using System.Text.Json;
using System.Text.RegularExpressions;

namespace MotionDesk.Widgets;

/// <summary>Optional photo overrides from existing installations.</summary>
public static class EuropeanPhotoCatalog
{
    public sealed record Entry(LandmarkCatalog.CityScene Scene, string Poster, bool IsPreview = false);
    private sealed record Receipt(int SchemaVersion, string Id, string Status, string MasterSha256, string MaskSha256);
    private static bool Safe(string path, bool directory = false)
    {
        try { return (directory ? Directory.Exists(path) : File.Exists(path)) &&
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0; }
        catch (Exception) { return false; }
    }
    public static IReadOnlyList<Entry> Discover(string? baseDirectory = null)
    {
        var result = DiscoverFolder(baseDirectory, false);
        var installedIds = result.Select(e => e.Scene.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        result.AddRange(DiscoverFolder(baseDirectory, true).Where(e => !installedIds.Contains(e.Scene.Id)));
        return result;
    }
    private static List<Entry> DiscoverFolder(string? baseDirectory, bool preview)
    {
        var result = new List<Entry>();
        var root = baseDirectory ?? AppContext.BaseDirectory;
        string folder = preview ? "europe-preview" : "europe";
        foreach (var part in new[] { "widgets", "wallpaper", "scenes", folder })
        {
            root = Path.Combine(root, part);
            if (!Safe(root, true)) return result;
        }
        foreach (var p in LandmarkCatalog.Europe)
        {
            try
            {
                var dir = Path.Combine(root, p.Id);
                if (!Safe(dir, true)) continue;
                var receipt = Path.Combine(dir, preview ? "preview.json" : "release.json");
                if (!Safe(receipt) || new FileInfo(receipt).Length is <= 0 or > 16384) continue;
                var m = JsonSerializer.Deserialize<Receipt>(File.ReadAllText(receipt), JsonSerializerOptions.Web);
                if (m is null || m.SchemaVersion != 1 || m.Id != p.Id || m.Status != (preview ? "review-preview" : "approved") ||
                    !Regex.IsMatch(m.MasterSha256 ?? "", "^[a-f0-9]{64}$") ||
                    !Regex.IsMatch(m.MaskSha256 ?? "", "^[a-f0-9]{64}$")) continue;
                string[] required = ["master.webp", "sky-mask.png", "dawn.webp", "day.webp",
                    "golden.webp", "blue.webp", "night.webp", "attribution.json"];
                if (required.Any(name => !Safe(Path.Combine(dir, name)) || new FileInfo(Path.Combine(dir,name)).Length <= 0)) continue;
                // WebP is preferred for compact add-ons; legacy JPEG remains supported.
                string? poster = new[] { "poster.webp", "poster.jpg", "poster.png" }
                    .Select(name => Path.Combine(dir, name))
                    .FirstOrDefault(path => Safe(path) && new FileInfo(path).Length is > 0 and <= 16 * 1024 * 1024);
                if (poster is null) continue;
                string relative = "scenes/" + folder + "/" + p.Id + "/";
                result.Add(new Entry(p with
                {
                    File = relative + "master.webp", SkyMask = relative + "sky-mask.png"
                }, poster, preview));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            { /* Optional broken scene is omitted. */ }
        }
        return result;
    }
}
