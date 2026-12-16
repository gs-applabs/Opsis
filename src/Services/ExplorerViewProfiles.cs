using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Win32;

namespace MotionDesk.Services
{
    /// <summary>
    /// P0 Explorer view profiles: reversible, current-user Windows settings only.
    /// No Explorer injection, binary patching, elevation or third-party dependency.
    /// </summary>
    public static class ExplorerViewProfiles
    {
        private const string AdvancedPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        private static readonly (string Path, string Name)[] Entries =
        {
            (AdvancedPath, "HideFileExt"),
            (AdvancedPath, "Hidden"),
            (AdvancedPath, "UseCompactMode"),
            (AdvancedPath, "LaunchTo"),
            (AdvancedPath, "ShowStatusBar"),
            (AdvancedPath, "ShowSyncProviderNotifications"),
            (AdvancedPath, "ShowPreviewHandlers")
        };
        public static string BackupPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Opsis", "Backups", "explorer-view-before-opsis.json");

        public sealed class ValueSnapshot
        {
            public string Path { get; set; } = "";
            public string Name { get; set; } = "";
            public bool Exists { get; set; }
            public int Value { get; set; }
            public bool RestoreOnReset { get; set; } = true;
        }

        public static bool HasBackup => File.Exists(BackupPath);
        private static readonly object Gate = new();

        private static int? ReadRaw(string name)
        {
            using var key = Registry.CurrentUser.OpenSubKey(AdvancedPath, false);
            var raw = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (raw == null) return null;
            if (raw is not int value || key!.GetValueKind(name) != RegistryValueKind.DWord)
                throw new InvalidDataException("Unexpected Explorer registry value type: " + name);
            return value;
        }

        private static void WriteRaw(string name, int? value)
        {
            if (value == null)
            {
                using var key = Registry.CurrentUser.OpenSubKey(AdvancedPath, true);
                key?.DeleteValue(name, false);
                return;
            }
            using var writable = Registry.CurrentUser.CreateSubKey(AdvancedPath, true)
                ?? throw new InvalidOperationException("Cannot open Explorer preferences.");
            writable.SetValue(name, value.Value, RegistryValueKind.DWord);
        }

        private static void CheckRuntimeHold()
        {
            if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold)
                throw new InvalidOperationException("Windows compatibility review required.");
        }

        private static void ApplyVerified(IReadOnlyDictionary<string, int?> before, IReadOnlyDictionary<string, int?> changes)
        {
            try { ShellPreferenceTransaction.Apply(before, changes, ReadRaw, WriteRaw, CheckWritable); }
            finally { NotifyExplorer(); }
        }


        public static void BackupIfMissing()
        {
            lock (Gate) BackupCore(Entries.Select(x => x.Name), new Dictionary<string,int?>());
        }

        internal static List<ValueSnapshot> ExtendBackup(IEnumerable<ValueSnapshot> saved, IEnumerable<string> changed, Func<string,int?> read)
        {
            var result = saved.ToList();
            var names = changed.ToHashSet(StringComparer.Ordinal);
            if (names.Any(n => !Entries.Any(x => x.Name == n))) throw new ArgumentException("Unsupported Explorer preference.");
            foreach (var (path, name) in Entries)
            {
                bool touched = names.Contains(name);
                if (!touched && !Entries.Take(4).Any(x => x.Name == name)) continue;
                int index = result.FindIndex(x => x.Path == path && x.Name == name);
                if (index >= 0 && (result[index].RestoreOnReset || !touched)) continue;
                var raw = read(name);
                var value = new ValueSnapshot { Path = path, Name = name, Exists = raw.HasValue, Value = raw.GetValueOrDefault(), RestoreOnReset = touched };
                if (index < 0) result.Add(value);
                else result[index] = value;
            }
            return result;
        }

        private static void BackupCore(IEnumerable<string> changed, IReadOnlyDictionary<string,int?> before)
        {
            var values = HasBackup ? ReadBackup() : new List<ValueSnapshot>();
            var extended = ExtendBackup(values, changed, name => before.TryGetValue(name,out var original) ? original : ReadRaw(name));
            if (extended.SequenceEqual(values)) return;
            MotionDesk.Containers.NativeMigration.RejectReparsePath(BackupPath);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(BackupPath + ".bak");
            Directory.CreateDirectory(Path.GetDirectoryName(BackupPath)!);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(BackupPath);
            AtomicFile.WriteAllText(BackupPath, JsonSerializer.Serialize(extended, new JsonSerializerOptions { WriteIndented = true }));
        }

        public static Dictionary<string,int> ReadOptions() =>
            Entries.ToDictionary(x => x.Name, x => ReadOption(x.Name), StringComparer.Ordinal);

        public static void ApplyProductivity()
        {
            ApplyOptions(new Dictionary<string, int>
            {
                ["HideFileExt"] = 0, ["Hidden"] = 1, ["UseCompactMode"] = 1, ["LaunchTo"] = 1
            });
        }

        /// <summary>Read one of the explicitly supported Explorer settings.</summary>
        public static int ReadOption(string name)
        {
            if (Array.FindIndex(Entries, e => e.Name == name) < 0)
                throw new ArgumentOutOfRangeException(nameof(name));
            return ReadRaw(name) ?? DefaultValue(name);
        }

        private static int DefaultValue(string name) => name switch
            {
                "HideFileExt" => 1,
                "Hidden" => 2,
                "UseCompactMode" => 0,
                "LaunchTo" => 2,
                "ShowStatusBar" or "ShowSyncProviderNotifications" or "ShowPreviewHandlers" => 1,
                _ => 0
            };

        /// <summary>Apply an individual Explorer preference, preserving the P0 backup.</summary>
        public static bool IsValid(string name, int value) => name switch
            {
                "HideFileExt" or "UseCompactMode" or "ShowStatusBar" or "ShowSyncProviderNotifications" or "ShowPreviewHandlers" => value is 0 or 1,
                "Hidden" => value is 1 or 2,
                "LaunchTo" => value is 1 or 2,
                _ => false
            };

        private static void CheckWritable()
        {
            OpsisModCompatibility.RequireDirectNativeWrite("Explorer");
        }

        public static void ApplyOption(string name, int value)
        {
            // Preserve the single-option API contract used by legacy callers and ShellSmoke.
            if (Array.FindIndex(Entries, e => e.Name == name) < 0) throw new ArgumentOutOfRangeException(nameof(name));
            if (!IsValid(name, value)) throw new ArgumentOutOfRangeException(nameof(value));
            ApplyOptions(new Dictionary<string, int> { [name] = value });
        }

        internal static void ApplyObservedOption(string name, int value, int expected) =>
            ApplyOptions(new Dictionary<string, int> { [name] = value },
                new Dictionary<string, int> { [name] = expected });

        // Validate the entire selection before any write. Preserve exact prior
        // value presence, not the display default; one Shell notification per batch.
        public static void ApplyOptions(IReadOnlyDictionary<string, int> options, IReadOnlyDictionary<string,int>? expected = null)
        {
            ArgumentNullException.ThrowIfNull(options);
            var requested = options.ToArray();
            if (requested.Length > Entries.Length || requested.Any(x => !IsValid(x.Key, x.Value)))
                throw new ArgumentException("Unsupported Explorer preference.", nameof(options));
            lock (Gate)
            {
                CheckWritable();
                var before = requested.ToDictionary(x => x.Key, x => ReadRaw(x.Key), StringComparer.Ordinal);
                if (expected != null && requested.Any(x => !expected.TryGetValue(x.Key,out var value) || (before[x.Key] ?? DefaultValue(x.Key)) != value))
                    throw new InvalidOperationException("Explorer preferences changed outside Opsis. Refresh first.");
                var changes = requested.Where(x => (before[x.Key] ?? DefaultValue(x.Key)) != x.Value)
                    .ToDictionary(x => x.Key, x => (int?)x.Value, StringComparer.Ordinal);
                if (changes.Count == 0) return;
                BackupCore(changes.Keys, before);
                ApplyVerified(before, changes);
            }
        }

        private static List<ValueSnapshot> ReadBackup()
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(BackupPath);
            using var input = new FileStream(BackupPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(BackupPath);
            if (input.Length is <= 0 or > 32768) throw new InvalidDataException("Explorer backup size invalid.");
            var bytes = new byte[32769];
            var count = input.ReadAtLeast(bytes, bytes.Length, false);
            if (count > 32768) throw new InvalidDataException("Explorer backup too large.");
            int start = count >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            using var doc = JsonDocument.Parse(bytes.AsMemory(start, count - start));
            PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Invalid Explorer backup.");
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("Path", out _) || !item.TryGetProperty("Name", out _) ||
                    !item.TryGetProperty("Exists", out _) || !item.TryGetProperty("Value", out _) ||
                    item.EnumerateObject().Any(x => x.Name is not ("Path" or "Name" or "Exists" or "Value" or "RestoreOnReset")))
                    throw new InvalidDataException("Incomplete or unsupported Explorer backup item.");
            }
            var values = doc.RootElement.Deserialize<List<ValueSnapshot>>()
                ?? throw new InvalidDataException("Invalid Explorer backup.");
            if (values.Count < 4 || values.Count > Entries.Length) throw new InvalidDataException("Unexpected Explorer backup format.");
            foreach (var value in values)
                if (value == null || value.Path != AdvancedPath || Array.FindIndex(Entries, x => x.Name == value.Name) < 0 ||
                    values.FindAll(x => x != null && x.Name == value.Name).Count != 1)
                    throw new InvalidDataException("Invalid Explorer backup item.");
            foreach (var (_, name) in Entries[..4])
                if (!values.Exists(x => x.Name == name)) throw new InvalidDataException("Missing original Explorer backup item.");
            if (!values.Any(x => x.RestoreOnReset) || values.Any(x => !x.RestoreOnReset && !Entries.Take(4).Any(k => k.Name == x.Name)))
                throw new InvalidDataException("Invalid Explorer backup ownership.");
            return values;
        }

        // Review only. The existing ApplyOptions transaction remains the only writer.
        public sealed record PreferenceDelta(string Name, int Before, int After);
        public static IReadOnlyList<PreferenceDelta> ReviewChanges(IReadOnlyDictionary<string,int> observed,
            IReadOnlyDictionary<string,int> requested)
        {
            if (observed.Count != Entries.Length || requested.Count != Entries.Length)
                throw new InvalidDataException("A complete Explorer preference snapshot is required.");
            var rows = new List<PreferenceDelta>();
            foreach (var (_, name) in Entries)
            {
                if (!observed.TryGetValue(name, out int before) || !requested.TryGetValue(name, out int after) ||
                    !IsValid(name, before) || !IsValid(name, after))
                    throw new InvalidDataException("Invalid Explorer preference: " + name);
                if (before != after) rows.Add(new PreferenceDelta(name,before,after));
            }
            return rows;
        }

        public static void Restore()
        {
            lock (Gate)
            {
                CheckWritable();
                if (!HasBackup) throw new FileNotFoundException("No Explorer settings backup found.", BackupPath);
                var changes = ReadBackup().Where(x => x.RestoreOnReset).ToDictionary(x => x.Name, x => x.Exists ? (int?)x.Value : null, StringComparer.Ordinal);
                var before = changes.Keys.ToDictionary(name => name, ReadRaw, StringComparer.Ordinal);
                ApplyVerified(before, changes);
            }
        }

        private static void NotifyExplorer()
        {
            // SHCNE_ASSOCCHANGED; Shell may apply some view changes on next Explorer window.
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll")]
        private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
    }
}
