namespace OpsisMusicOverlay;

internal enum VisualPreset
{
    Radial, MirrorBars, AlbumArt, Bars, Oscilloscope, DualWave, Particles, Starfield, Tunnel,
    Spiral, BatteryBars, PlasmaBlobs, Fireworks, Ribbon, Kaleidoscope, Rain, PulseRings,
    GridWave, Vortex, Sunburst, Bubbles,
    Waterfall, FrequencyTerrain, StereoConstellation, AuroraRibbons, HarmonicLattice, CinematicOrbit,
    CymaticPlate, SpectralPrism, Ferrofluid, SonicMechanism, SpectrumPromotional
}

internal static class VisualPresets
{
    public static readonly (VisualPreset Preset, string Title, string Mode)[] All =
    [
        (VisualPreset.AlbumArt, "Album Art", "none"), (VisualPreset.Bars, "Bars", "bars"),
        (VisualPreset.Oscilloscope, "Oscilloscope", "wave"), (VisualPreset.Radial, "Radial Spectrum", "circular"),
        (VisualPreset.MirrorBars, "Mirror Bars", "mirrorBars"), (VisualPreset.DualWave, "Dual Wave", "dualWave"),
        (VisualPreset.Particles, "Particles", "particles"), (VisualPreset.Starfield, "Starfield", "starfield"),
        (VisualPreset.Tunnel, "Tunnel", "tunnel"), (VisualPreset.Spiral, "Spiral", "spiral"),
        (VisualPreset.BatteryBars, "Battery Bars", "battery"), (VisualPreset.PlasmaBlobs, "Plasma Blobs", "plasma"),
        (VisualPreset.Fireworks, "Fireworks", "fireworks"), (VisualPreset.Ribbon, "Ribbon", "ribbon"),
        (VisualPreset.Kaleidoscope, "Kaleidoscope", "kaleidoscope"), (VisualPreset.Rain, "Rain", "rain"),
        (VisualPreset.PulseRings, "Pulse Rings", "pulseRings"), (VisualPreset.GridWave, "Grid Wave", "gridWave"),
        (VisualPreset.Vortex, "Vortex", "vortex"), (VisualPreset.Sunburst, "Sunburst", "sunburst"),
        (VisualPreset.Bubbles, "Bubbles", "bubbles"),
        (VisualPreset.Waterfall, "Spectrum Waterfall", "waterfall"),
        (VisualPreset.FrequencyTerrain, "Frequency Terrain", "frequencyTerrain"),
        (VisualPreset.StereoConstellation, "Stereo Phase Constellation", "stereoConstellation"),
        (VisualPreset.AuroraRibbons, "Aurora Ribbons", "auroraRibbons"),
        (VisualPreset.HarmonicLattice, "Harmonic Lattice", "harmonicLattice"),
        (VisualPreset.CinematicOrbit, "Cinematic Orbit", "cinematicOrbit"),
        (VisualPreset.CymaticPlate, "Cymatic Plate", "cymaticPlate"),
        (VisualPreset.SpectralPrism, "Spectral Prism", "spectralPrism"),
        (VisualPreset.Ferrofluid, "Ferrofluid", "ferrofluid"),
        (VisualPreset.SonicMechanism, "Sonic Mechanism", "sonicMechanism"),
        (VisualPreset.SpectrumPromotional, "Spectrum Promotional", "spectrumPromotional")
    ];
    public static string ModeOf(VisualPreset preset) => All.FirstOrDefault(item => item.Preset == preset).Mode ?? "circular";
}

// Portable visual styling only: never transports microphone consent, monitor identity or enabled/privacy state.
internal sealed record PortableMusicStyle(int Schema, VisualPreset Preset, double X, double Y,
    int WidthPercent, int HeightPercent, string[] Palette)
{
    internal void Validate()
    {
        if (Schema != 1 || !Enum.IsDefined(Preset) || !double.IsFinite(X) || !double.IsFinite(Y) ||
            X is < 0 or > 1 || Y is < 0 or > 1 ||
            WidthPercent is < MusicOverlaySettings.MinSize or > MusicOverlaySettings.MaxSize ||
            HeightPercent is < MusicOverlaySettings.MinSize or > MusicOverlaySettings.MaxSize ||
            Palette == null || Palette.Length != 4 ||
            Palette.Any(color => color is not { Length: 7 } || color[0] != '#' || !color.Skip(1).All(Uri.IsHexDigit)))
            throw new InvalidDataException("Invalid portable visualizer style.");
    }
}

internal sealed record MusicOverlaySettings(
    string? Display = null,
    double X = 0.5,
    double Y = 0.88,
    VisualPreset Preset = VisualPreset.Radial,
    string? Typeface = null,
    bool Enabled = false,
    bool HideTrackMetadata = false, // privacy toggle during screen sharing; persists until restored
    string? InputDeviceId = null,   // null=default output loopback, otherwise explicit microphone/line-in device
    int WidthPercent = 100,
    int HeightPercent = 100,
    string[]? RadialColors = null,
    string[]? MirrorColors = null,
    int LayoutVersion = 0,
    Dictionary<VisualPreset, string[]>? PresetColors = null)
{
    public const double DefaultX = 0.5;
    public const double DefaultY = 0.88;
    public const int MinSize = 50;
    public const int MaxSize = 300;
    private static readonly string[] DefaultColors = ["#87eaff", "#a896ff", "#ff8bc9", "#ffe7ac"];

    public MusicOverlaySettings Normalize()
    {
        var useCenter = LayoutVersion == 0 && Display == null && X == 0.96 && Y == 0.87;
        return this with
        {
            X = useCenter ? 0.5 : double.IsFinite(X) ? Math.Clamp(X, 0, 1) : DefaultX,
            Y = useCenter ? 0.5 : double.IsFinite(Y) ? Math.Clamp(Y, 0, 1) : DefaultY,
            WidthPercent = Math.Clamp(WidthPercent, MinSize, MaxSize),
            HeightPercent = Math.Clamp(HeightPercent, MinSize, MaxSize),
            RadialColors = NormalizePalette(RadialColors),
            MirrorColors = NormalizePalette(MirrorColors),
            Preset = Enum.IsDefined(Preset) ? Preset : VisualPreset.Radial,
            PresetColors = PresetColors?.Where(pair => Enum.IsDefined(pair.Key) && NormalizePalette(pair.Value) != null)
                .ToDictionary(pair => pair.Key, pair => NormalizePalette(pair.Value)!),
            LayoutVersion = 1
        };
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public string[] Palette => (Preset switch
    {
        VisualPreset.Radial => RadialColors,
        VisualPreset.MirrorBars => MirrorColors,
        _ => PresetColors?.GetValueOrDefault(Preset)
    }) ?? FactoryPalette(Preset);

    // Default recipes match the exact shared visualizer catalogue. Existing custom palettes win.
    private static string[] FactoryPalette(VisualPreset preset) => preset switch
    {
        VisualPreset.PlasmaBlobs => ["#102448", "#146aaf", "#3edcde", "#ffca75"],
        VisualPreset.Bars => ["#122137", "#296f9b", "#56dfe3", "#f3dfaa"],
        VisualPreset.Oscilloscope => ["#10283e", "#197ca9", "#72e5df", "#e9fff7"],
        VisualPreset.Radial => ["#15293d", "#257ba9", "#70e7dc", "#f9e3ac"],
        VisualPreset.MirrorBars => ["#182638", "#4166b1", "#6fe9eb", "#e4b7f4"],
        VisualPreset.DualWave => ["#13283a", "#2e75a0", "#67efc3", "#ffd6a0"],
        VisualPreset.BatteryBars => ["#15262d", "#35796a", "#80dbad", "#ffe49a"],
        VisualPreset.Particles => ["#20213b", "#7566b5", "#69cce3", "#ffe8ba"],
        VisualPreset.Starfield => ["#0b1937", "#4777c7", "#a1b9ff", "#fff1d2"],
        VisualPreset.Fireworks => ["#281a44", "#be4777", "#ffab52", "#fff1c9"],
        VisualPreset.Rain => ["#112c42", "#4187a8", "#8cc8d8", "#e7fbff"],
        VisualPreset.Bubbles => ["#1b3148", "#508fa9", "#b991e6", "#f5eefe"],
        VisualPreset.Spiral => ["#151f3b", "#6655aa", "#68deed", "#fff0bb"],
        VisualPreset.Ribbon => ["#182638", "#5163aa", "#74c9e8", "#ffe3cc"],
        VisualPreset.PulseRings => ["#14223a", "#506fd0", "#68ead8", "#fff5ba"],
        VisualPreset.GridWave => ["#101e33", "#3e6ba2", "#69d9d4", "#c9edff"],
        VisualPreset.Vortex => ["#15132b", "#75459a", "#ed875b", "#fff1d2"],
        VisualPreset.Sunburst => ["#32192a", "#bd4e35", "#ffa844", "#fff4cb"],
        VisualPreset.Tunnel => ["#071c32", "#176d88", "#fa7858", "#ffe2b7"],
        VisualPreset.Kaleidoscope => ["#2a194f", "#bb459c", "#25e8b3", "#ffdf81"],
        VisualPreset.Waterfall => ["#13243c", "#247caa", "#2bc7d7", "#fff0a1"],
        VisualPreset.FrequencyTerrain => ["#12314b", "#247ba0", "#4ee0db", "#e8faff"],
        VisualPreset.StereoConstellation => ["#202d52", "#7e9bf9", "#78f7c7", "#e8fff8"],
        VisualPreset.AuroraRibbons => ["#103b45", "#21b7a3", "#a0f4bd", "#a98cfa"],
        VisualPreset.HarmonicLattice => ["#22345c", "#6788f2", "#bd94ff", "#f6e8ff"],
        VisualPreset.CinematicOrbit => ["#172744", "#487bcf", "#ffb65c", "#fff2d6"],
        VisualPreset.CymaticPlate => ["#171e28", "#946d3c", "#edbc6c", "#fff2c8"],
        VisualPreset.SpectralPrism => ["#111d36", "#358bb8", "#c77ae8", "#fff1c8"],
        VisualPreset.Ferrofluid => ["#111921", "#354c59", "#90c4d2", "#f8e9ba"],
        VisualPreset.SonicMechanism => ["#161b23", "#7e6345", "#c9a46c", "#b4d8e6"],
        VisualPreset.SpectrumPromotional => ["#173c78", "#35cbf9", "#c651ed", "#dfefff"],
        _ => DefaultColors
    };

    public MusicOverlaySettings WithPalette(string[]? colors)
    {
        var normalized = NormalizePalette(colors);
        if (Preset == VisualPreset.Radial) return this with { RadialColors = normalized };
        if (Preset == VisualPreset.MirrorBars) return this with { MirrorColors = normalized };
        var palettes = PresetColors == null ? new Dictionary<VisualPreset, string[]>() : new Dictionary<VisualPreset, string[]>(PresetColors);
        if (normalized == null) palettes.Remove(Preset);
        else palettes[Preset] = normalized;
        return this with { PresetColors = palettes };
    }

    public Color PaletteColor(int index) => ColorTranslator.FromHtml(Palette[index]);

    private static string[]? NormalizePalette(string[]? colors)
    {
        if (colors == null || colors.Length != DefaultColors.Length) return null;
        return colors.Select((color, index) =>
            color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit)
                ? color.ToLowerInvariant()
                : DefaultColors[index]).ToArray();
    }
}
