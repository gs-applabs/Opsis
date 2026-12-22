using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace MotionDesk.Widgets
{
    // Ζώνη ως ΚΑΝΟΝΙΚΟΠΟΙΗΜΕΝΟ (0..1) ορθογώνιο πάνω στο working area μιας οθόνης — όχι απόλυτα
    // pixels, ώστε το ίδιο layout να έχει νόημα σε οποιαδήποτε ανάλυση/μέγεθος οθόνης.
    public sealed class ZoneRect
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }

        // ΔΙΟΡΘΩΣΗ πραγματικού bug ("Opsis zones να εφάπτονται ακριβώς... να μην υπάρχουν κενά
        // μεταξύ τους" — εξακολουθούσε να υπάρχει κενό ΑΚΟΜΑ ΚΙ ΑΦΟΥ το gap μηδενίστηκε στο
        // BuildTemplate): ο προηγούμενος κώδικας στρογγυλοποιούσε το Width/Height ΑΝΕΞΑΡΤΗΤΑ από
        // το X/Y (δύο ξεχωριστές πράξεις (int) στρογγυλοποίησης) — δύο γειτονικές ζώνες με
        // ΑΚΡΙΒΩΣ το ίδιο κοινό όριο σε κανονικοποιημένες συντεταγμένες (π.χ. ζώνη Α τελειώνει στο
        // 1/3, ζώνη Β ξεκινά στο 1/3) μπορούσαν να καταλήξουν σε ΔΙΑΦΟΡΕΤΙΚΑ pixel όρια μόλις το
        // workingArea.Width δεν διαιρείται ακριβώς με το count (π.χ. 1927px σε 3 στήλες) — κλασικό
        // σφάλμα περικοπής floating-point, άσχετο με το ίδιο το gap. Η λύση: στρογγυλοποίηση των
        // ΑΠΟΛΥΤΩΝ ΑΚΡΩΝ (left/top/right/bottom) αντί για στρογγυλοποίηση μήκους — δύο ζώνες με το
        // ΙΔΙΟ κανονικοποιημένο κοινό όριο υπολογίζουν ΤΗΝ ΙΔΙΑ ακριβώς τιμή Math.Round(όριο*W) και
        // άρα καταλήγουν πάντα στο ίδιο pixel, εγγυημένα, όχι απλώς "συνήθως".
        public Rectangle ToAbsolute(Rectangle workingArea)
        {
            int left = workingArea.X + (int)Math.Round(X * workingArea.Width);
            int top = workingArea.Y + (int)Math.Round(Y * workingArea.Height);
            int right = workingArea.X + (int)Math.Round((X + Width) * workingArea.Width);
            int bottom = workingArea.Y + (int)Math.Round((Y + Height) * workingArea.Height);
            return new Rectangle(left, top, right - left, bottom - top);
        }
    }

    public sealed class ZoneLayoutData
    {
        // No layout | Focus | Columns | Rows | Grid | PriorityGrid | Custom
        public string Template { get; set; } = "Rows";
        public List<ZoneRect> Zones { get; set; } = new();
        // "WxH" of the monitor this layout was made for — lets a layout follow its monitor when Windows renumbers \\.\DISPLAYn after a reconnect
        public string? Resolution { get; set; }
    }

    // Πραγματική συμπεριφορά στυλ FancyZones (PowerToys), όχι Fences: τα layouts είναι ΔΕΔΟΜΕΝΑ
    // ανά οθόνη (κανένα μόνιμα ορατό παράθυρο-ζώνη στην επιφάνεια εργασίας) — ζητήθηκε ρητά μετά
    // από screenshots του πραγματικού FancyZones Editor. Ένα ελαφρύ, ημιδιάφανο overlay
    // (ZoneOverlayWindow) εμφανίζεται ΜΟΝΟ όσο κρατάς Shift ενώ σέρνεις ένα παράθυρο.
    public static class ZoneLayoutStore
    {
        private static string ConfigPath => Path.Combine(Services.AppPaths.AppDataFolder, "zonelayouts.json");

        private static Dictionary<string, ZoneLayoutData>? _cache;
        private static readonly object LayoutGate=new();
        private static bool _invalidStorage;
        private static string NamedPath => Path.Combine(Services.AppPaths.AppDataFolder, "zone-presets.json");
        private static readonly object NamedGate = new();

        private static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) &&
            name == name.Trim() && name.Length <= 60 && !name.Any(char.IsControl);

        private static Dictionary<string, string> ReadNamedCore()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(NamedPath);
            if (!File.Exists(NamedPath)) return result;
            using var input = new FileStream(NamedPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(NamedPath);
            const int maximum = 4 * 1024 * 1024;
            if (input.Length is <= 0 or > maximum) throw new InvalidDataException("Invalid zone preset library size.");
            var bytes = new byte[maximum + 1];
            int count = input.ReadAtLeast(bytes, bytes.Length, false);
            if (count > maximum) throw new InvalidDataException("Zone preset library exceeds quota.");
            using var document = JsonDocument.Parse(bytes.AsMemory(0, count));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid zone preset library.");
            foreach (var item in document.RootElement.EnumerateObject())
            {
                if (result.Count >= 60 || !ValidName(item.Name) ||
                    !TryImportLayoutJson(item.Value.GetRawText(), out var layout, out _) ||
                    !result.TryAdd(item.Name, ExportLayoutJson(layout)))
                    throw new InvalidDataException("Invalid or duplicate zone preset.");
            }
            return result;
        }

        private static void WriteNamedCore(Dictionary<string, string> library)
        {
            var values = library.ToDictionary(x => x.Key, x => JsonSerializer.Deserialize<JsonElement>(x.Value));
            string json = JsonSerializer.Serialize(values);
            if (System.Text.Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024)
                throw new InvalidDataException("Zone preset library exceeds quota.");
            MotionDesk.Containers.NativeMigration.RejectReparsePath(NamedPath);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(NamedPath + ".bak");
            Directory.CreateDirectory(Path.GetDirectoryName(NamedPath)!);
            MotionDesk.Services.AtomicFile.WriteAllText(NamedPath, json);
        }

        public static string[] ListNamed()
        {
            lock (NamedGate) return ReadNamedCore().Keys.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }

        public static ZoneLayoutData ReadNamed(string name)
        {
            if (!ValidName(name)) throw new ArgumentException("Invalid zone preset name.");
            lock (NamedGate)
            {
                var library = ReadNamedCore();
                if (!library.TryGetValue(name, out var json)) throw new InvalidOperationException("Zone preset not found.");
                if (!TryImportLayoutJson(json, out var layout, out var error)) throw new InvalidDataException(error);
                return layout;
            }
        }

        public static void SaveNamed(string name, ZoneLayoutData layout, bool replace = false)
        {
            if (!ValidName(name)) throw new ArgumentException("Invalid zone preset name.");
            string json = ExportLayoutJson(layout);
            lock (NamedGate)
            {
                var library = ReadNamedCore();
                if (library.TryGetValue(name, out var old))
                {
                    if (!replace) throw new InvalidOperationException("Explicit replacement required.");
                    if (old == json) return;
                }
                else if (library.Count >= 60) throw new InvalidDataException("Maximum 60 zone presets.");
                library[name] = json;
                MotionDesk.Services.OpsisRecoveryHub.Snapshot("Before saving named zone preset");
                WriteNamedCore(library);
            }
        }

        public static void DeleteNamed(string name)
        {
            if (!ValidName(name)) throw new ArgumentException("Invalid zone preset name.");
            lock (NamedGate)
            {
                var library = ReadNamedCore();
                if (!library.Remove(name)) return;
                MotionDesk.Services.OpsisRecoveryHub.Snapshot("Before deleting named zone preset");
                WriteNamedCore(library);
            }
        }

        /// <summary>Portable, monitor-agnostic export. Neither screen IDs nor machine paths travel.</summary>
        public static string ExportLayoutJson(ZoneLayoutData layout)
        {
            if (!IsValidPortableLayout(layout)) throw new ArgumentException("Invalid zone layout", nameof(layout));
            return JsonSerializer.Serialize(new { schemaVersion = 1, layout = new ZoneLayoutData
            {
                Template = layout.Template,
                Zones = layout.Zones.Select(z => new ZoneRect { X = z.X, Y = z.Y, Width = z.Width, Height = z.Height }).ToList(),
                Resolution = null // never bind a portable layout to its source monitor
            } }, new JsonSerializerOptions { WriteIndented = true });
        }

        /// <summary>Only parses and previews a portable layout; nothing is applied or saved.</summary>
        public static bool TryImportLayoutJson(string? json, out ZoneLayoutData layout, out string error)
        {
            layout = new ZoneLayoutData();
            error = "";
            if (string.IsNullOrWhiteSpace(json) || json.Length > 65536)
            {
                error = "Empty or oversized layout file (maximum 64 KiB)."; return false;
            }
            try
            {
                using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 12 });
                if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                    !doc.RootElement.TryGetProperty("schemaVersion", out var schema) || schema.GetInt32() != 1 ||
                    !doc.RootElement.TryGetProperty("layout", out var data))
                { error = "Unsupported layout schema."; return false; }
                var candidate = data.Deserialize<ZoneLayoutData>();
                if (!IsValidPortableLayout(candidate))
                { error = "The layout contains invalid or out-of-bounds zones."; return false; }
                candidate!.Resolution = null;
                layout = candidate;
                return true;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or OverflowException)
            { error = "Invalid layout JSON: " + ex.Message; return false; }
        }

        private static bool IsValidPortableLayout(ZoneLayoutData? layout)
        {
            if (layout == null || layout.Zones == null || layout.Zones.Count > 48 ||
                string.IsNullOrEmpty(layout.Template) || layout.Template.Length > 64 ||
                layout.Zones.Count == 0 && layout.Template != "No layout") return false;
            foreach (var z in layout.Zones)
            {
                if (z == null || !double.IsFinite(z.X) || !double.IsFinite(z.Y) ||
                    !double.IsFinite(z.Width) || !double.IsFinite(z.Height) ||
                    z.X < 0 || z.Y < 0 || z.Width <= 0 || z.Height <= 0 ||
                    z.X + z.Width > 1.0000001 || z.Y + z.Height > 1.0000001) return false;
            }
            return true;
        }

        private static Dictionary<string, ZoneLayoutData> Load()
        {
            if (_cache != null) return _cache;
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var loaded = JsonSerializer.Deserialize<Dictionary<string, ZoneLayoutData>>(MotionDesk.Services.AtomicFile.ReadAllText(ConfigPath));
                    if(loaded!=null && loaded.Count<=128 && loaded.All(x=>!string.IsNullOrWhiteSpace(x.Key)&&IsValidPortableLayout(x.Value)))
                    { _cache=new(loaded,StringComparer.OrdinalIgnoreCase);return _cache; }
                    _invalidStorage=true;
                }
            }
            catch(Exception ex) when(ex is JsonException or IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
            { _invalidStorage=true; MotionDesk.Services.RotatingLogger.Write("Zone layout storage: "+ex.GetType().Name); }
            _cache = new Dictionary<string, ZoneLayoutData>(StringComparer.OrdinalIgnoreCase);
            return _cache;
        }

        internal static ZoneLayoutData CopyLayout(ZoneLayoutData data)
        {
            if(!IsValidPortableLayout(data))throw new InvalidDataException("Invalid zone layout.");
            return new ZoneLayoutData { Template=data.Template,Resolution=data.Resolution,
                Zones=data.Zones.Select(z=>new ZoneRect { X=z.X,Y=z.Y,Width=z.Width,Height=z.Height }).ToList() };
        }

        private static void PublishLayouts(Dictionary<string,ZoneLayoutData> next)
        {
            if(_invalidStorage)throw new InvalidDataException("Existing zone storage requires recovery before writing.");
            if(next.Count>128 || next.Any(x=>!IsValidPortableLayout(x.Value)))throw new InvalidDataException("Invalid or oversized zone catalog.");
            MotionDesk.Containers.NativeMigration.RejectReparsePath(ConfigPath);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(ConfigPath+".bak");
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            MotionDesk.Services.AtomicFile.WriteAllText(ConfigPath,JsonSerializer.Serialize(next,new JsonSerializerOptions{WriteIndented=true}));
            _cache=next;
        }

        /// <summary>Find an exact shared vertical/horizontal boundary (does not resize diagonal or non-touching zones).</summary>
        public static bool TryJoinAdjacent(ZoneRect a, ZoneRect b, out ZoneRect union)
        {
            union = new ZoneRect();
            const double eps = 0.00001;
            bool vertical = Math.Abs(a.Y - b.Y) < eps && Math.Abs(a.Height - b.Height) < eps &&
                (Math.Abs(a.X + a.Width - b.X) < eps || Math.Abs(b.X + b.Width - a.X) < eps);
            bool horizontal = Math.Abs(a.X - b.X) < eps && Math.Abs(a.Width - b.Width) < eps &&
                (Math.Abs(a.Y + a.Height - b.Y) < eps || Math.Abs(b.Y + b.Height - a.Y) < eps);
            if (!vertical && !horizontal) return false;
            double x = Math.Min(a.X,b.X), y = Math.Min(a.Y,b.Y);
            union = new ZoneRect { X = x, Y = y,
                Width = Math.Max(a.X+a.Width,b.X+b.Width) - x,
                Height = Math.Max(a.Y+a.Height,b.Y+b.Height) - y };
            return true;
        }

        /// <summary>Move a shared border by a bounded percentage while preserving the outer edges.
        /// Operates on an isolated clone; the caller explicitly applies it via SetLayout.</summary>
        public static bool TryResizeSharedBorder(ZoneLayoutData source, int a, int b, double delta, out ZoneLayoutData updated)
        {
            updated = source;
            if (a < 0 || b < 0 || a == b || a >= source.Zones.Count || b >= source.Zones.Count ||
                !double.IsFinite(delta) || Math.Abs(delta) > 0.30) return false;
            var zones = source.Zones.Select(z => new ZoneRect { X=z.X, Y=z.Y, Width=z.Width, Height=z.Height }).ToList();
            var left = zones[a]; var right = zones[b];
            if (!TryJoinAdjacent(left,right,out _)) return false;
            const double eps = 0.00001, minSize = 0.07;
            if (Math.Abs(left.Y-right.Y)<eps && Math.Abs(left.Height-right.Height)<eps)
            {
                if (left.X > right.X) (left,right) = (right,left);
                if (left.Width + delta < minSize || right.Width - delta < minSize) return false;
                left.Width += delta; right.X += delta; right.Width -= delta;
            }
            else
            {
                if (left.Y > right.Y) (left,right) = (right,left);
                if (left.Height + delta < minSize || right.Height - delta < minSize) return false;
                left.Height += delta; right.Y += delta; right.Height -= delta;
            }
            updated = new ZoneLayoutData { Template = "Custom", Zones = zones, Resolution = source.Resolution };
            return IsValidPortableLayout(updated);
        }

        // A missing explicit layout is a runtime recommendation, never a
        // persisted migration. Keep the existing templates and exact edges.
        internal static ZoneLayoutData RecommendedLayout(int width, int height)
        {
            if (width <= 0 || height <= 0) return BuildTemplate("Columns", 3, 2);
            if (height > width) return BuildTemplate("Rows", 3, 2);
            if (width < 1800) return BuildTemplate("Columns", 2, 2);
            return BuildTemplate("Columns", 3, 2);
        }

        public static ZoneLayoutData GetLayout(string screenDeviceName)
        {
            lock(LayoutGate)
            {
            var map = Load();
            if (map.TryGetValue(screenDeviceName, out var data) && IsValidPortableLayout(data)) return CopyLayout(data);

            // No layout under this device name: when a monitor is reconnected Windows can hand it a different \\.\DISPLAYn name.
            // Adopt an ORPHANED layout (its key is not a currently connected screen) that was made for the same resolution.
            try
            {
                var screen = Screen.AllScreens.FirstOrDefault(sc => sc.DeviceName == screenDeviceName);
                if (screen != null)
                {
                    string res = $"{screen.Bounds.Width}x{screen.Bounds.Height}";
                    var connected = new HashSet<string>(Screen.AllScreens.Select(sc => sc.DeviceName));
                    var orphans=map.Where(kv=>!connected.Contains(kv.Key) && kv.Value?.Resolution==res && IsValidPortableLayout(kv.Value)).Take(2).ToArray();
                    // Never guess between indistinguishable disconnected monitors.
                    if(orphans.Length==1 && Screen.AllScreens.Count(s=>s.Bounds.Width==screen.Bounds.Width && s.Bounds.Height==screen.Bounds.Height)==1)
                    {
                        var orphan=orphans[0];
                        var next=new Dictionary<string,ZoneLayoutData>(map,StringComparer.OrdinalIgnoreCase);
                        next[screenDeviceName]=CopyLayout(orphan.Value);next.Remove(orphan.Key);
                        PublishLayouts(next);
                        return CopyLayout(orphan.Value);
                    }
                    return RecommendedLayout(screen.WorkingArea.Width, screen.WorkingArea.Height);
                }
            }
            catch (Exception) { /* fall through to the default layout */ }
            // Προεπιλογή για μια οθόνη που δεν έχει ρυθμιστεί ακόμα: 3 στήλες, το πιο κοινό
            // πρώτο-run layout στο πραγματικό FancyZones.
            return BuildTemplate("Columns", 3, 2);
            }
        }

        public static void SetLayout(string screenDeviceName, ZoneLayoutData data)
        {
            if(string.IsNullOrWhiteSpace(screenDeviceName))throw new ArgumentException("Missing monitor identity.");
            lock(LayoutGate)
            {
                var next=new Dictionary<string,ZoneLayoutData>(Load(),StringComparer.OrdinalIgnoreCase);
                var copy=CopyLayout(data);
                var scr=Screen.AllScreens.FirstOrDefault(sc=>sc.DeviceName==screenDeviceName);
                if(scr!=null)copy.Resolution=$"{scr.Bounds.Width}x{scr.Bounds.Height}";
                next[screenDeviceName]=copy;
                PublishLayouts(next);
            }
        }

        // Apply the same normalized layout to explicitly reviewed monitor identities.
        // Build independent geometry for every screen and publish the cache only after disk commit.
        internal static Dictionary<string, ZoneLayoutData> PlanMonitorLayouts(
            IReadOnlyDictionary<string, ZoneLayoutData> existing, ZoneLayoutData layout,
            IEnumerable<(string Device, int Width, int Height)> targets)
        {
            string portable = ExportLayoutJson(layout);
            var requested = targets.Take(33).ToArray();
            if (requested.Length is < 1 or > 32 ||
                requested.Select(x=>x.Device).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=requested.Length ||
                requested.Any(x=>string.IsNullOrWhiteSpace(x.Device)||x.Width<=0||x.Height<=0))
                throw new InvalidDataException("Invalid monitor selection.");
            var next = new Dictionary<string, ZoneLayoutData>(StringComparer.OrdinalIgnoreCase);
            foreach(var pair in existing) next.Add(pair.Key,CopyLayout(pair.Value));
            foreach(var target in requested)
            {
                if(!TryImportLayoutJson(portable,out var copy,out var error))throw new InvalidDataException(error);
                copy.Resolution=$"{target.Width}x{target.Height}";
                next[target.Device]=copy;
            }
            return next;
        }

        public static void ApplyReviewedMonitorLayouts(ZoneLayoutData layout,
            IReadOnlyList<(string Device, int Width, int Height)> reviewed)
        {
            var current=Screen.AllScreens.Select(x=>(Device:x.DeviceName,Width:x.Bounds.Width,Height:x.Bounds.Height)).ToArray();
            if(reviewed.Any(x=>!current.Contains(x)))
                throw new InvalidOperationException("Monitor topology changed; review again.");
            lock(LayoutGate)PublishLayouts(PlanMonitorLayouts(Load(),layout,reviewed));
        }

        // Profile snapshots store only explicit per-monitor settings; absence is
        // represented by null, not by an invented default. Other screens survive.
        internal static Dictionary<string,ZoneLayoutData?> CaptureExplicit(IEnumerable<string> devices)
        {
            lock(LayoutGate)
            {
                var map=Load();
                if(_invalidStorage)throw new InvalidDataException("Zone storage requires recovery.");
                return devices.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(d=>d,d=>map.TryGetValue(d,out var z)?CopyLayout(z):null,StringComparer.OrdinalIgnoreCase);
            }
        }

        internal static Dictionary<string,ZoneLayoutData> PlanExplicit(IReadOnlyDictionary<string,ZoneLayoutData> existing,
            IReadOnlyDictionary<string,ZoneLayoutData?> requested)
        {
            if(requested.Count>16 || requested.Keys.Any(string.IsNullOrWhiteSpace))throw new InvalidDataException("Invalid profile zone targets.");
            var next=existing.ToDictionary(x=>x.Key,x=>CopyLayout(x.Value),StringComparer.OrdinalIgnoreCase);
            foreach(var (device,layout) in requested)
                if(layout==null)next.Remove(device);else next[device]=CopyLayout(layout);
            return next;
        }

        internal static void ApplyExplicit(IReadOnlyDictionary<string,ZoneLayoutData?> requested)
        {
            lock(LayoutGate)
            {
                var previous=Load();
                var next=PlanExplicit(previous,requested);
                if(JsonSerializer.Serialize(previous)!=JsonSerializer.Serialize(next))PublishLayouts(next);
            }
        }

        public static bool AnyLayoutActive() { lock(LayoutGate)return Load().Values.Any(d=>IsValidPortableLayout(d) && d.Zones.Count>0); }

        // Δημιουργεί ένα layout από ένα από τα 6 templates του πραγματικού FancyZones Editor.
        // n1/n2 σημαίνουν διαφορετικά πράγματα ανά template (στήλες/σειρές, ή cols×rows στο Grid).
        // ΔΙΟΡΘΩΣΗ πραγματικού bug (v1.5.0 request — "δεν γίνονται stretch τα παράθυρα στα
        // περιθώρια της οθόνης"): το gap/2 εφαρμοζόταν ΣΥΜΜΕΤΡΙΚΑ σε ΟΛΕΣ τις πλευρές κάθε ζώνης,
        // ΑΚΟΜΑ και στις πλευρές που ακουμπάνε την ίδια την άκρη της οθόνης (όπου δεν υπάρχει
        // διπλανή ζώνη να δικαιολογεί κενό). Έτσι ακόμα και με τέλεια αντιστάθμιση του αόρατου
        // περιθωρίου του DWM (βλ. ZoneSnapEngine.AdjustForInvisibleFrame), το ΠΑΡΑΘΥΡΟ κουμπώνει
        // σωστά στη ζώνη, αλλά η ίδια η ζώνη ποτέ δεν έφτανε μέχρι την άκρη — γι' αυτό ο χρήστης
        // έβλεπε ένα σταθερό κενό (~0.6% της οθόνης) ακόμα και μετά τη διόρθωση του DWM margin.
        // Λύση: το gap μπαίνει ΜΟΝΟ ανάμεσα σε δύο ζώνες (εσωτερικές γραμμές πλέγματος) — οι
        // πλευρές που ακουμπάνε X=0/Y=0/X+W=1/Y+H=1 (πραγματική άκρη οθόνης) δεν παίρνουν ΠΟΤΕ
        // padding. Το "Priority Grid" παρακάτω ήταν ήδη γραμμένο έτσι χειροκίνητα (0/1 anchors) —
        // δεν είχε ποτέ αυτό το bug, μόνο τα loop-based templates (Columns/Rows/Grid/Custom).
        public static ZoneLayoutData BuildTemplate(string template, int n1 = 3, int n2 = 2)
        {
            var zones = new List<ZoneRect>();
            // Ζητήθηκε ρητά "οι ζώνες να εφάπτονται ακριβώς ώστε και τα παράθυρα να εφάπτονται,
            // χωρίς κενά μεταξύ τους" — μηδενισμός του προηγούμενου μικρού οπτικού κενού
            // (FancyZones-style) ανάμεσα σε γειτονικές ζώνες. Η υπόλοιπη λογική (CellRange/
            // Priority Grid) παραμένει ίδια — με gap=0 απλώς δεν αφαιρεί τίποτα πλέον.
            const double gap = 0.0;

            // Άκρα ενός κελιού [index, index+1) πάνω σε "count" ίσα κομμάτια του 0..1, με gap/2
            // ΜΟΝΟ στις εσωτερικές πλευρές (index>0 για την αρχή, index<count-1 για το τέλος).
            static (double start, double length) CellRange(int index, int count, double gap)
            {
                double rawStart = index * (1.0 / count);
                double rawEnd = (index + 1) * (1.0 / count);
                double start = index == 0 ? 0.0 : rawStart + gap / 2;
                double end = index == count - 1 ? 1.0 : rawEnd - gap / 2;
                return (start, end - start);
            }

            switch (template)
            {
                case "No layout":
                    break;

                case "Focus":
                    // Απλοποιημένο για v1: μία μεγάλη, κεντραρισμένη ζώνη (το πραγματικό Focus
                    // είναι μια στοίβα από ζώνες που κάνεις κύκλο με Ctrl+Alt+βελάκια — πολύ
                    // μεγαλύτερο scope για ένα πρώτο πέρασμα). Το 10% περιθώριο εδώ είναι σκόπιμο
                    // (κεντραρισμένη ζώνη, ΟΧΙ ακουμπισμένη στην άκρη) — δεν αφορά αυτό το fix.
                    zones.Add(new ZoneRect { X = 0.1, Y = 0.1, Width = 0.8, Height = 0.8 });
                    break;

                case "Columns":
                    for (int i = 0; i < n1; i++)
                    {
                        var (x, w) = CellRange(i, n1, gap);
                        zones.Add(new ZoneRect { X = x, Y = 0, Width = w, Height = 1.0 });
                    }
                    break;

                case "Rows":
                    // n2 = πλήθος σειρών — σταθερή σύμβαση σε όλα τα templates: n1 = στήλες, n2 =
                    // σειρές (ίδια με το Grid παρακάτω), ώστε το ίδιο ζευγάρι steppers στο editor
                    // να οδηγεί σωστά όποιο template κι αν είναι επιλεγμένο.
                    for (int i = 0; i < n2; i++)
                    {
                        var (y, h) = CellRange(i, n2, gap);
                        zones.Add(new ZoneRect { X = 0, Y = y, Width = 1.0, Height = h });
                    }
                    break;

                case "Grid":
                case "Custom":
                    for (int r = 0; r < n2; r++)
                        for (int c = 0; c < n1; c++)
                        {
                            var (x, w) = CellRange(c, n1, gap);
                            var (y, h) = CellRange(r, n2, gap);
                            zones.Add(new ZoneRect { X = x, Y = y, Width = w, Height = h });
                        }
                    break;

                case "Code & Docs":
                    // Portrait-friendly dual-pane developer layout. Both zones share
                    // exactly one rounded pixel boundary after ToAbsolute().
                    zones.Add(new ZoneRect { X = 0, Y = 0, Width = 0.62, Height = 1.0 });
                    zones.Add(new ZoneRect { X = 0.62, Y = 0, Width = 0.38, Height = 1.0 });
                    break;

                case "Priority Grid":
                    // Μία μεγάλη ζώνη αριστερά (60%) + δύο μικρότερες στοιβαγμένες δεξιά (40%) —
                    // το κλασικό προεπιλεγμένο σχήμα του πραγματικού FancyZones Priority Grid.
                    zones.Add(new ZoneRect { X = 0, Y = 0, Width = 0.6 - gap / 2, Height = 1.0 });
                    zones.Add(new ZoneRect { X = 0.6 + gap / 2, Y = 0, Width = 0.4 - gap / 2, Height = 0.5 - gap / 2 });
                    zones.Add(new ZoneRect { X = 0.6 + gap / 2, Y = 0.5 + gap / 2, Width = 0.4 - gap / 2, Height = 0.5 - gap / 2 });
                    break;
            }

            return new ZoneLayoutData { Template = template, Zones = zones };
        }
    }
}
