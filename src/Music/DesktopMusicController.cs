using MotionDesk.Services;
using System.Text.Json;
using Microsoft.Win32;

namespace OpsisMusicOverlay;

internal sealed class DesktopMusicController : IDisposable
{
    private static string SettingsPath => Path.Combine(MotionDesk.Services.AppPaths.AppDataFolder, "music-overlay.json");
    private MediaSessionReader? media;
    private CancellationTokenSource? activeReadCancellation;
    private readonly CancellationTokenSource shutdown = new();
    private const int ActiveInterval = 42, IdleInterval = 250, SuspendedInterval = 500, BackpressureInterval = 100;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = IdleInterval };
    private readonly WallpaperMusicSurface surface = new();
    private const int BandCount = 64;
    private static readonly float[] Silence = new float[BandCount];
    private readonly byte[] frequency = new byte[AudioSpectrumService.VisualizerFrequencyLength];
    private readonly byte[] waveform = new byte[AudioSpectrumService.VisualizerWaveformLength];
    private readonly byte[] stereoLeft = new byte[AudioSpectrumService.VisualizerWaveformLength];
    private readonly byte[] stereoRight = new byte[AudioSpectrumService.VisualizerWaveformLength];
    private MusicOverlaySettings settings = ReadSettings();
    private AudioSpectrumService? spectrum;
    private MediaSnapshot? snapshot;
    private bool paused, reading, disposed, drawing;
    private int playbackGeneration;
    private volatile bool locked;
    private long nextRead, previewUntil, nextDisplayLookup;
    private VisualPreset? previewPreset;
    private Screen? display;
    private string? displaySetting;
    private string? monitorId;

    public DesktopMusicController()
    {
        // The overlay selects an isolated input; never change the system loopback.
        SystemEvents.SessionSwitch += SessionSwitched;
        timer.Tick += Tick;
        if (CanRun(SessionPermitted, settings.Enabled, false)) timer.Start();
    }

    public MusicOverlaySettings Settings => settings;
    internal bool SessionPermitted => RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.MusicVisualizer);
    internal static bool CanRun(bool permitted, bool requested, bool preview) => permitted && (requested || preview);

    // Keep the settings controller available without retaining an active capture or reader.
    // Same surface instance preserves outstanding WebView script backpressure across transitions.
    internal void ReconcileSession()
    {
        if (disposed) return;
        if (!SessionPermitted)
        {
            timer.Stop();
            try { StopPlayback(); }
            finally { ReleaseMedia(); }
        }
        else if (settings.Enabled)
        {
            nextDisplayLookup = nextRead = 0;
            SetTickInterval(IdleInterval);
            timer.Start();
        }
    }

    private void ReleaseMedia()
    {
        try { activeReadCancellation?.Cancel(); }
        finally
        {
            var old = media;
            media = null;
            old?.Dispose();
        }
    }

    public void SetAudioInput(string? deviceId)
    {
        if (settings.InputDeviceId == deviceId) return;
        // Avoid silently switching to a microphone: the UI has a separate, explicit selector.
        if (deviceId != null && !SharedLoopbackCapture.AvailableInputs().Any(x => x.Id == deviceId))
            return;
        StopAudio(); // recreate the overlay capture without interrupting system widgets
        surface.Clear();
        settings = settings with { InputDeviceId = deviceId };
        SaveSettings();
    }

    public void SetTrackPrivacy(bool enabled)
    {
        if (settings.HideTrackMetadata == enabled) return;
        settings = settings with { HideTrackMetadata = enabled };
        SaveSettings();
        // Clear cached album cover on the next frame, not only when the song changes.
        surface.Clear();
    }

    public void SetEnabled(bool enabled)
    {
        if (settings.Enabled == enabled) return;
        settings = settings with { Enabled = enabled };
        SaveSettings();
        if (CanRun(SessionPermitted, enabled, false))
        {
            nextRead = 0;
            timer.Start();
        }
        else
        {
            timer.Stop();
            try { StopPlayback(); }
            finally { ReleaseMedia(); }
        }
    }

    internal static int SelectTickInterval(bool suspended, bool visible, bool rendererReady) =>
        suspended ? SuspendedInterval : !visible ? IdleInterval : rendererReady ? ActiveInterval : BackpressureInterval;

    private void SetTickInterval(int interval)
    {
        if (timer.Interval != interval) timer.Interval = interval;
    }

    private async void Tick(object? sender, EventArgs e)
    {
        if (disposed) return;
        var now = Environment.TickCount64;
        bool preview = now < previewUntil;
        if (!preview && previewPreset.HasValue)
        {
            previewPreset = null;
            previewUntil = 0;
            surface.Clear();
        }
        if (!CanRun(SessionPermitted, settings.Enabled, preview))
        {
            timer.Stop();
            try { StopPlayback(); }
            finally { ReleaseMedia(); }
            return;
        }
        if (paused || locked)
        {
            if (drawing || spectrum != null || snapshot != null || previewUntil != 0) StopPlayback();
            SetTickInterval(SelectTickInterval(true, false, false));
            return;
        }

        // Reuse the display selection across visualizer frames, checking for hotplug periodically.
        if (now >= nextDisplayLookup || displaySetting != settings.Display)
        {
            displaySetting = settings.Display;
            // An explicitly selected missing monitor must not expose private
            // metadata on the primary display. Resume when that display returns.
            display = displaySetting == null ? Screen.PrimaryScreen :
                Screen.AllScreens.FirstOrDefault(s => string.Equals(s.DeviceName, displaySetting, StringComparison.OrdinalIgnoreCase));
            monitorId = display == null ? null : MonitorTopologyService.ForDevice(display.DeviceName)?.Id;
            nextDisplayLookup = now + 1000;
        }
        // Per-monitor presentation privacy: no title, artwork OR visualizer drawn there.
        var hide = display != null && (MotionDesk.Services.AppSettings.Peek().PresentationMonitorIds?.Any(id =>
            id.Equals(display.DeviceName,StringComparison.OrdinalIgnoreCase) ||
            id.Equals(monitorId,StringComparison.OrdinalIgnoreCase)) ?? false);
        if (hide || display == null)
        {
            // Do not reopen an audio endpoint on an excluded or unavailable screen.
            if (drawing || spectrum != null || snapshot != null || previewUntil != 0) StopPlayback();
            SetTickInterval(SelectTickInterval(true, false, false));
            return;
        }
        if (settings.Enabled) spectrum ??= new AudioSpectrumService(BandCount, settings.InputDeviceId);
        bool audible = settings.Enabled && (spectrum?.HasRecentSignal ?? false);
        if (preview || audible || snapshot != null)
        {
            drawing = true;
            // The renderer owns the single outstanding request. Avoid allocating FFT
            // snapshots and JSON payloads for frames which it would discard.
            bool ready = surface.CanAcceptFrame;
            SetTickInterval(SelectTickInterval(false, true, ready));
            if (ready)
            {
                if (preview && previewPreset is VisualPreset sample)
                {
                    // Same production renderer, explicitly synthetic input and no media metadata.
                    _ = surface.RenderAsync(display, PresetPreviewSettings(settings, sample), null, Silence, true, null, null);
                }
                else
                {
                    bool stereo = false;
                    bool requestStereo = audible && settings.Preset == VisualPreset.StereoConstellation;
                    var bands = spectrum == null ? Silence : spectrum.GetBands(
                        requestStereo ? stereoLeft : null, requestStereo ? stereoRight : null, out stereo);
                    spectrum?.CopyVisualizerFrame(frequency, waveform);
                    if (!stereo) StereoSampleRing.Clear(stereoLeft, stereoRight);
                    _ = surface.RenderAsync(display, settings, snapshot, bands, preview && !audible && snapshot == null,
                        spectrum == null ? null : frequency, spectrum == null ? null : waveform,
                        stereo ? stereoLeft : null, stereo ? stereoRight : null);
                }
            }
        }
        else
        {
            SetTickInterval(SelectTickInterval(false, false, false));
            if (drawing)
            {
                drawing = false;
                surface.Clear();
            }
        }

        if (!settings.Enabled || reading || now < nextRead) return;
        nextRead = now + 750;
        reading = true;
        var generation = playbackGeneration;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            activeReadCancellation = timeout;
            var reader = media ??= new MediaSessionReader();
            var current = await reader.ReadAsync(timeout.Token);
            if (!disposed && SessionPermitted && settings.Enabled && generation == playbackGeneration && !paused && !locked
                && !timeout.IsCancellationRequested) snapshot = current;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { RotatingLogger.Write("Visualizer media read: " + ex.GetType().Name); }
        finally { activeReadCancellation = null; reading = false; }
    }

    public void SetHostPaused(bool value)
    {
        if (disposed || paused == value) return;
        paused = value;
        if (value)
        {
            StopPlayback();
            SetTickInterval(SelectTickInterval(true, false, false));
        }
        else if (settings.Enabled)
        {
            nextDisplayLookup = 0;
            SetTickInterval(SelectTickInterval(false, false, false));
        }
    }

    private void SessionSwitched(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)
            locked = e.Reason == SessionSwitchReason.SessionLock;
    }

    public void Refresh() => nextRead = 0;
    public void SetPreset(VisualPreset preset)
    {
        if (!Enum.IsDefined(preset)) return;
        StopPresetPreview();
        if (settings.Preset == preset) return;
        settings = settings with { Preset = preset }; SaveSettings();
    }
    public void SetTypeface(string? name)
    {
        if (settings.Typeface == name) return;
        settings = settings with { Typeface = name }; SaveSettings();
    }
    internal static MusicOverlaySettings PresetPreviewSettings(MusicOverlaySettings current, VisualPreset preset)
    {
        if (!Enum.IsDefined(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        return current with { Preset = preset, HideTrackMetadata = true };
    }

    internal bool PreviewPreset(VisualPreset preset)
    {
        if (disposed || !SessionPermitted || paused || locked || !Enum.IsDefined(preset)) return false;
        surface.Clear();
        previewPreset = preset;
        previewUntil = Environment.TickCount64 + 15000;
        SetTickInterval(ActiveInterval);
        timer.Start();
        return true;
    }

    internal void StopPresetPreview()
    {
        if (!previewPreset.HasValue) return;
        StopPreview();
    }

    public void Preview()
    {
        if (disposed || !SessionPermitted || paused || locked) return;
        if (previewPreset.HasValue) { previewPreset = null; surface.Clear(); }
        previewUntil = Environment.TickCount64 + 15000;
        SetTickInterval(ActiveInterval);
        timer.Start();
    }
    public void StopPreview()
    {
        bool wasSample = previewPreset.HasValue;
        previewPreset = null;
        previewUntil = 0;
        if (wasSample) surface.Clear();
        if (settings.Enabled) return;
        timer.Stop();
        try { StopPlayback(); }
        finally { ReleaseMedia(); }
    }

    public void ResetPosition() => SetPosition(settings.Display, MusicOverlaySettings.DefaultX, MusicOverlaySettings.DefaultY);

    public void SetSize(int width, int height)
    {
        width = Math.Clamp(width, MusicOverlaySettings.MinSize, MusicOverlaySettings.MaxSize);
        height = Math.Clamp(height, MusicOverlaySettings.MinSize, MusicOverlaySettings.MaxSize);
        if (settings.WidthPercent == width && settings.HeightPercent == height) return;
        settings = settings with { WidthPercent = width, HeightPercent = height };
        SaveSettings();
    }

    public void SetColor(int index, Color color)
    {
        var palette = (string[])settings.Palette.Clone();
        if (index < 0 || index >= palette.Length) return;
        var value = $"#{color.R:x2}{color.G:x2}{color.B:x2}";
        if (string.Equals(palette[index], value, StringComparison.OrdinalIgnoreCase)) return;
        palette[index] = value;
        settings = settings.WithPalette(palette);
        SaveSettings();
    }

    public void CopyPaletteTo(VisualPreset target)
    {
        if (!Enum.IsDefined(target) || target == settings.Preset) return;
        var current = settings.Preset;
        var colors = (string[])settings.Palette.Clone();
        settings = (settings with { Preset = target }).WithPalette(colors) with { Preset = current };
        SaveSettings();
    }

    internal PortableMusicStyle CaptureStyle() => new(1, settings.Preset, settings.X, settings.Y,
        settings.WidthPercent, settings.HeightPercent, (string[])settings.Palette.Clone());

    private static void RequireStylePath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a local style JSON file.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
    }

    internal static PortableMusicStyle ReadStyle(string path)
    {
        RequireStylePath(path);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        RequireStylePath(path);
        var bytes = new byte[16385];
        int count = input.ReadAtLeast(bytes, bytes.Length, false);
        if (count is <= 0 or > 16384) throw new InvalidDataException("Visualizer style exceeds quota.");
        using var doc = JsonDocument.Parse(bytes.AsMemory(0, count));
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        if (doc.RootElement.EnumerateObject().Any(x => x.Name is not ("Schema" or "Preset" or "X" or "Y" or "WidthPercent" or "HeightPercent" or "Palette")))
            throw new InvalidDataException("Unsupported visualizer style field.");
        var style = doc.RootElement.Deserialize<PortableMusicStyle>() ?? throw new InvalidDataException("Invalid style.");
        style.Validate(); return style;
    }

    internal void ExportStyle(string path)
    {
        RequireStylePath(path);
        var style = CaptureStyle(); style.Validate();
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(output, style, new JsonSerializerOptions { WriteIndented = true });
        output.Flush(true);
    }

    internal void ApplyStyle(PortableMusicStyle style)
    {
        style.Validate();
        var next = (settings with { Preset = style.Preset, X = style.X, Y = style.Y,
            WidthPercent = style.WidthPercent, HeightPercent = style.HeightPercent }).WithPalette(style.Palette);
        // Persist before publishing. The same renderer and input selection stay active.
        MotionDesk.Containers.NativeMigration.RejectReparsePath(SettingsPath);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(SettingsPath + ".bak");
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        AtomicFile.WriteAllText(SettingsPath, JsonSerializer.Serialize(next));
        settings = next;
    }

    public void ResetPalette()
    {
        var reset = settings.WithPalette(null);
        if (settings.Palette.SequenceEqual(reset.Palette, StringComparer.OrdinalIgnoreCase)) return;
        settings = reset;
        SaveSettings();
    }

    public void SetPosition(string? display, double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) return;
        x = Math.Clamp(x, 0, 1); y = Math.Clamp(y, 0, 1);
        if (settings.Display == display && settings.X == x && settings.Y == y) return;
        bool changedDisplay = settings.Display != display;
        settings = settings with { Display = display, X = x, Y = y };
        if (changedDisplay) { surface.Clear(); nextDisplayLookup = 0; }
        SaveSettings();
    }

    private static MusicOverlaySettings ReadSettings()
    {
        try
        {
            return (JsonSerializer.Deserialize<MusicOverlaySettings>(File.ReadAllText(SettingsPath)) ?? new()).Normalize();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(LayoutVersion: 1); }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var temporary = SettingsPath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings));
            File.Move(temporary, SettingsPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void StopPlayback()
    {
        playbackGeneration++;
        previewPreset = null;
        previewUntil = 0;
        nextRead = 0;
        snapshot = null;
        drawing = false;
        surface.Clear();
        StopAudio();
    }

    private void StopAudio() { spectrum?.Dispose(); spectrum = null; StereoSampleRing.Clear(stereoLeft, stereoRight); }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        shutdown.Cancel();
        timer.Dispose();
        SystemEvents.SessionSwitch -= SessionSwitched;
        StopAudio();
        ReleaseMedia();
        surface.Dispose();
        shutdown.Dispose();
    }
}
