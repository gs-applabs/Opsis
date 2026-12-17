using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MotionDesk.Services;

/// <summary>
/// A strictly limited, DATA-ONLY compatibility importer for simple Rainmeter INI
/// String skins with bounded literal variables. No Rainmeter binary, Lua, plugin measure, dynamic variables,
/// !Bang commands, external network or filesystem actions are ever executed.
/// Unsupported active elements are rejected rather than silently simulated.
/// </summary>
public static class OpsisRainmeterSkinImporter
{
    public sealed record Preview(string Name, string Binding, string Text, string AccentHex,
        int FontSize, int Width, int Height, OpsisWidgetDesigner.Row[]? Rows = null, string? DisplayFormat = null,
        string? FontFace = null, string? StringStyle = null, string? StringAlign = null, string? BarOrientation = null, bool BarFlip = false, string? HistogramStart = null, OpsisWidgetDesigner.ShapeSpec[]? Shapes = null, string? WebpBase64 = null);

    private static readonly HashSet<string> HeaderSections = new(StringComparer.OrdinalIgnoreCase)
    { "Rainmeter", "Variables", "Metadata" };
    private static readonly HashSet<string> HeaderFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Update", "AccurateText", "DynamicWindowSize", "BackgroundMode",
        "SolidColor", "Author", "Version", "Information", "License",
        "Name", "X", "Y", "W", "H"
    };

    private static string SafeName(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrWhiteSpace(name)) return "Imported Skin";
        var result = new string(name.Select(ch => char.IsLetterOrDigit(ch) || ch is ' ' or '_' or '-'
            ? ch : '_').Take(55).ToArray()).Trim();
        return result.Length == 0 ? "Imported Skin" : result;
    }

    private static Dictionary<string, Dictionary<string, string>> Parse(string ini)
    {
        if (Encoding.UTF8.GetByteCount(ini) > 64 * 1024)
            throw new InvalidDataException("Skin exceeds safe size quota.");
        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string>? current = null;
        foreach (var raw in ini.Split('\n'))
        {
            var line = raw.Trim().TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith(';')) continue;
            if (line.StartsWith('[') && line.EndsWith(']') && line.Length > 2)
            {
                var key = line[1..^1];
                if (key.Length > 90 || sections.ContainsKey(key))
                    throw new InvalidDataException("Duplicate or oversized INI section.");
                current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                sections.Add(key, current);
                continue;
            }
            var index = line.IndexOf('=');
            if (current == null || index < 1)
                throw new InvalidDataException("Unsupported or malformed INI line.");
            var name = line[..index].Trim();
            var value = line[(index + 1)..].Trim();
            if (name.Length is < 1 or > 90 || value.Length > 1000 ||
                current.ContainsKey(name))
                throw new InvalidDataException("Unsafe or duplicate INI property.");
            current[name] = value;
        }
        if (sections.Count > 20) throw new InvalidDataException("Too many INI sections.");
        return sections;
    }

    private static int Number(string value, int fallback, int min, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ||
            n < min || n > max)
            throw new InvalidDataException("Unsupported numeric Rainmeter option.");
        return n;
    }

    // DEV-D03: bounded literal arithmetic in visual geometry only.
    // No dynamic Calc measure, functions, identifiers, scripts or runtime polling.
    private static int VisualNumber(string value, int fallback, int min, int max)
    {
        value = value.Trim();
        if (!value.StartsWith('(')) return Number(value, fallback, min, max);
        if (value.Length > 64 || !value.EndsWith(')'))
            throw new InvalidDataException("Unsupported Rainmeter visual expression.");
        int pos = 0;
        InvalidDataException Invalid() => new("Unsupported or out-of-range Rainmeter visual expression.");
        void Space() { while (pos < value.Length && value[pos] == ' ') pos++; }
        bool Take(char c)
        {
            Space();
            if (pos >= value.Length || value[pos] != c) return false;
            pos++; return true;
        }
        decimal Bound(decimal n) => Math.Abs(n) <= 1000000m ? n : throw Invalid();
        decimal Factor(int depth)
        {
            if (depth > 8) throw Invalid();
            bool negative = Take('-');
            if (!negative) _ = Take('+');
            decimal n;
            if (Take('('))
            {
                n = Expression(depth + 1);
                if (!Take(')')) throw Invalid();
            }
            else
            {
                Space();
                int start = pos;
                while (pos < value.Length && char.IsAsciiDigit(value[pos])) pos++;
                if (pos == start || pos - start > 7 ||
                    !decimal.TryParse(value.AsSpan(start, pos - start), NumberStyles.None, CultureInfo.InvariantCulture, out n))
                    throw Invalid();
            }
            return Bound(negative ? -n : n);
        }
        decimal Product(int depth)
        {
            decimal n = Factor(depth);
            while (true)
            {
                if (Take('*')) n = Bound(n * Factor(depth));
                else if (Take('/'))
                {
                    decimal divisor = Factor(depth);
                    if (divisor == 0) throw Invalid();
                    n = Bound(n / divisor);
                }
                else return n;
            }
        }
        decimal Expression(int depth)
        {
            decimal n = Product(depth);
            while (true)
            {
                if (Take('+')) n = Bound(n + Product(depth));
                else if (Take('-')) n = Bound(n - Product(depth));
                else return n;
            }
        }
        try
        {
            // Require one outer parenthesized expression.
            if (!Take('(')) throw Invalid();
            decimal result = Expression(1);
            if (!Take(')')) throw Invalid();
            Space();
            if (pos != value.Length || result != decimal.Truncate(result) || result < min || result > max)
                throw Invalid();
            return (int)result;
        }
        catch (OverflowException) { throw Invalid(); }
    }

    private static string Color(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "#00D2FF";
        var (rgb, alpha) = ParseColor(raw);
        if (alpha != "FF")
            throw new InvalidDataException("This native meter cannot preserve Rainmeter color opacity.");
        return "#" + rgb;
    }

    private static (string Rgb, string Alpha) ParseColor(string raw)
    {
        if (Regex.IsMatch(raw, @"\A[0-9A-Fa-f]{6}(?:[0-9A-Fa-f]{2})?\z", RegexOptions.CultureInvariant))
        {
            string hex = raw.ToUpperInvariant();
            return (hex[..6], hex.Length == 8 ? hex[6..] : "FF");
        }
        var values = raw.Split(',');
        if (values.Length is < 3 or > 4) throw new InvalidDataException("Unsupported Rainmeter color.");
        if (values.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Empty Rainmeter color component.");
        var rgba = values.Select(v => Number(v, -1, 0, 255)).ToArray();
        return ($"{rgba[0]:X2}{rgba[1]:X2}{rgba[2]:X2}", $"{(rgba.Length == 4 ? rgba[3] : 255):X2}");
    }

    // Only literal variables in whitelisted visual and supported scalar measure fields.
    // No nesting, system variables, includes, measure type substitution or actions; arithmetic checked separately.
    private static readonly HashSet<string> LiteralFields = new(StringComparer.OrdinalIgnoreCase)
    { "Text", "FontColor", "FontSize", "FontFace", "StringStyle", "StringAlign", "W", "H" };
    private static readonly Regex VariableToken = new(@"#[A-Za-z][A-Za-z0-9_]{0,39}#", RegexOptions.CultureInvariant);

    private static string ExpandLiteralVariables(string text)
    {
        var sections = Parse(text);
        if (!sections.TryGetValue("Variables", out var variables) || variables.Count == 0) return text;
        if (variables.Count > 24) throw new InvalidDataException("Too many literal skin variables.");
        foreach (var (name, value) in variables)
        {
            if (!Regex.IsMatch(name, @"\A[A-Za-z][A-Za-z0-9_]{0,39}\z", RegexOptions.CultureInvariant) ||
                value.Length > 250 || value.Any(c => char.IsControl(c) || c is '#' or '[' or ']' or '!' or '@'))
                throw new InvalidDataException("Unsupported or recursive skin variable.");
        }
        var expanded = new StringBuilder();
        foreach (var (section, options) in sections)
        {
            if (section.Equals("Variables", StringComparison.OrdinalIgnoreCase)) continue;
            expanded.Append('[').Append(section).AppendLine("]");
            bool stringMeter = options.TryGetValue("Meter", out var kind) && kind.Equals("String", StringComparison.OrdinalIgnoreCase);
            bool imageMeter = kind != null && kind.Equals("Image", StringComparison.OrdinalIgnoreCase);
            foreach (var (key, raw) in options)
            {
                string value = raw;
                if (VariableToken.IsMatch(raw))
                {
                    bool imageField = imageMeter && (key.Equals("ImageName", StringComparison.OrdinalIgnoreCase) ||
                        key.Equals("W", StringComparison.OrdinalIgnoreCase) || key.Equals("H", StringComparison.OrdinalIgnoreCase));
                    bool barField = kind != null && kind.Equals("Bar", StringComparison.OrdinalIgnoreCase) &&
                        (key.Equals("BarColor", StringComparison.OrdinalIgnoreCase) || key.Equals("W", StringComparison.OrdinalIgnoreCase) || key.Equals("H", StringComparison.OrdinalIgnoreCase) ||
                         key.Equals("BarOrientation", StringComparison.OrdinalIgnoreCase) || key.Equals("Flip", StringComparison.OrdinalIgnoreCase));
                    bool histogramField = kind != null && kind.Equals("Histogram", StringComparison.OrdinalIgnoreCase) &&
                        (key.Equals("PrimaryColor", StringComparison.OrdinalIgnoreCase) || key.Equals("W", StringComparison.OrdinalIgnoreCase) || key.Equals("H", StringComparison.OrdinalIgnoreCase) ||
                         key.Equals("GraphStart", StringComparison.OrdinalIgnoreCase) || key.Equals("GraphOrientation", StringComparison.OrdinalIgnoreCase) ||
                         key.Equals("AutoScale", StringComparison.OrdinalIgnoreCase) || key.Equals("Flip", StringComparison.OrdinalIgnoreCase));
                    bool shapeField = kind != null && kind.Equals("Shape", StringComparison.OrdinalIgnoreCase) &&
                        (key.Equals("W", StringComparison.OrdinalIgnoreCase) || key.Equals("H", StringComparison.OrdinalIgnoreCase) ||
                         key.Equals("X", StringComparison.OrdinalIgnoreCase) || key.Equals("Y", StringComparison.OrdinalIgnoreCase) ||
                         Regex.IsMatch(key, @"\AShape[2-8]?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
                    bool constantCalcField = options.TryGetValue("Measure", out var measureKind) &&
                        measureKind.Equals("Calc", StringComparison.OrdinalIgnoreCase) && key.Equals("Formula", StringComparison.OrdinalIgnoreCase);
                    // Allow literal parameters only for measure types already supported
                    // by PreviewScalar; its existing exact format and total-only
                    // CPU/RAM validation still applies after expansion.
                    bool scalarParameter = measureKind != null &&
                        ((measureKind.Equals("Time", StringComparison.OrdinalIgnoreCase) && key.Equals("Format", StringComparison.OrdinalIgnoreCase)) ||
                         (measureKind.Equals("CPU", StringComparison.OrdinalIgnoreCase) && key.Equals("Processor", StringComparison.OrdinalIgnoreCase)) ||
                         (measureKind.Equals("PhysicalMemory", StringComparison.OrdinalIgnoreCase) && key.Equals("Total", StringComparison.OrdinalIgnoreCase)));
                    bool positionedField = kind != null && (SupportedMeter(kind) || imageMeter) &&
                        (key.Equals("X", StringComparison.OrdinalIgnoreCase) || key.Equals("Y", StringComparison.OrdinalIgnoreCase));
                    if (!(stringMeter && LiteralFields.Contains(key)) && !imageField && !barField && !histogramField && !shapeField && !constantCalcField && !scalarParameter && !positionedField)
                        throw new InvalidDataException("Variables are only supported in whitelisted visual and scalar parameter fields.");
                    value = VariableToken.Replace(raw, match =>
                    {
                        if (!variables.TryGetValue(match.Value[1..^1], out var literal))
                            throw new InvalidDataException("Unknown literal skin variable: " + match.Value);
                        return literal;
                    });
                    if (value.Length > 1000 || value.Contains('#'))
                        throw new InvalidDataException("Expanded skin variable exceeds safe limits.");
                }
                expanded.Append(key).Append('=').AppendLine(value);
                if (expanded.Length > 64 * 1024) throw new InvalidDataException("Expanded skin exceeds safe quota.");
            }
        }
        return expanded.ToString();
    }

    // Declarative single-level MeterStyle inheritance from a style-only section
    // or a supported parent meter. Meter/MeterStyle themselves are never inherited.
    // Parents remain visible meters; all options still pass the native validation.
    private static string ExpandMeterStyles(string text)
    {
        var sections = Parse(text);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var original = sections.ToDictionary(x => x.Key,
            x => new Dictionary<string, string>(x.Value, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        bool expandedAny = false;
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "FontColor","FontSize","FontFace","StringAlign","StringStyle","AntiAlias","Text",
            "X","Y","W","H","SolidColor","BarColor","BarOrientation","Flip",
            "PrimaryColor","GraphStart","GraphOrientation","AutoScale","PreserveAspectRatio","Hidden"
        };
        foreach (var (name, meter) in sections.Where(x => x.Value.ContainsKey("Meter")).ToArray())
        {
            if (!meter.Remove("MeterStyle", out var expression)) continue;
            expandedAny = true;
            var names = expression.Split('|', StringSplitOptions.TrimEntries);
            if (names.Length is < 1 or > 4 || names.Any(string.IsNullOrWhiteSpace) ||
                names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
                throw new InvalidDataException("Invalid MeterStyle list.");
            var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var styleName in names)
            {
                if (name.Equals(styleName, StringComparison.OrdinalIgnoreCase) || HeaderSections.Contains(styleName) ||
                    !original.TryGetValue(styleName, out var style) || style.Count == 0 ||
                    style.ContainsKey("Measure") || style.ContainsKey("MeterStyle"))
                    throw new InvalidDataException("Unsupported or nested MeterStyle: " + styleName);
                bool parentMeter = style.TryGetValue("Meter", out var parentKind);
                if (parentMeter && !SupportedMeter(parentKind!))
                    throw new InvalidDataException("Unsupported parent meter: " + styleName);
                // Standalone declarative Shape/Image style sections are now supported.
                // Parent meters remain restricted; the ordinary geometry, image-path,
                // quota and active-content validators still inspect the expanded meter.
                bool ExtraStaticProperty(string key) => !parentMeter &&
                    ((meter["Meter"].Equals("Shape", StringComparison.OrdinalIgnoreCase) &&
                        Regex.IsMatch(key, @"\AShape[2-8]?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) ||
                     (meter["Meter"].Equals("Image", StringComparison.OrdinalIgnoreCase) &&
                        key.Equals("ImageName", StringComparison.OrdinalIgnoreCase)));
                if (style.Keys.Any(k => !allowed.Contains(k) && !ExtraStaticProperty(k) &&
                    !(parentMeter && k.Equals("Meter", StringComparison.OrdinalIgnoreCase))))
                    throw new InvalidDataException("Unsupported or active MeterStyle: " + styleName);
                if (!parentMeter) used.Add(styleName);
                foreach (var (key, value) in style)
                    if (!key.Equals("Meter", StringComparison.OrdinalIgnoreCase)) merged[key] = value;
            }
            foreach (var (key, value) in meter) merged[key] = value;
            sections[name] = merged;
        }
        if (!expandedAny) return text;
        var result = new StringBuilder();
        foreach (var (name, options) in sections.Where(x => !used.Contains(x.Key)))
        {
            result.Append('[').Append(name).AppendLine("]");
            foreach (var (key, value) in options) result.Append(key).Append('=').AppendLine(value);
            if (result.Length > 64 * 1024) throw new InvalidDataException("Expanded styles exceed quota.");
        }
        return result.ToString();
    }

    private static bool SupportedMeter(string kind) => kind.Equals("String", StringComparison.OrdinalIgnoreCase) || kind.Equals("Bar", StringComparison.OrdinalIgnoreCase) || kind.Equals("Histogram", StringComparison.OrdinalIgnoreCase);

    public static Preview PreviewIni(string text, string importedName) => PreviewCore(text, importedName, null);

    private static Preview PreviewCore(string text, string importedName, string? sourceDirectory)
    {
        text = ExpandLiteralVariables(ExpandMeterStyles(text));
        var sections = Parse(text);
        if (sections.Values.Any(options => options.Values.Any(value => VariableToken.IsMatch(value))))
            throw new InvalidDataException("Unresolved or unsupported skin variable.");
        var meters = sections.Where(x => x.Value.ContainsKey("Meter")).ToArray();
        bool hasImage = meters.Any(x => x.Value["Meter"].Equals("Image", StringComparison.OrdinalIgnoreCase));
        bool hasShape = meters.Any(x => x.Value["Meter"].Equals("Shape", StringComparison.OrdinalIgnoreCase));
        if (meters.Length > 1 && meters.Any(m=>m.Value.ContainsKey("X") || m.Value.ContainsKey("Y")) &&
            !(hasShape && meters.All(m=>m.Value["Meter"].Equals("Shape",StringComparison.OrdinalIgnoreCase))))
            return PreviewMixed(sections,meters,importedName,sourceDirectory,positioned:true);
        if (meters.Length > 1 && (hasImage || hasShape) &&
            (hasImage || meters.Any(x => !x.Value["Meter"].Equals("Shape", StringComparison.OrdinalIgnoreCase))))
            return PreviewMixed(sections, meters, importedName, sourceDirectory);
        if (hasImage)
        {
            if (meters.Length != 1 || sourceDirectory == null) throw new InvalidDataException("Image requires a standalone local INI and sibling WebP or legacy PNG/JPEG.");
            return PreviewImage(sections, meters[0], importedName, sourceDirectory);
        }
        if (meters.Any(x => x.Value["Meter"].Equals("Shape", StringComparison.OrdinalIgnoreCase)))
        {
            if (meters.Length > 8 || meters.Any(x => !x.Value["Meter"].Equals("Shape", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Mixed Shape and other meter types cannot be preserved by this native layout.");
            var shapes = new List<OpsisWidgetDesigner.ShapeSpec>();
            int canvasWidth = 190, canvasHeight = 80;
            foreach (var meter in meters)
            {
                if (HeaderSections.Contains(meter.Key)) throw new InvalidDataException("Invalid meter header.");
                var subset = sections.Where(x => HeaderSections.Contains(x.Key))
                    .ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
                var options = new Dictionary<string, string>(meter.Value, StringComparer.OrdinalIgnoreCase);
                int x = options.Remove("X", out var xText) ? VisualNumber(xText, 0, 0, 1200) : 0;
                int y = options.Remove("Y", out var yText) ? VisualNumber(yText, 0, 0, 700) : 0;
                subset.Add(meter.Key, options);
                var part = PreviewShapes(subset, new KeyValuePair<string, Dictionary<string, string>>(meter.Key, options), importedName);
                foreach (var shape in part.Shapes!)
                {
                    var moved = shape with { X = shape.X + x, Y = shape.Y + y };
                    if (moved.X + moved.Width > 1200 || moved.Y + moved.Height > 700 || shapes.Count >= 8)
                        throw new InvalidDataException("Combined shapes exceed native canvas or shape quota.");
                    shapes.Add(moved);
                }
                canvasWidth = Math.Max(canvasWidth, x + (options.ContainsKey("W") ?
                    VisualNumber(options["W"], 190, 1, 1200) : part.Shapes!.Max(s => s.X + s.Width)));
                canvasHeight = Math.Max(canvasHeight, y + (options.ContainsKey("H") ?
                    VisualNumber(options["H"], 80, 1, 700) : part.Shapes!.Max(s => s.Y + s.Height)));
            }
            if (sections.Keys.Any(k => !HeaderSections.Contains(k) && !meters.Any(m => m.Key.Equals(k, StringComparison.OrdinalIgnoreCase))))
                throw new InvalidDataException("Unrecognized active skin section.");
            if (canvasWidth > 1200 || canvasHeight > 700) throw new InvalidDataException("Combined shape canvas exceeds quota.");
            return new Preview(importedName, "Text", "", "#00D2FF", 30, canvasWidth, canvasHeight, Shapes: shapes.ToArray());
        }
        if (meters.Length <= 1) return PreviewSingle(text, importedName);
        if (meters.Length > 8 || meters.Any(x => !SupportedMeter(x.Value["Meter"])))
            throw new InvalidDataException("Only 1–8 built-in String, Bar or Histogram meters are supported.");
        if (sections.Keys.Any(x => x.Contains("Plugin", StringComparison.OrdinalIgnoreCase) || x.Contains("Script", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Executable/plugin components are unsupported.");
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in sections.Keys.Where(HeaderSections.Contains)) used.Add(header);
        var previews = new List<Preview>();
        foreach (var meter in meters)
        {
            if (HeaderSections.Contains(meter.Key)) throw new InvalidDataException("Invalid meter header.");
            used.Add(meter.Key);
            var subset = new StringBuilder();
            void AddSection(string name, Dictionary<string, string> options)
            {
                subset.Append('[').Append(name).AppendLine("]");
                foreach (var (key, value) in options) subset.Append(key).Append('=').AppendLine(value);
            }
            foreach (var header in sections.Where(x => HeaderSections.Contains(x.Key))) AddSection(header.Key, header.Value);
            if (meter.Value.TryGetValue("MeasureName", out var measure) && measure.Length > 0)
            {
                if (!sections.TryGetValue(measure, out var measureOptions) || HeaderSections.Contains(measure) || measureOptions.ContainsKey("Meter"))
                    throw new InvalidDataException("Invalid linked measure.");
                used.Add(measure); AddSection(measure, measureOptions);
            }
            AddSection(meter.Key, meter.Value);
            previews.Add(PreviewSingle(subset.ToString(), importedName));
        }
        if (sections.Keys.Any(x => !used.Contains(x))) throw new InvalidDataException("Unrecognized active skin section.");
        var first = previews[0];
        int totalHeight = previews.Sum(x => x.Height);
        if (totalHeight > 700) throw new InvalidDataException("Combined rows exceed native canvas height; refusing clipped conversion.");
        return first with { Width = previews.Max(x => x.Width), Height = totalHeight,
            Rows = previews.Select(x => new OpsisWidgetDesigner.Row(x.Binding, x.Text, x.AccentHex, x.FontSize, x.DisplayFormat, x.FontFace, x.StringStyle, x.StringAlign, x.BarOrientation, x.BarFlip, x.HistogramStart)).ToArray() };
    }

    // Mixed compositions use the native stacked row renderer, not Rainmeter's
    // arbitrary positioning. Explicit review is required; external resources
    // and unsupported active sections remain fail-closed.
    // Rainmeter r/R coordinates reference the previous meter's origin/end on
    // the same axis. Evaluate only bounded signed literal offsets; no runtime
    // expressions or references are introduced.
    private static int PositionedCoordinate(string raw, int? previousOrigin, int? previousExtent, int maximum)
    {
        if (raw.EndsWith("r", StringComparison.OrdinalIgnoreCase))
        {
            if (!previousOrigin.HasValue || !previousExtent.HasValue ||
                !Regex.IsMatch(raw, @"\A[+-]?[0-9]{1,4}[rR]\z", RegexOptions.CultureInvariant) ||
                !int.TryParse(raw[..^1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int offset))
                throw new InvalidDataException("Relative meter position requires a previous meter and a literal offset.");
            long position = (long)previousOrigin.Value + (raw[^1] == 'R' ? previousExtent.Value : 0) + offset;
            if (position < 0 || position > maximum)
                throw new InvalidDataException("Relative meter position exceeds native canvas.");
            return (int)position;
        }
        return VisualNumber(raw, 0, 0, maximum);
    }

    private static Preview PreviewMixed(Dictionary<string, Dictionary<string, string>> sections,
        KeyValuePair<string, Dictionary<string, string>>[] meters, string name, string? directory, bool positioned=false)
    {
        if (meters.Length is < 2 or > 8) throw new InvalidDataException("Mixed widget requires 2–8 meters.");
        var used = new HashSet<string>(sections.Keys.Where(HeaderSections.Contains), StringComparer.OrdinalIgnoreCase);
        var converted = new List<Preview>();
        var boxes=new List<OpsisWidgetDesigner.ElementBounds>();
        int cursorY=0;
        foreach (var meter in meters)
        {
            if (HeaderSections.Contains(meter.Key)) throw new InvalidDataException("Invalid meter header.");
            used.Add(meter.Key);
            var options = new Dictionary<string, string>(meter.Value, StringComparer.OrdinalIgnoreCase);
            var subset = sections.Where(x => HeaderSections.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
            var kind = options["Meter"];
            int x=0,y=cursorY;
            if(positioned)
            {
                var previous = boxes.Count == 0 ? null : boxes[^1];
                x=options.Remove("X",out var rawX)?PositionedCoordinate(rawX,previous?.X,previous?.Width,1200):0;
                y=options.Remove("Y",out var rawY)?PositionedCoordinate(rawY,previous?.Y,previous?.Height,700):cursorY;
            }
            if (kind.Equals("Shape", StringComparison.OrdinalIgnoreCase) || kind.Equals("Image", StringComparison.OrdinalIgnoreCase))
            {
                // Refuse absolute mixed positions that cannot be represented by stacked rows.
                if (options.Remove("X", out var stackedX) && VisualNumber(stackedX, 0, 0, 1200) != 0 ||
                    options.Remove("Y", out var stackedY) && VisualNumber(stackedY, 0, 0, 700) != 0)
                    throw new InvalidDataException("Mixed visual meters support stacked rows only, not absolute offsets.");
                var part = new KeyValuePair<string, Dictionary<string, string>>(meter.Key, options);
                subset.Add(meter.Key, options);
                converted.Add(kind.Equals("Shape", StringComparison.OrdinalIgnoreCase) ? PreviewShapes(subset, part, name) :
                    directory == null ? throw new InvalidDataException("Image requires a local INI file.") : PreviewImage(subset, part, name, directory));
            }
            else
            {
                if (!SupportedMeter(kind)) throw new InvalidDataException("Unsupported mixed meter type.");
                if (options.TryGetValue("MeasureName", out var measure) && measure.Length > 0)
                {
                    if (!sections.TryGetValue(measure, out var measureOptions) || HeaderSections.Contains(measure) || measureOptions.ContainsKey("Meter"))
                        throw new InvalidDataException("Invalid linked measure.");
                    used.Add(measure); subset.Add(measure, measureOptions);
                }
                subset.Add(meter.Key, options);
                var ini = new StringBuilder();
                foreach (var (section, values) in subset)
                {
                    ini.Append('[').Append(section).AppendLine("]");
                    foreach (var (key, value) in values) ini.Append(key).Append('=').AppendLine(value);
                }
                converted.Add(PreviewSingle(ini.ToString(), name));
            }
            if(positioned)
            {
                var part=converted[^1];
                int width=options.TryGetValue("W",out var widthText)?VisualNumber(widthText,part.Width,1,1200):part.Width;
                int meterHeight=options.TryGetValue("H",out var heightText)?VisualNumber(heightText,part.Height,1,700):part.Height;
                if(!OpsisWidgetDesigner.ValidBounds(new(x,y,width,meterHeight),1200,700))throw new InvalidDataException("Meter exceeds free canvas bounds.");
                boxes.Add(new(x,y,width,meterHeight)); cursorY=y+meterHeight;
            }
        }
        if (sections.Keys.Any(x => !used.Contains(x))) throw new InvalidDataException("Unrecognized active skin section.");
        int height = positioned?Math.Max(80,boxes.Max(b=>b.Y+b.Height)):converted.Sum(x => x.Height);
        if (height > 700) throw new InvalidDataException("Mixed rows exceed native canvas height.");
        var rows = converted.Select((p,i) => new OpsisWidgetDesigner.Row(p.Binding, p.Text, p.AccentHex, p.FontSize, p.DisplayFormat,
            p.FontFace, p.StringStyle, p.StringAlign, p.BarOrientation, p.BarFlip, p.HistogramStart,
            p.Shapes, p.WebpBase64, p.Shapes != null || p.WebpBase64 != null ? p.Width : null,
            p.Shapes != null || p.WebpBase64 != null ? p.Height : null, positioned?boxes[i]:null)).ToArray();
        var result = new Preview(name, "Text", "", "#00D2FF", 30, positioned?Math.Max(190,boxes.Max(b=>b.X+b.Width)):converted.Max(x => x.Width), height, Rows: rows);
        _ = ToLayout(result);
        return result;
    }

    private static Preview PreviewImage(Dictionary<string, Dictionary<string, string>> sections,
        KeyValuePair<string, Dictionary<string, string>> meter, string name, string directory)
    {
        foreach (var (section, options) in sections)
        {
            if (section.Equals(meter.Key, StringComparison.OrdinalIgnoreCase)) continue;
            if (!HeaderSections.Contains(section) || options.Keys.Any(key => !HeaderFields.Contains(key)))
                throw new InvalidDataException("Unsupported active Image section.");
        }
        var opts = meter.Value;
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Meter", "ImageName", "W", "H", "PreserveAspectRatio" };
        if (HeaderSections.Contains(meter.Key) || opts.Keys.Any(k => !allowed.Contains(k)) ||
            !opts.TryGetValue("ImageName",out var imageName) ||
            !Regex.IsMatch(imageName, @"\A[A-Za-z0-9_ -]{1,80}\.(?:webp|png|jpe?g)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
            (opts.TryGetValue("PreserveAspectRatio",out var aspect) && aspect != "1"))
            throw new InvalidDataException("Only a local sibling WebP or legacy PNG/JPEG with preserved aspect ratio is supported.");
        if (!OpsisEcosystemGallery.SafeRelative(imageName))
            throw new InvalidDataException("Unsafe Windows skin image name.");
        var file = Path.Combine(directory,imageName);
        for (string? p = file; p != null; p = Path.GetDirectoryName(p))
            if (PackagePaths.IsLink(p)) throw new InvalidDataException("Linked skin images are not supported.");
        using var input = new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(file);
        if (input.Length <= 0 || input.Length > OpsisWidgetDesigner.WidgetImageSourceLimit)
            throw new InvalidDataException("Skin image exceeds source quota.");
        var bytes = new byte[OpsisWidgetDesigner.WidgetImageSourceLimit + 1];
        int count = input.ReadAtLeast(bytes,bytes.Length,false);
        if (count > OpsisWidgetDesigner.WidgetImageSourceLimit) throw new InvalidDataException("Skin image exceeds source quota.");
        string data = OpsisWidgetDesigner.EncodeWidgetWebp(bytes.AsSpan(0,count).ToArray(),Path.GetExtension(file));
        using var bitmap = OpsisWidgetDesigner.DecodeWidgetWebp(data);
        int width = opts.TryGetValue("W",out var w) ? VisualNumber(w,bitmap.Width,1,1200) : bitmap.Width;
        int height = opts.TryGetValue("H",out var h) ? VisualNumber(h,bitmap.Height,1,700) : bitmap.Height;
        return new Preview(name,"Text","","#00D2FF",30,Math.Max(190,width),Math.Max(80,height),WebpBase64:data);
    }

    private static string ShapeColor(string raw)
    {
        var (rgb, alpha) = ParseColor(raw);
        return "#" + alpha + rgb;
    }

    private static Preview PreviewShapes(Dictionary<string, Dictionary<string, string>> sections,
        KeyValuePair<string, Dictionary<string, string>> meter, string name)
    {
        foreach (var (section, options) in sections)
        {
            if (section.Equals(meter.Key, StringComparison.OrdinalIgnoreCase)) continue;
            if (!HeaderSections.Contains(section) || options.Keys.Any(key => !HeaderFields.Contains(key)))
                throw new InvalidDataException("Unsupported active shape section.");
        }
        var opts = meter.Value;
        if (HeaderSections.Contains(meter.Key) || opts.Keys.Any(k => !Regex.IsMatch(k, @"\A(?:Meter|W|H|Shape[2-8]?)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
            throw new InvalidDataException("Unsupported shape meter property.");
        var shapes = new List<OpsisWidgetDesigner.ShapeSpec>();
        for (int i = 1; i <= 8; i++)
        {
            string key = i == 1 ? "Shape" : "Shape" + i;
            if (!opts.TryGetValue(key, out string? raw)) continue;
            if (i != shapes.Count + 1) throw new InvalidDataException("Shape sequence has a gap.");
            var parts = raw.Split('|', StringSplitOptions.TrimEntries);
            var first = parts[0].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (first.Length != 2) throw new InvalidDataException("Missing shape coordinates.");
            var coords = first[1].Split(',');
            if (coords.Any(string.IsNullOrWhiteSpace)) throw new InvalidDataException("Empty shape coordinate.");
            var n = coords.Select(c => VisualNumber(c, -1, 0, 1200)).ToArray();
            string kind; int x, y, w, h;
            if (first[0].Equals("Rectangle", StringComparison.OrdinalIgnoreCase) && n.Length == 4)
            { kind = "Rectangle"; x = n[0]; y = n[1]; w = n[2]; h = n[3]; }
            else if (first[0].Equals("Ellipse", StringComparison.OrdinalIgnoreCase) && n.Length is 3 or 4)
            { kind = "Ellipse"; int rx = n[2], ry = n.Length == 4 ? n[3] : rx; x = n[0] - rx; y = n[1] - ry; w = rx * 2; h = ry * 2; }
            else throw new InvalidDataException("Only integer rectangle and ellipse shapes are supported.");
            if (x < 0 || y < 0 || w < 1 || h < 1 || x + w > 1200 || y + h > 700)
                throw new InvalidDataException("Shape exceeds safe canvas bounds.");
            string fill = "#FFFFFFFF", stroke = "#FF000000"; int strokeWidth = 1;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in parts.Skip(1))
            {
                string modifier;
                if (part.StartsWith("Fill Color ", StringComparison.OrdinalIgnoreCase)) { modifier = "Fill"; fill = ShapeColor(part[11..]); }
                else if (part.StartsWith("Stroke Color ", StringComparison.OrdinalIgnoreCase)) { modifier = "Stroke"; stroke = ShapeColor(part[13..]); }
                else if (part.StartsWith("StrokeWidth ", StringComparison.OrdinalIgnoreCase)) { modifier = "Width"; strokeWidth = VisualNumber(part[12..], -1, 0, 20); }
                else throw new InvalidDataException("Unsupported shape modifier.");
                if (!seen.Add(modifier)) throw new InvalidDataException("Duplicate shape modifier.");
            }
            shapes.Add(new(kind, x, y, w, h, fill, stroke, strokeWidth));
        }
        if (shapes.Count == 0) throw new InvalidDataException("Missing Shape definition.");
        int width = opts.TryGetValue("W", out var wValue) ? VisualNumber(wValue, 190, 1, 1200) : shapes.Max(s => s.X + s.Width);
        int height = opts.TryGetValue("H", out var hValue) ? VisualNumber(hValue, 80, 1, 700) : shapes.Max(s => s.Y + s.Height);
        if (shapes.Any(s => s.X + s.Width > width || s.Y + s.Height > height))
            throw new InvalidDataException("Shape clipping is unsupported.");
        return new Preview(name, "Text", "", "#00D2FF", 30, Math.Max(190, width), Math.Max(80, height), Shapes: shapes.ToArray());
    }

    private static Preview PreviewSingle(string text, string importedName)
    {
        var sections = Parse(text);
        if (sections.Keys.Any(s => s.Contains("Script", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("Plugin", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Executable/plugin skin components are unsupported.");
        // Dynamic expressions, variables and bangs remain unsupported.
        if (text.Contains("[#", StringComparison.Ordinal) ||
            text.Contains("[!", StringComparison.Ordinal) ||
            text.Contains("!Execute", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Dynamic expressions or commands are unsupported.");

        var meters = sections.Where(pair => pair.Value.TryGetValue("Meter", out var meter) &&
            SupportedMeter(meter)).ToArray();
        if (meters.Length != 1)
            throw new InvalidDataException("This importer requires exactly one supported meter.");
        if (sections.Any(pair => pair.Value.TryGetValue("Meter", out var meter) &&
            !SupportedMeter(meter)))
            throw new InvalidDataException("Other meter types must be converted manually.");
        var meterOptions = meters[0].Value;
        bool histogram = meterOptions["Meter"].Equals("Histogram", StringComparison.OrdinalIgnoreCase);
        bool bar = histogram || meterOptions["Meter"].Equals("Bar", StringComparison.OrdinalIgnoreCase);
        string Read(string key, string fallback = "") =>
            meterOptions.TryGetValue(key, out var value) ? value : fallback;
        // Standalone scalar layouts have no element bounds. Never silently discard
        // a requested offset; multi-meter free layouts remove and preserve X/Y before this call.
        if (VisualNumber(Read("X"), 0, 0, 1200) != 0 || VisualNumber(Read("Y"), 0, 0, 700) != 0)
            throw new InvalidDataException("Standalone scalar meter offsets require a native free-layout composition.");
        var binding = "Text";
        string? displayFormat = null;
        var display = Read("Text");
        if (Read("MeasureName") is { Length: > 0 } measure)
        {
            if (!sections.TryGetValue(measure, out var options) ||
                !options.TryGetValue("Measure", out var type))
                throw new InvalidDataException("Missing or unsupported built-in measure.");
            var format = options.TryGetValue("Format", out var f) ? f : "";
            if (type.Equals("Time", StringComparison.OrdinalIgnoreCase))
            {
                (binding, displayFormat) = format switch
                {
                    "" or "%H:%M:%S" => ("Clock", "HH:mm:ss"),
                    "%H:%M" => ("Clock", "HH:mm"),
                    "%I:%M %p" => ("Clock", "hh:mm tt"),
                    "%I:%M:%S %p" => ("Clock", "hh:mm:ss tt"),
                    "%d/%m/%Y" => ("Date", "dd/MM/yyyy"),
                    "%Y-%m-%d" => ("Date", "yyyy-MM-dd"),
                    "%m/%d/%Y" => ("Date", "MM/dd/yyyy"),
                    "%d.%m.%Y" => ("Date", "dd.MM.yyyy"),
                    "%d-%m-%Y" => ("Date", "dd-MM-yyyy"),
                    "%Y/%m/%d" => ("Date", "yyyy/MM/dd"),
                    "%Y.%m.%d" => ("Date", "yyyy.MM.dd"),
                    "%A, %d %B %Y" => ("Date", "dddd, dd MMMM yyyy"),
                    "%d %b %Y" => ("Date", "dd MMM yyyy"),
                    "%a, %d %b %Y" => ("Date", "ddd, dd MMM yyyy"),
                    "%d %B %Y" => ("Date", "dd MMMM yyyy"),
                    _ => throw new InvalidDataException("Unsupported Rainmeter Time format.")
                };
            }
            else if (type.Equals("CPU", StringComparison.OrdinalIgnoreCase) && format == "" &&
                (!options.TryGetValue("Processor", out var processor) || processor == "0"))
                binding = "CPU";
            else if (type.Equals("PhysicalMemory", StringComparison.OrdinalIgnoreCase) && format == "" &&
                (!options.TryGetValue("Total", out var total) || total == "0"))
                binding = "RAM";
            else if (type.Equals("Calc", StringComparison.OrdinalIgnoreCase) && format == "" && !bar &&
                options.TryGetValue("Formula", out var formula) && !string.IsNullOrWhiteSpace(formula))
            {
                // A constant Calc is converted once into native static text. No
                // measure polling, expression references or executable runtime.
                // A static prefix/suffix around one substitution is data only.
                // Reject additional percent tokens or unresolved measure references.
                int marker = display.IndexOf("%1", StringComparison.Ordinal);
                if (display.Length != 0 && (marker < 0 || display.IndexOf('%', marker + 2) >= 0 ||
                    display.IndexOf('%') != marker || (marker + 2 < display.Length && char.IsAsciiDigit(display[marker + 2])) ||
                    display.Contains('[') || display.Contains(']')))
                    throw new InvalidDataException("Constant Calc supports one literal %1 placeholder.");
                int result = VisualNumber("(" + formula + ")", 0, -1000000, 1000000);
                string value = result.ToString(CultureInfo.InvariantCulture);
                display = display.Length == 0 ? value : display.Replace("%1", value, StringComparison.Ordinal);
            }
            else throw new InvalidDataException("Only built-in Time, total CPU, used physical-memory and constant integer Calc String measures are supported.");
        }

        // No active components other than one meter and one allowlisted built-in measure.
        foreach (var (section, opts) in sections)
        {
            if (section.Equals(meters[0].Key, StringComparison.OrdinalIgnoreCase))
            {
                var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "Meter","MeasureName","Text","FontColor","FontSize","FontFace","AntiAlias",
                    "StringAlign","StringStyle","X","Y","W","H","SolidColor","Hidden"
                };
                if (bar) allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Meter", "MeasureName", "BarColor", "BarOrientation", "Flip", "X", "Y", "W", "H", "Hidden" };
                if (histogram) allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Meter", "MeasureName", "PrimaryColor", "GraphStart", "GraphOrientation", "Flip", "AutoScale", "X", "Y", "W", "H", "Hidden" };
                if (opts.Keys.Any(k => !allowed.Contains(k)))
                    throw new InvalidDataException("Unsupported meter property.");
            }
            else if (HeaderSections.Contains(section))
            {
                if (section.Equals("Variables", StringComparison.OrdinalIgnoreCase) && opts.Count > 0)
                    throw new InvalidDataException("Skin variables are not evaluated.");
                if (opts.Keys.Any(k => !HeaderFields.Contains(k)))
                    throw new InvalidDataException("Unsupported global Rainmeter property.");
            }
            else if (section.Equals(Read("MeasureName"), StringComparison.OrdinalIgnoreCase))
            {
                var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Measure", "UpdateDivider", "DynamicVariables" };
                if (binding is "Clock" or "Date") allowed.Add("Format");
                if (binding == "CPU") allowed.Add("Processor");
                if (binding == "RAM") allowed.Add("Total");
                if (binding == "Text" && opts.TryGetValue("Measure", out var measureType) &&
                    measureType.Equals("Calc", StringComparison.OrdinalIgnoreCase)) allowed.Add("Formula");
                if (opts.Keys.Any(k => !allowed.Contains(k)))
                    throw new InvalidDataException("Unsupported measure option.");
                if (opts.TryGetValue("DynamicVariables", out var flag) && flag != "0")
                    throw new InvalidDataException("Dynamic measures cannot be imported.");
            }
            else throw new InvalidDataException("Unknown active Rainmeter skin section.");
        }
        if (!bar && binding != "Text" && display.Length > 0 && !OpsisWidgetDesigner.ValidMeasureText(display))
            throw new InvalidDataException("Dynamic String text requires exactly one supported %1 placeholder.");
        if (Read("Hidden", "0") != "0") throw new InvalidDataException("Hidden String meters cannot be represented faithfully.");
        if (display.Length > 250) throw new InvalidDataException("String meter text exceeds widget layout quota.");
        if (binding == "Text" && string.IsNullOrWhiteSpace(display))
            throw new InvalidDataException("Static String skin has no content.");
        var font = VisualNumber(Read("FontSize"), 30, 12, 80);
        var w = VisualNumber(Read("W"), 330, 190, 1200);
        var h = VisualNumber(Read("H"), 135, 80, 700);
        var accent = Color(histogram ? Read("PrimaryColor", "0,128,0") : bar ? Read("BarColor", "0,128,0") : Read("FontColor"));
        string? histogramStart = histogram ? Read("GraphStart", "Right").ToLowerInvariant() switch { "left" => "Left", "right" => "Right", _ => throw new InvalidDataException("Unsupported GraphStart.") } : null;
        if (histogram && (!Read("GraphOrientation", "Vertical").Equals("Vertical", StringComparison.OrdinalIgnoreCase) || Read("AutoScale", "0") != "0"))
            throw new InvalidDataException("Only fixed-scale vertical Histogram is supported.");
        string? orientation = bar ? Read("BarOrientation", "Vertical").ToLowerInvariant() switch { "horizontal" => "Horizontal", "vertical" => "Vertical", _ => throw new InvalidDataException("Unsupported BarOrientation.") } : null;
        bool flip = bar && (Read("Flip", "0") switch { "0" => false, "1" => true, _ => throw new InvalidDataException("Unsupported Bar Flip.") });
        if (!OpsisWidgetDesigner.ValidBar(binding, orientation, flip)) throw new InvalidDataException("Bar requires total CPU or used RAM.");
        string? face = Read("FontFace") is { Length: > 0 } faceValue ? faceValue : null;
        string? style = Read("StringStyle").ToLowerInvariant() switch
        { "" => null, "normal" => "Normal", "bold" => "Bold", "italic" => "Italic", "bolditalic" => "BoldItalic",
            _ => throw new InvalidDataException("Unsupported StringStyle.") };
        string? align = Read("StringAlign").ToLowerInvariant() switch
        { "" => null, "left" => "Left", "center" => "Center", "right" => "Right",
            _ => throw new InvalidDataException("Unsupported StringAlign.") };
        if (!OpsisWidgetDesigner.ValidTypography(face, style, align)) throw new InvalidDataException("Unsupported Rainmeter typography.");
        return new Preview(importedName, binding, display, accent, font, w, h, DisplayFormat: displayFormat,
            FontFace: face, StringStyle: style, StringAlign: align, BarOrientation: orientation, BarFlip: flip, HistogramStart: histogramStart);
    }

    public static Preview PreviewFile(string filename)
    {
        if (!Path.GetExtension(filename).Equals(".ini", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected a Rainmeter .ini file under 64 KiB.");
        filename = Path.GetFullPath(filename);
        if (!OpsisRecoveryHub.IsLocalPreparationPath(filename)) throw new InvalidDataException("Choose a local skin file.");
        for (string? p = filename; p != null; p = Path.GetDirectoryName(p))
            if (PackagePaths.IsLink(p)) throw new InvalidDataException("Linked skin files are not supported.");
        using var stream = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(filename);
        if (stream.Length > 64 * 1024) throw new InvalidDataException("Skin exceeds safe size quota.");
        var bytes = new byte[64 * 1024 + 1];
        int count = 0;
        while (count < bytes.Length)
        {
            int read = stream.Read(bytes, count, bytes.Length - count);
            if (read == 0) break;
            count += read;
        }
        if (count > 64 * 1024) throw new InvalidDataException("Skin exceeds safe size quota.");
        // Rainmeter commonly uses UTF-16 LE or UTF-8. Retain BOM support
        // without replacing malformed byte sequences with a different skin.
        Encoding encoding = new UTF8Encoding(false, true);
        int offset = 0;
        if (count >= 4 && bytes[0] == 0xff && bytes[1] == 0xfe && bytes[2] == 0 && bytes[3] == 0)
        { encoding = new UTF32Encoding(false, true, true); offset = 4; }
        else if (count >= 4 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0xfe && bytes[3] == 0xff)
        { encoding = new UTF32Encoding(true, true, true); offset = 4; }
        else if (count >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf) offset = 3;
        else if (count >= 2 && bytes[0] == 0xff && bytes[1] == 0xfe)
        { encoding = new UnicodeEncoding(false, true, true); offset = 2; }
        else if (count >= 2 && bytes[0] == 0xfe && bytes[1] == 0xff)
        { encoding = new UnicodeEncoding(true, true, true); offset = 2; }
        string text;
        try { text = encoding.GetString(bytes, offset, count - offset); }
        catch (DecoderFallbackException ex) { throw new InvalidDataException("Malformed Rainmeter skin encoding.", ex); }
        return PreviewCore(text, SafeName(filename), Path.GetDirectoryName(filename));
    }

    public sealed record BatchPreview(string FileName, Preview? Conversion, string? Error);

    public static IReadOnlyList<BatchPreview> PreviewBatch(IEnumerable<string> filenames, System.Threading.CancellationToken token)
    {
        var files=filenames.Distinct(StringComparer.OrdinalIgnoreCase).Take(13).ToArray();
        if(files.Length is <1 or >12)throw new InvalidDataException("Choose 1–12 Rainmeter INI files.");
        var result=new List<BatchPreview>();
        foreach(var file in files)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var preview=PreviewFile(file);
                _=ToLayout(preview);
                result.Add(new BatchPreview(Path.GetFileName(file),preview,null));
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { result.Add(new BatchPreview(Path.GetFileName(file),null,ex.Message)); }
        }
        token.ThrowIfCancellationRequested();
        return result;
    }

    public static string Import(string filename, string? nameOverride = null)
    {
        return ImportPreview(PreviewFile(filename), nameOverride);
    }

    // Consume the exact data the user reviewed, without rereading a mutable INI.
    internal static OpsisWidgetDesigner.Layout ToLayout(Preview preview, string? nameOverride = null)
    {
        var layout = new OpsisWidgetDesigner.Layout
        {
            Name = nameOverride ?? preview.Name, Binding = preview.Binding, Text = preview.Text,
            AccentHex = preview.AccentHex, FontSize = preview.FontSize,
            Width = preview.Width, Height = preview.Height, Rows = preview.Rows?.ToArray(),
            DisplayFormat = preview.DisplayFormat, FontFace = preview.FontFace,
            StringStyle = preview.StringStyle, StringAlign = preview.StringAlign, BarOrientation = preview.BarOrientation, BarFlip = preview.BarFlip, HistogramStart = preview.HistogramStart, Shapes = preview.Shapes?.ToArray(), WebpBase64 = preview.WebpBase64
        };
        OpsisWidgetDesigner.Validate(layout);
        return layout;
    }

    internal static string ImportPreview(Preview preview, string? nameOverride = null)
    {
        var layout = ToLayout(preview, nameOverride);
        OpsisWidgetDesigner.Save(layout);
        return layout.Name;
    }
}
