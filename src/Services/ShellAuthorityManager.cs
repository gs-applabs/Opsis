using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

// Single policy/transition authority for the existing companion taskbar and
// dock. Neither owns explorer.exe, Windows taskbar visibility or shell files.
// The existing owners retain their forms, timers and normal shutdown.
internal static class ShellAuthorityManager
{
    internal sealed record Journal(int Schema, bool Before, bool Requested, string Phase, DateTime Utc);
    private static string JournalPath => Path.Combine(OpsisRecoveryHub.Root, "shell-authority.json");
    private static string? _checkedPath;
    private static bool _journalClear;
    private static bool _transition;

    internal static Journal? ReadJournal()
    {
        string path = JournalPath;
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        FileStream opened;
        try { opened = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        using var stream = opened;
        if (stream.Length is <= 0 or > 4096) throw new InvalidDataException("Invalid shell journal size.");
        using var doc = JsonDocument.Parse(stream);
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        foreach (var required in new[] { "Schema", "Before", "Requested", "Phase", "Utc" })
            if (!doc.RootElement.TryGetProperty(required, out _))
                throw new InvalidDataException("Missing shell journal field: " + required);
        var value = doc.RootElement.Deserialize<Journal>() ?? throw new InvalidDataException("Invalid shell journal.");
        if (value.Schema != 1 || value.Phase is not ("Pending" or "Committed" or "RolledBack") ||
            value.Utc == default) throw new InvalidDataException("Unknown shell journal state.");
        return value;
    }

    private static void WriteJournal(Journal value)
    {
        string path = JournalPath;
        _checkedPath = path;
        _journalClear = false; // failed persistence must never reuse a prior admission
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path + ".bak");
        Directory.CreateDirectory(OpsisRecoveryHub.Root);
        AtomicFile.WriteAllText(path, JsonSerializer.Serialize(value));
        if (ReadJournal() != value) throw new IOException("Shell journal readback failed.");
        _checkedPath = path;
        _journalClear = value.Phase != "Pending";
    }

    // Cached once per data profile; only this UI-thread owner writes the journal.
    // Pending or corrupt evidence fails closed after restart; user preferences
    // are not silently rewritten and the original Windows taskbar stays usable.
    internal static bool JournalAllowsOverlay()
    {
        if (RuntimeSessionPolicy.IsTerminating || !ShellPickerRuntimeJournal.AllowsRuntime) return false;
        if (_transition) return true;
        string path = JournalPath;
        if (_checkedPath == path) return _journalClear;
        _checkedPath = path;
        try { _journalClear = ReadJournal()?.Phase != "Pending"; }
        catch (Exception ex) { _journalClear = false; RotatingLogger.Write("Shell journal held: " + ex.Message); }
        return _journalClear;
    }

    // Native styling and the companion taskbar are alternate owners. Do not
    // change saved preferences automatically: return to Windows first, then opt in.
    internal static bool NativeSurfacePermitted(bool replacementRequested, bool journalClear, bool mutationAllowed) =>
        !replacementRequested && journalClear && mutationAllowed;

    internal static void RequireNativeSurfaceAdmission(string area)
    {
        if (area is not ("Start" or "Taskbar"))
            throw new ArgumentOutOfRangeException(nameof(area));
        void RequireOwner()
        {
            if (_transition || !NativeSurfacePermitted(AppSettings.Peek().ReplaceWindowsTaskbar,
                JournalAllowsOverlay(), WindowsUpdateGuard.CanStartNativeMutation()))
                throw new InvalidOperationException("Native shell change blocked: restore the Windows taskbar and resolve any pending compatibility review.");
        }
        RequireOwner();
        // Reuse the area-specific direct-write guard, not a cached visual-only
        // advisory. Includes unknown and same-area enabled Windhawk mods.
        OpsisModCompatibility.RequireDirectNativeWrite(area);
        RequireOwner();
    }

    internal static bool CompanionSurfacePermitted(bool nativeTaskbar, bool nativeGestures, bool nativeStart) =>
        !nativeTaskbar && !nativeGestures && !nativeStart;

    internal static bool CompatibilityAllowsOverlay(bool fresh = false)
    {
        try
        {
            if (!CompanionSurfacePermitted(ShellEngine.TaskbarConfigured,
                TaskbarMouse.WheelVolume || TaskbarMouse.MiddleClickClose, ShellStartEngine.StartConfigured))
                return false;
            return OpsisIntegrationAudit.TaskbarOverlayAllowed(true,
                fresh ? OpsisModCompatibility.RefreshScan() : OpsisModCompatibility.ScanCached(), false);
        }
        catch (Exception ex) { RotatingLogger.Write("Shell authority compatibility: " + ex.Message); return false; }
    }

    internal static bool DockPermitted(bool session, bool held) => session && !held;

    internal static bool ObserveGeneration(ref (IntPtr Handle, uint Pid) previous,
        (IntPtr Handle, uint Pid) current, Action releasePrevious)
    {
        if (current.Handle == IntPtr.Zero || current.Pid == 0) current = default;
        if (previous == current) return false;
        // Update only after release succeeds; a failed owner remains retryable.
        releasePrevious();
        previous = current;
        return true;
    }

    internal static Rectangle ResolveOverlay(OpsisTaskbarDesigner.Profile profile, Rectangle desired,
        Rectangle work, IReadOnlyList<Rectangle> reservations) =>
        OpsisTaskbarDesigner.AvoidDeskStrip(profile, desired, work, reservations);

    internal static void YieldToDock(Rectangle reservation) => ReplacementTaskbar.YieldToDeskStrip(reservation);

    // Explicit preference change, not automatic recovery of a possibly stale
    // setting. Durable intent precedes all side effects. Keep the Windows bar
    // available on failure; a subsequent explicit selection can resolve Pending.
    internal static void SetReplacementPreference(bool requested)
    {
        if (RuntimeSessionPolicy.IsTerminating)
            throw new InvalidOperationException("Shell authority is shutting down.");
        if (_transition) throw new InvalidOperationException("Shell transition already active.");
        // Read persisted classic Start only on an explicit transition, not every timer tick.
        if (requested && (!WindowsUpdateGuard.CanStartNativeMutation() || !CompatibilityAllowsOverlay(fresh:true) ||
            StartStudioPreferences.Read().MenuStyle != "Off"))
            throw new InvalidOperationException("Shell compatibility review required or another taskbar owner is present.");
        try { _ = ReadJournal(); } // refuse malformed journal; don't overwrite recovery evidence
        catch
        {
            _checkedPath = JournalPath; _journalClear = false;
            ReplacementTaskbar.Stop();
            throw;
        }
        bool before = AppSettings.Load().ReplaceWindowsTaskbar;
        var intent = new Journal(1, before, requested, "Pending", DateTime.UtcNow);
        try { WriteJournal(intent); }
        catch { ReplacementTaskbar.Stop(); throw; }
        bool saveAttempted = false;
        _transition = true;
        try
        {
            ReplacementTaskbar.Stop();
            AppSettings.Update(s =>
            {
                if (s.ReplaceWindowsTaskbar != before) throw new IOException("Taskbar preference changed outside transition.");
                saveAttempted = true;
                s.ReplaceWindowsTaskbar = requested;
            });
            if (AppSettings.Load().ReplaceWindowsTaskbar != requested) throw new IOException("Taskbar preference readback failed.");
            if (requested) ReplacementTaskbar.RefreshSettings();
            WriteJournal(intent with { Phase = "Committed" });
        }
        catch (Exception failure)
        {
            try
            {
                ReplacementTaskbar.Stop();
                if (saveAttempted)
                {
                    AppSettings.Update(s =>
                    {
                        // Only the recorded before/requested values exist for this
                        // boolean; the serialized settings update preserves other fields.
                        s.ReplaceWindowsTaskbar = before;
                    });
                    if (AppSettings.Load().ReplaceWindowsTaskbar != before) throw new IOException("Taskbar preference rollback failed.");
                }
                WriteJournal(intent with { Phase = "RolledBack" });
            }
            catch (Exception rollback)
            {
                _journalClear = false;
                WindowsUpdateGuard.HoldForRecovery();
                throw new AggregateException("Shell transition and rollback failed.", failure, rollback);
            }
            throw;
        }
        finally { _transition = false; }
    }
}
