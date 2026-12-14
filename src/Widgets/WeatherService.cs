using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace MotionDesk.Services
{
    public enum WeatherCondition { Clear, PartlyCloudy, Cloudy, Fog, Drizzle, Rain, Snow, Thunderstorm }

    public sealed class WeatherResult
    {
        public double TemperatureC { get; set; }
        public double WindKmh { get; set; }
        public double? HumidityPercent { get; set; }
        public WeatherCondition Condition { get; set; }
        public string Source { get; set; } = "";
    }

    public class WeatherService
    {
        private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(10) };

        // ΚΡΙΣΙΜΟ bug-fix: η παλιά έκδοση έχτιζε το URL με $"...{latitude}..." χωρίς ρητό
        // CultureInfo — σε οποιαδήποτε κουλτούρα χρησιμοποιεί κόμμα ως δεκαδικό διαχωριστικό
        // (π.χ. el-GR), το 37.9838 γινόταν "37,9838" μέσα στο URL. Το Open-Meteo δεν πετούσε
        // HTTP error γι' αυτό (επέστρεφε κανονικό 200 με JSON σφάλματος), οπότε ΔΕΝ πιανόταν από
        // το catch — το widget έδειχνε σιωπηλά "Weather unavailable" χωρίς κανένα log. Λύση:
        // CultureInfo.InvariantCulture ρητά σε κάθε αριθμό που μπαίνει σε URL.
        private static string BuildOpenMeteoUrl(double lat, double lon) =>
            $"https://api.open-meteo.com/v1/forecast?latitude={lat.ToString(CultureInfo.InvariantCulture)}&longitude={lon.ToString(CultureInfo.InvariantCulture)}&current_weather=true";

        // Η legacy "current_weather=true" παράμετρος του Open-Meteo ΔΕΝ περιλαμβάνει υγρασία —
        // χρειάζεται η νεότερη "current=" παράμετρος (ζητήθηκε ρητά "ποσοστό υγρασίας" στο widget).
        private static string BuildOpenMeteoCurrentUrl(double lat, double lon) =>
            $"https://api.open-meteo.com/v1/forecast?latitude={lat.ToString(CultureInfo.InvariantCulture)}&longitude={lon.ToString(CultureInfo.InvariantCulture)}&current=temperature_2m,relative_humidity_2m,wind_speed_10m,weather_code";

        // Κλίμακα Μποφόρ (0-12) από ταχύτητα ανέμου σε km/h — τυπικά όρια της κλίμακας.
        public static int ToBeaufort(double windKmh) => windKmh switch
        {
            < 1 => 0,
            < 6 => 1,
            < 12 => 2,
            < 20 => 3,
            < 29 => 4,
            < 39 => 5,
            < 50 => 6,
            < 62 => 7,
            < 75 => 8,
            < 89 => 9,
            < 103 => 10,
            < 118 => 11,
            _ => 12,
        };

        public static async Task<string> GetWeatherJsonAsync(double latitude = 37.9838, double longitude = 23.7275)
        {
            try
            {
                return await _httpClient.GetStringAsync(BuildOpenMeteoUrl(latitude, longitude));
            }
            catch (Exception ex)
            {
                return JsonSerializer.Serialize(new { error = ex.Message });
            }
        }

        // Ενιαίο, ομαλοποιημένο αποτέλεσμα καιρού με αυτόματο fallback σε δεύτερο δωρεάν πάροχο
        // (wttr.in, χωρίς API key) αν ο πρώτος (Open-Meteo) αποτύχει — ζητήθηκε ρητά "κάποιος
        // πάροχος/ιστοσελίδα δωρεάν πρόσβασης ή διάφοροι providers/sites" ώστε το widget να μην
        // μένει μόνιμα "Weather unavailable" αν ο ένας πάροχος έχει πρόβλημα.
        public static async Task<WeatherResult?> GetNormalizedWeatherAsync(double latitude, double longitude)
        {
            var fromOpenMeteo = await TryOpenMeteoAsync(latitude, longitude);
            if (fromOpenMeteo != null) return fromOpenMeteo;

            return await TryWttrInAsync(latitude, longitude);
        }

        private static async Task<WeatherResult?> TryOpenMeteoAsync(double lat, double lon)
        {
            try
            {
                string json = await _httpClient.GetStringAsync(BuildOpenMeteoCurrentUrl(lat, lon));
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("current", out var current)) return null;
                double temp = current.GetProperty("temperature_2m").GetDouble();
                double wind = current.GetProperty("wind_speed_10m").GetDouble();
                double? humidity = current.TryGetProperty("relative_humidity_2m", out var rh) ? rh.GetDouble() : null;
                int code = current.TryGetProperty("weather_code", out var wc) ? wc.GetInt32() : 0;
                return new WeatherResult { TemperatureC = temp, WindKmh = wind, HumidityPercent = humidity, Condition = ClassifyWeatherCode(code), Source = "Open-Meteo" };
            }
            catch (Exception) { return null; }
        }

        // wttr.in: δωρεάν, χωρίς εγγραφή/API key, δέχεται απευθείας συντεταγμένες στο URL path.
        // https://github.com/chubin/wttr.in — χρησιμοποιείται εδώ μόνο ως εφεδρικός (fallback)
        // πάροχος όταν το Open-Meteo δεν απαντήσει.
        private static async Task<WeatherResult?> TryWttrInAsync(double lat, double lon)
        {
            try
            {
                string coord = $"{lat.ToString(CultureInfo.InvariantCulture)},{lon.ToString(CultureInfo.InvariantCulture)}";
                string url = $"https://wttr.in/{coord}?format=j1";
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.UserAgent.ParseAdd("curl/8.0");
                using var resp = await _httpClient.SendAsync(req);
                if (!resp.IsSuccessStatusCode) return null;
                string json = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                var current = doc.RootElement.GetProperty("current_condition")[0];
                double temp = double.Parse(current.GetProperty("temp_C").GetString()!, CultureInfo.InvariantCulture);
                double wind = double.Parse(current.GetProperty("windspeedKmph").GetString()!, CultureInfo.InvariantCulture);
                double? humidity = current.TryGetProperty("humidity", out var hum) ? double.Parse(hum.GetString()!, CultureInfo.InvariantCulture) : null;
                int wttrCode = int.Parse(current.GetProperty("weatherCode").GetString()!, CultureInfo.InvariantCulture);
                return new WeatherResult { TemperatureC = temp, WindKmh = wind, HumidityPercent = humidity, Condition = ClassifyWttrCode(wttrCode), Source = "wttr.in" };
            }
            catch (Exception) { return null; }
        }

        // ---- Wallpaper "Weather" mode: richer data than the widget (cloud cover, wind direction, precipitation, UTC offset).
        // Cached for 10 minutes per location (shared by every screen's bridge); on failure the last good payload (even if stale)
        // is returned, otherwise {"ok":false} and the wallpaper keeps a clear sky with the real time of day.
        private static readonly object _wpLock = new();
        private static readonly Dictionary<string, (string Json, DateTime At)> _wpCache = new(StringComparer.Ordinal);
        private static readonly HashSet<string> _wpRefreshing = new(StringComparer.Ordinal);
        private const int WallpaperWeatherCacheLimit = 8;

        private static string BuildWallpaperUrl(double lat, double lon) =>
            $"https://api.open-meteo.com/v1/forecast?latitude={lat.ToString(CultureInfo.InvariantCulture)}&longitude={lon.ToString(CultureInfo.InvariantCulture)}" +
            "&current=temperature_2m,relative_humidity_2m,precipitation,weather_code,cloud_cover,wind_speed_10m,wind_direction_10m,is_day&timezone=auto";

        private static int CodeForCondition(WeatherCondition c) => c switch
        {
            WeatherCondition.Clear => 0, WeatherCondition.PartlyCloudy => 2, WeatherCondition.Cloudy => 3, WeatherCondition.Fog => 45,
            WeatherCondition.Drizzle => 51, WeatherCondition.Rain => 63, WeatherCondition.Snow => 73, WeatherCondition.Thunderstorm => 95, _ => 0
        };

        // Synchronous, non-blocking accessors for the WebView2 host object (async Task<T> across the COM bridge is not reliable):
        // GetWallpaperWeatherCached returns whatever is cached for this location (or {"ok":false,"pending":true}),
        // RequestWallpaperWeatherRefresh starts a background refresh when the cache is missing/stale (de-duplicated).

        public static string GetWallpaperWeatherCached(double lat, double lon)
        {
            string key = $"{lat.ToString(CultureInfo.InvariantCulture)},{lon.ToString(CultureInfo.InvariantCulture)}";
            lock (_wpLock)
            {
                if (_wpCache.TryGetValue(key, out var cached))
                    return DateTime.UtcNow - cached.At >= TimeSpan.FromMinutes(10)
                        ? MarkStale(cached.Json) : cached.Json;
            }
            return "{\"ok\":false,\"pending\":true}";
        }

        public static void RequestWallpaperWeatherRefresh(double lat, double lon)
        {
            string key = $"{lat.ToString(CultureInfo.InvariantCulture)},{lon.ToString(CultureInfo.InvariantCulture)}";
            lock (_wpLock)
            {
                if (_wpCache.TryGetValue(key, out var cached) && DateTime.UtcNow - cached.At < TimeSpan.FromMinutes(10)) return;
                // Different configured scenes (e.g. Ancient Athens and the selected city) must not block each other.
                if (_wpRefreshing.Count >= 4 || !_wpRefreshing.Add(key)) return;
            }
            _ = Task.Run(async () =>
            {
                try { await GetWallpaperWeatherJsonAsync(lat, lon); }
                catch (Exception) { /* offline: the page keeps polling */ }
                finally { lock (_wpLock) _wpRefreshing.Remove(key); }
            });
        }

        public static async Task<string> GetWallpaperWeatherJsonAsync(double lat, double lon)
        {
            string key = $"{lat.ToString(CultureInfo.InvariantCulture)},{lon.ToString(CultureInfo.InvariantCulture)}";
            lock (_wpLock)
            {
                if (_wpCache.TryGetValue(key, out var cached) && DateTime.UtcNow - cached.At < TimeSpan.FromMinutes(10)) return cached.Json;
            }

            string? json = null;
            try
            {
                // plan 0B.5: one interface, providers per region with fallback (NWS stations in the US, Open-Meteo best regional model, MET Norway)
                var fetch = await WeatherHub.Default.GetAsync(lat, lon).ConfigureAwait(false);
                if (fetch.Observation != null) json = WeatherPayload.Build(fetch.Observation, lat, lon, DateTime.UtcNow, stale: false);
            }
            catch (Exception) { /* fall through to the legacy provider */ }

            if (json == null)
            {
                var fallback = await GetNormalizedWeatherAsync(lat, lon);
                if (fallback != null)
                    json = JsonSerializer.Serialize(new
                    {
                        ok = true, code = CodeForCondition(fallback.Condition), temp = fallback.TemperatureC, humidity = fallback.HumidityPercent ?? -1,
                        precip = 0.0, cloud = -1, wind = fallback.WindKmh, windDir = 270,
                        isDay = SolarCalc.IsDay(DateTime.UtcNow, lat, lon),
                        utcOffsetSec = WeatherPayload.GuessOffsetSeconds(lon, DateTime.UtcNow),
                        source = fallback.Source, observedAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                        fetchedAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture), stale = false
                    });
            }

            lock (_wpLock)
            {
                if (json != null)
                {
                    _wpCache[key] = (json, DateTime.UtcNow);
                    if (_wpCache.Count > WallpaperWeatherCacheLimit)
                        _wpCache.Remove(_wpCache.OrderBy(x => x.Value.At).First().Key);
                    return json;
                }
                if (_wpCache.TryGetValue(key, out var cached)) return MarkStale(cached.Json);
            }
            return "{\"ok\":false}";
        }

        private static string MarkStale(string json)
        {
            try
            {
                var node = System.Text.Json.Nodes.JsonNode.Parse(json)?.AsObject();
                if (node == null) return json;
                node["stale"] = true;
                return node.ToJsonString();
            }
            catch (Exception) { return json; }
        }

        // Open-Meteo geocoding API (ίδιος δωρεάν πάροχος με τον καιρό, χωρίς API key) — επιτρέπει
        // στο widget να έχει πραγματική επιλογή τοποθεσίας αντί για μόνιμα κλειδωμένη Αθήνα.
        public static async Task<(double Lat, double Lon, string Name)?> GeocodeAsync(string cityName)
        {
            var list = await GeocodeMultipleAsync(cityName, 1);
            if (list.Count == 0) return null;
            return (list[0].Lat, list[0].Lon, list[0].Name);
        }

        public sealed class GeocodeMatch
        {
            public double Lat { get; set; }
            public double Lon { get; set; }
            public string Name { get; set; } = "";
            public string Country { get; set; } = "";
            public string Source { get; set; } = "Open-Meteo (CC BY 4.0)";
        }

        // Ζητήθηκε ρητά μετά από αναφορά χρήστη: η αναζήτηση έβγαζε "δεν βρέθηκε" για "Αθηνα" στα
        // ελληνικά. Αιτία: το Open-Meteo geocoding API ψάχνει με βάση το δικό του "language" παράμετρο
        // ΚΑΙ στο ποια γλώσσα/γραφή ταιριάζει το όνομα, όχι μόνο στο πώς εμφανίζεται το αποτέλεσμα —
        // με hardcoded "en" ένα ελληνικό όνομα απλά δεν έβρισκε τίποτα. Επιβεβαιώθηκε ζωντανά:
        // name=Αθηνα&language=en -> 0 αποτελέσματα, name=Αθηνα&language=el -> βρίσκει Αθήνα.
        // Τώρα στέλνουμε τη γλώσσα της εφαρμογής. Επίσης ζητήθηκε να εμφανίζονται επιλογές όταν
        // υπάρχουν πολλές πόλεις με το ίδιο όνομα (π.χ. "Αθήνα, Ελλάδα" vs "Αθήνα, Ουκρανία") αντί να
        // παίρνουμε σιωπηλά την πρώτη — γι' αυτό η πολλαπλή εκδοχή επιστρέφει έως `count` αποτελέσματα.
        public static async Task<System.Collections.Generic.List<GeocodeMatch>> GeocodeMultipleAsync(string cityName, int count = 5)
        {
            var matches = new System.Collections.Generic.List<GeocodeMatch>();
            string term = MotionDesk.UI.PageSearch.Normalize(cityName.Trim());
            var local = MotionDesk.Widgets.LandmarkCatalog.Cities.FirstOrDefault(city => city.Id != "patras-harbor" &&
                (MotionDesk.UI.PageSearch.Normalize(city.Name) == term || MotionDesk.UI.PageSearch.Normalize(city.NameEn) == term));
            bool attica = term is "αττικη" or "attica" or "athina";
            if (attica) local = MotionDesk.Widgets.LandmarkCatalog.Cities.FirstOrDefault(city => city.Id == "parthenon");
            if (local != null)
            {
                bool greek = LocalizationManager.CurrentLanguage == "el";
                return [new GeocodeMatch
                {
                    Lat = local.Lat, Lon = local.Lon, Name = attica ? (greek ? "Αθήνα, Αττική" : "Athens, Attica") : (greek ? local.Name : local.NameEn),
                    Country = local.Country ?? (greek ? "Ελλάδα" : "Greece"), Source = "Opsis"
                }];
            }
            try
            {
                string lang = string.IsNullOrWhiteSpace(LocalizationManager.CurrentLanguage) ? "en" : LocalizationManager.CurrentLanguage;
                string url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(cityName)}&count={count}&language={lang}&format=json";
                string json = await _httpClient.GetStringAsync(url);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("results", out var results))
                {
                    foreach (var r in results.EnumerateArray())
                    {
                        matches.Add(new GeocodeMatch
                        {
                            Lat = r.GetProperty("latitude").GetDouble(),
                            Lon = r.GetProperty("longitude").GetDouble(),
                            Name = r.GetProperty("name").GetString() ?? cityName,
                            Country = r.TryGetProperty("country", out var c) ? (c.GetString() ?? "") : "",
                        });
                    }
                }
                // Μία επαναπροσπάθεια με "en" αν η τοπική γλώσσα δεν βρήκε τίποτα — κάποια ονόματα
                // (ειδικά μικρών πόλεων) υπάρχουν στη βάση μόνο στα αγγλικά.
                if (matches.Count == 0 && lang != "en")
                {
                    string fallbackUrl = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(cityName)}&count={count}&language=en&format=json";
                    string fallbackJson = await _httpClient.GetStringAsync(fallbackUrl);
                    using var fallbackDoc = JsonDocument.Parse(fallbackJson);
                    if (fallbackDoc.RootElement.TryGetProperty("results", out var fallbackResults))
                    {
                        foreach (var r in fallbackResults.EnumerateArray())
                        {
                            matches.Add(new GeocodeMatch
                            {
                                Lat = r.GetProperty("latitude").GetDouble(),
                                Lon = r.GetProperty("longitude").GetDouble(),
                                Name = r.GetProperty("name").GetString() ?? cityName,
                                Country = r.TryGetProperty("country", out var c) ? (c.GetString() ?? "") : "",
                            });
                        }
                    }
                }
            }
            catch (Exception) { }
            return matches;
        }

        // WMO weather codes (Open-Meteo current_weather.weathercode) -> ομαδοποιημένη συνθήκη.
        // https://open-meteo.com/en/docs (πίνακας WMO Weather interpretation codes)
        public static WeatherCondition ClassifyWeatherCode(int code) => code switch
        {
            0 => WeatherCondition.Clear,
            1 or 2 => WeatherCondition.PartlyCloudy,
            3 => WeatherCondition.Cloudy,
            45 or 48 => WeatherCondition.Fog,
            51 or 53 or 55 or 56 or 57 => WeatherCondition.Drizzle,
            61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 => WeatherCondition.Rain,
            71 or 73 or 75 or 77 or 85 or 86 => WeatherCondition.Snow,
            95 or 96 or 99 => WeatherCondition.Thunderstorm,
            _ => WeatherCondition.PartlyCloudy,
        };

        // wttr.in χρησιμοποιεί δικούς του (worldweatheronline-style) κωδικούς, διαφορετικούς
        // από τους WMO codes του Open-Meteo — ξεχωριστή χαρτογράφηση.
        private static WeatherCondition ClassifyWttrCode(int code) => code switch
        {
            113 => WeatherCondition.Clear,
            116 => WeatherCondition.PartlyCloudy,
            119 or 122 => WeatherCondition.Cloudy,
            143 or 248 or 260 => WeatherCondition.Fog,
            176 or 263 or 266 or 293 or 296 or 353 => WeatherCondition.Drizzle,
            185 or 281 or 284 or 299 or 302 or 305 or 308 or 311 or 314 or 317 or 320 or 356 or 359 or 362 or 365 => WeatherCondition.Rain,
            179 or 182 or 227 or 230 or 323 or 326 or 329 or 332 or 335 or 338 or 368 or 371 or 374 or 377 => WeatherCondition.Snow,
            200 or 386 or 389 or 392 or 395 => WeatherCondition.Thunderstorm,
            _ => WeatherCondition.PartlyCloudy,
        };
    }
}
