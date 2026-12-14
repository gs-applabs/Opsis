using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;
using Microsoft.Win32;
using MotionDesk.Appearance;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

/// <summary>
/// One choice for the feel of an older Windows: Start menu, taskbar, colours, Explorer habits, right-click menu and
/// background are set together. The user's own values are saved before the first change and put back by Restore.
/// The backgrounds are Opsis' own drawings.
/// </summary>
internal static class EraExperience
{
    internal static readonly string[] Eras = { "XP", "Vista", "7", "8", "10" };

    // The Windows 11 right-click menu is replaced by the full one while this (empty) per-user entry exists.
    private const string ClassicMenuKey = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
    private static readonly string[] ExplorerNames = { "LaunchTo", "ShowStatusBar", "UseCompactMode" };

    private sealed record Recipe(int Accent, bool Dark, bool Transparency, bool Search, bool TaskView, int Combine,
        ShellEngine.Look Taskbar, int Colour, int IconSize, int Compact,
        int? Caption, int? CaptionText, CornerStyle Corners, bool RibbonOpen, int Button);

    private static Recipe For(string era) => era switch
    {
        "XP" => new(0x0A5BD3, false, false, false, false, 2, ShellEngine.Look.Custom, 0x245EDC, 16, 1, 0x0A5BD3, 0xFFFFFF, CornerStyle.Round, false, 1),
        "Vista" => new(0x1C7A8C, false, true, false, false, 2, ShellEngine.Look.DarkBlur, 0, 20, 1, 0x1F4652, 0xFFFFFF, CornerStyle.Round, false, 2),
        "7" => new(0x3A78C2, false, true, false, false, 0, ShellEngine.Look.Custom, 0x3F6FA8, 32, 1, 0xB9D1EA, 0x000000, CornerStyle.Round, false, 3),
        "8" => new(0x00829A, false, false, false, false, 0, ShellEngine.Look.Custom, 0x00647A, 32, 0, 0x00829A, 0xFFFFFF, CornerStyle.Square, true, 4),
        "10" => new(0x0078D7, true, true, true, true, 0, ShellEngine.Look.Custom, 0x101010, 0, 0, null, null, CornerStyle.Square, true, 5),
        _ => throw new ArgumentOutOfRangeException(nameof(era))
    };

    public sealed class Saved
    {
        public string Era { get; set; } = "";
        public List<AppearanceEngine.SnapshotEntry> Appearance { get; set; } = new();
        public Dictionary<string, int?> Explorer { get; set; } = new();
        public bool ClassicMenu { get; set; }
        public string StartStyle { get; set; } = "Off";
        public int Look { get; set; }
        public int Maximized { get; set; } = -1;
        public int Colour { get; set; }
        public int Shape { get; set; }
        public int Hide { get; set; }
        public int IconSize { get; set; }
        public int Clock { get; set; }
        public int Button { get; set; }
        public int StartLook { get; set; }
        public int StartCorner { get; set; }
        public int StartHide { get; set; }
        public string? Wallpaper { get; set; }
        public WallpaperStyle Style { get; set; }
        public bool LiveWallpaper { get; set; }
        public int? Caption { get; set; }
        public int? CaptionText { get; set; }
        public CornerStyle Corners { get; set; }
        public List<bool> Ribbon { get; set; } = new();
        public int? RibbonMinimized { get; set; }
    }

    // While these (empty) per-user entries exist, Explorer windows use the Windows 10 toolbar and address bar.
    private static readonly string[] RibbonKeys =
    {
        @"Software\Classes\CLSID\{2aa9162e-c906-4dd9-ad0b-3d24a8eef5a0}",
        @"Software\Classes\CLSID\{6480100b-5a83-4d1e-9f69-8ae5a88e9a33}"
    };
    private const string RibbonState = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Ribbon";
    private const string RibbonMinimized = "MinimizedStateTabletModeOff";

    /// <summary>Title-bar colour and corners of open windows: read and write the user's window effects.</summary>
    internal sealed record Windows(Func<EffectsSettings> Read, Action<EffectsSettings> Write);

    private static string BackupFile => Path.Combine(AppPaths.AppDataFolder, "era-backup.json");

    private static Saved? Read()
    {
        if (!File.Exists(BackupFile)) return null;
        return JsonSerializer.Deserialize<Saved>(File.ReadAllText(BackupFile));
    }

    private static void Write(Saved saved) => AtomicFile.WriteAllText(BackupFile, JsonSerializer.Serialize(saved));

    /// <summary>The era in force, or null when the Windows look is the user's own.</summary>
    internal static string? Current
    {
        get
        {
            try { return Read()?.Era; }
            catch (Exception ex) { RotatingLogger.Write("Era experience: " + ex.Message); return null; }
        }
    }

    /// <returns>What could not be changed; empty when everything was.</returns>
    internal static List<string> Apply(string era, AppearanceEngine engine, IWallpaperApi wallpaper, Windows windows)
    {
        var recipe = For(era);
        var failed = new List<string>();
        var saved = Read();
        if (saved is null)
        {
            var now = AppSettings.Load();
            var picture = wallpaper.Current();
            var effects = windows.Read();
            saved = new Saved
            {
                Appearance = engine.Snapshot(),
                Explorer = ExplorerNames.ToDictionary(n => n, ReadExplorer),
                ClassicMenu = Exists(ClassicMenuKey),
                StartStyle = StartStudioPreferences.Read().MenuStyle,
                Look = now.TaskbarEngineLook, Maximized = now.TaskbarEngineMaximizedLook, Colour = now.TaskbarEngineColor,
                Shape = now.TaskbarEngineShape, Hide = now.TaskbarEngineHide, IconSize = now.TaskbarEngineIconSize,
                Clock = now.TaskbarEngineClock, Button = now.TaskbarEngineButton, StartLook = now.StartEngineLook, StartCorner = now.StartEngineCorner, StartHide = now.StartEngineHide,
                Wallpaper = picture.Path, Style = picture.Style,
                LiveWallpaper = WallpaperHostEngine.Instance.IsEnabled,
                Caption = effects.CaptionRgb, CaptionText = effects.CaptionTextRgb, Corners = effects.Corners,
                Ribbon = RibbonKeys.Select(Exists).ToList(), RibbonMinimized = ReadRibbonState()
            };
        }
        saved.Era = era;
        Write(saved);   // before anything changes: a crash half way must still be reversible

        void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception ex) { failed.Add(what + ": " + ex.Message); RotatingLogger.Write("Era experience " + era + ": " + what + ": " + ex.Message); }
        }

        Try("theme and taskbar buttons", () => engine.Apply(new Look
        {
            Name = era, Dark = recipe.Dark, AccentRgb = recipe.Accent, AccentOnSurfaces = true, Transparency = recipe.Transparency,
            TaskbarCentered = false, ShowSearch = recipe.Search, ShowTaskView = recipe.TaskView, ShowWidgets = false,
            ShowFileExtensions = false, ShowHiddenFiles = false, TaskbarCombine = recipe.Combine, Animations = true
        }));
        Try("Explorer", () =>
        {
            WriteExplorer("LaunchTo", 1);
            WriteExplorer("ShowStatusBar", 1);
            WriteExplorer("UseCompactMode", recipe.Compact);
        });
        Try("right-click menu", () => SetKey(ClassicMenuKey, true));
        Try("Explorer toolbar", () =>
        {
            foreach (var key in RibbonKeys) SetKey(key, true);
            WriteRibbonState(recipe.RibbonOpen ? 0 : 1);
        });
        Try("window frames", () =>
        {
            var effects = windows.Read();
            effects.CaptionRgb = recipe.Caption; effects.CaptionTextRgb = recipe.CaptionText; effects.Corners = recipe.Corners;
            windows.Write(effects);
        });
        Try("Start menu", () => StartMenuKey.Apply(era));
        Try("Start menu background", () => { Store(s => { s.StartEngineCorner = 0; s.StartEngineHide = 0; }); ShellStartEngine.Apply(ShellEngine.Look.Windows); });
        Try("taskbar look", () =>
        {
            Store(s =>
            {
                s.TaskbarEngineMaximizedLook = -1; s.TaskbarEngineShape = 0; s.TaskbarEngineHide = 0;
                s.TaskbarEngineIconSize = recipe.IconSize; s.TaskbarEngineClock = 2; s.TaskbarEngineButton = recipe.Button;
                if (recipe.Colour != 0) s.TaskbarEngineColor = recipe.Colour;
            });
            ShellEngine.Apply(recipe.Taskbar);
        });
        Try("background", () =>
        {
            if (WallpaperHostEngine.Instance.IsEnabled) WallpaperHostEngine.Instance.Disable();
            var screen = Screen.PrimaryScreen?.Bounds.Size ?? new Size(1920, 1080);
            var folder = Path.Combine(AppPaths.AppDataFolder, "era-wallpapers");
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "opsis-" + era.ToLowerInvariant() + ".png");
            using (var picture = Draw(era, screen)) picture.Save(file, ImageFormat.Png);
            wallpaper.Set(file, WallpaperStyle.Fill);
        });
        return failed;
    }

    /// <returns>What could not be put back; the saved values are kept until everything is.</returns>
    internal static List<string> Restore(AppearanceEngine engine, IWallpaperApi wallpaper, Windows windows)
    {
        var failed = new List<string>();
        if (Read() is not { } saved) return failed;
        void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception ex) { failed.Add(what + ": " + ex.Message); RotatingLogger.Write("Era experience restore: " + what + ": " + ex.Message); }
        }
        Try("theme and taskbar buttons", () => engine.Restore(saved.Appearance));
        Try("Explorer", () => { foreach (var pair in saved.Explorer) WriteExplorer(pair.Key, pair.Value); });
        Try("right-click menu", () => SetKey(ClassicMenuKey, saved.ClassicMenu));
        Try("Explorer toolbar", () =>
        {
            for (int i = 0; i < saved.Ribbon.Count && i < RibbonKeys.Length; i++) SetKey(RibbonKeys[i], saved.Ribbon[i]);
            if (saved.Ribbon.Count > 0) WriteRibbonState(saved.RibbonMinimized);
        });
        Try("window frames", () =>
        {
            var effects = windows.Read();
            effects.CaptionRgb = saved.Caption; effects.CaptionTextRgb = saved.CaptionText; effects.Corners = saved.Corners;
            windows.Write(effects);
        });
        Try("Start menu", () => StartMenuKey.Apply(saved.StartStyle));
        Try("Start menu background", () =>
        {
            Store(s => { s.StartEngineCorner = saved.StartCorner; s.StartEngineHide = saved.StartHide; });
            ShellStartEngine.Apply((ShellEngine.Look)saved.StartLook);
        });
        Try("taskbar look", () =>
        {
            Store(s =>
            {
                s.TaskbarEngineMaximizedLook = saved.Maximized; s.TaskbarEngineColor = saved.Colour; s.TaskbarEngineShape = saved.Shape;
                s.TaskbarEngineHide = saved.Hide; s.TaskbarEngineIconSize = saved.IconSize; s.TaskbarEngineClock = saved.Clock; s.TaskbarEngineButton = saved.Button;
            });
            ShellEngine.Apply((ShellEngine.Look)saved.Look);
        });
        Try("background", () =>
        {
            if (!string.IsNullOrEmpty(saved.Wallpaper) && File.Exists(saved.Wallpaper)) wallpaper.Set(saved.Wallpaper, saved.Style);
            if (saved.LiveWallpaper) WallpaperHostEngine.Instance.Enable();
        });
        // The taskbar was seen to keep the previous theme when told only before its own look was removed: tell it again.
        Try("redraw", Broadcaster.SettingsChanged);
        // On a slow machine Explorer is still taking the engine's look off at that moment: say it once more afterwards.
        _ = Task.Delay(3000).ContinueWith(_ => Try("redraw", Broadcaster.SettingsChanged), TaskScheduler.Default);
        if (failed.Count == 0) File.Delete(BackupFile);
        return failed;
    }

    private static void Store(Action<AppSettings> change)
    {
        var settings = AppSettings.Load();
        change(settings);
        settings.Save();
    }

    private static bool Exists(string path)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key is not null;
    }

    private static void SetKey(string path, bool on)
    {
        if (on)
        {
            if (Exists(path)) return;   // an entry the user (or another tool) made is left as it is
            using var key = Registry.CurrentUser.CreateSubKey(path + @"\InprocServer32");
            key.SetValue("", "");
        }
        else Registry.CurrentUser.DeleteSubKeyTree(path, false);
    }

    private static int? ReadRibbonState()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RibbonState);
        return key?.GetValue(RibbonMinimized) as int?;
    }

    private static void WriteRibbonState(int? value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RibbonState);
        if (value is { } number) key.SetValue(RibbonMinimized, number, RegistryValueKind.DWord);
        else key.DeleteValue(RibbonMinimized, false);
    }

    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    private static int? ReadExplorer(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Advanced);
        return key?.GetValue(name) as int?;
    }

    private static void WriteExplorer(string name, int? value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Advanced);
        if (value is { } number) key.SetValue(name, number, RegistryValueKind.DWord);
        else key.DeleteValue(name, false);
    }

    // Own drawings in the colours people remember; no Microsoft artwork.
    internal static Bitmap Draw(string era, Size size)
    {
        var picture = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(picture);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = size.Width, h = size.Height;
        var all = new RectangleF(0, 0, w, h);
        void Sky(Color top, Color bottom)
        {
            using var brush = new LinearGradientBrush(all, top, bottom, LinearGradientMode.Vertical);
            g.FillRectangle(brush, all);
        }
        void Glow(float x, float y, float radiusX, float radiusY, Color colour)
        {
            using var path = new GraphicsPath();
            path.AddEllipse(x - radiusX, y - radiusY, 2 * radiusX, 2 * radiusY);
            using var brush = new PathGradientBrush(path) { CenterColor = colour, SurroundColors = new[] { Color.FromArgb(0, colour) } };
            g.FillPath(brush, path);
        }
        void Hill(Color colour, params (float X, float Y)[] points)
        {
            using var path = new GraphicsPath();
            path.AddCurve(points.Select(p => new PointF(p.X * w, p.Y * h)).ToArray(), 0.6f);
            path.AddLines(new[] { new PointF(w * 1.1f, h * 1.1f), new PointF(-w * 0.1f, h * 1.1f) });
            path.CloseFigure();
            using var brush = new SolidBrush(colour);
            g.FillPath(brush, path);
        }
        switch (era)
        {
            case "XP":
                Sky(Color.FromArgb(38, 104, 214), Color.FromArgb(176, 212, 250));
                Glow(w * .72f, h * .22f, w * .20f, h * .09f, Color.FromArgb(200, Color.White));
                Glow(w * .28f, h * .33f, w * .15f, h * .07f, Color.FromArgb(170, Color.White));
                Hill(Color.FromArgb(96, 160, 48), (-.1f, .72f), (.3f, .60f), (.62f, .70f), (1.1f, .62f));
                Hill(Color.FromArgb(62, 132, 34), (-.1f, .86f), (.45f, .80f), (.75f, .74f), (1.1f, .84f));
                break;
            case "Vista":
                Sky(Color.FromArgb(4, 22, 30), Color.FromArgb(10, 64, 62));
                for (int i = 0; i < 5; i++)
                {
                    using var pen = new Pen(Color.FromArgb(46 - i * 6, 120, 255, 214), h * (.02f + i * .018f));
                    g.DrawBezier(pen, -w * .1f, h * (.80f - i * .03f), w * .3f, h * (.30f + i * .02f), w * .6f, h * (.95f - i * .05f), w * 1.1f, h * (.28f + i * .03f));
                }
                Glow(w * .22f, h * .30f, w * .28f, h * .34f, Color.FromArgb(70, 90, 230, 190));
                break;
            case "7":
                Sky(Color.FromArgb(10, 60, 120), Color.FromArgb(24, 112, 176));
                Glow(w * .5f, h * .45f, w * .46f, h * .60f, Color.FromArgb(150, 150, 214, 255));
                for (int i = -3; i <= 3; i++)
                {
                    using var pen = new Pen(Color.FromArgb(34, Color.White), h * .012f);
                    g.DrawBezier(pen, w * .5f, h * 1.05f, w * (.5f + i * .04f), h * .7f, w * (.5f + i * .12f), h * .45f, w * (.5f + i * .2f), -h * .05f);
                }
                break;
            case "8":
                g.Clear(Color.FromArgb(0, 92, 112));
                for (int i = 0; i < 4; i++)
                {
                    using var brush = new SolidBrush(Color.FromArgb(46 + i * 22, 0, 178, 190));
                    g.FillPolygon(brush, new[] { new PointF(w * (.56f + i * .11f), h), new PointF(w * (.70f + i * .11f), h * (.52f - i * .08f)), new PointF(w * (.84f + i * .11f), h) });
                }
                break;
            default:
                Sky(Color.FromArgb(2, 12, 32), Color.FromArgb(0, 40, 88));
                Glow(w * .68f, h * .48f, w * .30f, h * .46f, Color.FromArgb(150, 40, 150, 255));
                for (int i = 0; i < 6; i++)
                {
                    using var brush = new SolidBrush(Color.FromArgb(22, 110, 190, 255));
                    g.FillPolygon(brush, new[] { new PointF(w * .68f, h * .48f), new PointF(-w * .05f, h * (i * .2f - .05f)), new PointF(-w * .05f, h * (i * .2f + .06f)) });
                }
                break;
        }
        return picture;
    }
}
