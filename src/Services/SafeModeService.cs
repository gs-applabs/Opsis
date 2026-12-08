using System;
using System.IO;
using System.Runtime.InteropServices;

namespace MotionDesk.Services
{
    // Safe mode (v2.0 handoff, Φάση 1 §S, ΥΠΟΧΡΕΩΤΙΚΟ) — αν η εφαρμογή κρασάρει στην εκκίνηση ≥2
    // φορές στη σειρά, ή ο χρήστης κρατάει Shift κατά την εκκίνηση, η επόμενη εκκίνηση γίνεται
    // χωρίς wallpaper/plugins/αυτόματη επαναφορά "Last Session" — μόνο το βασικό UI. Ο μετρητής
    // μηδενίζεται μετά από 30s επιτυχούς λειτουργίας (βλ. MarkStartupHealthy, καλείται από ένα
    // one-shot Timer στο TrayApplicationContext).
    public static class SafeModeService
    {
        private static string CounterPath => Path.Combine(AppPaths.AppDataFolder, "startup_counter.txt");

        public static bool IsSafeMode { get; private set; }
        public static bool TriggeredByShift { get; private set; }
        public static int ConsecutiveFailedStartups { get; private set; }

        // Καλείται ΟΣΟ ΤΟ ΔΥΝΑΤΟΝ ΝΩΡΙΤΕΡΑ στο Main() — πριν αρχικοποιηθεί οτιδήποτε βαρύ (wallpaper,
        // plugins). Αυξάνει τον μετρητή ΠΡΙΝ ξέρουμε αν αυτή η εκτέλεση θα πετύχει· αν η εφαρμογή
        // κρασάρει πριν προλάβει να καλέσει MarkStartupHealthy(), ο μετρητής μένει αυξημένος και η
        // ΕΠΟΜΕΝΗ εκκίνηση το βλέπει.
        public static void EvaluateAtStartup()
        {
            // Before reading startup settings or admitting any optional owners.
            // Unresolved conflicts abort startup instead of loading a mixed profile.
            OpsisRecoveryHub.RecoverInterruptedSettingsRestore();
            TriggeredByShift = IsShiftHeld();
            ConsecutiveFailedStartups = ReadCounter();
            IsSafeMode = TriggeredByShift || ConsecutiveFailedStartups >= 2;
            // If persistence fails, do not admit optional desktop services in
            // this session. A corrupt or inaccessible counter is not a clean boot.
            if (!TryWriteCounter(NextCounter(ConsecutiveFailedStartups))) IsSafeMode = true;
        }

        private static bool _recoveryRequired;
        internal static void MarkRecoveryRequired()
        {
            _recoveryRequired = true;
            IsSafeMode = true;
            TryWriteCounter(Math.Max(2, ConsecutiveFailedStartups));
        }

        public static void MarkStartupHealthy()
        {
            if (!_recoveryRequired) TryWriteCounter(0);
        }

        // A clean deliberate exit before the 30-second healthy milestone is not
        // a new startup failure, but must not erase earlier real failures either.
        internal static int CounterAfterCleanEarlyExit(int previousFailures) => Math.Max(0, previousFailures);
        internal static void MarkCleanEarlyExit()
        {
            if (!_recoveryRequired) TryWriteCounter(CounterAfterCleanEarlyExit(ConsecutiveFailedStartups));
        }

        internal static int NextCounter(int previousFailures) =>
            previousFailures == int.MaxValue ? int.MaxValue : Math.Max(0, previousFailures) + 1;

        internal static int ParseCounter(string text) =>
            int.TryParse(text.Trim(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int value) ? value : 2;

        private static bool IsShiftHeld() => (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;

        private static int ReadCounter()
        {
            try
            {
                using var stream = new FileStream(CounterPath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                char[] buffer = new char[65];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                return count == buffer.Length ? 2 : ParseCounter(new string(buffer, 0, count));
            }
            catch (FileNotFoundException) { return 0; } // genuine first launch
            catch (Exception) { return 2; } // unknown history: conservative recovery
        }

        private static bool TryWriteCounter(int n)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.AppDataFolder);
                // Reuse the existing flushed atomic writer. Do not recover a
                // stale backup as a healthy startup counter on a failed read.
                AtomicFile.WriteAllText(CounterPath, n.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return true;
            }
            catch (Exception) { return false; }
        }

        private const int VK_SHIFT = 0x10;
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
    }
}
