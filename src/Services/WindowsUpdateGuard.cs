using System;
using System.IO;
using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>
/// Cheap registry-fingerprint check before any optional shell integrations start.
/// On changed Windows build, puts invasive Opsis shell preferences into an explicit
/// review hold and captures user configuration. Does not patch Windows system files.
/// </summary>
public static class WindowsUpdateGuard
{
    public sealed class State
    {
        public int Schema { get; set; } = 1;
        public string LastApprovedFingerprint { get; set; } = "";
        public string PendingFingerprint { get; set; } = "";
        public string LastApprovedShellStamp { get; set; } = "";
        public string PendingShellStamp { get; set; } = "";
        public DateTime? DetectedUtc { get; set; }
        public string LastSnapshotId { get; set; } = "";
    }

    private static readonly object Gate = new();
    private static volatile bool _runtimeHold;
    private static volatile bool _restartRequired;
    public static bool RuntimeHold => _runtimeHold;
    private static string StateFile => Path.Combine(OpsisRecoveryHub.Root, "update-guard.json");

    public static State Read()
    {
        lock (Gate)
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(StateFile);
            if (!File.Exists(StateFile)) return new State();
            using var stream = new FileStream(StateFile, FileMode.Open, FileAccess.Read, FileShare.Read);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(StateFile);
            if (stream.Length is <= 0 or > 32 * 1024)
                throw new InvalidDataException("Update Guard state oversized or empty.");
            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Update Guard state changed during read.");
            ReadOnlyMemory<byte> json = bytes;
            if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf) json = json.Slice(3);
            using var doc = JsonDocument.Parse(json);
            PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
            var saved = doc.RootElement.Deserialize<State>()
                ?? throw new InvalidDataException("Invalid Update Guard state.");
            if (!string.IsNullOrEmpty(saved.LastApprovedShellStamp) && !ValidStamp(saved.LastApprovedShellStamp) ||
                !string.IsNullOrEmpty(saved.PendingShellStamp) && !ValidStamp(saved.PendingShellStamp))
                throw new InvalidDataException("Invalid Windows shell stamp.");
            if (saved.Schema != 1) throw new InvalidDataException("Unknown Update Guard schema.");
            return saved;
        }
    }

    private static void Save(State state)
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(StateFile);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(StateFile + ".bak");
        Directory.CreateDirectory(OpsisRecoveryHub.Root);
        AtomicFile.WriteAllText(StateFile, JsonSerializer.Serialize(state));
    }

    public static bool RequiresReview
    {
        get
        {
            if (_runtimeHold) return true;
            try
            {
                var s = Read();
                return HasPending(s);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or System.Security.SecurityException)
            {
                _runtimeHold = true;
                RotatingLogger.Write("Windows update guard unreadable; shell features held: " + e.Message);
                return true;
            }
        }
    }

    // An initial baseline and each changed Windows build trigger one asynchronous
    // read-only inventory of six known shell files. Idle sessions do not hash
    // system files repeatedly, avoiding extra SSD traffic or startup latency.
    private static void ScheduleShellInventory()
    {
        if (AppSettings.IsIsolatedForTests()) return;
        _ = System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var impact = OpsisRecoveryHub.InspectUpdateImpact();
                RotatingLogger.Write("Windows shell inventory: " + impact);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            { RotatingLogger.Write("Windows shell inventory failed: " + e.Message); }
        });
    }

    /// <summary>
    /// Called on startup before plugins and shell replacements. No full-disk scan;
    /// writes only on first install or when a Windows update changes the fingerprint.
    /// </summary>
    public static bool EvaluateStartup()
    {
        try { return EvaluateFingerprint(); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or System.Security.SecurityException)
        {
            _runtimeHold = true;
            RotatingLogger.Write("Windows compatibility state unavailable; shell features held: " + e.Message);
            return true;
        }
    }

    internal static bool ValidStamp(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static bool HasPending(State state) =>
        !string.IsNullOrEmpty(state.PendingFingerprint) || !string.IsNullOrEmpty(state.PendingShellStamp);

    internal static void HoldForRecovery()
    {
        _runtimeHold = true;
        SafeModeService.MarkRecoveryRequired();
    }

    internal static bool CanStartNativeMutation() =>
        WindowsPlatformCapabilities.IsSupportedHost && !SafeModeService.IsSafeMode &&
        !EvaluateStartup() && !RequiresReview && !RuntimeHold;

    internal static void RequireNativeWrite()
    {
        if (!CanStartNativeMutation())
            throw new InvalidOperationException("Windows shell compatibility review required.");
    }

    private static bool EvaluateFingerprint()
    {
        lock (Gate)
        {
            if (_runtimeHold) return true;
            var fingerprint = OpsisRecoveryHub.WindowsFingerprint();
            var state = Read();
            if (!IsUsableFingerprint(fingerprint))
            {
                _runtimeHold = true;
                return true;
            }
            var stamp = OpsisRecoveryHub.ReadShellCompatibilityStamp();
            if (!HasPending(state) && (string.IsNullOrWhiteSpace(state.LastApprovedFingerprint) ||
                state.LastApprovedFingerprint == fingerprint && string.IsNullOrEmpty(state.LastApprovedShellStamp)))
            {
                state.LastApprovedFingerprint = fingerprint;
                state.LastApprovedShellStamp = stamp;
                Save(state);
                ScheduleShellInventory();
                return false;
            }
            if (!HasPending(state) && state.LastApprovedFingerprint == fingerprint &&
                string.Equals(state.LastApprovedShellStamp, stamp, StringComparison.OrdinalIgnoreCase))
                return false;
            // A UBR-only change does not force manual review when the existing
            // monitored shell metadata is unchanged. Never clear a pending hold.
            if (CanAdvanceWithinFamily(state, fingerprint, stamp))
            {
                state.LastApprovedFingerprint = fingerprint;
                Save(state);
                ScheduleShellInventory();
                return false;
            }
            if (state.PendingFingerprint == fingerprint &&
                string.Equals(state.PendingShellStamp, stamp, StringComparison.OrdinalIgnoreCase))
            {
                _runtimeHold = true;
                return true;
            }
            // One snapshot per detected Windows build. Failure must not block boot,
            // but pending review must still be persisted whenever possible.
            try { state.LastSnapshotId = OpsisRecoveryHub.Snapshot("Before Windows shell compatibility review").Id; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            { RotatingLogger.Write("Update guard backup warning: " + e.Message); }
            _runtimeHold = true; // latch before any disk write can fail
            state.PendingFingerprint = fingerprint;
            state.PendingShellStamp = stamp;
            state.DetectedUtc = DateTime.UtcNow;
            Save(state);
            ScheduleShellInventory();
            return true;
        }
    }

    internal static bool CanAdvanceWithinFamily(State state, string fingerprint, string stamp)
    {
        if (HasPending(state) || !IsUsableFingerprint(state.LastApprovedFingerprint) ||
            !IsUsableFingerprint(fingerprint) || !ValidStamp(stamp) ||
            !string.Equals(state.LastApprovedShellStamp, stamp, StringComparison.OrdinalIgnoreCase)) return false;
        var before = state.LastApprovedFingerprint.Split(';');
        var after = fingerprint.Split(';');
        return WindowsPlatformCapabilities.SameSupportedFamily(
                int.Parse(before[0][6..], System.Globalization.CultureInfo.InvariantCulture),
                int.Parse(after[0][6..], System.Globalization.CultureInfo.InvariantCulture)) &&
            int.Parse(after[1][4..], System.Globalization.CultureInfo.InvariantCulture) >=
                int.Parse(before[1][4..], System.Globalization.CultureInfo.InvariantCulture) &&
            before.Skip(2).SequenceEqual(after.Skip(2), StringComparer.Ordinal);
    }

    private static bool IsUsableFingerprint(string? fingerprint)
    {
        if (string.IsNullOrEmpty(fingerprint)) return false;
        var fields = fingerprint.Split(';');
        return fields.Length >= 2 && fields[0].StartsWith("Build=", StringComparison.Ordinal) &&
            int.TryParse(fields[0][6..], out var build) && build > 0 &&
            fields[1].StartsWith("UBR=", StringComparison.Ordinal) &&
            int.TryParse(fields[1][4..], out var ubr) && ubr >= 0;
    }

    /// <summary>Only the user can acknowledge the new Windows build after reviewing.</summary>
    public static void ApproveCurrentBuild()
    {
        lock (Gate)
        {
            var state = Read();
            var fingerprint = OpsisRecoveryHub.WindowsFingerprint();
            if (!IsUsableFingerprint(fingerprint)) throw new InvalidDataException("Windows build could not be identified.");
            string stamp = OpsisRecoveryHub.ReadShellCompatibilityStamp();
            if (HasPending(state)) _runtimeHold = true;
            state.LastApprovedFingerprint = fingerprint;
            state.LastApprovedShellStamp = stamp;
            state.PendingFingerprint = "";
            state.PendingShellStamp = "";
            state.DetectedUtc = null;
            Save(state);
            var persisted = Read();
            if (HasPending(persisted) || persisted.LastApprovedFingerprint != fingerprint ||
                !string.Equals(persisted.LastApprovedShellStamp, stamp, StringComparison.OrdinalIgnoreCase))
            {
                _runtimeHold = true;
                throw new IOException("Windows compatibility approval could not be verified on disk.");
            }
            RotatingLogger.Write("Windows compatibility approval persisted: " + fingerprint + "; restart required=" + _runtimeHold);
            // The approval is persisted, but plugins and shell replacements may already have been held (or partly started) in this process:
            // the process-level latch stays until Opsis is restarted, so nothing is enabled automatically after the approval.
            if (_runtimeHold) _restartRequired = true;
        }
    }

    /// <summary>True after the user approved a build while the process was holding shell features: Opsis must be restarted before they come back.</summary>
    public static bool RestartRequired => _restartRequired;

    /// <summary>Tests only (isolated settings): simulates a fresh process.</summary>
    public static void ResetProcessLatchForTests()
    {
        if (!AppSettings.IsIsolatedForTests()) throw new InvalidOperationException("Only available in an isolated test run.");
        _runtimeHold = false; _restartRequired = false;
    }
}
