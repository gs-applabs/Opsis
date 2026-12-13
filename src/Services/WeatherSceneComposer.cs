using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

/// <summary>
/// Scene Composer: author/persist safe combinations of the existing Weather Wallpaper
/// renderer options without duplicating its weather, astronomical or WebView2 engines.
/// Scenes can come from core or approved contributions using this same declarative schema.
/// </summary>
public static class WeatherSceneComposer
{
    public sealed class Scene
    {
        public int Schema { get; set; } = 1;
        public string Name { get; set; } = "";
        public string Weather { get; set; } = "Auto";
        public string Time { get; set; } = "Auto";
        public string Wind { get; set; } = "Auto";
        public string Landmark { get; set; } = "Auto";
        public int PhotoFocus { get; set; } = 50;
        public bool Glass { get; set; } = true;
        public int RainLandscape { get; set; } = 100;
        public int RainGlass { get; set; } = 100;
        public bool ShowInfo { get; set; } = true;
    }
    private static readonly object Gate = new();
    private static string Root => Path.Combine(AppPaths.AppDataFolder, "weather-scenes");
    private static readonly HashSet<string> Weather = new(StringComparer.Ordinal)
        { "Auto","Clear","PartlyCloudy","Cloudy","Drizzle","Rain","HeavyRain","Thunderstorm","Snow","Fog" };
    private static readonly HashSet<string> Time = new(StringComparer.Ordinal)
        { "Auto","Dawn","Day","Dusk","Night" };
    private static readonly HashSet<string> Wind = new(StringComparer.Ordinal)
        { "Auto","Calm","LightBreeze","FreshBreeze","Strong","Gale" };
    private static string PathFor(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 60 ||
            name.Any(x => !char.IsLetterOrDigit(x) && x is not (' ' or '_' or '-')))
            throw new ArgumentException("Invalid Weather scene name.", nameof(name));
        string file = name.Trim() + ".json";
        if (!OpsisEcosystemGallery.SafeRelative(file))
            throw new ArgumentException("Reserved Weather scene name.", nameof(name));
        return Path.Combine(Root, file);
    }

    public static Scene Capture(string name)
    {
        var s = WallpaperSettings.Load();
        return new Scene
        {
            Name = name.Trim(), Weather = s.WeatherSimulation, Time = s.TimeSimulation,
            Wind = s.WindSimulation, Landmark = s.WeatherLandmarkId,
            PhotoFocus = s.WeatherPhotoFocusX, Glass = s.WeatherGlass,
            RainLandscape = s.RainLandscapeIntensity, RainGlass = s.RainGlassIntensity,
            ShowInfo = s.WeatherShowInfo
        };
    }

    public static void Validate(Scene s)
    {
        PathFor(s.Name);
        if (s.Name != s.Name.Trim() || s.Schema != 1 || !Weather.Contains(s.Weather) || !Time.Contains(s.Time) ||
            !Wind.Contains(s.Wind) || !LandmarkCatalog.IsValid(s.Landmark) ||
            s.PhotoFocus is < 0 or > 100 || s.RainLandscape is < 0 or > 200 ||
            s.RainGlass is < 0 or > 200)
            throw new InvalidDataException("Invalid or unsupported Weather scene setting.");
    }

    public static IReadOnlyList<string> List() => Directory.Exists(Root)
        ? Directory.EnumerateFiles(Root, "*.json", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileNameWithoutExtension).Where(x => !string.IsNullOrWhiteSpace(x))
            .Cast<string>().OrderBy(x => x).Take(250).ToArray()
        : Array.Empty<string>();

    public static void Save(Scene scene)
    {
        Validate(scene);
        lock (Gate)
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(Root);
            Directory.CreateDirectory(Root);
            var path = PathFor(scene.Name);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(path + ".bak");
            if (File.Exists(path) || Directory.Exists(path)) throw new IOException("Scene already exists.");
            MotionDesk.Containers.NativeMigration.RejectReparsePath(Root);
            if (Directory.EnumerateFiles(Root, "*.json").Take(250).Count() >= 250)
                throw new InvalidDataException("Scene catalog limit reached (250).");
            AtomicFile.WritePortableBytes(path,JsonSerializer.SerializeToUtf8Bytes(scene,new JsonSerializerOptions { WriteIndented=true }),false,
                ()=>MotionDesk.Containers.NativeMigration.RejectReparsePath(path));
        }
    }

    private const int MaxSceneBytes = 32 * 1024;

    // One declarative parser for local scenes and theme bundles. No renderer
    // activation or settings changes while examining untrusted metadata.
    internal static Scene Parse(string json)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxSceneBytes)
            throw new InvalidDataException("Scene too large.");
        using var document = JsonDocument.Parse(json);
        PluginCapabilityManifest.RequireUniqueFields(document.RootElement);
        var scene = document.RootElement.Deserialize<Scene>()
            ?? throw new InvalidDataException("Missing scene.");
        Validate(scene);
        return scene;
    }

    public static Scene Read(string name)
    {
        var path = PathFor(name);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        if (stream.Length is <= 0 or > MaxSceneBytes) throw new InvalidDataException("Scene too large or empty.");
        var bytes = new byte[MaxSceneBytes + 1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (count > MaxSceneBytes) throw new InvalidDataException("Scene too large.");
        using var buffer = new MemoryStream(bytes, 0, count, writable: false);
        using var reader = new StreamReader(buffer, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var scene = Parse(reader.ReadToEnd());
        if (!string.Equals(scene.Name, name.Trim(), StringComparison.Ordinal))
            throw new InvalidDataException("Scene name mismatch.");
        return scene;
    }

    public static void Update(string name, Scene edited)
    {
        Validate(edited);
        if (!string.Equals(name, edited.Name, StringComparison.Ordinal))
            throw new InvalidOperationException("Use Save as for a new scene name.");
        lock (Gate)
        {
            var previous = Read(name);
            if (JsonSerializer.Serialize(previous) == JsonSerializer.Serialize(edited)) return;
            var path = PathFor(name);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(path + ".bak");
            OpsisRecoveryHub.Snapshot("Before editing Weather scene " + name);
            AtomicFile.WriteAllText(path, JsonSerializer.Serialize(edited, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    public static Scene ReadPortable(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a local scene JSON file.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        var bytes = new byte[MaxSceneBytes + 1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (count is <= 0 or > MaxSceneBytes) throw new InvalidDataException("Invalid scene size.");
        using var buffer = new MemoryStream(bytes, 0, count, writable: false);
        using var reader = new StreamReader(buffer, System.Text.Encoding.UTF8, true);
        return Parse(reader.ReadToEnd());
    }

    public static void ExportPortable(string name, string destination)
    {
        var scene = Read(name);
        if (!Path.IsPathFullyQualified(destination) || destination.StartsWith(@"\\", StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(destination), ".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a local JSON destination.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(Path.GetDirectoryName(destination)!);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(output, scene, new JsonSerializerOptions { WriteIndented = true });
        output.Flush(true);
    }

    public static void Delete(string name)
    {
        lock (Gate)
        {
            var path = PathFor(name);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
            File.Delete(path);
        }
    }

    // Only the scene-owned fields are restored. Mode and the explicit legacy
    // landmark enable flag are preserved independently of the scene metadata.
    internal sealed record SceneState(string Mode,string Weather,string Time,string Wind,string Landmark,
        bool Landmarks,int PhotoFocus,bool Glass,int RainLandscape,int RainGlass,bool ShowInfo);

    internal static SceneState StateOf(WallpaperSettings s) => new(s.Mode,s.WeatherSimulation,s.TimeSimulation,
        s.WindSimulation,s.WeatherLandmarkId,s.WeatherLandmarks,s.WeatherPhotoFocusX,s.WeatherGlass,
        s.RainLandscapeIntensity,s.RainGlassIntensity,s.WeatherShowInfo);

    internal static SceneState TargetOf(Scene scene)
    {
        Validate(scene);
        return new("Weather",scene.Weather,scene.Time,scene.Wind,scene.Landmark,scene.Landmark!=LandmarkCatalog.Off,
            scene.PhotoFocus,scene.Glass,scene.RainLandscape,scene.RainGlass,scene.ShowInfo);
    }

    internal static void CopyState(WallpaperSettings s,SceneState v)
    {
        s.Mode=v.Mode;s.WeatherSimulation=v.Weather;s.TimeSimulation=v.Time;s.WindSimulation=v.Wind;
        s.WeatherLandmarkId=v.Landmark;s.WeatherLandmarks=v.Landmarks;s.WeatherPhotoFocusX=v.PhotoFocus;
        s.WeatherGlass=v.Glass;s.RainLandscapeIntensity=v.RainLandscape;s.RainGlassIntensity=v.RainGlass;s.WeatherShowInfo=v.ShowInfo;
    }

    private static void WriteVerified(SceneState v)
    {
        var settings=WallpaperSettings.Load();
        CopyState(settings,v);
        settings.Save();
        if(StateOf(WallpaperSettings.Load())!=v)throw new IOException("Weather scene settings readback differs.");
        // Refresh is an asynchronous request to the existing renderer, not a
        // physical visual acceptance claim.
        WallpaperHostEngine.Instance.RefreshAll();
    }

    public static void Apply(string name) => ApplyReviewed(Read(name));

    internal static void ApplyReviewed(Scene scene)
    {
        var target=TargetOf(scene);
        lock(Gate)
        {
            if(SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold || RuntimeSessionPolicy.IsTerminating)
                throw new InvalidOperationException("Weather scene activation requires compatibility review.");
            var before=StateOf(WallpaperSettings.Load());
            if(before==target)return;
            OpsisRecoveryHub.Snapshot("Before applying Weather scene "+scene.Name);
            try { WriteVerified(target); }
            catch(Exception failure)
            {
                try { WriteVerified(before); }
                catch(Exception recovery) { throw new AggregateException("Weather application failed; recovery not verified.",failure,recovery); }
                throw;
            }
        }
    }
}
