using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Win32;

namespace MotionDesk.Services;

/// <summary>Documented Windows Start preferences only. No process injection, policy
/// override, pinned database edits or Explorer restart. Values may be ignored by
/// particular Windows builds or policy; confirm in the Windows Start UI.</summary>
public static class NativeStartPreferences
{
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string Start = @"Software\Microsoft\Windows\CurrentVersion\Start";
    private static readonly (string Id, string Path, int Max)[] Options =
    {
        ("Start_Layout", Advanced, 2),
        ("ShowAllPinsList", Start, 1),
        ("Start_IrisRecommendations", Advanced, 1),
        ("ShowRecentList", Start, 1),
        ("Start_TrackDocs", Advanced, 1)
    };
    private static readonly object Gate = new();
    private static string BackupPath => Path.Combine(AppPaths.AppDataFolder, "native-start-original.json");
    public static bool HasBackup => File.Exists(BackupPath);
    public static bool IsSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);
    public static bool IsValid(string id, int value) =>
        Options.Any(x => x.Id == id && value >= 0 && value <= x.Max);

    private static void CheckWritable()
    {
        if (!IsSupported) throw new PlatformNotSupportedException("Windows 11 is required.");
        if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold)
            throw new InvalidOperationException("Windows compatibility review required.");
        var mods = OpsisModCompatibility.ScanCached();
        if (mods.Any(x => x.Risk == "High" ||
            (x.Product.StartsWith("Windhawk: ", StringComparison.Ordinal) && x.Area == "Start")))
            throw new InvalidOperationException("Competing Start customization detected. Review it before applying Opsis preferences.");
    }

    public static Dictionary<string, int?> Read()
    {
        var values = new Dictionary<string, int?>(StringComparer.Ordinal);
        foreach (var entry in Options)
        {
            values.Add(entry.Id, ReadValue(entry.Id));
        }
        return values;
    }

    private static int? ReadValue(string id)
    {
        var entry = Options.Single(x => x.Id == id);
        using var key = Registry.CurrentUser.OpenSubKey(entry.Path, false);
        var raw = key?.GetValue(id, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (raw == null) return null;
        if (raw is not int value || key!.GetValueKind(id) != RegistryValueKind.DWord || !IsValid(id, value))
            throw new InvalidDataException("Unsupported current Start preference: " + id);
        return value;
    }

    private static void Write(string id, int? value)
    {
        var entry = Options.Single(x => x.Id == id);
        if (value == null)
        {
            using var key = Registry.CurrentUser.OpenSubKey(entry.Path, true);
            key?.DeleteValue(entry.Id, false);
        }
        else
        {
            using var key = Registry.CurrentUser.CreateSubKey(entry.Path);
            key.SetValue(entry.Id, value.Value, RegistryValueKind.DWord);
        }
    }

    private static void ApplyChanges(Dictionary<string, int?> before, Dictionary<string, int?> changes)
    {
        ApplyVerifiedChanges(before, changes, ReadValue, Write, CheckWritable);
    }

    // Shared verified transaction for apply and restore. Injectable I/O permits
    // regression tests without editing the test machine's Start preferences.
    internal static void ApplyVerifiedChanges(
        IReadOnlyDictionary<string, int?> before, IReadOnlyDictionary<string, int?> changes,
        Func<string, int?> read, Action<string, int?> write, Action checkWritable) =>
        ShellPreferenceTransaction.Apply(before, changes, read, write, checkWritable);

    internal static Dictionary<string,int?> ExtendBackup(Dictionary<string,int?> saved, IReadOnlyDictionary<string,int?> before, IEnumerable<string> requested)
    {
        if (saved.Count > Options.Length ||
            saved.Any(p => !Options.Any(x => x.Id == p.Key) || p.Value.HasValue && !IsValid(p.Key,p.Value.Value)))
            throw new InvalidDataException("Invalid Start backup values.");
        var result = new Dictionary<string,int?>(saved,StringComparer.Ordinal);
        foreach (var id in requested)
        {
            if (!Options.Any(x=>x.Id==id) || !before.TryGetValue(id,out var value) || value.HasValue && !IsValid(id,value.Value))
                throw new InvalidDataException("Invalid Start backup extension.");
            result.TryAdd(id,value);
        }
        return result;
    }

    private static Dictionary<string,int?> LoadBackup()
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(BackupPath);
        using var stream = new FileStream(BackupPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(BackupPath);
        if (stream.Length is <= 0 or > 4096) throw new InvalidDataException("Start backup unavailable or invalid.");
        var bytes = new byte[4097];
        int count = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (count > 4096) throw new InvalidDataException("Start backup oversized.");
        using var reader = new StreamReader(new MemoryStream(bytes, 0, count, writable: false), System.Text.Encoding.UTF8, true);
        return ParseBackup(reader.ReadToEnd());
    }

    internal static Dictionary<string,int?> ParseBackup(string json)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(json) > 4096) throw new InvalidDataException("Start backup oversized.");
        using var document = JsonDocument.Parse(json);
        PluginCapabilityManifest.RequireUniqueFields(document.RootElement);
        var saved = document.RootElement.Deserialize<Dictionary<string,int?>>()
            ?? throw new InvalidDataException("Invalid Start backup.");
        if (saved.Count == 0) throw new InvalidDataException("Empty Start backup.");
        return ExtendBackup(saved,saved,Array.Empty<string>());
    }

    public static void Apply(Dictionary<string, int> changes, IReadOnlyDictionary<string,int?>? expected = null)
    {
        if (changes.Any(p => !IsValid(p.Key, p.Value))) throw new InvalidDataException("Invalid Start preference.");
        lock (Gate)
        {
            CheckWritable();
            var before = Read();
            if (expected != null && changes.Keys.Any(id => !expected.TryGetValue(id,out var value) || before[id] != value))
                throw new InvalidOperationException("Start preferences changed outside Opsis. Refresh first.");
            var changed = changes.Where(p=>before[p.Key]!=p.Value).ToDictionary(p=>p.Key,p=>(int?)p.Value,StringComparer.Ordinal);
            if (changed.Count == 0) return;
            // New backups own only explicitly modified preferences. Existing dictionary backups remain readable.
            var saved = HasBackup ? LoadBackup() : new Dictionary<string,int?>(StringComparer.Ordinal);
            var extended = ExtendBackup(saved,before,changed.Keys);
            if (!HasBackup || extended.Count != saved.Count)
            {
                MotionDesk.Containers.NativeMigration.RejectReparsePath(BackupPath);
                MotionDesk.Containers.NativeMigration.RejectReparsePath(BackupPath + ".bak");
                AtomicFile.WriteAllText(BackupPath, JsonSerializer.Serialize(extended));
            }
            ApplyChanges(before, changed);
        }
    }

    public static void Restore()
    {
        lock (Gate)
        {
            CheckWritable();
            var saved = LoadBackup();
            ApplyChanges(Read(), saved);
        }
    }

    public static void OpenWindowsSettings(bool folders = false)
    {
        Process.Start(new ProcessStartInfo(folders ? "ms-settings:personalization-start-places" : "ms-settings:personalization-start") { UseShellExecute = true });
    }
}
