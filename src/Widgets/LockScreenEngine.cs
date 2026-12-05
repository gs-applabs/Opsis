using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace MotionDesk.Widgets
{
    // Φόντο οθόνης κλειδώματος — επίσημος μηχανισμός Personalization CSP
    // (HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\PersonalizationCSP), ο ίδιος που
    // χρησιμοποιούν εργαλεία MDM/Intune για να ορίσουν lock screen image. Απαιτεί εγγραφή σε
    // HKLM, άρα δικαιώματα διαχειριστή — αντί να απαιτεί ολόκληρη η εφαρμογή elevated εκκίνηση,
    // ανοίγει έναν ελάχιστο elevated "helper" (η ίδια η exe, με κρυφό όρισμα γραμμής εντολών) ΜΟΝΟ
    // για αυτή τη μία εγγραφή registry — βλ. Program.cs. Σε Windows Home edition αυτό το κλειδί
    // μπορεί να αγνοηθεί από το shell (η CSP/policy μηχανή είναι πιο περιορισμένη εκεί)· η οθόνη
    // το αναφέρει καθαρά αντί να προσποιείται εγγύηση.
    internal static class LockScreenEngine
    {
        private const string PersonalizationCspKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\PersonalizationCSP";

        public static string GetWindowsEdition()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                return key?.GetValue("EditionID") as string ?? "Unknown";
            }
            catch (Exception) { return "Unknown"; }
        }

        public static bool IsHomeEdition() =>
            GetWindowsEdition().Contains("Core", StringComparison.OrdinalIgnoreCase);

        public static string? GetCurrentLockScreenImagePath()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(PersonalizationCspKey);
                return key?.GetValue("LockScreenImagePath") as string;
            }
            catch (Exception) { return null; }
        }

        private const string JournalKey = @"SOFTWARE\Opsis\LockScreenBackup";
        private static readonly string[] Names = { "LockScreenImagePath", "LockScreenImageUrl", "LockScreenImageStatus" };
        internal sealed record PolicyValue(bool Present, int Kind, string Text, int Number);
        private sealed record Journal(Dictionary<string, PolicyValue> Original, Dictionary<string, PolicyValue> Before, Dictionary<string, PolicyValue> Applied);
        private static PolicyValue Missing => new(false, 0, "", 0);

        private static PolicyValue ReadPolicy(RegistryKey hive, string policyKey, string name)
        {
            using var key = hive.OpenSubKey(policyKey);
            var raw = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (raw == null) return Missing;
            var kind = key!.GetValueKind(name);
            if (kind == RegistryValueKind.DWord && raw is int number) return new(true, (int)kind, "", number);
            if (kind is RegistryValueKind.String or RegistryValueKind.ExpandString && raw is string value && value.Length <= 4096)
                return new(true, (int)kind, value, 0);
            throw new InvalidDataException("Unsupported lock-screen policy value: " + name);
        }

        private static void WritePolicy(RegistryKey hive, string policyKey, string name, PolicyValue value)
        {
            if (!value.Present)
            {
                using var existing = hive.OpenSubKey(policyKey, true);
                existing?.DeleteValue(name, false); existing?.Flush(); return;
            }
            using var key = hive.CreateSubKey(policyKey);
            key.SetValue(name, value.Kind == (int)RegistryValueKind.DWord ? (object)value.Number : value.Text, (RegistryValueKind)value.Kind);
            key.Flush();
        }

        private static bool ValidMap(Dictionary<string, PolicyValue>? map) => map != null && map.Count == Names.Length &&
            Names.All(name => map.TryGetValue(name, out var value) && value != null && value.Text != null && value.Text.Length <= 4096 &&
                (!value.Present ? value == Missing : value.Kind == (int)RegistryValueKind.DWord && value.Text.Length == 0 ||
                    (value.Kind == (int)RegistryValueKind.String || value.Kind == (int)RegistryValueKind.ExpandString) && value.Number == 0));

        private static Journal? ReadJournal(RegistryKey hive, string journalKey)
        {
            using var key = hive.OpenSubKey(journalKey);
            var raw = key?.GetValue("State", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (raw == null) return null;
            if (raw is not string json || json.Length > 131072) throw new InvalidDataException("Invalid lock-screen backup.");
            var journal = System.Text.Json.JsonSerializer.Deserialize<Journal>(json);
            if (journal == null || !ValidMap(journal.Original) || !ValidMap(journal.Before) || !ValidMap(journal.Applied))
                throw new InvalidDataException("Invalid lock-screen backup.");
            return journal;
        }

        private static void SaveJournal(RegistryKey hive, string journalKey, Journal journal)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(journal);
            if (json.Length > 131072) throw new InvalidDataException("Lock-screen backup exceeds quota.");
            using var key = hive.CreateSubKey(journalKey);
            key.SetValue("State", json, RegistryValueKind.String); key.Flush();
        }

        internal static bool OwnedPolicy(PolicyValue current, PolicyValue original, PolicyValue before, PolicyValue applied) =>
            current == original || current == before || current == applied;

        private static void RunExclusive(Action action)
        {
            using var mutex = new System.Threading.Mutex(false, @"Global\Opsis.LockScreen.Policy");
            bool entered = false;
            try
            {
                try { entered = mutex.WaitOne(0); } catch (System.Threading.AbandonedMutexException) { entered = true; }
                if (!entered) throw new InvalidOperationException("Another lock-screen change is running.");
                action();
            }
            finally { if (entered) mutex.ReleaseMutex(); }
        }

        public static void WriteLockScreenRegistry(string imagePath)
        {
            Services.OpsisScreensaverStudio.RequireLocalImage(imagePath);
            if (Path.GetExtension(imagePath).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".bmp"))
                throw new InvalidDataException("Unsupported lock-screen image format.");
            RunExclusive(() => ApplyPolicyCore(Registry.LocalMachine, PersonalizationCspKey, JournalKey, imagePath));
        }

        // Internal seam, no arbitrary registry paths exposed by the elevated CLI.
        internal static void ApplyPolicyCore(RegistryKey hive, string policyKey, string journalKey, string imagePath)
        {
                PolicyValue Read(string name) => ReadPolicy(hive, policyKey, name);
                void Write(string name, PolicyValue value) => WritePolicy(hive, policyKey, name, value);
                var before = Names.ToDictionary(name => name, Read);
                var journal = ReadJournal(hive, journalKey);
                // Unowned existing values may belong to MDM or an older Opsis version.
                if (journal == null && before.Values.Any(v => v.Present))
                    throw new InvalidOperationException("Existing lock-screen policy has no Opsis ownership backup. Use Windows or your administrator.");
                if (journal != null && Names.Any(name => !OwnedPolicy(before[name], journal.Original[name], journal.Before[name], journal.Applied[name])))
                    throw new InvalidOperationException("Lock-screen policy changed outside Opsis.");
                var next = new Dictionary<string, PolicyValue>
                {
                    [Names[0]] = new(true, (int)RegistryValueKind.String, imagePath, 0),
                    [Names[1]] = new(true, (int)RegistryValueKind.String, imagePath, 0),
                    [Names[2]] = new(true, (int)RegistryValueKind.DWord, "", 1)
                };
                var original = journal?.Original ?? before;
                SaveJournal(hive, journalKey, new(original, before, next));
                Services.ShellPreferenceTransaction.Apply(before, next, Read, Write, () => { });
                SaveJournal(hive, journalKey, new(original, next, next));
        }

        public static void ClearLockScreenRegistry()
        {
            RunExclusive(() => RestorePolicyCore(Registry.LocalMachine, PersonalizationCspKey, JournalKey));
        }

        internal static void RestorePolicyCore(RegistryKey hive, string policyKey, string journalKey)
        {
                PolicyValue Read(string name) => ReadPolicy(hive, policyKey, name);
                void Write(string name, PolicyValue value) => WritePolicy(hive, policyKey, name, value);
                var journal = ReadJournal(hive, journalKey);
                if (journal == null) throw new InvalidOperationException("No owned lock-screen backup. Existing policy was not modified.");
                var before = Names.ToDictionary(name => name, Read);
                if (Names.Any(name => !OwnedPolicy(before[name], journal.Original[name], journal.Before[name], journal.Applied[name])))
                    throw new InvalidOperationException("Lock-screen policy changed outside Opsis.");
                Services.ShellPreferenceTransaction.Apply(before, journal.Original, Read, Write, () => { });
                using var key = hive.OpenSubKey(journalKey, true);
                key?.DeleteValue("State", false); key?.Flush();
        }

        // "Auto-detect failure": όχι με Scheduled Task (μοιάζει με persistence mechanism που
        // χρησιμοποιεί και malware — ρητή απόφαση να ΜΗΝ το κάνουμε έτσι). Αντ' αυτού το ίδιο το
        // Opsis, στην κανονική του εκκίνηση με τα Windows, ελέγχει αν η τρέχουσα τιμή registry
        // ταιριάζει ακόμα με το αναμενόμενο αρχείο· αν όχι (π.χ. το επανέφερε ένα Windows update ή
        // το άλλαξε ο χρήστης από το Settings app), εμφανίζει ένα pop-up με κουμπί στον χρήστη για να
        // το ενεργοποιήσει ξανά ή όχι — βλ. TrayApplicationContext.CheckLockScreenFollowsWallpaper.
        public static bool MatchesExpected(string expectedPath) =>
            string.Equals(GetCurrentLockScreenImagePath(), expectedPath, StringComparison.OrdinalIgnoreCase);

        // Καλείται από το κύριο UI — ανοίγει elevated instance της ίδιας exe μόνο για αυτή την
        // ενέργεια (εμφανίζει το πραγματικό UAC prompt των Windows), περιμένει να τελειώσει, μετά
        // διαβάζει πίσω την τιμή για να επιβεβαιώσει αν πέτυχε.
        public static bool TrySetLockScreenImageElevated(string imagePath, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (Services.SafeModeService.IsSafeMode || Services.WindowsUpdateGuard.RequiresReview || Services.WindowsUpdateGuard.RuntimeHold)
            { errorMessage = "Windows compatibility review required."; return false; }
            try
            {
                Services.WindowsUpdateGuard.RequireNativeWrite();
                string exePath = Environment.ProcessPath!;
                // ArgumentList, όχι interpolated string — ειδικά εδώ που η επανεκκίνηση γίνεται elevated
                // (Verb=runas): μια διαδρομή με " θα μπορούσε αλλιώς να σπάσει/αλλάξει τα ορίσματα της
                // ανυψωμένης διεργασίας.
                var psi = new ProcessStartInfo(exePath)
                {
                    UseShellExecute = true,
                    Verb = "runas"
                };
                psi.ArgumentList.Add("--set-lockscreen");
                psi.ArgumentList.Add(imagePath);
                using var proc = Process.Start(psi);
                if (proc == null || !proc.WaitForExit(15000)) { errorMessage = "Helper completion not verified."; return false; }
                if (proc.ExitCode != 0) { errorMessage = "Lock-screen policy change refused or failed; backup retained."; return false; }
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                errorMessage = "cancelled"; // ο χρήστης αρνήθηκε το UAC prompt
                return false;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }

            return string.Equals(GetCurrentLockScreenImagePath(), imagePath, StringComparison.OrdinalIgnoreCase);
        }

        // Ίδιο μοτίβο με το TrySetLockScreenImageElevated, για την αντίστροφη ενέργεια.
        public static bool TryResetLockScreenElevated(out string errorMessage)
        {
            errorMessage = string.Empty;
            try
            {
                string exePath = Environment.ProcessPath!;
                var psi = new ProcessStartInfo(exePath) { UseShellExecute = true, Verb = "runas" };
                psi.ArgumentList.Add("--reset-lockscreen");
                using var proc = Process.Start(psi);
                if (proc == null || !proc.WaitForExit(15000)) { errorMessage = "Helper completion not verified."; return false; }
                if (proc.ExitCode != 0) { errorMessage = "Lock-screen policy change refused or failed; backup retained."; return false; }
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                errorMessage = "cancelled";
                return false;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }

            return true; // helper verified exact original policy, which may contain a value
        }
    }
}
