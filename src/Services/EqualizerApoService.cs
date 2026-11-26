using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace MotionDesk.Services
{
    // ΠΡΑΓΜΑΤΙΚΗ, system-wide ενίσχυση ήχου — ζητήθηκε ρητά μετά από έρευνα στο πραγματικό FXSound
    // repo (github.com/fxsound2/fxsound-app): επιβεβαιώθηκε (WebFetch στο ίδιο το repo) ότι ΑΚΟΜΑ
    // ΚΙ ΕΚΕΙ η πραγματική επεξεργασία system-wide ήχου γίνεται μέσω ΞΕΧΩΡΙΣΤΟΥ, ΚΛΕΙΣΤΟΥ virtual
    // audio driver ("FxSound Audio Enhancer virtual audio driver") — ΔΕΝ περιλαμβάνεται καν στο
    // ίδιο το open-source repo τους. Ένα τέτοιο driver χρειάζεται kernel-mode driver signing
    // (ακόμα πιο απαιτητικό από απλό code-signing certificate) — εκτός εμβέλειας εδώ.
    //
    // Η ΠΡΑΓΜΑΤΙΚΗ, εφικτή λύση (βρέθηκε μέσω έρευνας παρόμοιων GitHub projects, π.χ.
    // github.com/psidex/EACS): το Equalizer APO (equalizerapo.sourceforge.io) είναι ένα ΗΔΗ
    // δωρεάν, ανοιχτού κώδικα, ήδη-υπογεγραμμένο, ευρέως-εμπιστευμένο (εκατομμύρια downloads)
    // πραγματικό Windows Audio Processing Object — τρέχει ΜΕΣΑ στο audiodg.exe του ίδιου του
    // Windows, system-wide, ΧΩΡΙΣ κανένα virtual driver. Ελέγχεται απλά γράφοντας το δικό του
    // config.txt (ίδιο ακριβώς μοτίβο ενσωμάτωσης με FFmpeg/7-Zip σε αυτό το project: ανίχνευση
    // εξωτερικού, ήδη-λυμένου εργαλείου αντί να ξαναγραφτεί ο τροχός). Δεν αγγίζουμε το υπόλοιπο
    // config.txt του χρήστη — προσθέτουμε ΜΟΝΟ μία γραμμή "Include: MotionDesk.txt" (αν λείπει)
    // και γράφουμε το δικό μας preset σε ΞΕΧΩΡΙΣΤΟ αρχείο.
    public static class EqualizerApoService
    {
        /// <summary>Μόνο για δοκιμές: ανακατεύθυνση σε προσωρινό φάκελο αντί για το πραγματικό Equalizer APO.</summary>
        internal static string? ConfigDirOverride;
        private static string ConfigDir => ConfigDirOverride ?? @"C:\Program Files\EqualizerAPO\config";
        private static string ConfigFile => Path.Combine(ConfigDir, "config.txt");
        private static string MotionDeskIncludeFile => Path.Combine(ConfigDir, "Opsis.txt");
        private const string IncludeLine = "Include: Opsis.txt";
        // Από τη μετονομασία "MotionDesk" -> "Opsis": ο παλιός include-γραμμή/αρχείο καθαρίζονται
        // στο επόμενο ApplyPreset ώστε να μη μείνει ένα "ορφανό" παλιό preset ενεργό στο σύστημα
        // του χρήστη για πάντα (το config.txt του EqualizerAPO είναι εξωτερικό, κοινόχρηστο αρχείο —
        // δεν το διαβάζει κανείς άλλος μέσα στην εφαρμογή για να το μεταναστεύσει αλλού).
        private static readonly object WriteGate = new();
        private const int ConfigByteLimit = 1024 * 1024;
        private const string LegacyIncludeLine = "Include: MotionDesk.txt";

        public static bool IsInstalled => Directory.Exists(ConfigDir) && File.Exists(ConfigFile);

        public static void OpenDownloadPage()
        {
            try { Process.Start(new ProcessStartInfo("https://equalizerapo.sourceforge.io/") { UseShellExecute = true }); }
            catch { }
        }

        // Γράφει το preset ως πραγματικά parametric EQ filters (Equalizer APO syntax) στο δικό
        // μας Opsis.txt, και εγγυάται ότι το config.txt το συμπεριλαμβάνει (Include) — δεν
        // πειράζει τίποτα άλλο που έχει ήδη ο χρήστης στο config.txt του.
        public static (bool Success, string Message) ApplyPreset(string presetName, bool confirmed = false)
        {
            if (!confirmed) return (false, "Explicit system-wide EQ confirmation required.");
            if (!IsInstalled) return (false, LocalizationManager.T("Apo.NotFound"));

            string filters = presetName switch
            {
                "Bass Boost" => "Preamp: -3 dB\nFilter 1: ON LSC Fc 120 Hz Gain 7.0 dB Q 0.70\n",
                "Treble Boost" => "Preamp: -3 dB\nFilter 1: ON HSC Fc 6500 Hz Gain 6.0 dB Q 0.70\n",
                "Vocal Boost" => "Preamp: -2 dB\nFilter 1: ON PK Fc 2500 Hz Gain 5.0 dB Q 1.0\n",
                "Loudness" => "Preamp: -4 dB\nFilter 1: ON LSC Fc 100 Hz Gain 6.0 dB Q 0.70\nFilter 2: ON HSC Fc 9000 Hz Gain 5.0 dB Q 0.70\n",
                _ => "Preamp: 0 dB\n", // "Flat"
            };

            return WriteInclude(filters);
        }

        /// <summary>Εφαρμόζει ένα προφίλ 10 ζωνών (ή εισαγμένο από το Waveframe / αρχείο Equalizer APO) σε ΟΛΟ το σύστημα.</summary>
        public static (bool Success, string Message) ApplyProfile(AudioEqProfile profile, bool confirmed = false)
        {
            if (!confirmed) return (false, "Explicit system-wide EQ confirmation required.");
            if (!IsInstalled) return (false, LocalizationManager.T("Apo.NotFound"));
            try { return WriteInclude(profile.ToEqualizerApo()); }
            catch (InvalidDataException ex) { return (false, ex.Message); }
        }

        // Κοινή εγγραφή: δικό μας Opsis.txt + (μία φορά) η γραμμή Include στο config.txt. Δεν πειράζει τίποτα άλλο του χρήστη.
        private static byte[] ReadBounded(string path)
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (input.Length > ConfigByteLimit) throw new InvalidDataException("APO configuration exceeds safe quota.");
            var bytes = new byte[(int)input.Length];
            input.ReadExactly(bytes);
            return bytes;
        }

        private static string Decode(byte[] bytes)
        {
            using var reader = new StreamReader(new MemoryStream(bytes), System.Text.Encoding.UTF8, true);
            return reader.ReadToEnd();
        }

        // Plain-text APO files are not JSON settings. Publish complete flushed
        // text by rename, never truncate a live config or remove the legacy file.
        private static void Publish(string path, byte[] bytes)
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
            string stage = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { output.Write(bytes); output.Flush(flushToDisk: true); }
                MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
                File.Move(stage, path, overwrite: true);
            }
            finally { try { File.Delete(stage); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        private static (bool Success, string Message) WriteInclude(string filters)
        {
            // an isolated run (self-test, UI audit: OPSIS_APPDATA) must never change the SYSTEM-WIDE equalizer of the machine it runs on
            if (ConfigDirOverride == null && AppSettings.IsIsolatedForTests()) return (false, "isolated test run: the system equalizer is not changed");
            lock (WriteGate)
            {
                try
                {
                    var originalConfig = ReadBounded(ConfigFile);
                    MotionDesk.Containers.NativeMigration.RejectReparsePath(MotionDeskIncludeFile);
                    byte[]? originalOwned = File.Exists(MotionDeskIncludeFile) ? ReadBounded(MotionDeskIncludeFile) : null;
                    string existing = Decode(originalConfig);
                    var lines = existing.Split('\n').ToList();
                    int removed = lines.RemoveAll(l => l.Trim() == LegacyIncludeLine);
                    bool hasInclude = lines.Any(l => l.Trim() == IncludeLine);
                    string updated = removed > 0 ? string.Join("\n", lines) : existing;
                    if (!hasInclude)
                    {
                        string newline = existing.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
                        updated += (updated.Length > 0 && !updated.EndsWith("\n") ? newline : "") + IncludeLine + newline;
                    }
                    var owned = System.Text.Encoding.UTF8.GetBytes("// Generated by Opsis (Audio Enhancement).\n" + filters);
                    if (owned.Length > ConfigByteLimit || System.Text.Encoding.UTF8.GetByteCount(updated) > ConfigByteLimit)
                        throw new InvalidDataException("APO configuration exceeds safe quota.");
                    bool ownedChanged = originalOwned == null || !originalOwned.SequenceEqual(owned);
                    // Recheck the observed config before changing either file.
                    if (!ReadBounded(ConfigFile).SequenceEqual(originalConfig))
                        throw new IOException("APO configuration changed; review it before applying.");
                    if (ownedChanged) Publish(MotionDeskIncludeFile, owned);
                    try
                    {
                        if (!ReadBounded(ConfigFile).SequenceEqual(originalConfig))
                            throw new IOException("APO configuration changed; review it before applying.");
                        if (updated != existing)
                            Publish(ConfigFile, System.Text.Encoding.UTF8.GetBytes(updated));
                    }
                    catch (Exception failure)
                    {
                        // Only restore bytes still owned by this transaction.
                        // Never overwrite an external edit during error recovery.
                        if (ownedChanged)
                        {
                            try
                            {
                                if (!ReadBounded(MotionDeskIncludeFile).SequenceEqual(owned))
                                    throw new IOException("APO include changed externally; automatic restore refused.");
                                if (originalOwned == null) File.Delete(MotionDeskIncludeFile);
                                else Publish(MotionDeskIncludeFile, originalOwned);
                            }
                            catch (Exception restore)
                            { return (false, "APO update and include recovery failed: " + failure.Message + "; " + restore.Message); }
                        }
                        throw;
                    }
                    return (true, "OK");
                }
                catch (UnauthorizedAccessException) { return (false, LocalizationManager.T("Apo.NoWriteAccess")); }
                catch (InvalidDataException ex) { return (false, ex.Message); }
                catch (IOException ex) { return (false, ex.Message); }
            }
        }
    }
}
