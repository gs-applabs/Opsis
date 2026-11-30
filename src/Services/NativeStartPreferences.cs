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
        ("Start_IrisRecommendations", Advanced, 1)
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
        ApplyVerifiedChanges(before, changes, ReadValue, Write, () =>
        {
            if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold)
                throw new InvalidOperationException("Windows compatibility review required.");
        });
    }

    // Shared verified transaction for apply and restore. Injectable I/O permits
    // regression tests without editing the test machine's Start preferences.
    internal static void ApplyVerifiedChanges(
        IReadOnlyDictionary<string, int?> before, IReadOnlyDictionary<string, int?> changes,
        Func<string, int?> read, Action<string, int?> write, Action checkWritable)
    {
        var attempted = new List<string>();
        try
        {
            foreach (var pair in changes)
            {
                if (before[pair.Key] == pair.Value) continue;
                checkWritable();
                if (read(pair.Key) != before[pair.Key])
                    throw new InvalidOperationException("Start preference changed outside Opsis: " + pair.Key);
                attempted.Add(pair.Key);
                write(pair.Key, pair.Value);
                if (read(pair.Key) != pair.Value)
                    throw new IOException("Start preference could not be verified: " + pair.Key);
            }
        }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            foreach (var id in attempted.AsEnumerable().Reverse())
            {
                try
                {
                    var current = read(id);
                    if (current == before[id]) continue;
                    if (current != changes[id])
                        throw new InvalidOperationException("Start rollback refused external change: " + id);
                    write(id, before[id]);
                    if (read(id) != before[id]) throw new IOException("Start rollback verification failed: " + id);
                }
                catch (Exception ex) { errors.Add(ex); }
            }
            if (errors.Count > 1)
                throw new AggregateException("Start update and rollback failed; original backup retained.", errors);
            throw;
        }
    }

    public static void Apply(Dictionary<string, int> changes)
    {
        if (changes.Any(p => !IsValid(p.Key, p.Value))) throw new InvalidDataException("Invalid Start preference.");
        lock (Gate)
        {
            CheckWritable();
            var before = Read();
            if (changes.All(p => before[p.Key] == p.Value)) return;
            if (!HasBackup)
                AtomicFile.WriteAllText(BackupPath, JsonSerializer.Serialize(before));
            ApplyChanges(before, changes.ToDictionary(p => p.Key, p => (int?)p.Value, StringComparer.Ordinal));
        }
    }

    public static void Restore()
    {
        lock (Gate)
        {
            CheckWritable();
            if (!HasBackup || new FileInfo(BackupPath).Length > 4096)
                throw new InvalidDataException("Start backup unavailable or invalid.");
            var saved = JsonSerializer.Deserialize<Dictionary<string, int?>>(File.ReadAllText(BackupPath))
                ?? throw new InvalidDataException("Invalid Start backup.");
            if (saved.Count != Options.Length || Options.Any(x => !saved.ContainsKey(x.Id)) ||
                saved.Any(p => p.Value.HasValue && !IsValid(p.Key, p.Value.Value)))
                throw new InvalidDataException("Invalid Start backup values.");
            ApplyChanges(Read(), saved);
        }
    }

    public static void OpenWindowsSettings(bool folders = false)
    {
        Process.Start(new ProcessStartInfo(folders ? "ms-settings:personalization-start-places" : "ms-settings:personalization-start") { UseShellExecute = true });
    }
}
