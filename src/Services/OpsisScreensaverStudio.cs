using System;
using System.IO;
using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>
/// Data-only local screensaver scene presets. Launches a native fullscreen Opsis
/// preview or the separately selected installed Opsis SCR. No arbitrary saver
/// executable or automatic changes to Windows timeout/security settings.
/// </summary>
public static class OpsisScreensaverStudio
{
    public sealed class Profile
    {
        public int Schema { get; set; } = 1;
        public string Mode { get; set; } = "Clock"; // Clock | StaticImage | ClockAndImage
        public string ImagePath { get; set; } = "";
        public int DimPercent { get; set; } = 20;
        public bool ShowSeconds { get; set; } = true;
        public string ClockPosition { get; set; } = "Center";
        public string ImageFit { get; set; } = "Fill";
    }
    private static string FilePath => Path.Combine(AppPaths.AppDataFolder, "screensaver-studio.json");
    private static readonly object Sync = new();

    public static void Validate(Profile? p)
    {
        if (p == null || p.Schema != 1 ||
            p.Mode is not ("Clock" or "StaticImage" or "ClockAndImage") ||
            p.ClockPosition is not ("Center" or "TopLeft" or "TopRight" or "BottomLeft" or "BottomRight") ||
            p.ImageFit is not ("Fill" or "Fit") ||
            p.DimPercent is < 0 or > 75 || p.ImagePath == null || p.ImagePath.Length > 2048)
            throw new InvalidDataException("Invalid screensaver scene.");
        if ((p.Mode is "StaticImage" or "ClockAndImage") &&
            (!Path.IsPathFullyQualified(p.ImagePath) ||
             Path.GetExtension(p.ImagePath).ToLowerInvariant() is not (".jpg" or ".jpeg" or ".png" or ".bmp")))
            throw new InvalidDataException("Select a local, supported image format.");
    }

    public static Profile Read()
    {
        lock (Sync)
        {
            if (!File.Exists(FilePath)) return new Profile();
            if (new FileInfo(FilePath).Length > 32 * 1024)
                throw new InvalidDataException("Screensaver profile is oversized.");
            var p = JsonSerializer.Deserialize<Profile>(AtomicFile.ReadAllText(FilePath))
                ?? throw new InvalidDataException("Screensaver settings are unreadable.");
            Validate(p);
            return p;
        }
    }

    internal static void RequireLocalImage(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType is not (DriveType.Fixed or DriveType.Removable) ||
            !File.Exists(path) || new FileInfo(path).Length > 64L * 1024 * 1024)
            throw new InvalidDataException("Choose a local supported image under 64 MiB.");
        for (string? item = Path.GetFullPath(path); item != null; item = Path.GetDirectoryName(item))
            if (PackagePaths.IsLink(item)) throw new InvalidDataException("Linked screensaver images are not supported.");
    }

    public static void Save(Profile profile)
    {
        Validate(profile);
        if (profile.Mode != "Clock") RequireLocalImage(profile.ImagePath);
        lock (Sync)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var json = JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true });
            if (File.Exists(FilePath) && AtomicFile.ReadAllText(FilePath) == json) return;
            OpsisRecoveryHub.Snapshot("Before screensaver scene changes");
            AtomicFile.WriteAllText(FilePath, json);
        }
    }
}
