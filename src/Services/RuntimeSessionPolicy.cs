using System.Threading;

namespace MotionDesk.Services;

// Session-only admission gate. This is not a second settings store or a
// scheduler. Each existing service remains responsible for its lifecycle.
[Flags]
internal enum SessionBackgroundService
{
    None = 0,
    DockRestore = 1,
    UsageAlerts = 2,
    DiscordPresence = 4,
    ScheduledAutomations = 8,
    PeriodicWallpaperAccent = 16,
    AnimatedWallpaper = 32,
    DeskStrip = 64,
    Widgets = 128,
    MusicVisualizer = 256,
    AppearanceAutomatic = 512,
    AutoTile = 1024,
    AdaptiveSampling = 2048,
    ReplacementTaskbar = 4096,
    ZoneSnap = 8192,
    HotCorners = 16384,
    WindowRules = 32768,
    CursorEffects = 65536,
    DesktopHotkeys = 131072,
    DesktopToolbar = 262144,
    VirtualWorkspaceWallpaper = 524288,
    IndependentWeatherOverlay = 1048576,
    QuickHideMouseHook = 2097152,
    Background = DockRestore | UsageAlerts | DiscordPresence | ScheduledAutomations | PeriodicWallpaperAccent,
    All = Background | AnimatedWallpaper | DeskStrip | Widgets | MusicVisualizer | AppearanceAutomatic | AutoTile | AdaptiveSampling | ReplacementTaskbar | ZoneSnap | HotCorners | WindowRules | CursorEffects | DesktopHotkeys | DesktopToolbar | VirtualWorkspaceWallpaper | IndependentWeatherOverlay | QuickHideMouseHook
}

internal static class RuntimeSessionPolicy
{
    // Admission mask and irreversible terminal bit share one atomic word:
    // neither a queued settings write nor a racing bit update can reopen it.
    private const int TerminalBit = unchecked((int)0x80000000);
    private static int _allowed = (int)SessionBackgroundService.All;
    internal static bool IsTerminating => (Volatile.Read(ref _allowed) & TerminalBit) != 0;
    internal static void BeginShutdown() => Interlocked.Exchange(ref _allowed, TerminalBit);
    internal static SessionBackgroundService StartupMask(bool reduced) => reduced ? SessionBackgroundService.None : SessionBackgroundService.All;
    internal static bool UseContainersOnly(bool requested, bool nativeEnabled, bool safeMode, bool explicitPage)
        => requested && nativeEnabled && !safeMode && !explicitPage;
    internal static SessionBackgroundService Allowed => Normalize((SessionBackgroundService)Volatile.Read(ref _allowed));

    // Reject undefined/zero service requests rather than accidentally
    // granting a capability that has no registered owner.
    internal static bool Allows(SessionBackgroundService allowed, SessionBackgroundService service, bool savedEnabled, bool safeMode)
        => savedEnabled && !safeMode && service != SessionBackgroundService.None &&
           (service & ~SessionBackgroundService.All) == 0 && (allowed & service) == service;

    internal static bool Allows(SessionBackgroundService service, bool savedEnabled, bool safeMode)
        => Allows(Allowed, service, savedEnabled, safeMode);

    internal static bool IsPermitted(SessionBackgroundService service) =>
        Allows(Allowed, service, true, SafeModeService.IsSafeMode);

    internal static SessionBackgroundService ReplaceBackground(SessionBackgroundService current, bool allow)
        => allow ? current | SessionBackgroundService.Background : current & ~SessionBackgroundService.Background;

    // Single menu selection changes exactly one known service bit.
    internal static SessionBackgroundService ToggleSelection(SessionBackgroundService current, SessionBackgroundService service)
    {
        int bits = (int)service;
        return bits > 0 && (bits & (bits - 1)) == 0 && Normalize(service) == service
            ? Normalize(current ^ service) : Normalize(current);
    }

    internal static SessionBackgroundService Normalize(SessionBackgroundService mask) => mask & SessionBackgroundService.All;
    internal static SessionBackgroundService ReconcileMask(SessionBackgroundService current, SessionBackgroundService desired, SessionBackgroundService retry) =>
        Normalize((current ^ desired) | retry);
    internal static void SetAllowed(SessionBackgroundService mask)
        => Update(_ => (int)Normalize(mask));

    internal static void SetAllowed(SessionBackgroundService service, bool allowed)
        => Update(old => (int)Normalize((SessionBackgroundService)(allowed ? old | (int)service : old & ~(int)service)));

    private static void Update(Func<int,int> change)
    {
        int old;
        do
        {
            old = Volatile.Read(ref _allowed);
            if ((old & TerminalBit) != 0) return;
        } while (Interlocked.CompareExchange(ref _allowed, change(old), old) != old);
    }
}
