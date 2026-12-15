using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace MotionDesk.Services
{
    /// <summary>
    /// Safe Windows 11 taskbar presets. HKCU-only, opt-in and reversible.
    /// Does not hook Explorer, patch system binaries or replace Start.
    /// </summary>
    public static class TaskbarViewProfiles
    {
        private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        private const string Search = @"Software\Microsoft\Windows\CurrentVersion\Search";
        private const string SearchHover = @"Software\Microsoft\Windows\CurrentVersion\Feeds\DSB";
        private static readonly (string Path, string Name)[] Keys =
        {
            (Advanced, "TaskbarAl"),           // 0 left, 1 center (Windows 11)
            (Advanced, "TaskbarDa"),           // Widgets visibility
            (Advanced, "ShowTaskViewButton"), // Task View visibility
            (Search, "SearchboxTaskbarMode"),   // Search display (build dependent)
            (Advanced, "TaskbarGlomLevel"),
            (Advanced, "MMTaskbarGlomLevel"),
            (Advanced, "TaskbarBadges"),
            (Advanced, "MMTaskbarEnabled"),
            (Advanced, "MMTaskbarMode"),
            (Advanced, "TaskbarFlashing"),
            (Advanced, "ShowSecondsInSystemClock"),
            (Advanced, "TaskbarSd"), // Show desktop at the far corner
            (Advanced, "TaskbarSn"), // Allow sharing a window; never initiates sharing
            (SearchHover, "OpenOnHover") // Search flyout preference; build dependent
        };

        public sealed class SavedValue
        {
            public string Path { get; set; } = "";
            public string Name { get; set; } = "";
            public bool Exists { get; set; }
            public int Value { get; set; }
            // Old backups did not distinguish untouched baseline entries. Preserve their historical semantics.
            public bool RestoreOnReset { get; set; } = true;
        }

        public static string BackupPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Opsis", "Backups", "taskbar-before-opsis.json");

        public static bool HasBackup => File.Exists(BackupPath);
        // Historical public member name; admission follows the current product floor.
        public static bool IsWindows11 => WindowsPlatformCapabilities.IsSupportedHost;

        private static readonly object PreferenceGate = new();

        public static void ApplyMinimal() => ApplyOptions(new Dictionary<string, int>
        {
            ["TaskbarAl"] = 0, ["TaskbarDa"] = 0, ["ShowTaskViewButton"] = 0, ["SearchboxTaskbarMode"] = 0
        });

        public static void ApplyStandard() => ApplyOptions(new Dictionary<string, int>
        {
            ["TaskbarAl"] = 1, ["TaskbarDa"] = 1, ["ShowTaskViewButton"] = 1, ["SearchboxTaskbarMode"] = 1
        });

        private static int? ReadRaw(string name)
        {
            var entry = Keys.Single(x => x.Name == name);
            using var key = Registry.CurrentUser.OpenSubKey(entry.Path, false);
            var raw = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (raw == null) return null;
            if (raw is not int value || key!.GetValueKind(name) != RegistryValueKind.DWord)
                throw new InvalidDataException("Unexpected Taskbar registry value type: " + name);
            return value;
        }

        private static void WriteRaw(string name, int? value)
        {
            var entry = Keys.Single(x => x.Name == name);
            if (value == null)
            {
                using var key = Registry.CurrentUser.OpenSubKey(entry.Path, true);
                key?.DeleteValue(name, false);
                return;
            }
            using var writable = Registry.CurrentUser.CreateSubKey(entry.Path)
                ?? throw new InvalidOperationException("Could not access Taskbar registry settings.");
            writable.SetValue(name, value.Value, RegistryValueKind.DWord);
        }

        private static void CheckRuntimeHold()
        {
            if (!IsWindows11 || SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold)
                throw new InvalidOperationException("Windows compatibility review required.");
        }

        // Windows (User Choice Protection Driver) refuses writes of the Widgets button value by other programs.
        // It is applied on its own, so that a refusal never takes the other preferences down with it.
        private const string Protected = "TaskbarDa";
        private static string? _protectedNotice;

        /// <summary>Message for the user when the last apply or restore had to leave a Windows-protected preference as it was; null otherwise.</summary>
        internal static string? TakeProtectedNotice() => Interlocked.Exchange(ref _protectedNotice, null);

        private static void ApplyVerified(IReadOnlyDictionary<string, int?> before, IReadOnlyDictionary<string, int?> changes, bool onlyRequest)
        {
            _protectedNotice = null;
            try
            {
                ApplySkippingProtected(before, changes, Protected,
                    part => ShellPreferenceTransaction.Apply(before, part, ReadRaw, WriteRaw, CheckWritable),
                    () =>
                    {
                        _protectedNotice = LocalizationManager.T("Taskbar.WidgetsProtected");
                        RotatingLogger.Write("Taskbar: Windows refused to change " + Protected + " (protected setting).");
                        if (onlyRequest) throw new InvalidOperationException(_protectedNotice);
                    });
            }
            finally { NotifyShell(); }
        }

        internal static void ApplySkippingProtected(IReadOnlyDictionary<string, int?> before, IReadOnlyDictionary<string, int?> changes,
            string protectedName, Action<IReadOnlyDictionary<string, int?>> apply, Action refused)
        {
            var rest = changes.Where(x => x.Key != protectedName).ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
            if (rest.Count > 0) apply(rest);
            if (!changes.TryGetValue(protectedName, out var value) || before[protectedName] == value) return;
            try { apply(new Dictionary<string, int?>(StringComparer.Ordinal) { [protectedName] = value }); }
            catch (UnauthorizedAccessException) { refused(); }
        }

        public static void ApplyOptions(IReadOnlyDictionary<string, int> options) => ApplyOptions(options, null);

        public static void ApplyOptions(IReadOnlyDictionary<string, int> options, IReadOnlyDictionary<string, int>? expected)
        {
            ArgumentNullException.ThrowIfNull(options);
            var requested = options.ToArray();
            if (requested.Length > Keys.Length || requested.Any(x => !IsValid(x.Key, x.Value)))
                throw new ArgumentException("Unsupported Taskbar preference.", nameof(options));
            if (!IsWindows11) throw new PlatformNotSupportedException("Windows 11 24H2 or later (x64) is required.");
            lock (PreferenceGate)
            {
                CheckWritable();
                var before = requested.ToDictionary(x => x.Key, x => ReadRaw(x.Key), StringComparer.Ordinal);
                if (expected != null && requested.Any(x => !expected.TryGetValue(x.Key, out var value) ||
                    (before[x.Key] ?? DefaultValue(x.Key)) != value))
                    throw new InvalidOperationException("Taskbar preferences changed outside Opsis. Refresh first.");
                var changes = requested.Where(x => before[x.Key] != x.Value)
                    .ToDictionary(x => x.Key, x => (int?)x.Value, StringComparer.Ordinal);
                if (changes.Count == 0) return;
                BackupIfMissing(changes.Keys, before);
                ApplyVerified(before, changes, requested.Length == 1);
            }
        }

        /// <summary>Read only known Taskbar preferences; defaults follow Windows 11.</summary>
        public static int ReadOption(string name)
        {
            var index = Array.FindIndex(Keys, entry => entry.Name == name);
            if (index < 0) throw new ArgumentOutOfRangeException(nameof(name));
            return ReadRaw(name) ?? DefaultValue(name);
        }

        private static int DefaultValue(string name) => name switch
            {
                "TaskbarAl" => 1,
                "TaskbarDa" => 1,
                "ShowTaskViewButton" => 1,
                "SearchboxTaskbarMode" => 1,
                "TaskbarGlomLevel" or "MMTaskbarGlomLevel" or "MMTaskbarMode" => 0,
                "TaskbarBadges" or "MMTaskbarEnabled" or "TaskbarFlashing" or "TaskbarSd" or "TaskbarSn" or "OpenOnHover" => 1,
                "ShowSecondsInSystemClock" => 0,
                _ => 0
            };

        internal static void ApplyObservedOption(string name, int value, int expected) =>
            ApplyOptions(new Dictionary<string, int> { [name] = value },
                new Dictionary<string, int> { [name] = expected });

        /// <summary>Change one supported Taskbar option and retain the original P0 backup.</summary>
        public static void ApplyOption(string name, int value)
        {
            if (!IsWindows11) throw new PlatformNotSupportedException("Windows 11 24H2 or later (x64) is required.");
            var index = Array.FindIndex(Keys, entry => entry.Name == name);
            if (index < 0) throw new ArgumentOutOfRangeException(nameof(name));
            bool valid = IsValid(name, value);
            if (!valid) throw new ArgumentOutOfRangeException(nameof(value));
            ApplyOptions(new Dictionary<string, int> { [name] = value });
        }

        public static bool IsValid(string name, int value) =>
            Array.FindIndex(Keys, x => x.Name == name) >= 0 &&
            (name == "SearchboxTaskbarMode" ? value is >= 0 and <= 3 :
            name is "TaskbarGlomLevel" or "MMTaskbarGlomLevel" or "MMTaskbarMode" ? value is >= 0 and <= 2 : value is 0 or 1);

        private static void CheckWritable()
        {
            if (!IsWindows11) throw new PlatformNotSupportedException("Windows 11 24H2 or later (x64) is required.");
            OpsisModCompatibility.RequireDirectNativeWrite("Taskbar");
        }

        private static List<SavedValue> ReadBackup()
        {
            if (new FileInfo(BackupPath).Length > 32768) throw new InvalidDataException("Taskbar backup too large.");
            var values = JsonSerializer.Deserialize<List<SavedValue>>(File.ReadAllText(BackupPath))
                ?? throw new InvalidDataException("Invalid Taskbar backup.");
            if (values.Count < 4 || values.Count > Keys.Length) throw new InvalidDataException("Unexpected Taskbar backup.");
            foreach (var value in values)
                if (value == null || Array.FindIndex(Keys, x => x.Path == value.Path && x.Name == value.Name) < 0 ||
                    values.FindAll(x => x != null && x.Name == value.Name).Count != 1)
                    throw new InvalidDataException("Invalid Taskbar backup item.");
            foreach (var (_, name) in Keys[..4])
                if (!values.Exists(x => x.Name == name)) throw new InvalidDataException("Missing original Taskbar backup item.");
            if (!values.Any(x => x.RestoreOnReset) || values.Any(x => !x.RestoreOnReset && !Keys.Take(4).Any(k => k.Name == x.Name)))
                throw new InvalidDataException("Invalid Taskbar backup ownership.");
            return values;
        }

        public static void Restore()
        {
            lock (PreferenceGate)
            {
                CheckWritable();
                if (!HasBackup) throw new FileNotFoundException("Taskbar backup missing.", BackupPath);
                var changes = ReadBackup().Where(x => x.RestoreOnReset).ToDictionary(x => x.Name, x => x.Exists ? (int?)x.Value : null, StringComparer.Ordinal);
                var before = changes.Keys.ToDictionary(name => name, ReadRaw, StringComparer.Ordinal);
                ApplyVerified(before, changes, false);
            }
        }

        // Preserve the original four-key backup format; append newer preferences
        // only on first actual change, using the same snapshot as the transaction.
        internal static List<SavedValue> ExtendBackup(IEnumerable<SavedValue> saved, IEnumerable<string> changed,
            Func<string,int?> read)
        {
            var result = saved.ToList();
            var names = changed.ToHashSet(StringComparer.Ordinal);
            if (names.Any(n => !Keys.Any(k => k.Name == n)))
                throw new ArgumentException("Unsupported Taskbar backup preference.");
            foreach (var (path, name) in Keys)
            {
                if (!names.Contains(name) && !Keys.Take(4).Any(k => k.Name == name)) continue;
                int index = result.FindIndex(x => x.Path == path && x.Name == name);
                bool touched = names.Contains(name);
                if (index >= 0 && (result[index].RestoreOnReset || !touched)) continue;
                var raw = read(name);
                var entry = new SavedValue { Path = path, Name = name, Exists = raw.HasValue,
                    Value = raw.GetValueOrDefault(), RestoreOnReset = touched };
                if (index < 0) result.Add(entry);
                else result[index] = entry; // First real edit: capture the current value, not the earlier baseline.
            }
            return result;
        }

        private static void BackupIfMissing(IEnumerable<string> changed, IReadOnlyDictionary<string,int?> before)
        {
            var values = HasBackup ? ReadBackup() : new List<SavedValue>();
            var extended = ExtendBackup(values, changed, name => before.TryGetValue(name,out var original) ? original : ReadRaw(name));
            if (extended.SequenceEqual(values)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(BackupPath)!);
            AtomicFile.WriteAllText(BackupPath, JsonSerializer.Serialize(extended, new JsonSerializerOptions { WriteIndented = true }));
        }

        private static string AutoHideBackup => Path.Combine(AppPaths.AppDataFolder, "native-taskbar-autohide.json");
        private static readonly object AutoHideGate = new();

        [StructLayout(LayoutKind.Sequential)]
        private struct AppBarData
        {
            public uint Size;
            public IntPtr Window;
            public uint CallbackMessage, Edge;
            public int Left, Top, Right, Bottom;
            public IntPtr Parameter;
        }

        [DllImport("shell32.dll")]
        private static extern UIntPtr SHAppBarMessage(uint message, ref AppBarData data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindWindow(string className, string? windowName);

        private static AppBarData AppBar() => new() { Size = (uint)Marshal.SizeOf<AppBarData>() };
        public static int ReadAutoHide()
        {
            var shell = FindWindow("Shell_TrayWnd", null);
            if (shell == IntPtr.Zero) throw new InvalidOperationException("Native taskbar is not available.");
            var data = AppBar();
            int state = (SHAppBarMessage(4, ref data).ToUInt64() & 1) != 0 ? 1 : 0;
            if (FindWindow("Shell_TrayWnd", null) != shell)
                throw new InvalidOperationException("Native taskbar changed during read.");
            return state;
        }

        /// <summary>True when the native taskbar window exists (Explorer is running): the state is neither read nor written without it.</summary>
        public static bool ShellPresent => FindWindow("Shell_TrayWnd", null) != IntPtr.Zero;

        private static void RequireShell()
        {
            if (!ShellPresent) throw new InvalidOperationException("Native taskbar is not available (Explorer is not running).");
        }

        private static void SetAutoHide(int value)
        {
            WindowsUpdateGuard.RequireNativeWrite();
            var data = AppBar();
            // ABM_SETSTATE requires the HWND. Windows 7+ always-on-top is
            // implicit and ABM_GETSTATE no longer returns its bit.
            data.Window = FindWindow("Shell_TrayWnd", null);
            if (data.Window == IntPtr.Zero) throw new InvalidOperationException("Native taskbar is not available.");
            data.Parameter = new IntPtr(2 | value);
            SHAppBarMessage(10, ref data);
            if (ReadAutoHide() != value) throw new InvalidOperationException("Native taskbar did not accept auto-hide change.");
        }

        public static void ApplyAutoHide(int value) => ApplyAutoHide(value, null);

        public static void ApplyAutoHide(int value, int? expected)
        {
            if (value is not (0 or 1)) throw new ArgumentOutOfRangeException(nameof(value));
            if (expected.HasValue && expected.Value is not (0 or 1)) throw new ArgumentOutOfRangeException(nameof(expected));
            lock (AutoHideGate)
            {
                CheckWritable();
                if (AppSettings.Peek().ReplaceWindowsTaskbar) throw new InvalidOperationException("Turn off Opsis taskbar replacement first.");
                RequireShell();
                int before = ReadAutoHide();
                if (expected.HasValue && before != expected.Value)
                    throw new InvalidOperationException("Native taskbar auto-hide changed outside Opsis. Refresh first.");
                if (before == value) return;
                if (!File.Exists(AutoHideBackup))
                    AtomicFile.WriteAllText(AutoHideBackup, JsonSerializer.Serialize(before));
                // Keep the original backup if the shell disappears or readback
                // fails: a failed verification does not prove the write never happened.
                ShellPreferenceTransaction.Apply(
                    new Dictionary<string, int?> { ["auto-hide"] = before },
                    new Dictionary<string, int?> { ["auto-hide"] = value },
                    _ => { RequireShell(); return ReadAutoHide(); },
                    (_, requested) => SetAutoHide(requested!.Value),
                    () => { CheckRuntimeHold(); RequireShell(); });
            }
        }

        public static void RestoreAutoHide()
        {
            lock (AutoHideGate)
            {
                CheckWritable();
                if (!File.Exists(AutoHideBackup)) return;
                if (new FileInfo(AutoHideBackup).Length > 32) throw new InvalidDataException("Invalid auto-hide backup.");
                int original = JsonSerializer.Deserialize<int>(AtomicFile.ReadAllText(AutoHideBackup));
                if (original is not (0 or 1)) throw new InvalidDataException("Invalid auto-hide backup.");
                if (AppSettings.Peek().ReplaceWindowsTaskbar) throw new InvalidOperationException("Turn off Opsis taskbar replacement first.");
                RequireShell();
                int before = ReadAutoHide();
                ShellPreferenceTransaction.Apply(
                    new Dictionary<string, int?> { ["auto-hide"] = before },
                    new Dictionary<string, int?> { ["auto-hide"] = original },
                    _ => { RequireShell(); return ReadAutoHide(); },
                    (_, requested) => SetAutoHide(requested!.Value),
                    () => { CheckRuntimeHold(); RequireShell(); });
                RequireShell();
                if (ReadAutoHide() != original) throw new IOException("Native taskbar auto-hide restore could not be verified.");
                File.Delete(AutoHideBackup); // restored: the next change takes a fresh backup of the then-current state
            }
        }

        public static void OpenWindowsStartSettings()
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:personalization-start") { UseShellExecute = true });
        }

        public static void OpenWindowsTaskbarSettings()
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:taskbar") { UseShellExecute = true });
        }

        private static void NotifyShell()
        {
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            // Grouping, badges and alignment are re-read by the taskbar only on this message; without it
            // the change (and the restore) waits for the next Explorer restart.
            SendNotifyMessage(new IntPtr(0xFFFF), 0x001A /* WM_SETTINGCHANGE */, IntPtr.Zero, "TraySettings");
        }

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool SendNotifyMessage(IntPtr window, uint message, IntPtr wParam, string lParam);
    }
}
