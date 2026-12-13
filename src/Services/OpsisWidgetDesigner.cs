using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>
/// Safe, portable custom widget layouts. Binding keys are a fixed built-in
/// vocabulary. No HTML, scripts, executable or arbitrary data-source paths.
/// </summary>
public static class OpsisWidgetDesigner
{
    public sealed record Row(string Binding, string Text, string AccentHex, int FontSize, string? DisplayFormat = null, string? FontFace = null, string? StringStyle = null, string? StringAlign = null, string? BarOrientation = null, bool BarFlip = false, string? HistogramStart = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ShapeSpec[]? Shapes = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? WebpBase64 = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? VisualWidth = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? VisualHeight = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ElementBounds? Bounds = null);

    public sealed record ElementBounds(int X, int Y, int Width, int Height);

    public sealed record ShapeSpec(string Kind, int X, int Y, int Width, int Height, string Fill, string Stroke, int StrokeWidth);

    public sealed class Layout
    {
        public int Schema { get; set; } = 1;
        public string Name { get; set; } = "";
        public string Binding { get; set; } = "Clock"; // Clock | Date | Text | CPU | RAM | Battery
        public string Text { get; set; } = "";
        public string? DisplayFormat { get; set; }
        public string? FontFace { get; set; }
        public string? StringStyle { get; set; }
        public string? StringAlign { get; set; }
        public string? BarOrientation { get; set; }
        public bool BarFlip { get; set; }
        public string? HistogramStart { get; set; }
        public ShapeSpec[]? Shapes { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? WebpBase64 { get; set; }
        public string AccentHex { get; set; } = "#00D2FF";
        public int FontSize { get; set; } = 30;
        public int Width { get; set; } = 330;
        public int Height { get; set; } = 135;
        public int OpacityPercent { get; set; } = 95;
        public bool AlwaysOnTop { get; set; } = false;
        // Position of the primary label inside the widget canvas (0..100 percent).
        public int ContentXPercent { get; set; } = 50;
        public int ContentYPercent { get; set; } = 50;
        public bool ShowWidgetBorder { get; set; } = true;
        public Row[]? Rows { get; set; }
    }

    private static readonly object Sync = new();
    private static string Folder => Path.Combine(AppPaths.AppDataFolder, "widget-designs");
    private static string FileFor(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 60 ||
            name.Any(x => !char.IsLetterOrDigit(x) && x is not (' ' or '_' or '-')))
            throw new ArgumentException("Widget name must be 1–60 letters, digits, spaces, '_' or '-'.");
        if (name != name.Trim()) throw new ArgumentException("Widget name cannot start or end with spaces.");
        string stem = name.ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" ||
            stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                (char.IsAsciiDigit(stem[3]) || stem[3] is '¹' or '²' or '³'))
            throw new ArgumentException("Reserved Windows widget name.");
        return Path.Combine(Folder, name + ".json");
    }

    // Only named, validated local designs are eligible. No Gallery preview,
    // arbitrary path or executable is persisted as an automatic startup request.
    internal static IReadOnlyList<string> NormalizeStartupNames(IEnumerable<string>? names)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in (names ?? Array.Empty<string>()).Take(250))
        {
            try
            {
                _ = FileFor(name);
                if (seen.Add(name)) result.Add(name);
                if (result.Count == 24) break;
            }
            catch (ArgumentException) { }
        }
        return result;
    }

    internal static bool IsStartupSelected(string name) =>
        NormalizeStartupNames(AppSettings.Peek().StartupCustomWidgets).Contains(name, StringComparer.OrdinalIgnoreCase);

    internal static void SetStartupSelected(string name, bool enabled)
    {
        _ = FileFor(name);
        if (enabled) _ = Read(name); // verify design before enabling
        AppSettings.Update(settings =>
        {
        var names = NormalizeStartupNames(settings.StartupCustomWidgets).ToList();
        bool changed;
        if (enabled)
        {
            if (names.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
            if (names.Count >= 24) throw new InvalidOperationException("Startup custom widget limit reached (24).");
            names.Add(name);
            changed = true;
        }
        else changed = names.RemoveAll(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)) != 0;
        if (!changed) return;
        settings.StartupCustomWidgets = names;
        });
    }

    public static Layout Copy(Layout layout)
    {
        Validate(layout);
        return JsonSerializer.Deserialize<Layout>(JsonSerializer.Serialize(layout))!;
    }

    public static Layout ReadPortable(string path)
    {
        if (!Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase) ||
            !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal))
            throw new InvalidDataException("Choose a local widget JSON file.");
        for (string? item = Path.GetFullPath(path); item != null; item = Path.GetDirectoryName(item))
            if (PackagePaths.IsLink(item)) throw new InvalidDataException("Linked widget files are not supported.");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var buffer = new byte[32769];
        int count = stream.ReadAtLeast(buffer, buffer.Length, false);
        if (count > 32768) throw new InvalidDataException("Widget layout too large.");
        return ParsePortable(buffer.AsSpan(0, count).ToArray());
    }

    internal static Layout ParsePortable(byte[] data)
    {
        if (data.Length is <= 0 or > 32768) throw new InvalidDataException("Widget layout too large.");
        using var doc = JsonDocument.Parse(data);
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        if (doc.RootElement.TryGetProperty("Rows", out var rows) && rows.ValueKind == JsonValueKind.Array)
            foreach (var row in rows.EnumerateArray())
            {
                PluginCapabilityManifest.RequireUniqueFields(row);
                if(row.TryGetProperty("Bounds",out var bounds) && bounds.ValueKind!=JsonValueKind.Null)
                    PluginCapabilityManifest.RequireUniqueFields(bounds);
                if (row.TryGetProperty("Shapes", out var rowShapes) && rowShapes.ValueKind == JsonValueKind.Array)
                    foreach (var shape in rowShapes.EnumerateArray()) PluginCapabilityManifest.RequireUniqueFields(shape);
            }
        if (doc.RootElement.TryGetProperty("Shapes", out var shapes) && shapes.ValueKind == JsonValueKind.Array)
            foreach (var shape in shapes.EnumerateArray()) PluginCapabilityManifest.RequireUniqueFields(shape);
        var layout = doc.RootElement.Deserialize<Layout>() ?? throw new InvalidDataException("Invalid widget layout.");
        // Read-only compatibility with the earlier development PNG layout; all
        // subsequent exports/saves serialize only the normalized WebP field.
        if (doc.RootElement.TryGetProperty("PngBase64", out var legacy) && legacy.ValueKind != JsonValueKind.Null)
        {
            if (layout.WebpBase64 != null || legacy.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Conflicting legacy widget image.");
            string value = legacy.GetString()!;
            if (value.Length > 21848) throw new InvalidDataException("Legacy widget image exceeds quota.");
            byte[] input;
            try { input = Convert.FromBase64String(value); }
            catch (FormatException ex) { throw new InvalidDataException("Invalid legacy widget image.",ex); }
            layout.WebpBase64 = EncodeWidgetWebp(input, ".png");
        }
        Validate(layout);
        return layout;
    }

    public static void Export(string name, string path)
    {
        var layout = Read(name);
        if (!Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a JSON destination.");
        for (string? item = Path.GetDirectoryName(Path.GetFullPath(path)); item != null; item = Path.GetDirectoryName(item))
            if (PackagePaths.IsLink(item)) throw new InvalidDataException("Linked export path.");
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(output, layout, new JsonSerializerOptions { WriteIndented = true });
        output.Flush(true);
    }

    // Only the four explicitly supported formats, never arbitrary expressions.
    internal static bool ValidTypography(string? face, string? style, string? align) =>
        (face == null || (face.Length is > 0 and <= 80 && face.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_'))) &&
        (style is null or "Normal" or "Bold" or "Italic" or "BoldItalic") &&
        (align is null or "Left" or "Center" or "Right");

    internal static bool ValidBar(string binding, string? orientation, bool flip) => orientation == null ? !flip :
        (binding is "CPU" or "RAM") && (orientation is "Horizontal" or "Vertical");

    internal static bool ValidHistogram(string? orientation, string? start) => start == null ||
        (orientation == "Vertical" && start is ("Left" or "Right"));

    private static bool ShapeColor(string? color) => color is { Length: 9 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);

    internal static bool ValidShapes(Layout layout) => layout.Shapes == null ||
        (layout.Binding == "Text" && layout.Rows == null && layout.BarOrientation == null &&
        layout.Shapes.Length is >= 1 and <= 8 && layout.Shapes.All(s => s != null &&
            (s.Kind is "Rectangle" or "Ellipse") && s.X >= 0 && s.Y >= 0 &&
            s.Width is > 0 and <= 1200 && s.Height is > 0 and <= 700 &&
            s.X <= layout.Width - s.Width && s.Y <= layout.Height - s.Height &&
            ShapeColor(s.Fill) && ShapeColor(s.Stroke) && s.StrokeWidth is >= 0 and <= 20));

    internal const int WidgetImageSourceLimit = 512 * 1024;
    internal const int WidgetWebpLimit = 16 * 1024;

    internal static string EncodeWidgetWebp(byte[] bytes, string extension)
    {
        if (bytes.Length is < 1 or > WidgetImageSourceLimit)
            throw new InvalidDataException("Widget image source exceeds 512 KiB quota.");
        // Same Skia decoder as Wallpaper Packs, with tighter widget bounds.
        using var bitmap = WallpaperPackImage.Decode(bytes, extension, 1200, 700, 840000);
        if (extension.Equals(".webp",StringComparison.OrdinalIgnoreCase) && bytes.Length <= WidgetWebpLimit)
            return Convert.ToBase64String(bytes);
        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        foreach (int quality in new[] {100,90,75,60,45})
        {
            using var encoded = image.Encode(SkiaSharp.SKEncodedImageFormat.Webp,quality);
            if (encoded != null && encoded.Size > 0 && encoded.Size <= WidgetWebpLimit)
                return Convert.ToBase64String(encoded.ToArray());
        }
        throw new InvalidDataException("WebP image exceeds 16 KiB widget quota after encoding.");
    }

    internal static System.Drawing.Bitmap DecodeWidgetWebp(string encoded)
    {
        if (encoded.Length is < 16 or > 21848)
            throw new InvalidDataException("Widget WebP exceeds quota.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(encoded); }
        catch (FormatException ex) { throw new InvalidDataException("Invalid widget WebP encoding.",ex); }
        if (bytes.Length is < 12 or > WidgetWebpLimit ||
            !bytes.AsSpan(0,4).SequenceEqual("RIFF"u8) || !bytes.AsSpan(8,4).SequenceEqual("WEBP"u8))
            throw new InvalidDataException("Expected a bounded WebP container.");
        using var bitmap = WallpaperPackImage.Decode(bytes,".webp",1200,700,840000);
        return WallpaperPackImage.ToDrawingBitmap(bitmap);
    }

    private static bool ValidWebp(Layout layout)
    {
        if (layout.WebpBase64 == null) return true;
        if (layout.Binding != "Text" || layout.Rows != null || layout.Shapes != null || layout.BarOrientation != null) return false;
        using var bitmap = DecodeWidgetWebp(layout.WebpBase64);
        return true;
    }

    // One allowlist for importer validation, editor selection and native renderer.
    private static readonly string[] ClockFormats = ["HH:mm", "HH:mm:ss", "hh:mm tt", "hh:mm:ss tt"];
    private static readonly string[] DateFormats = ["dd/MM/yyyy", "yyyy-MM-dd", "MM/dd/yyyy", "dddd, dd MMMM yyyy", "dd.MM.yyyy", "dd-MM-yyyy", "yyyy/MM/dd", "yyyy.MM.dd", "dd MMM yyyy", "ddd, dd MMM yyyy", "dd MMMM yyyy"];
    private static string[] AllowedFormats(string binding) => binding switch
    {
        "Clock" => ClockFormats, "Date" => DateFormats, _ => Array.Empty<string>()
    };
    internal static string[] TemporalFormats(string binding) => AllowedFormats(binding).ToArray();

    // Dynamic widget text is opt-in via exactly one literal %1 token.
    // Existing layouts without a valid template keep their previous display.
    public static bool ValidMeasureText(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 250 ||
            text.Any(c => char.IsControl(c) || c is '[' or ']' or '!')) return false;
        int marker = text.IndexOf("%1", StringComparison.Ordinal);
        if (marker < 0 || (marker + 2 < text.Length && char.IsAsciiDigit(text[marker + 2]))) return false;
        for (int i = 0; i + 1 < text.Length; i++)
            if (text[i] == '%' && char.IsAsciiDigit(text[i + 1]) && i != marker) return false;
        return true;
    }

    public static string FormatMeasureText(string binding, string text, string value, string fallback) =>
        binding != "Text" && ValidMeasureText(text) ? text.Replace("%1", value, StringComparison.Ordinal) : fallback;

    public static bool ValidDisplayFormat(string binding, string? format) =>
        format == null || AllowedFormats(binding).Contains(format, StringComparer.Ordinal);

    internal static string FormatTemporal(string binding, string? format, DateTime value)
    {
        if (!ValidDisplayFormat(binding, format) || binding is not ("Clock" or "Date"))
            throw new InvalidDataException("Unsupported temporal widget format.");
        // Literal separators preserve the requested Rainmeter format in all locales.
        string pattern = format switch { "HH:mm" => "HH':'mm", "HH:mm:ss" => "HH':'mm':'ss",
            "hh:mm tt" => "hh':'mm tt", "hh:mm:ss tt" => "hh':'mm':'ss tt",
            "dd.MM.yyyy" => "dd'.'MM'.'yyyy", "dd-MM-yyyy" => "dd'-'MM'-'yyyy",
            "dd/MM/yyyy" => "dd'/'MM'/'yyyy", "yyyy-MM-dd" => "yyyy'-'MM'-'dd",
            "MM/dd/yyyy" => "MM'/'dd'/'yyyy", "dddd, dd MMMM yyyy" => "dddd, dd MMMM yyyy",
            "yyyy/MM/dd" => "yyyy'/'MM'/'dd", "yyyy.MM.dd" => "yyyy'.'MM'.'dd",
            "dd MMM yyyy" => "dd MMM yyyy", "ddd, dd MMM yyyy" => "ddd, dd MMM yyyy",
            "dd MMMM yyyy" => "dd MMMM yyyy",
            _ => binding == "Clock" ? "HH:mm:ss" : "dddd, dd MMMM yyyy" };
        return value.ToString(pattern, System.Globalization.CultureInfo.CurrentCulture);
    }

    private static bool ValidVisualRow(Row row)
    {
        if (row.Shapes == null && row.WebpBase64 == null)
            return row.VisualWidth == null && row.VisualHeight == null;
        if (row.Binding != "Text" || row.BarOrientation != null || row.Shapes != null && row.WebpBase64 != null ||
            row.VisualWidth is not (>= 190 and <= 1200) || row.VisualHeight is not (>= 80 and <= 700))
            return false;
        var visual = new Layout { Binding = "Text", Width = row.VisualWidth.Value, Height = row.VisualHeight.Value,
            Shapes = row.Shapes, WebpBase64 = row.WebpBase64 };
        return ValidShapes(visual) && ValidWebp(visual);
    }

    internal static bool ValidBounds(ElementBounds b,int width,int height) => b.X>=0 && b.Y>=0 && b.Width>=1 && b.Height>=1 &&
        (long)b.X+b.Width<=width && (long)b.Y+b.Height<=height;

    internal static ElementBounds MoveBounds(ElementBounds b,int x,int y,int width,int height) =>
        b with { X=Math.Clamp(x,0,width-b.Width), Y=Math.Clamp(y,0,height-b.Height) };

    internal static Rectangle ScaleBounds(ElementBounds b,int width,int height,Rectangle area)
    {
        int x=area.Left+(int)((long)b.X*area.Width/width), y=area.Top+(int)((long)b.Y*area.Height/height);
        int right=area.Left+(int)((long)(b.X+b.Width)*area.Width/width), bottom=area.Top+(int)((long)(b.Y+b.Height)*area.Height/height);
        return Rectangle.FromLTRB(x,y,right,bottom);
    }

    public static void Validate(Layout? layout)
    {
        if (layout == null) throw new InvalidDataException("Null layout.");
        FileFor(layout.Name);
        if (!ValidShapes(layout) || !ValidWebp(layout) || layout.Schema != 1 || layout.Binding is not ("Clock" or "Date" or "Text" or "CPU" or "RAM" or "Battery") ||
            !ValidBar(layout.Binding, layout.BarOrientation, layout.BarFlip) || !ValidHistogram(layout.BarOrientation, layout.HistogramStart) || !ValidDisplayFormat(layout.Binding, layout.DisplayFormat) || !ValidTypography(layout.FontFace, layout.StringStyle, layout.StringAlign) ||
            layout.Text == null || layout.Text.Length > 250 || layout.AccentHex == null ||
            layout.AccentHex.Length != 7 || layout.AccentHex[0] != '#' ||
            !int.TryParse(layout.AccentHex.AsSpan(1), System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out _) ||
            layout.FontSize is < 12 or > 80 || layout.Width is < 190 or > 1200 ||
            layout.Height is < 80 or > 700 || layout.OpacityPercent is < 60 or > 100 ||
            layout.ContentXPercent is < 0 or > 100 || layout.ContentYPercent is < 0 or > 100)
            throw new InvalidDataException("Unsupported widget layout field.");
        if (layout.Rows != null && (layout.Rows.Length is < 2 or > 8 || layout.Rows.Any(row => row == null ||
            row.Binding is not ("Clock" or "Date" or "Text" or "CPU" or "RAM" or "Battery") ||
            !ValidVisualRow(row) || !ValidBar(row.Binding, row.BarOrientation, row.BarFlip) || !ValidHistogram(row.BarOrientation, row.HistogramStart) || !ValidDisplayFormat(row.Binding, row.DisplayFormat) || !ValidTypography(row.FontFace, row.StringStyle, row.StringAlign) ||
            row.Text == null || row.Text.Length > 250 || row.FontSize is < 12 or > 80 ||
            row.AccentHex == null || row.AccentHex.Length != 7 || row.AccentHex[0] != '#' ||
            !int.TryParse(row.AccentHex.AsSpan(1), System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out _))))
            throw new InvalidDataException("Unsupported composite widget row.");
        if (layout.Rows is { } rows && rows.Any(r=>r.Bounds!=null) &&
            rows.Any(r=>r.Bounds==null || !ValidBounds(r.Bounds,layout.Width,layout.Height)))
            throw new InvalidDataException("Free layout requires every row to have bounded canvas coordinates.");
        if (System.Text.Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(layout, new JsonSerializerOptions { WriteIndented = true })) > 32768)
            throw new InvalidDataException("Widget exceeds portable 32 KiB quota.");
    }

    public static IReadOnlyList<string> List()
    {
        if (!Directory.Exists(Folder) || !PackagePaths.IsExistingUnlinkedPath(AppPaths.AppDataFolder, Folder))
            return Array.Empty<string>();
        var names = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Folder, "*.json", SearchOption.TopDirectoryOnly).Take(250))
        {
            try
            {
                string name = Path.GetFileNameWithoutExtension(file);
                _ = FileFor(name);
                if (PackagePaths.IsExistingUnlinkedPath(AppPaths.AppDataFolder, file)) names.Add(name);
            }
            catch (ArgumentException) { }
        }
        return names.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static void Save(Layout layout)
    {
        Validate(layout);
        lock (Sync)
        {
            Directory.CreateDirectory(Folder);
            var file = FileFor(layout.Name);
            if (!PackagePaths.IsExistingUnlinkedPath(AppPaths.AppDataFolder, Folder)) throw new InvalidDataException("Linked widget storage.");
            if (File.Exists(file)) throw new IOException("Widget layout name already exists.");
            if (Directory.EnumerateFiles(Folder, "*.json").Take(250).Count() >= 250)
                throw new InvalidDataException("Widget layout quota reached.");
            AtomicFile.WritePortableBytes(file,System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(layout,new JsonSerializerOptions { WriteIndented=true })),false,
                ()=>MotionDesk.Containers.NativeMigration.RejectReparsePath(file));
        }
    }

    public static Layout Read(string name)
    {
        var file = FileFor(name);
        if (!PackagePaths.IsExistingUnlinkedPath(AppPaths.AppDataFolder, file)) throw new InvalidDataException("Missing or linked widget layout.");
        var layout = ReadPortable(file);
        Validate(layout);
        if (!string.Equals(layout.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Widget name mismatch.");
        return layout;
    }

    /// <summary>Save a visual edit only to the selected existing layout, after backup.</summary>
    public static void Update(string existingName, Layout changed) => UpdateCore(existingName,changed,null);

    public static void UpdateReviewed(string existingName,Layout changed,Layout expected) => UpdateCore(existingName,changed,JsonSerializer.Serialize(expected));

    private static void UpdateCore(string existingName, Layout changed,string? expected)
    {
        Validate(changed);
        if (!string.Equals(existingName, changed.Name, StringComparison.Ordinal))
            throw new InvalidOperationException("Use Save As to rename a widget layout.");
        lock (Sync)
        {
            var file = FileFor(existingName);
            if (!File.Exists(file)) throw new FileNotFoundException("Widget design not found.", file);
            if (!PackagePaths.IsExistingUnlinkedPath(AppPaths.AppDataFolder, file)) throw new InvalidDataException("Linked widget layout.");
            var current=JsonSerializer.Serialize(Read(existingName));
            if(expected!=null && current!=expected)throw new InvalidOperationException("Widget changed since opening designer; reload before saving.");
            if (current == JsonSerializer.Serialize(changed)) return;
            MotionDesk.Containers.NativeMigration.RejectReparsePath(file + ".bak");
            OpsisRecoveryHub.Snapshot("Before updating widget " + existingName);
            AtomicFile.WriteAllText(file, JsonSerializer.Serialize(changed, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    /// <summary>Pure geometry calculation for canvas/editor, no OS handles.</summary>
    public static (int X, int Y) Position(int canvasWidth, int canvasHeight,
        int contentWidth, int contentHeight, int xPercent, int yPercent)
    {
        var w = Math.Max(0, canvasWidth - contentWidth);
        var h = Math.Max(0, canvasHeight - contentHeight);
        return ((int)Math.Round(w * Math.Clamp(xPercent, 0, 100) / 100.0),
                (int)Math.Round(h * Math.Clamp(yPercent, 0, 100) / 100.0));
    }

    public static void Delete(string name)
    {
        lock (Sync)
        {
            var file = FileFor(name);
            if (!File.Exists(file)) return;
            if (!PackagePaths.IsExistingUnlinkedPath(AppPaths.AppDataFolder, file)) throw new InvalidDataException("Linked widget layout.");
            OpsisRecoveryHub.Snapshot("Before deleting widget " + name);
            // Disarm before removing the file so recreating a design with the
            // same name never inherits the deleted design’s startup consent.
            SetStartupSelected(name, false);
            File.Delete(file);
        }
    }
}
