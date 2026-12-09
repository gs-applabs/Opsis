using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MotionDesk.Widgets;

namespace MotionDesk.Services
{
    // Ζητήθηκε ρητά "δυνατότητα φόρτωσης video μεμονωμένων ή playlists με αρχεία zip/7zip" —
    // εξάγει ένα .zip/.7z σε φάκελο κάτω από το AppData και επιστρέφει τα βίντεο που βρέθηκαν
    // μέσα (αναδρομικά), ώστε να προστεθούν στο Wallpaper Library σαν να τα είχε προσθέσει ο
    // χρήστης ένα-ένα ή μέσω "Προσθήκη φακέλου".
    public static class ArchivePlaylistService
    {
        public static readonly string[] SupportedArchiveExtensions = { ".zip", ".7z" };

        private static string ExtractRootDir => Path.Combine(AppPaths.AppDataFolder, "extracted_playlists");

        public static bool IsArchive(string path) =>
            SupportedArchiveExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

        // .7z δεν έχει built-in υποστήριξη στο .NET (σε αντίθεση με .zip, System.IO.Compression) —
        // αντί να προστεθεί μια νέα, βαριά εξάρτηση (π.χ. SevenZipSharp) μόνο για αυτό, γίνεται
        // shell-out στο ήδη εγκατεστημένο 7-Zip του χρήστη, ίδιο μοτίβο με το FFmpeg
        // (WmvConversionService.FindFfmpeg) — ένα προαιρετικό εξωτερικό εργαλείο, όχι bundled.
        public static string? FindSevenZip()
        {
            string[] candidates =
            {
                "7z",
                @"C:\Program Files\7-Zip\7z.exe",
                @"C:\Program Files (x86)\7-Zip\7z.exe",
            };
            foreach (var candidate in candidates)
            {
                try
                {
                    if (DependencyManagerService.ProbeExecutable(candidate, "-h", 2000, 0, 1)) return candidate;
                }
                catch { }
            }
            return null;
        }

        public static bool IsSevenZipAvailable => FindSevenZip() != null;

        public static void OpenSevenZipDownloadPage()
        {
            try { Process.Start(new ProcessStartInfo("https://www.7-zip.org/download.html") { UseShellExecute = true }); }
            catch { }
        }

        // Εξάγει το αρχείο (zip ή 7z) και επιστρέφει όλα τα αρχεία βίντεο που βρέθηκαν μέσα,
        // αναδρομικά. Γυρνάει άδεια λίστα (όχι exception) αν η εξαγωγή αποτύχει ή δεν βρέθηκαν
        // βίντεο, ώστε ο caller να συνεχίσει κανονικά με τα υπόλοιπα επιλεγμένα αρχεία.
        private static readonly object ExtractGate = new();

        public static List<string> ExtractVideos(string archivePath)
        {
            // Publish only a complete extraction. Old pre-v2 folders can contain
            // failed partial imports; keep their files for existing wallpaper references.
            lock (ExtractGate)
            {
                string? staging = null;
                try
                {
                    if (!IsArchive(archivePath) || !File.Exists(archivePath)) return new();
                    MotionDesk.Containers.NativeMigration.RejectReparsePath(ExtractRootDir);
                    Directory.CreateDirectory(ExtractRootDir);
                    var destination = Path.Combine(ExtractRootDir, Path.GetFileNameWithoutExtension(archivePath) + "_" + QuickHash(archivePath) + "_v2");
                    MotionDesk.Containers.NativeMigration.RejectReparsePath(destination);
                    if (Directory.Exists(destination)) return ReadExtractedVideos(destination);

                    staging = Path.Combine(ExtractRootDir, ".pending-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(staging);
                    bool extracted = string.Equals(Path.GetExtension(archivePath), ".zip", StringComparison.OrdinalIgnoreCase)
                        ? ExtractZip(archivePath, staging) : ExtractSevenZip(archivePath, staging);
                    if (!extracted || ReadExtractedVideos(staging).Count == 0) return new();
                    MotionDesk.Containers.NativeMigration.RejectReparsePath(destination);
                    Directory.Move(staging, destination);
                    staging = null;
                    return ReadExtractedVideos(destination);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
                {
                    RotatingLogger.Write("Playlist extraction failed: " + ex.Message);
                    return new();
                }
                finally
                {
                    if (staging != null)
                    {
                        try
                        {
                            MotionDesk.Containers.NativeMigration.RejectReparsePath(staging);
                            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        { RotatingLogger.Write("Playlist temporary cleanup deferred: " + ex.Message); }
                    }
                }
            }
        }

        internal static List<string> ReadExtractedVideos(string root)
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(root);
            var pending = new Stack<string>();
            var result = new List<string>();
            pending.Push(root);
            int inspected = 0;
            long bytes = 0;
            while (pending.TryPop(out var folder))
            {
                foreach (var path in Directory.EnumerateFileSystemEntries(folder))
                {
                    if (++inspected > 20000) throw new InvalidDataException("Playlist archive entry quota exceeded.");
                    var attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("Linked playlist archive entry.");
                    if ((attributes & FileAttributes.Directory) != 0) { pending.Push(path); continue; }
                    long length = new FileInfo(path).Length;
                    if (length > 8L * 1024 * 1024 * 1024 || length > 16L * 1024 * 1024 * 1024 - bytes)
                        throw new InvalidDataException("Playlist archive expanded size quota exceeded.");
                    bytes += length;
                    if (length > 0 && WallpaperSettings.SupportedVideoExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                        result.Add(path);
                }
            }
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        private static bool ExtractZip(string archivePath, string destDir)
        {
            try { SafeZip.Extract(archivePath, destDir); return true; }
            catch (Exception ex) { RotatingLogger.Write("zip extraction refused: " + ex.Message); return false; }
        }

        private static bool ExtractSevenZip(string archivePath, string destDir)
        {
            string? sevenZip = FindSevenZip();
            if (sevenZip == null) return false;
            try
            {
                // ArgumentList (όχι interpolated Arguments string) — μια διαδρομή που περιέχει " θα έσπαγε
                // το parsing της γραμμής εντολών (ή, χειρότερα, θα μπορούσε να εισάγει επιπλέον ορίσματα).
                var psi = new ProcessStartInfo(sevenZip) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
                psi.ArgumentList.Add("x");
                psi.ArgumentList.Add(Path.GetFullPath(archivePath));
                psi.ArgumentList.Add("-o" + destDir);
                psi.ArgumentList.Add("-y");
                using var proc = Process.Start(psi);
                if (proc == null) return false;
                // Το 7z γράφει συνεχώς λίστα αρχείων στο stdout — αν το pipe δεν διαβάζεται γεμίζει και
                // το 7z μπλοκάρει για πάντα (το UI thread περιμένει εδώ). Αδειάζουμε και τα δύο ασύγχρονα.
                var drainOutput = proc.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
                var drainErrors = proc.StandardError.BaseStream.CopyToAsync(Stream.Null);
                proc.StandardInput.Close();
                // Broken/password-protected archives or external tools must not
                // leave an import waiting forever. No interactive console exists.
                if (!proc.WaitForExit((int)TimeSpan.FromMinutes(15).TotalMilliseconds))
                {
                    try { proc.Kill(entireProcessTree: true); proc.WaitForExit(5000); } catch { }
                    return false;
                }
                if (!System.Threading.Tasks.Task.WhenAll(drainOutput, drainErrors).Wait(TimeSpan.FromSeconds(5))) return false;
                return proc.ExitCode == 0;
            }
            catch { return false; }
        }

        private static string QuickHash(string path)
        {
            try
            {
                var info = new FileInfo(path);
                string raw = $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
                using var sha = System.Security.Cryptography.SHA1.Create();
                byte[] bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(raw));
                return Convert.ToHexString(bytes)[..10];
            }
            catch { return Guid.NewGuid().ToString("N")[..10]; }
        }
    }
}
