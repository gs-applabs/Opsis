using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MotionDesk.Services
{
    /// <summary>
    /// Προφίλ ισοσταθμιστή 10 ζωνών, ίδιο με του Waveframe (32 Hz ... 16 kHz, ±12 dB). Εφαρμόζεται ΣΕ ΟΛΟ ΤΟ ΣΥΣΤΗΜΑ μέσω Equalizer APO
    /// (βλ. <see cref="EqualizerApoService.ApplyProfile"/>) και ανταλλάσσεται με το Waveframe: το Waveframe εξάγει .txt (Equalizer APO) ή
    /// preset JSON και το Opsis τα εισάγει. Καθαρή λογική, χωρίς UI/registry: δοκιμάζεται με unit tests.
    /// </summary>
    public sealed class AudioEqProfile
    {
        public static readonly int[] Frequencies = { 32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
        public const double MaxGainDb = 12;

        public string Name { get; set; } = "";
        public double[] Bands { get; set; } = new double[10];
        public double BassBoostDb { get; set; }
        // Import-only notice; do not persist a second copy of Media Suite DSP state.
        [System.Text.Json.Serialization.JsonIgnore]
        public bool MediaSuiteImportIsPartial { get; private set; }
        /// <summary>Γραμμές Equalizer APO που δεν αντιστοιχούν στις 10 ζώνες (π.χ. από εισαγωγή): περνούν αυτούσιες αφού καθαριστούν.</summary>
        public List<string> ExtraLines { get; set; } = new();

        public bool IsFlat => Bands.All(b => Math.Abs(b) < 0.05) && Math.Abs(BassBoostDb) < 0.05 && ExtraLines.Count == 0;

        public AudioEqProfile Clone() => new() { Name = Name, Bands = (double[])Bands.Clone(), BassBoostDb = BassBoostDb, ExtraLines = new List<string>(ExtraLines) };

        /// <summary>Τα 16 presets του Waveframe (ίδιες τιμές), για κοινή εμπειρία ανάμεσα στις δύο εφαρμογές.</summary>
        public static readonly IReadOnlyList<(string Key, string El, string En, double[] Bands)> BuiltIn = new List<(string, string, string, double[])>
        {
            ("flat", "Επίπεδο", "Flat", new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
            ("music", "Μουσική", "Music", new double[] { 3, 2, 1, 0, 1, 2, 1, 1, 2, 2 }),
            ("gaming", "Gaming", "Gaming", new double[] { 4, 3, 1, -1, -1, 0, 2, 3, 4, 4 }),
            ("movies", "Ταινίες", "Movies", new double[] { 6, 5, 3, 1, 0, 0, 1, 2, 3, 4 }),
            ("voice", "Φωνή", "Voice", new double[] { -4, -3, -2, 0, 2, 4, 5, 3, 1, 0 }),
            ("bassBoost", "Ενίσχυση μπάσων", "Bass boost", new double[] { 8, 7, 5, 2, 0, 0, 0, 0, 0, 0 }),
            ("classical", "Κλασική", "Classical", new double[] { 1, 1, 0, 0, 0, 0, 0, 1, 2, 2 }),
            ("rock", "Rock", "Rock", new double[] { 3, 2, 1, -1, -1, 1, 2, 3, 3, 2 }),
            ("pop", "Pop", "Pop", new double[] { -1, 0, 2, 4, 4, 2, 0, -1, -1, -1 }),
            ("jazz", "Jazz", "Jazz", new double[] { 2, 1, 0, 1, 2, 2, 1, 1, 2, 3 }),
            ("electronic", "Electronic", "Electronic", new double[] { 5, 4, 1, 0, -1, 1, 1, 2, 4, 5 }),
            ("hiphop", "Hip-Hop", "Hip-Hop", new double[] { 6, 5, 3, 1, 0, -1, 0, 1, 2, 2 }),
            ("acoustic", "Ακουστική", "Acoustic", new double[] { 2, 2, 1, 0, 0, 1, 2, 2, 1, 1 }),
            ("latin", "Latin", "Latin", new double[] { 3, 2, 1, 0, 1, 2, 3, 3, 2, 1 }),
            ("smallSpeakers", "Μικρά ηχεία", "Small speakers", new double[] { 4, 3, 2, 1, 0, 1, 2, 3, 3, 2 }),
            ("trebleBoost", "Ενίσχυση πρίμων", "Treble boost", new double[] { 0, 0, 0, 0, 0, 1, 3, 5, 6, 6 }),
        };

        // ---- Equalizer APO: εξαγωγή ------------------------------------------------------------------------------

        /// <summary>
        /// Κείμενο Equalizer APO. Ίδιος αλγόριθμος με το toEqualizerApo του Waveframe: το preamp αναιρεί τη μεγαλύτερη ενίσχυση
        /// (ζώνη ή ζώνη+bass shelf) ώστε η έξοδος να μην ψαλιδίζει· μία γραμμή Filter ανά ενεργή ζώνη, shelves στα άκρα.
        /// </summary>
        public string ToEqualizerApo()
        {
            if (Bands == null || Bands.Length > 10 || Bands.Any(v => !double.IsFinite(v)) || !double.IsFinite(BassBoostDb) ||
                ExtraLines == null || ExtraLines.Count > 128)
                throw new System.IO.InvalidDataException("Invalid EQ profile.");
            // Revalidate all persisted additional filters before export or application.
            var extras = new List<string>();
            double extraBoost = 0;
            foreach (var line in ExtraLines)
            {
                if (!TryReadFilter(line, out var type, out var fc, out var gain, out var q))
                    throw new System.IO.InvalidDataException("Unsupported EQ filter.");
                extras.Add(Rebuild(type, fc, gain, q));
                extraBoost += Math.Max(0, gain);
            }
            var bands = Bands.Take(10).Select(Clamp).ToList();
            while (bands.Count < 10) bands.Add(0);
            double bass = Clamp(BassBoostDb);
            double maxBoost = 0;
            for (int i = 0; i < 10; i++) maxBoost = Math.Max(maxBoost, bands[i] + (i <= 2 ? bass : 0));
            maxBoost = Math.Max(maxBoost, Math.Max(bass, 0)) + extraBoost;
            double preamp = maxBoost <= 0 ? 0 : -Math.Ceiling(maxBoost * 10) / 10.0;      // (no negative zero: "-0.0")

            var sb = new StringBuilder();
            sb.Append("# ").Append(Sanitize(!string.IsNullOrEmpty(Name) ? Name : "Opsis EQ")).Append(" — generated by Opsis (Audio Enhancement)\r\n");
            sb.Append("Preamp: ").Append(F(preamp)).Append(" dB\r\n");
            int n = 1;
            for (int i = 0; i < 10; i++)
            {
                if (Math.Abs(bands[i]) < 0.05) continue;
                string type = i == 0 ? "LSC" : i == 9 ? "HSC" : "PK";
                double q = type == "PK" ? 1.41 : 0.70;
                sb.Append($"Filter {n++}: ON {type} Fc {Frequencies[i]} Hz Gain {F(bands[i])} dB Q {q.ToString("0.00", CultureInfo.InvariantCulture)}\r\n");
            }
            if (Math.Abs(bass) >= 0.05) sb.Append($"Filter {n++}: ON LSC Fc 100 Hz Gain {F(bass)} dB Q 0.70\r\n");
            foreach (var extra in extras) sb.Append(extra).Append("\r\n");
            return sb.ToString();
        }

        private static double Clamp(double v) => Math.Clamp(v, -MaxGainDb, MaxGainDb);
        private static string F(double v) => (Math.Round(v * 10) / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
        private static string Sanitize(string s) => Regex.Replace(s, @"[\r\n]+", " ");

        // ---- Equalizer APO: εισαγωγή -----------------------------------------------------------------------------

        private static readonly Regex PreampRx = new(@"^Preamp:\s*(-?\d+(?:\.\d+)?)\s*dB$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex FilterRx = new(@"^Filter\s*\d*:\s*ON\s+(PK|LSC|HSC|LS|HS)\s+Fc\s+(\d+(?:\.\d+)?)\s*Hz\s+Gain\s+(-?\d+(?:\.\d+)?)\s*dB(?:\s+Q\s+(\d+(?:\.\d+)?))?\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Διαβάζει ΜΟΝΟ γραμμές Preamp/Filter (ON, τύπου PK/LSC/HSC). Οτιδήποτε άλλο (Include, Convolution, VSTPlugin, Copy, Channel...)
        /// αγνοείται — ένα εισαγόμενο αρχείο δεν μπορεί ποτέ να φορτώσει άλλα αρχεία ή πρόσθετα στο σύστημα ήχου του χρήστη.
        /// Φίλτρα που πέφτουν πάνω στις 10 συχνότητες γίνονται ζώνες· τα υπόλοιπα κρατιούνται ως ExtraLines.
        /// </summary>
        private static bool TryReadFilter(string? line, out string type, out double fc, out double gain, out double q)
        {
            type = ""; fc = gain = 0; q = 0.7;
            if (string.IsNullOrWhiteSpace(line) || line.Length > 256 || line.Any(ch => char.IsControl(ch) && ch != '\t')) return false;
            var match = FilterRx.Match(line.Trim());
            if (!match.Success || !double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out fc) ||
                !double.TryParse(match.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out gain) ||
                (match.Groups[4].Success && !double.TryParse(match.Groups[4].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out q))) return false;
            type = match.Groups[1].Value.ToUpperInvariant();
            return double.IsFinite(fc) && double.IsFinite(gain) && double.IsFinite(q) && fc is >= 10 and <= 24000 && Math.Abs(gain) <= 30 && q is >= 0.05 and <= 50;
        }

        public static AudioEqProfile FromEqualizerApo(string text, string name = "Imported")
        {
            if (Encoding.UTF8.GetByteCount(text) > 256 * 1024) throw new System.IO.InvalidDataException("EQ input exceeds quota.");
            var p = new AudioEqProfile { Name = name };
            var usedBands = new HashSet<int>();
            var filters = new List<(string Type, double Fc, double Gain, double Q, string Line)>();
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (!TryReadFilter(line, out var type, out var fc, out var gain, out var q)) continue;
                if (filters.Count >= 128) throw new System.IO.InvalidDataException("Too many EQ filters.");
                filters.Add((type, fc, gain, q, line));
            }
            foreach (var f in filters)
            {
                int idx = Array.IndexOf(Frequencies, (int)Math.Round(f.Fc));
                bool standardShape = (idx == 0 && f.Type is "LSC" or "LS") || (idx == 9 && f.Type is "HSC" or "HS") || (idx > 0 && idx < 9 && f.Type == "PK");
                if (idx >= 0 && Math.Abs(f.Fc - Frequencies[idx]) < 0.5 && standardShape && usedBands.Add(idx)) p.Bands[idx] = Clamp(f.Gain);
                else p.ExtraLines.Add(Rebuild(f.Type, f.Fc, f.Gain, f.Q));
            }
            return p;
        }

        private static string Rebuild(string type, double fc, double gain, double q) =>
            $"Filter: ON {type} Fc {fc.ToString("0.##", CultureInfo.InvariantCulture)} Hz Gain {F(gain)} dB Q {q.ToString("0.00", CultureInfo.InvariantCulture)}";

        // ---- Waveframe preset JSON ({ name, bands[10], bassBoost, ... }) ---------------------------------------------

        public static AudioEqProfile? FromWaveframeJson(string json)
        {
            try
            {
                if (Encoding.UTF8.GetByteCount(json) > 256 * 1024) return null;
                using var doc = JsonDocument.Parse(json);
                JsonElement root = doc.RootElement;
                bool multiple = root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 1;
                if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0) root = root[0];
                if (root.ValueKind != JsonValueKind.Object) return null;
                PluginCapabilityManifest.RequireUniqueFields(root);
                if (!root.TryGetProperty("bands", out var bands) || bands.ValueKind != JsonValueKind.Array ||
                    bands.GetArrayLength() != Frequencies.Length) return null;
                var p = new AudioEqProfile { Name = root.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "Waveframe" : "Waveframe" };
                int i = 0;
                foreach (var b in bands.EnumerateArray())
                {
                    if (b.ValueKind != JsonValueKind.Number || !b.TryGetDouble(out double gain) || !double.IsFinite(gain)) return null;
                    p.Bands[i++] = Clamp(gain);
                }
                if (root.TryGetProperty("bassBoost", out var bb))
                {
                    if (bb.ValueKind != JsonValueKind.Number || !bb.TryGetDouble(out double bass) || !double.IsFinite(bass)) return null;
                    p.BassBoostDb = Clamp(bass);
                }
                // R16.31 Media Suite 3.0.0 presets include player-local DSP
                // fields. Only transfer the common EQ/bass subset; never
                // claim compressor, balance or other effects were applied.
                p.MediaSuiteImportIsPartial = multiple || root.EnumerateObject().Any(x =>
                    x.Name is not ("name" or "bands" or "bassBoost"));
                return p;
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException) { return null; }
        }

        /// <summary>Αυτόματη αναγνώριση: JSON (Waveframe) ή κείμενο Equalizer APO. null αν δεν περιέχει τίποτα χρήσιμο.</summary>
        public static AudioEqProfile? Import(string content, string fallbackName)
        {
            string trimmed = content.TrimStart('﻿', ' ', '\t', '\r', '\n');
            if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
            {
                var j = FromWaveframeJson(trimmed);
                if (j != null) { if (string.IsNullOrWhiteSpace(j.Name)) j.Name = fallbackName; return j; }
                return null;
            }
            try
            {
                var apo = FromEqualizerApo(content, fallbackName);
                return apo.IsFlat && !content.Split('\n').Any(line => TryReadFilter(line.Trim(), out _, out _, out _, out _)) ? null : apo;
            }
            catch (System.IO.InvalidDataException) { return null; }
        }
    }
}
