using System.Runtime.InteropServices;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

internal static class AutoTileService
{
    private static System.Windows.Forms.Timer? _timer;
    internal static bool ActivityDemand => _timer != null;
    private static readonly Dictionary<string, string> Previous = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<IntPtr, TilePreview>? _undoManual;

    internal sealed record TilePreview(string Title, IntPtr Window, Rectangle Before, Rectangle After, string Monitor)
    {
        internal uint ProcessId { get; init; }
        internal uint ThreadId { get; init; }
    }

    private static bool SameOwner(TilePreview tile) => tile.ProcessId != 0 && tile.ThreadId != 0 &&
        GetWindowThreadProcessId(tile.Window, out uint pid) == tile.ThreadId && pid == tile.ProcessId;

    private static bool AtBounds(IntPtr hwnd,Rectangle bounds) => GetWindowRect(hwnd,out var actual) &&
        Rectangle.FromLTRB(actual.Left,actual.Top,actual.Right,actual.Bottom)==bounds;

    internal static bool FitsWorkArea(Rectangle target,Rectangle work) => target.Width>=120 && target.Height>=90 && work.Contains(target);

    private static bool IsTilingCandidate(IntPtr hwnd)
    {
        if (!IsWindow(hwnd) || IsIconic(hwnd) || IsZoomed(hwnd)) return false;
        long style = GetWindowLongPtr(hwnd, -16).ToInt64();
        long extended = GetWindowLongPtr(hwnd, -20).ToInt64();
        // Dialogs (including resizable dialogs), owned windows, tool palettes and
        // temporary popups must never be tiled with their parent application.
        if (GetWindow(hwnd, 4) != IntPtr.Zero) return false; // GW_OWNER
        var cls = new System.Text.StringBuilder(128);
        if (GetClassName(hwnd, cls, cls.Capacity) > 0 &&
            (cls.ToString().Equals("#32770", StringComparison.OrdinalIgnoreCase) ||
             cls.ToString().Equals("tooltips_class32", StringComparison.OrdinalIgnoreCase))) return false;
        const long WS_THICKFRAME = 0x00040000L, WS_CHILD = 0x40000000L, WS_POPUP = 0x80000000L;
        const long WS_EX_TOOLWINDOW = 0x00000080L, WS_EX_DLGMODALFRAME = 0x00000001L;
        const long WS_EX_NOACTIVATE = 0x08000000L;
        return (style & WS_THICKFRAME) != 0 && (style & WS_CHILD) == 0 &&
            (extended & (WS_EX_TOOLWINDOW | WS_EX_DLGMODALFRAME | WS_EX_NOACTIVATE)) == 0 &&
            ((style & WS_POPUP) == 0 || (style & 0x00C00000L) != 0); // allow only captioned popups
    }

    private static Rectangle ResolveRuleRect(WinApi.AppWindow window, Screen screen, Rectangle fallback, AppSettings settings)
    {
        var program = Path.GetFileNameWithoutExtension(window.ExePath);
        foreach (var rule in settings.ZoneRules ?? new())
        {
            if (rule == null || rule.ZoneIndex<0 || rule.ZoneIndex>47 ||
                !program.Equals(Path.GetFileNameWithoutExtension(rule.Process),StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrWhiteSpace(rule.Extension))
            {
                var extension=rule.Extension.StartsWith('.') ? rule.Extension : "."+rule.Extension;
                // Explicit extension is matched as a token in the window title. Unknown document type
                // is NOT guessed from the process name (notepad can open anything).
                if (!System.Text.RegularExpressions.Regex.IsMatch(window.Title,
                    @"(?<![a-zA-Z0-9])"+System.Text.RegularExpressions.Regex.Escape(extension)+@"(?=\b|[^a-zA-Z0-9]|$)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase,System.TimeSpan.FromMilliseconds(50))) continue;
            }
            var layout=ZoneLayoutStore.GetLayout(screen.DeviceName);
            if (rule.ZoneIndex>=layout.Zones.Count) continue;
            var area=DesktopToolbar.WorkAreaForTiling(screen);
            var rect=layout.Zones[rule.ZoneIndex].ToAbsolute(area);
            if(rect.Width>=120 && rect.Height>=90) return rect;
        }
        return fallback;
    }

    // #44: one-shot temporary span; automatic tile enforcement is suspended while
    // a span is active, then the user can restore the original rectangle explicitly.
    private static readonly Dictionary<IntPtr, TilePreview> SpanUndo = new();
    // Spans suspend automatic moves in memory, never the persisted user preference.
    internal static bool ShouldApplyAutomatic(bool admitted, int activeSpans) => admitted && activeSpans == 0;

    private static void PruneExpiredSpans()
    {
        foreach (var (handle, tile) in SpanUndo.ToArray())
        {
            if (!SameOwner(tile) || !IsWindow(handle))
                SpanUndo.Remove(handle);
            else if (!IsIconic(handle) && GetWindowRect(handle, out var current) &&
                Rectangle.FromLTRB(current.Left, current.Top, current.Right, current.Bottom) != tile.After)
                SpanUndo.Remove(handle);
        }
    }

    internal static bool TrySpanWindow(IntPtr window, Screen monitor, ZoneLayoutData layout, int a, int b)
    {
        PruneExpiredSpans();
        if (SafeModeService.IsSafeMode || RuntimeSessionPolicy.IsTerminating || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold ||
            !IsTilingCandidate(window) || a < 0 || b < 0 || a >= layout.Zones.Count || b >= layout.Zones.Count ||
            !ZoneLayoutStore.TryJoinAdjacent(layout.Zones[a], layout.Zones[b], out var merged) ||
            Screen.FromHandle(window).DeviceName != monitor.DeviceName || !GetWindowRect(window, out var before)) return false;
        uint thread = GetWindowThreadProcessId(window, out uint pid);
        if (thread == 0 || pid == 0) return false;
        var original = Rectangle.FromLTRB(before.Left,before.Top,before.Right,before.Bottom);
        if (SpanUndo.TryGetValue(window, out var saved) && (!SameOwner(saved) || original != saved.After)) return false;
        var bounds = merged.ToAbsolute(DesktopToolbar.WorkAreaForTiling(monitor));
        if (!FitsWorkArea(bounds,DesktopToolbar.WorkAreaForTiling(monitor)) || (SpanUndo.Count>=48 && !SpanUndo.ContainsKey(window))) return false;
        // Keep the FIRST position for Undo, even if the user changes the joined zones.
        bool moved = SetWindowPos(window, IntPtr.Zero,bounds.X,bounds.Y,bounds.Width,bounds.Height,
            0x0010 | 0x0004 | 0x0200 | 0x4000);
        if (moved && GetWindowRect(window,out var observed) && GetWindowThreadProcessId(window,out var observedPid)==thread && observedPid==pid)
            SpanUndo[window] = new TilePreview(string.Empty, window, saved?.Before ?? original, Rectangle.FromLTRB(observed.Left,observed.Top,observed.Right,observed.Bottom), monitor.DeviceName)
            { ProcessId = pid, ThreadId = thread };
        if (moved) Previous.Clear();
        return moved && AtBounds(window,bounds);
    }

    internal static bool RestoreSpan(IntPtr hwnd)
    {
        if (SafeModeService.IsSafeMode || RuntimeSessionPolicy.IsTerminating || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) return false;
        if (!SpanUndo.TryGetValue(hwnd,out var tile)) return false;
        if(!SameOwner(tile) || (!IsIconic(hwnd) && !AtBounds(hwnd,tile.After))) { SpanUndo.Remove(hwnd); return false; }
        var before = tile.Before;
        if(!IsTilingCandidate(hwnd) || !Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(before)))return false;
        if(!SetWindowPos(hwnd,IntPtr.Zero,before.X,before.Y,before.Width,before.Height,0x0010 | 0x0004 | 0x0200 | 0x4000))return false;
        bool restored=SameOwner(tile) && AtBounds(hwnd,before);
        if(restored)SpanUndo.Remove(hwnd);
        else if(SameOwner(tile) && GetWindowRect(hwnd,out var actual))
            SpanUndo[hwnd]=tile with { After=Rectangle.FromLTRB(actual.Left,actual.Top,actual.Right,actual.Bottom) };
        Previous.Clear();
        return restored;
    }

    internal static IReadOnlyList<TilePreview> Preview()
    {
        var settings = AppSettings.Peek();
        var exclusions = new HashSet<string>(settings.ZoneExcludedApps, StringComparer.OrdinalIgnoreCase);
        var windows = WinApi.EnumerateAppWindows().Where(window =>
            WinApi.SameWindowOwner(window) &&
            !string.Equals(window.ExePath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) &&
            !exclusions.Contains(Path.GetFileNameWithoutExtension(window.ExePath)) &&
            IsTilingCandidate(window.Handle)).ToArray();
        var result = new List<TilePreview>();
        foreach (var screen in Screen.AllScreens)
        {
            if (AppActivity.IsFullscreenOn(screen)) continue;
            var area = DesktopToolbar.WorkAreaForTiling(screen);
            var selected = windows.Where(window => Screen.FromHandle(window.Handle).DeviceName == screen.DeviceName)
                .OrderBy(window => window.Handle.ToInt64()).Take(12).ToArray();
            var slots = AutoTileLayout.Arrange(area, selected.Length, settings.AutoTileMode, settings.AutoTileGap);
            for (int i = 0; i < slots.Length; i++)
            {
                if (!GetWindowRect(selected[i].Handle, out var original)) continue;
                result.Add(new TilePreview(selected[i].Title, selected[i].Handle,
                    Rectangle.FromLTRB(original.Left, original.Top, original.Right, original.Bottom),
                    ResolveRuleRect(selected[i],screen,slots[i],settings), screen.DeviceName)
                    { ProcessId = selected[i].ProcessId, ThreadId = selected[i].ThreadId });
            }
        }
        return result;
    }

    /// <summary>
    /// Apply the EXACT positions that the user approved in Preview(). Never enumerate
    /// windows again or substitute a different tiling plan after the confirmation.
    /// A window closed, moved to a different display, changed size or turned into a
    /// dialog meanwhile is skipped. Only successfully moved windows enter Undo.
    /// </summary>
    internal static int ApplyApprovedPreview(IReadOnlyList<TilePreview> approved)
    {
        if (approved == null || approved.Count == 0 || SafeModeService.IsSafeMode || RuntimeSessionPolicy.IsTerminating ||
            WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) return 0;
        var screens = Screen.AllScreens.ToDictionary(x => x.DeviceName, StringComparer.OrdinalIgnoreCase);
        var restore = new Dictionary<IntPtr, TilePreview>();
        foreach (var tile in approved.Take(48))
        {
            if (WindowsUpdateGuard.RuntimeHold || RuntimeSessionPolicy.IsTerminating) break;
            if (!screens.TryGetValue(tile.Monitor, out var screen) || AppActivity.IsFullscreenOn(screen) || !SameOwner(tile) ||
                !IsTilingCandidate(tile.Window) ||
                Screen.FromHandle(tile.Window).DeviceName != screen.DeviceName ||
                !GetWindowRect(tile.Window, out var current)) continue;
            var before = Rectangle.FromLTRB(current.Left, current.Top, current.Right, current.Bottom);
            if (before != tile.Before || before==tile.After || tile.After.Width < 120 || tile.After.Height < 90) continue;
            var work = DesktopToolbar.WorkAreaForTiling(screen);
            if (!work.IntersectsWith(tile.After) ||
                tile.After.Left < work.Left || tile.After.Top < work.Top ||
                tile.After.Right > work.Right || tile.After.Bottom > work.Bottom) continue;
            if (SetWindowPos(tile.Window, IntPtr.Zero, tile.After.X, tile.After.Y,
                    tile.After.Width, tile.After.Height, 0x0010 | 0x0004 | 0x0200 | 0x4000) &&
                SameOwner(tile) && GetWindowRect(tile.Window,out var actual))
            {
                var reached=Rectangle.FromLTRB(actual.Left,actual.Top,actual.Right,actual.Bottom);
                if(reached!=before)restore.TryAdd(tile.Window,tile with { After=reached });
            }
        }
        if (restore.Count > 0) { _undoManual = restore; Previous.Clear(); }
        return restore.Count;
    }

    /// <summary>Restore the original rectangles of the last manual tile action.</summary>
    internal static bool UndoLastManual()
    {
        if (_undoManual is not { Count: > 0 } undo || SafeModeService.IsSafeMode || RuntimeSessionPolicy.IsTerminating ||
            WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) return false;
        bool restored = false;
        foreach (var (hwnd, tile) in undo.ToArray())
        {
            if (WindowsUpdateGuard.RuntimeHold || RuntimeSessionPolicy.IsTerminating) break;
            if (!SameOwner(tile)) { undo.Remove(hwnd); continue; }
            if (!IsTilingCandidate(hwnd) || !GetWindowRect(hwnd,out var current))continue;
            if (Rectangle.FromLTRB(current.Left,current.Top,current.Right,current.Bottom)!=tile.After) { undo.Remove(hwnd); continue; }
            var rectangle = tile.Before;
            if (!Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(rectangle))) continue;
            if (rectangle.Width>=1 && rectangle.Height>=1 && SetWindowPos(hwnd,IntPtr.Zero,rectangle.X,rectangle.Y,rectangle.Width,rectangle.Height,
                0x0010 | 0x0004 | 0x0200 | 0x4000) && SameOwner(tile))
            {
                if(AtBounds(hwnd,rectangle)) { restored=true;undo.Remove(hwnd); }
                else if(GetWindowRect(hwnd,out var actual))undo[hwnd]=tile with { After=Rectangle.FromLTRB(actual.Left,actual.Top,actual.Right,actual.Bottom) };
            }
        }
        if(undo.Count==0)_undoManual=null;
        // Only a real restore changes the explicit automatic-tiling preference.
        if(restored && AppSettings.Peek().AutoTileEnabled)
        {
            AppSettings.Update(s=>s.AutoTileEnabled=false); RefreshSettings();
        }
        Previous.Clear();
        return restored;
    }

    internal static bool AllowsAutomatic(bool saved, bool permitted, bool review, bool hold) => saved && permitted && !review && !hold;

    internal static bool AutomaticAllowed => AllowsAutomatic(AppSettings.Peek().AutoTileEnabled,
        RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AutoTile), WindowsUpdateGuard.RequiresReview, WindowsUpdateGuard.RuntimeHold);

    internal static void RefreshSettings()
    {
        _timer?.Dispose();
        _timer = null;
        Previous.Clear();
        if (!AutomaticAllowed) { TaskWindowSnapshot.ClearIfIdle(); AppActivity.RequestRefresh(); return; }
        _timer = new System.Windows.Forms.Timer { Interval = 1300 };
        _timer.Tick += (_, _) => Apply();
        _timer.Start();
        _ = TaskWindowSnapshot.ReadOrRequest();
        AppActivity.RequestRefresh();
    }

    internal static void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        Previous.Clear();
        TaskWindowSnapshot.ClearIfIdle();
        AppActivity.RequestRefresh();
    }

    internal static void Apply(bool force = false)
    {
        if (WindowsUpdateGuard.RuntimeHold || (force && WindowsUpdateGuard.RequiresReview) || (!force && !AutomaticAllowed)) return;
        if (force)
        {
            // One undo stack per explicit user action; automatic tiling is never stacked.
            ApplyApprovedPreview(Preview());
            return;
        }
        PruneExpiredSpans();
        if (!ShouldApplyAutomatic(AutomaticAllowed, SpanUndo.Count)) return;
        var settings = AppSettings.Peek();
        var exclusions = new HashSet<string>(settings.ZoneExcludedApps, StringComparer.OrdinalIgnoreCase);
        var monitors = Screen.AllScreens;
        IReadOnlyList<WinApi.AppWindow> observed;
        if (!TaskWindowSnapshot.TryReadForMutation(out observed)) return;
        var windows = observed.Where(window =>
            WinApi.SameWindowOwner(window) &&
            !string.Equals(window.ExePath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) &&
            !exclusions.Contains(Path.GetFileNameWithoutExtension(window.ExePath)) &&
            IsTilingCandidate(window.Handle)).ToArray();
        foreach (var screen in monitors)
        {
            if (AppActivity.IsFullscreenOn(screen)) { Previous.Remove(screen.DeviceName); continue; }
            var area = DesktopToolbar.WorkAreaForTiling(screen);
            var selected = windows.Where(window => Screen.FromHandle(window.Handle).DeviceName == screen.DeviceName)
                .OrderBy(window => window.Handle.ToInt64()).Take(12).ToArray();
            var slots = AutoTileLayout.Arrange(area, selected.Length, settings.AutoTileMode, settings.AutoTileGap);
            if(slots.Length!=selected.Length) { Previous.Remove(screen.DeviceName);continue; }
            var targets=slots.Select((slot,i)=>ResolveRuleRect(selected[i],screen,slot,settings)).ToArray();
            var signature = settings.AutoTileMode + "|" + settings.AutoTileGap + "|" + area + "|" + string.Join(";", selected.Select((window,i) => $"{window.Handle}:{window.ProcessId}:{window.ThreadId}:{targets[i]}"));
            if (!force && Previous.TryGetValue(screen.DeviceName, out var old) && old == signature) continue;
            bool applied = true;
            for (int i = 0; i < slots.Length; i++)
            {
                if (WindowsUpdateGuard.RuntimeHold || (!force && !RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AutoTile))) return;
                if (!WinApi.SameWindowOwner(selected[i]) || !IsTilingCandidate(selected[i].Handle)) { applied = false; continue; }
                var slot = targets[i];
                if (!FitsWorkArea(slot,area)) { applied = false; continue; }
                if (GetWindowRect(selected[i].Handle, out var current) &&
                    Rectangle.FromLTRB(current.Left, current.Top, current.Right, current.Bottom) == slot) continue;
                if (!SetWindowPos(selected[i].Handle, IntPtr.Zero, slot.X, slot.Y, slot.Width, slot.Height, 0x0010 | 0x0004 | 0x0200 | 0x4000) || !AtBounds(selected[i].Handle,slot)) applied = false;
            }
            if (applied) Previous[screen.DeviceName] = signature;
            else Previous.Remove(screen.DeviceName);
        }
        foreach (var removed in Previous.Keys.Where(id => !monitors.Any(screen => screen.DeviceName == id)).ToArray())
            Previous.Remove(removed);
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int maxCount);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT bounds);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
}
