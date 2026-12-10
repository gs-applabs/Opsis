using MotionDesk.Services;

namespace MotionDesk.Widgets;

/// <summary>Demand-only shared view of the existing WinApi window enumerator.
/// No timer, subscription or persistent index. Consumers use their existing UI
/// refresh ticks; one worker serves all monitors and both taskbar surfaces.</summary>
internal static class TaskWindowSnapshot
{
    internal const int RefreshMs = 900;
    internal const int MaxAgeMs = 10000;
    internal const int MutationMaxAgeMs = 2000;
    private static readonly object Gate = new();
    private static WinApi.AppWindow[] _snapshot = [];
    private static long _completedAt = -1, _requestedAt = -1, _captureStartedAt = -1;
    private static bool _busy;
    private static int _generation;
    internal static bool HasRetainedSnapshot { get { lock (Gate) return _snapshot.Length != 0; } }

    internal static bool IsFresh(long now, long stamp, int maxAge) =>
        stamp >= 0 && now >= stamp && now - stamp < maxAge;

    internal static IReadOnlyList<WinApi.AppWindow> ReadOrRequest()
    {
        lock (Gate)
        {
            if (RuntimeSessionPolicy.IsTerminating) return Array.Empty<WinApi.AppWindow>();
            long now = Environment.TickCount64;
            if (!_busy && !IsFresh(now, _requestedAt, RefreshMs) && !IsFresh(now, _completedAt, RefreshMs))
            {
                _requestedAt = now;
                _busy = true;
                int generation = _generation;
                try { _ = Task.Run(() => Capture(generation)); }
                catch { _busy = false; throw; }
            }
            return IsFresh(now, _completedAt, MaxAgeMs) ? _snapshot : Array.Empty<WinApi.AppWindow>();
        }
    }

    // Mutating consumers must never treat an unavailable/stale scan as an empty desktop.
    internal static bool TryReadForMutation(out IReadOnlyList<WinApi.AppWindow> windows)
    {
        lock (Gate)
        {
            _ = ReadOrRequest();
            if (!RuntimeSessionPolicy.IsTerminating && IsFresh(Environment.TickCount64, _captureStartedAt, MutationMaxAgeMs))
            { windows = _snapshot; return true; }
            windows = Array.Empty<WinApi.AppWindow>();
            return false;
        }
    }

    private static void Capture(int generation)
    {
        try
        {
            lock (Gate)
                if (RuntimeSessionPolicy.IsTerminating || generation != _generation) return;
            long started = Environment.TickCount64;
            var next = WinApi.EnumerateAppWindows(2048, 8192).ToArray();
            lock (Gate)
            {
                if (generation == _generation && !RuntimeSessionPolicy.IsTerminating)
                {
                    _snapshot = next;
                    _captureStartedAt = started;
                    _completedAt = Environment.TickCount64;
                }
            }
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Task window snapshot: " + ex.Message); }
        finally { lock (Gate) _busy = false; }
    }

    internal static void ClearIfIdle()
    {
        if (!RuntimeSessionPolicy.IsTerminating &&
            (DeskStripHostEngine.ActivityDemand || ReplacementTaskbar.ActivityDemand || AutoTileService.ActivityDemand)) return;
        Invalidate();
    }

    // Shell generations must invalidate the shared snapshot even if a dock
    // remains active. A worker from the old generation may finish, not publish.
    internal static void Invalidate()
    {
        lock (Gate)
        {
            _generation++;
            _snapshot = [];
            _completedAt = _requestedAt = _captureStartedAt = -1;
            // Keep the worker gate until the actual enumeration exits.
        }
    }
}
