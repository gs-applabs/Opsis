using System.Text.Json;
using System.Text.Json.Serialization;
using MotionDesk.Services;

namespace MotionDesk.Widgets
{
    /// <summary>One user-adjustable property of a web wallpaper (declared in <c>opsis-wallpaper.json</c> next to its index.html).</summary>
    public sealed class WallpaperProperty
    {
        public string Key { get; set; } = "";
        public string Type { get; set; } = "text";          // slider | checkbox | color | combo | text
        public string Label { get; set; } = "";
        public string LabelEl { get; set; } = "";
        public double Min { get; set; } = 0;
        public double Max { get; set; } = 100;
        public double Step { get; set; } = 1;
        public JsonElement Default { get; set; }
        public List<string> Options { get; set; } = new();

        public string DefaultText => Default.ValueKind switch
        {
            JsonValueKind.String => Default.GetString() ?? "",
            JsonValueKind.Number => Default.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => Type == "checkbox" ? "false" : Type == "slider" ? Min.ToString(System.Globalization.CultureInfo.InvariantCulture) : "",
        };
    }

    /// <summary>
    /// Description of a web wallpaper: name, author and the properties the user can change in Opsis (sliders, check boxes, colours, lists, text).
    /// The page receives the values (and system/audio data) through window messages, see docs/WALLPAPER_API.md.
    /// </summary>
    public sealed class WallpaperManifest
    {
        public const string FileName = "opsis-wallpaper.json";
        public string Name { get; set; } = "";
        public string Author { get; set; } = "";
        public string WallpaperId { get; set; } = "";
        public string Category { get; set; } = "";
        public string Collection { get; set; } = "";
        public string NameEl { get; set; } = "";
        public string DescriptionEl { get; set; } = "";
        public string Description { get; set; } = "";
        public List<WallpaperProperty> Properties { get; set; } = new();

        private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

        /// <summary>The manifest of the wallpaper page at <paramref name="indexHtml"/>, or null when there is none / it is not valid.</summary>
        public static WallpaperManifest? LoadFor(string? indexHtml)
        {
            try
            {
                if (string.IsNullOrEmpty(indexHtml)) return null;
                string path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(indexHtml))!, FileName);
                const int maxBytes = 256 * 1024;
                if (!File.Exists(path) || new FileInfo(path).Length > maxBytes) return null;
                MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
                if (stream.Length > maxBytes) return null;
                var bytes = new byte[maxBytes + 1];
                int count = stream.ReadAtLeast(bytes, bytes.Length, false);
                if (count > maxBytes) return null;
                // Keep the existing BOM/comment/trailing-comma compatibility.
                using var buffer = new MemoryStream(bytes, 0, count, writable: false);
                using var reader = new StreamReader(buffer, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                using var document = JsonDocument.Parse(reader.ReadToEnd(), new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });
                PluginCapabilityManifest.RequireUniqueFields(document.RootElement);
                foreach (var field in document.RootElement.EnumerateObject())
                    if (field.Name.Equals("Properties", StringComparison.OrdinalIgnoreCase) && field.Value.ValueKind == JsonValueKind.Array)
                        foreach (var property in field.Value.EnumerateArray())
                            if (property.ValueKind == JsonValueKind.Object)
                                PluginCapabilityManifest.RequireUniqueFields(property);
                var m = document.RootElement.Deserialize<WallpaperManifest>(Options);
                if (m == null) return null;
                m.Properties = (m.Properties ?? new()).Where(p => p != null && !string.IsNullOrWhiteSpace(p.Key) && p.Key.Length <= 64)
                    .Where(p => p.Type != "slider" || ValidSlider(p))
                    .DistinctBy(p => p.Key, StringComparer.Ordinal).Take(40).ToList();
                foreach (var p in m.Properties)
                {
                    p.Options = (p.Options ?? new()).Where(v => v != null && v.Length <= 1024)
                        .Distinct(StringComparer.Ordinal).Take(100).ToList();
                }
                return m;
            }
            catch (Exception) { return null; }
        }

        // The native slider stores integral ticks. Limit the scaled range before any cast.
        private static bool ValidSlider(WallpaperProperty p) =>
            double.IsFinite(p.Min) && double.IsFinite(p.Max) && p.Max > p.Min &&
            double.IsFinite(p.Step) && p.Step > 0 &&
            Math.Abs(p.Min / p.Step) <= 1000000 && Math.Abs(p.Max / p.Step) <= 1000000 &&
            Math.Ceiling(p.Min / p.Step) < Math.Floor(p.Max / p.Step);

        private static string StoreKey(string source, string key) => source + "|" + key;

        public static void ResetValues(WallpaperSettings s, string source, WallpaperManifest manifest)
        {
            foreach (var p in manifest.Properties)
                s.PageProperties.Remove(StoreKey(source, p.Key));
        }

        public static string GetValue(WallpaperSettings s, string source, WallpaperProperty p)
        {
            var value = s.PageProperties.TryGetValue(StoreKey(source, p.Key), out var v) ? v : p.DefaultText;
            if (p.Type == "combo" && p.Options.Count > 0 && !p.Options.Contains(value))
                return p.Options.Contains(p.DefaultText) ? p.DefaultText : p.Options[0];
            if (p.Type == "slider" && (!double.TryParse(value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var n) || !double.IsFinite(n)))
                return p.Min.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return value;
        }

        public static void SetValue(WallpaperSettings s, string source, string key, string value) => s.PageProperties[StoreKey(source, key)] = value;

        /// <summary>{ "key": value, ... } with numbers and booleans typed, as the page expects.</summary>
        public static string ValuesJson(WallpaperSettings s, string source, WallpaperManifest m)
        {
            var d = new Dictionary<string, object>();
            foreach (var p in m.Properties)
            {
                string v = GetValue(s, source, p);
                d[p.Key] = p.Type switch
                {
                    "slider" => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? Math.Clamp(n, p.Min, p.Max) : p.Min,
                    "checkbox" => v.Equals("true", StringComparison.OrdinalIgnoreCase),
                    _ => v,
                };
            }
            return JsonSerializer.Serialize(d);
        }
    }
}
