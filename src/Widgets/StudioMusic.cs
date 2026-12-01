using OpsisMusicOverlay;

namespace MotionDesk.Widgets;

internal static class StudioMusic
{
    private static DesktopMusicController? controller;
    internal static void Start()
    {
        if (MotionDesk.Services.RuntimeSessionPolicy.IsPermitted(MotionDesk.Services.SessionBackgroundService.MusicVisualizer))
            controller ??= new DesktopMusicController();
    }

    internal static void ReconcileSession()
    {
        Start();
        controller?.ReconcileSession();
    }

    internal static void Stop()
    {
        controller?.Dispose();
        controller = null;
    }

    internal static Control CreateSettings(bool greek, Color background, Color surface, Color text)
    {
        // Opening the settings is an explicit request; the same controller can
        // edit saved preferences while session admission keeps playback stopped.
        if (!MotionDesk.Services.SafeModeService.IsSafeMode)
            controller ??= new DesktopMusicController();
        var installed = FontFamily.Families.Select(family => family.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string[] candidates = ["Potra", "Potra Light", "Pavelt", "MODERN WARFARE"];
        return new MusicOverlayPage(() => controller, greek, candidates.Where(installed.Contains).ToArray(), background, surface, text)
        {
            Width = 545
        };
    }
}
