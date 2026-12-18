using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MotionDesk.Services
{
    // Πραγματική λύση για το .wmv (όχι μόνο προειδοποίηση): μετατρέπει αυτόματα σε .webm (VP9/
    // Opus) μέσω FFmpeg πριν προστεθεί στο Wallpaper Studio, αφού το ενσωματωμένο player (WebView2/
    // Chromium) δεν έχει decoder για τον παλιό codec WMV3/VC-1. Επιλέχθηκε FFmpeg (εξωτερική
    // διεργασία, όχι COM) αντί για το legacy Windows Media Player ActiveX control ή για χειροποίητο
    // Media Foundation COM interop — και τα δύο θα απαιτούσαν εύθραυστο, μη-επαληθεύσιμο κώδικα
    // (ακριβές vtable/typelib interop) χωρίς πραγματική επιφάνεια εργασίας Windows διαθέσιμη εδώ
    // για ζωντανό έλεγχο· το FFmpeg είναι ο βιομηχανικός κανόνας γι' ακριβώς αυτή τη μετατροπή,
    // με σταθερό, καλά τεκμηριωμένο command-line interface.
    public static class WmvConversionService
    {
        private static string DefaultCacheDir
        {
            get
            {
                string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                if (string.IsNullOrWhiteSpace(videos))
                {
                    string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    if (string.IsNullOrWhiteSpace(profile)) return Path.Combine(AppPaths.AppDataFolder, "converted");
                    videos = Path.Combine(profile, "Videos");
                }
                return Path.Combine(videos, "Opsis");
            }
        }

        private static readonly System.Threading.SemaphoreSlim EncodeGate = new(1, 1);

        // Ο χρήστης μπορεί να επιλέξει δικό του φάκελο αποθήκευσης για ΟΛΑ τα μετατρεπόμενα
        // βίντεο (ζητήθηκε ρητά "να έχει επιλογή ο χρήστης το path αποθήκευσης") — προεπιλογή
        // είναι ο φάκελος Βίντεο/Opsis (AppData μόνο αν δεν υπάρχει διαδρομή προφίλ).
        public static string CacheDir
        {
            get
            {
                var custom = AppSettings.Load().WmvConversionOutputDir;
                return !string.IsNullOrWhiteSpace(custom) && Directory.Exists(Path.GetPathRoot(custom) ?? custom)
                    ? custom
                    : DefaultCacheDir;
            }
        }

        private static readonly object DetectionGate = new();
        private static string? _cachedFfmpegPath;
        private static DateTime _positiveUntil;

        public static string? FindFfmpeg()
        {
            lock (DetectionGate) return FindFfmpegLocked();
        }

        private static string? FindFfmpegLocked()
        {
            if (_cachedFfmpegPath != null && _positiveUntil > DateTime.UtcNow &&
                (_cachedFfmpegPath == "ffmpeg" || File.Exists(_cachedFfmpegPath))) return _cachedFfmpegPath;
            _cachedFfmpegPath = null;
            // Αρνητικό cache 30s: όταν το FFmpeg ΔΕΝ υπάρχει, κάθε κλήση (άνοιγμα σελίδας Ρυθμίσεων, κάθε
            // προσθήκη βίντεο) ξεκινούσε διεργασία probe + αναδρομική σάρωση του WinGet\Packages στο UI thread.
            if (_notFoundUntil > DateTime.UtcNow) return null;

            // 1) Ήδη στο PATH του συστήματος (π.χ. εγκαταστάθηκε από τον χρήστη ή μέσω winget).
            if (TryProbe("ffmpeg")) return CacheFfmpeg("ffmpeg");

            // 2) Προαιρετικό τοπικό αντίγραφο δίπλα στην εφαρμογή (ο χρήστης το τοποθέτησε ο
            // ίδιος, ή μελλοντικός installer bundle) — ΔΕΝ κατεβάζουμε τίποτα αυτόματα εμείς.
            string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg", "ffmpeg.exe");
            if (File.Exists(local) && TryProbe(local)) return CacheFfmpeg(local);

            // 3) WinGet εγκατάσταση (π.χ. "winget install Gyan.FFmpeg") — δεν βασιζόμαστε στο ΝΑ
            // έχει ήδη ανανεωθεί το PATH της τρέχουσας διεργασίας (οι μεταβλητές περιβάλλοντος
            // ΔΕΝ ανανεώνονται αυτόματα σε ήδη-τρέχουσες διεργασίες μετά από winget install, μόνο
            // σε νέες που ξεκινούν αφού το Explorer λάβει το WM_SETTINGCHANGE broadcast) — ψάχνουμε
            // απευθείας τους δύο γνωστούς φακέλους: το "shim" του WinGet (Links) και τον πραγματικό
            // φάκελο πακέτου (Packages\Gyan.FFmpeg_...\...\bin\ffmpeg.exe).
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string wingetLink = Path.Combine(localAppData, "Microsoft", "WinGet", "Links", "ffmpeg.exe");
            if (File.Exists(wingetLink) && TryProbe(wingetLink)) return CacheFfmpeg(wingetLink);

            string wingetPackages = Path.Combine(localAppData, "Microsoft", "WinGet", "Packages");
            if (Directory.Exists(wingetPackages))
            {
                try
                {
                    // Skip inaccessible folders and junctions; a stale first candidate must
                    // not hide a later working FFmpeg. Bound both traversal and probes.
                    var candidates = Directory.EnumerateDirectories(wingetPackages, "Gyan.FFmpeg_*", SearchOption.TopDirectoryOnly)
                        .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).Take(16)
                        .SelectMany(p => Directory.EnumerateFiles(p, "ffmpeg.exe", new EnumerationOptions
                        {
                            RecurseSubdirectories = true, MaxRecursionDepth = 5, IgnoreInaccessible = true,
                            AttributesToSkip = FileAttributes.ReparsePoint
                        }));
                    string? found = SelectWorkingCandidate(candidates, TryProbe);
                    if (found != null) return CacheFfmpeg(found);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            _notFoundUntil = DateTime.UtcNow.AddSeconds(30);
            return null;
        }

        // Shared fallback policy; a bounded number of distinct probes, no execution
        // of a directory or missing candidate. Tests inject only the probe.
        internal static string? SelectWorkingCandidate(IEnumerable<string> candidates, Func<string, bool> probe)
        {
            foreach (var candidate in candidates.Take(64).Distinct(StringComparer.OrdinalIgnoreCase).Take(8))
            {
                if (File.Exists(candidate) && probe(candidate)) return candidate;
            }
            return null;
        }

        private static DateTime _notFoundUntil = DateTime.MinValue;

        // Μετά από (ξανα)εγκατάσταση ζητάμε άμεση νέα ανίχνευση αντί να περιμένουμε τη λήξη του αρνητικού cache.
        public static void ResetDetection()
        {
            lock (DetectionGate) { _notFoundUntil = DateTime.MinValue; _positiveUntil = DateTime.MinValue; _cachedFfmpegPath = null; }
        }

        private static string CacheFfmpeg(string path)
        {
            _positiveUntil = DateTime.UtcNow.AddSeconds(30);
            return _cachedFfmpegPath = path;
        }

        private static bool TryProbe(string exe)
        {
            return DependencyManagerService.ProbeExecutable(exe, "-version", 2000, 0);
        }

        public static bool IsFfmpegAvailable => FindFfmpeg() != null;

        // Ανοίγει τη σελίδα λήψης σε browser — ΔΕΝ κατεβάζουμε/εκτελούμε τίποτα εμείς οι ίδιοι,
        // ο χρήστης εγκαθιστά το FFmpeg με δική του ρητή ενέργεια.
        // Κοινός, τοπικοποιημένος διάλογος "λείπει το FFmpeg" για όλα τα σημεία εισαγωγής .wmv.
        public static void PromptInstallFfmpeg(int wmvCount)
        {
            var choice = MessageBox.Show(
                string.Format(LocalizationManager.T("Dialog.FfmpegMissingFormat"), wmvCount),
                LocalizationManager.T("Dialog.FfmpegTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (choice == DialogResult.Yes) OpenFfmpegDownloadPage();
        }

        public static void OpenFfmpegDownloadPage()
        {
            try { Process.Start(new ProcessStartInfo("https://www.gyan.dev/ffmpeg/builds/") { UseShellExecute = true }); }
            catch { }
        }

        // Μετατρέπει ένα .wmv σε .webm ή .mp4, με cache βάσει μεγέθους+ημερομηνίας αρχείου ώστε να μην
        // ξαναμετατρέπεται το ίδιο αρχείο σε κάθε επανεκκίνηση της εφαρμογής.
        public static Task<string?> ConvertToMp4Async(string wmvPath) => ConvertAsync(wmvPath, false);

        public static Task<string?> ConvertToWebmAsync(string wmvPath) => ConvertAsync(wmvPath, true);

        private static async Task<string?> ConvertAsync(string wmvPath, bool webm)
        {
            await EncodeGate.WaitAsync().ConfigureAwait(false);
            try { return await ConvertCoreAsync(wmvPath, webm).ConfigureAwait(false); }
            finally { EncodeGate.Release(); }
        }

        private static async Task<string?> ConvertCoreAsync(string wmvPath, bool webm)
        {
            string? ffmpeg = await Task.Run(FindFfmpeg).ConfigureAwait(false);
            if (ffmpeg == null || !File.Exists(wmvPath)) return null;

            string extension = webm ? ".webm" : ".mp4";
            string outputPath;
            try
            {
                var cache = CacheDir;
                Directory.CreateDirectory(cache);
                outputPath = Path.Combine(cache, $"{Path.GetFileNameWithoutExtension(wmvPath)}_{QuickHash(wmvPath)}{extension}");
                if (File.Exists(outputPath) && new FileInfo(outputPath).Length > 0) return outputPath;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { return null; }

            // Γράφουμε πρώτα σε προσωρινό αρχείο και μετονομάζουμε μόνο σε επιτυχία — αλλιώς μια
            // διακοπή/αποτυχία άφηνε μισό αρχείο που το cache (File.Exists) θα επέστρεφε για πάντα
            // ως "έτοιμο". Το -pix_fmt yuv420p και το scale σε ζυγές διαστάσεις είναι απαραίτητα
            // για τους κωδικοποιητές (αλλιώς αποτυγχάνει σε WMV με περιττό πλάτος/ύψος ή μη-4:2:0 pixel format).
            string tempPath = outputPath + "." + Guid.NewGuid().ToString("N") + ".partial" + extension;
            // ArgumentList, όχι interpolated string — ένα " στο όνομα του αρχείου (έγκυρο σε NTFS)
            // θα έσπαγε το parsing των ορισμάτων του ffmpeg.
            var psi = new ProcessStartInfo(ffmpeg)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            foreach (var a in new[] { "-nostdin", "-y", "-i", wmvPath, "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2", "-pix_fmt", "yuv420p" })
                psi.ArgumentList.Add(a);
            string[] codecArgs = webm
                ? new[] { "-map", "0:v:0", "-map", "0:a:0?", "-c:v", "libvpx-vp9", "-deadline", "good", "-cpu-used", "4", "-row-mt", "1", "-threads", "2", "-b:v", "0", "-crf", "24", "-c:a", "libopus", "-b:a", "96k", "-f", "webm" }
                : new[] { "-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-c:a", "aac", "-movflags", "+faststart" };
            foreach (var a in codecArgs) psi.ArgumentList.Add(a);
            psi.ArgumentList.Add(tempPath);

            try
            {
                using var proc = Process.Start(psi);
                if (proc == null) return null;
                // ΚΡΙΣΙΜΟ: το FFmpeg γράφει συνεχώς πρόοδο στο stderr. Αν το pipe δεν διαβάζεται, γεμίζει
                // (~4KB) και το FFmpeg μπλοκάρει για πάντα — τα μεγάλα .wmv "κόλλαγαν" χωρίς σφάλμα.
                var errTask = proc.StandardError.BaseStream.CopyToAsync(Stream.Null);
                var outTask = proc.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
                await proc.WaitForExitAsync();
                await Task.WhenAll(errTask, outTask);

                if (proc.ExitCode == 0 && File.Exists(tempPath) && new FileInfo(tempPath).Length > 0)
                {
                    File.Move(tempPath, outputPath, overwrite: true);
                    return outputPath;
                }
                return null;
            }
            catch { return null; }
            finally
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            }
        }

        private static string QuickHash(string path)
        {
            try
            {
                var info = new FileInfo(path);
                string raw = $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
                using var sha = System.Security.Cryptography.SHA1.Create();
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                return Convert.ToHexString(bytes)[..10];
            }
            catch { return Guid.NewGuid().ToString("N")[..10]; }
        }
    }
}
