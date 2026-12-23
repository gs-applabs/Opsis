using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

/// <summary>Reads installed, declarative wallpaper manifests. Never executes a page during discovery.</summary>
public static class WallpaperGalleryCatalog
{
    public sealed record Entry(string Id, string Name, string NameEl, string Category,
        string IndexPath, string? PosterPath, string Description, string DescriptionEl);

    public static readonly string[] Categories = [
        "Abstract", "Nature", "Tech", "Space", "City / Night", "Minimal", "Weather",
        "Neon", "Fantasy", "Greek Landmarks", "European Capitals", "Historical Cities", "Seasonal", "Gaming", "Cinematic"
    ];

    private static readonly Regex ValidId = new("^[a-z0-9][a-z0-9_-]{0,79}$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static bool SafeExisting(string path, bool directory)
    {
        try
        {
            if (directory ? !Directory.Exists(path) : !File.Exists(path)) return false;
            MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { return false; }
    }

    /// <summary>Suppress only exact IDs already provided by the native Weather catalog.
    /// The original page remains on disk and Discover() remains unchanged for migration/recovery.
    /// No settings are written and an absent native scene exposes its legacy page again.</summary>
    public static IReadOnlyList<Entry> WithoutNativeWeatherDuplicates(IEnumerable<Entry> pages, IEnumerable<string> nativeWeatherIds)
    {
        var native = nativeWeatherIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return pages.Where(page => !native.Contains(page.Id)).ToList();
    }

    public sealed record DiscoveryReport(IReadOnlyList<Entry> Entries, int PackFolders, int RecognizedPackScenes, bool ScanLimited)
    {
        public IReadOnlyList<string> AmbiguousIds { get; init; } = Array.Empty<string>();
        public int BuiltInVideoScenes { get; init; }
    }

    public static IReadOnlyList<Entry> Discover(string? baseDirectory = null) => Inspect(baseDirectory).Entries;

    // Count installed pack folders and recognized scene IDs in the same bounded scan.
    // These are catalog diagnostics, never proof of a transaction receipt or install version.
    public static DiscoveryReport Inspect(string? baseDirectory = null)
    {
        string baseRoot = Path.GetFullPath(baseDirectory ?? AppContext.BaseDirectory);
        string wallpapers = Path.Combine(baseRoot, "wallpapers");
        string packs = Path.Combine(wallpapers, "packs");
        if (!SafeExisting(wallpapers, true)) return new DiscoveryReport(Array.Empty<Entry>(), 0, 0, false);
        var roots = new List<string> { Path.Combine(wallpapers, "samples") };
        if (SafeExisting(packs, true)) roots.Add(Path.Combine(packs, "opsis-100"));
        // Main installer owns this root, never the legacy add-on uninstaller.
        var builtInRoot = Path.Combine(wallpapers, "builtin-video");
        roots.Add(builtInRoot);
        var found = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        var builtInIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var recognizedPack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int packFolders = 0;
        bool scanLimited = false;

        foreach (string root in roots)
        {
            if (!SafeExisting(root, true)) continue;
            try
            {
                bool installedPack = string.Equals(root, Path.Combine(packs, "opsis-100"), StringComparison.OrdinalIgnoreCase);
                bool builtInVideo = string.Equals(root, builtInRoot, StringComparison.OrdinalIgnoreCase);
                var directories = Directory.EnumerateDirectories(root).Take(1001).ToArray();
                if (directories.Length > 1000) scanLimited = true;
                if (installedPack) packFolders = Math.Min(1000, directories.Length);
                var rootEntries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
                var rootConflicts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string directory in directories.Take(1000).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        if (!SafeExisting(directory, true)) continue;
                        string index = Path.Combine(directory, "index.html");
                        string manifestPath = Path.Combine(directory, WallpaperManifest.FileName);
                        if (!SafeExisting(index, false) || !SafeExisting(manifestPath, false)) continue;
                        if (new FileInfo(index).Length is <= 0 or > 512 * 1024) continue;
                        var manifest = WallpaperManifest.LoadFor(index);
                        if (manifest is null ||
                            !string.Equals(manifest.Collection, "OPSIS 100 3D Wallpapers", StringComparison.OrdinalIgnoreCase) ||
                            !ValidId.IsMatch(manifest.WallpaperId ?? "")) continue;
                        string id = (manifest.WallpaperId ?? "").ToLowerInvariant();
                        // Owner rejected this particular historical draft, not all Ancient Rome scenes.
                        // Preserve any installed legacy bytes; do not surface V15 in the Gallery.
                        if (id == "opsis-review-ancient-rome-v15") continue;
                        if (builtInVideo && (!string.Equals(Path.GetFileName(directory), id, StringComparison.OrdinalIgnoreCase) ||
                            !SafeExisting(Path.Combine(directory, "wallpaper.webm"), false) ||
                            new FileInfo(Path.Combine(directory, "wallpaper.webm")).Length <= 0)) continue;
                        if (id.StartsWith("eu-", StringComparison.Ordinal) ||
                            string.Equals(manifest.Category, "European Capitals", StringComparison.OrdinalIgnoreCase)) continue;
                        // Built-in Ancient Athens is never installed a second time as an addon.
                        string normalized = id.Replace("-", "").Replace("_", "");
                        if (normalized is "ancientathens" or "athens" or "ancientathenscore") continue;
                        string category = Categories.FirstOrDefault(c =>
                            string.Equals(c, manifest.Category, StringComparison.OrdinalIgnoreCase)) ?? "Abstract";
                        string? poster = new[] { "poster.webp", "poster.png", "poster.jpg" }
                            .Select(file => Path.Combine(directory, file))
                            .FirstOrDefault(file => SafeExisting(file, false) && new FileInfo(file).Length is > 0 and <= 16 * 1024 * 1024);
                        if (poster is null) continue;
                        string name = string.IsNullOrWhiteSpace(manifest.Name) ? id : manifest.Name;
                        // Duplicate IDs within a single root are ambiguous: never
                        // silently choose the last folder. Preserve all disk content.
                        if (rootConflicts.Contains(id)) continue;
                        var entry = new Entry(id, name, manifest.NameEl ?? "", category, index,
                            poster, manifest.Description ?? "", manifest.DescriptionEl ?? "");
                        if (!rootEntries.TryAdd(id, entry))
                        {
                            rootEntries.Remove(id);
                            rootConflicts.Add(id);
                            ambiguous.Add(id);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                    { /* One damaged scene must never hide its neighbors. */ }
                }
                foreach (var (id, entry) in rootEntries)
                {
                    if (installedPack) recognizedPack.Add(id);
                    if (builtInVideo) builtInIds.Add(id);
                    // Retain intentional installed-over-sample priority, with the
                    // existing built-in Signature exception.
                    if (id == "opsis-glass-signature" && found.ContainsKey(id)) continue;
                    found[id] = entry;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            { /* The optional pack can be absent or removed. */ }
        }
        return new DiscoveryReport(found.Values.OrderBy(x => Array.IndexOf(Categories, x.Category))
            .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.Id, StringComparer.OrdinalIgnoreCase).ToList(), packFolders, recognizedPack.Count, scanLimited)
        { AmbiguousIds = ambiguous.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray(), BuiltInVideoScenes = builtInIds.Count };
    }
}
