using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using MotionDesk.Services;

namespace MotionDesk.Widgets
{
    [ClassInterface(ClassInterfaceType.AutoDual)]
    [ComVisible(true)]
    public sealed class WallpaperBridge : IDisposable
    {
        private AudioPeakService? _audio;
        private bool _disposed;
        private bool OwnerClosed => _disposed || RuntimeSessionPolicy.IsTerminating;
        private readonly string? _screenDeviceName;

        public WallpaperBridge(string? screenDeviceName = null)
        {
            _screenDeviceName = screenDeviceName;
        }

        // Called by the page once its first frame is on screen (see index.html signalReady): the window is only REVEALED then, so the
        // user never sees a black rectangle while WebView2 is still starting up (the flicker at startup / when the overlay-only mode starts).
        internal Action? ContentReady { get; set; }
        public void NotifyReady() { if (!OwnerClosed) ContentReady?.Invoke(); }

        public float GetAudioPeak()
        {
            if (OwnerClosed) return 0f;
            _audio ??= new AudioPeakService();
            return _audio.GetPeak();
        }

        [ComVisible(false)]
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ContentReady = null; ApiChanged = null; SubscriptionChanged = null;
            _apiActive = WantsAudio = WantsGpu = WantsPointer = WantsStudioPointer = _studioPointerAllowed = false;
            var audio = _audio; _audio = null;
            try { audio?.Dispose(); }
            finally { PauseSpectrum(); }
        }

        internal bool AudioOwnersReleased => _audio == null && _spectrum == null;

        // ---- API for local web wallpapers (pushed to the page by the window, see WallpaperWindow.SetApiPump) ----
        private AudioSpectrumService? _spectrum;
        private readonly double[] _roundedAudioBands = new double[24];
        private bool _apiActive;
        private string _localPageUri = "";
        internal void PauseSpectrum() { var spectrum = _spectrum; _spectrum = null; spectrum?.Dispose(); }
        internal Action<bool>? ApiChanged { get; set; }
        public bool ApiActive { get => _apiActive; private set { if (OwnerClosed || _apiActive == value) return; _apiActive = value; ApiChanged?.Invoke(value); } }
        public bool WantsAudio { get; private set; }
        public bool WantsGpu { get; private set; }
        public bool WantsPointer { get; private set; }
        // Separate trusted built-in renderer admission from the local-page API.
        private bool _studioPointerAllowed;
        internal bool WantsStudioPointer { get; private set; }
        public void SetStudioPointerActive(bool active)
        {
            if (OwnerClosed) return;
            bool next = active && _studioPointerAllowed && !ApiActive;
            if (next == WantsStudioPointer) return;
            WantsStudioPointer = next;
            SubscriptionChanged?.Invoke();
        }
        internal Action? SubscriptionChanged { get; set; }
        public void SetSubscription(bool audio, bool gpu, bool pointer = false)
        {
            if (OwnerClosed) return;
            // Host-side admission: an inactive API cannot retain requests from
            // an old iframe or a delayed COM call after switching to remote media.
            if (!ApiActive) audio = gpu = pointer = false;
            bool timersChanged = WantsAudio != audio || WantsPointer != pointer;
            WantsAudio = audio;
            WantsGpu = gpu;
            WantsPointer = pointer;
            if (timersChanged) SubscriptionChanged?.Invoke();
        }

        public string GetPagePropertiesJson()
        {
            var s = WallpaperSettings.Load();
            string? index = MotionDesk.Widgets.MediaSource.LocalPagePath(s.PageSource);
            var m = WallpaperManifest.LoadFor(index);
            return index == null || m == null ? "{}" : WallpaperManifest.ValuesJson(s, index, m);
        }

        private static DateTime _disksAt = DateTime.MinValue;
        private static object? _disks;
        private static object DisksSnapshot()
        {
            if (_disks != null && (DateTime.UtcNow - _disksAt).TotalSeconds < 15) return _disks;
            var list = new List<object>();
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    double total = d.TotalSize / 1048576.0, free = d.AvailableFreeSpace / 1048576.0;
                    list.Add(new { name = d.Name.TrimEnd('\\'), totalMb = Math.Round(total), freeMb = Math.Round(free), usedPercent = total > 0 ? Math.Round((total - free) / total * 100, 1) : 0 });
                }
            }
            catch (Exception) { }
            _disksAt = DateTime.UtcNow; return _disks = list;
        }

        public string GetSystemJson(bool gpu) => BuildSystemJson(gpu);
        public string GetAudioBandsJson() => BuildAudioJson();

        internal string BuildSystemJson() => BuildSystemJson(WantsGpu);
        internal string BuildSystemJson(bool wantGpu)
        {
            lock (SnapshotLock)
            {
                var now = Environment.TickCount64;
                var cached = SystemJsonCache[wantGpu ? 1 : 0];
                if (cached.Json != null && now - cached.At < 500) return cached.Json;
                string json = ReadSystemJson(wantGpu);
                SystemJsonCache[wantGpu ? 1 : 0] = (now, json);
                return json;
            }
        }

        private static readonly object SnapshotLock = new();
        private static readonly (long At, string? Json)[] SystemJsonCache = new (long, string?)[2];

        private static string ReadSystemJson(bool wantGpu)
        {
            var m = MotionDesk.Services.AdvancedSystemMonitorService.Instance.GetSnapshot();
            var power = System.Windows.Forms.SystemInformation.PowerStatus;
            object? gpu = null;
            if (wantGpu)
            {
                var g = MotionDesk.Services.GpuMonitorService.Instance.GetSnapshot();
                var all = MotionDesk.Services.GpuMonitorService.Instance.GetAllSnapshots();
                gpu = new { name = g.Name, load = g.LoadPercent, temperature = g.TemperatureC, memoryUsedMb = g.MemoryUsedMb,
                            all = all.Select(a => new { name = a.Name, load = a.LoadPercent, temperature = a.TemperatureC, memoryUsedMb = a.MemoryUsedMb }) };
            }
            double total = m.TotalMemoryMb, avail = m.AvailableMemoryMb;
            return JsonSerializer.Serialize(new
            {
                cpu = Math.Round(m.CpuPercent, 1),
                ramTotalMb = Math.Round(total), ramAvailableMb = Math.Round(avail),
                ramUsedPercent = total > 0 ? Math.Round((total - avail) / total * 100, 1) : 0,
                netDownKbps = Math.Round(m.NetworkDownKbps, 1), netUpKbps = Math.Round(m.NetworkUpKbps, 1),
                processes = m.ProcessCount,
                batteryPercent = power.BatteryLifePercent is >= 0 and <= 1 ? (int)Math.Round(power.BatteryLifePercent * 100) : -1,
                charging = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online,
                gpu,
                disks = DisksSnapshot(),
            });
        }

        internal string BuildAudioJson()
        {
            if (OwnerClosed) return "[]";
            try
            {
                _spectrum ??= new MotionDesk.Services.AudioSpectrumService(24);
                var bands = _spectrum.GetBands();
                for (int i = 0; i < _roundedAudioBands.Length; i++) _roundedAudioBands[i] = Math.Round(bands[i], 3);
                return JsonSerializer.Serialize(_roundedAudioBands);
            }
            catch (Exception) { return "[]"; }
        }

        public string GetPerformanceMode() => WallpaperHostEngine.EffectivePerformanceMode(WallpaperSettings.Load());

        public bool GetIsLightTheme()
        {
            var settings = WallpaperSettings.Load();
            return settings.ThemeMode switch
            {
                "Light" => true,
                "Dark" => false,
                _ => ThemeService.IsLightTheme(), // Follow / Custom βασίζονται στα Windows εκτός αν έχει επιλεγεί παλέτα ρητά
            };
        }

        // Επιστρέφει JSON με mode, palette name/χρώματα και τις ρυθμίσεις animation (ταχύτητα/glow/πάχος γραμμής).
        private static Dictionary<string, object> VerifiedSkylineEdits(WallpaperSettings settings)
        {
            var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in (settings.WeatherSkylineEdits ?? new()).Take(32))
            {
                var edit = pair.Value;
                if (edit == null || edit.Width != 512 || edit.Height is < 1 or > 512 || edit.Rows?.Count != 512) continue;
                if (edit.Rows.Any(row => row < 0 || row > edit.Height)) continue;
                var relative = pair.Key.Replace('\\', '/');
                if (!relative.StartsWith("scenes/", StringComparison.Ordinal) || relative.Contains("..", StringComparison.Ordinal)) continue;
                var full = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "widgets", "wallpaper", relative.Replace('/', Path.DirectorySeparatorChar)));
                try
                {
                    if (!File.Exists(full) || new FileInfo(full).Length > 40L * 1024 * 1024) continue;
                    using var input = File.OpenRead(full);
                    var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));
                    if (sha.Equals(edit.Sha256, StringComparison.OrdinalIgnoreCase))
                        result[relative] = new { width = edit.Width, height = edit.Height, rows = edit.Rows };
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            return result;
        }

        // The image spans two side-by-side monitors only. Each WebView renders
        // its own crop of one continuous virtual image, accounting for bezel gap.
        internal static object? PanoramaInfo(WallpaperSettings cfg, string? monitorName)
        {
            if (string.IsNullOrWhiteSpace(cfg.PanoramaFirstMonitor) ||
                string.IsNullOrWhiteSpace(cfg.PanoramaSecondMonitor) ||
                string.Equals(cfg.PanoramaFirstMonitor, cfg.PanoramaSecondMonitor, StringComparison.OrdinalIgnoreCase)) return null;
            var first = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == cfg.PanoramaFirstMonitor);
            var second = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == cfg.PanoramaSecondMonitor);
            if (first == null || second == null || monitorName == null ||
                !new[] { first.DeviceName, second.DeviceName }.Contains(monitorName, StringComparer.OrdinalIgnoreCase)) return null;
            // Only horizontally adjacent screens with no overlap or large gaps.
            var left = first.Bounds.Left < second.Bounds.Left ? first : second;
            var right = left == first ? second : first;
            if (Math.Abs(left.Bounds.Right - right.Bounds.Left) > 40) return null;
            int bezel = Math.Clamp(cfg.PanoramaBezelGapPx, 0, 400);
            int top = Math.Min(first.Bounds.Top, second.Bounds.Top);
            int bottom = Math.Max(first.Bounds.Bottom, second.Bounds.Bottom);
            int totalWidth = Math.Max(1, left.Bounds.Width + right.Bounds.Width + bezel);
            var current = string.Equals(monitorName, left.DeviceName, StringComparison.OrdinalIgnoreCase) ? left : right;
            int x = current == left ? 0 : left.Bounds.Width + bezel;
            return new { width = totalWidth, height = Math.Max(1, bottom - top),
                offsetX = x, offsetY = current.Bounds.Top - top, bezelPx = bezel };
        }

        // Only the existing built-in Tide scene may consume this optional local
        // motion texture. No user/remote URL or second playback owner.
        private static string StudioMotionUri(string mode)
        {
            if (mode != "Studio Tide") return "";
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "widgets", "wallpaper", "gallery", "motion", "tide.webm");
                MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
                if (!File.Exists(path) || new FileInfo(path).Length is <= 0 or > 100L * 1024 * 1024) return "";
                return new Uri(path).AbsoluteUri;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or UriFormatException) { return ""; }
        }

        public string GetWaveConfigJson()
        {
            var settings = WallpaperSettings.Load();
            bool light = GetIsLightTheme();
            var palette = WavePalettes.Resolve(settings.PaletteName, light);
            // "overlay-only": the animated wallpaper is off but the info overlay is on -> the window shows the normal Windows wallpaper
            string effectiveMode = WallpaperHostEngine.Instance.EffectiveMode(settings);
            string pageUri = effectiveMode == "Page" ? MediaSource.PageUri(settings.PageSource) : "";
            bool localPage = BrowserNavigationPolicy.IsLocalFile(pageUri);
            string localUri = localPage ? pageUri : "";
            if (!string.Equals(_localPageUri, localUri, StringComparison.Ordinal))
            {
                _localPageUri = localUri;
                SetSubscription(false, false, false);
            }
            ApiActive = localPage;
            _studioPointerAllowed = StudioWallpaperCatalog.Find(effectiveMode) != null && settings.StudioPointerStrength > 0;
            if (!_studioPointerAllowed) SetStudioPointerActive(false);
            long everyMs = settings.RotateEveryMinutes * 60_000L;
            long firstMs = everyMs;
            if (everyMs > 0 && settings.LastRotateUtc is { } last) firstMs = Math.Max(15_000, everyMs - (long)(DateTime.UtcNow - last).TotalMilliseconds);

            return JsonSerializer.Serialize(new
            {
                mode = effectiveMode,
                desk = effectiveMode is "Desktop" or "Video" or "Image" or "Page" ? DeskInfo() : null,
                infoFont = string.IsNullOrWhiteSpace(settings.InfoFont) ? "Segoe UI Light" : settings.InfoFont,
                waveStyle = settings.WaveStyle,
                studioPointerStrength = Math.Clamp(settings.StudioPointerStrength, 0, 100),
                studioMotionUri = StudioMotionUri(effectiveMode),
                athensPhase = settings.AthensPhase,
                perf = WallpaperHostEngine.PerfObject(_screenDeviceName, settings),
                pageUri,
                elements = settings.Elements.Where(e => e.Enabled).Select(e => new { id = e.Id, scale = Math.Clamp(e.Scale, 40, 250) }),
                elSide = settings.ElementsSide is "Right" or "Center" ? settings.ElementsSide : "Left",
                elClockTheme = settings.ElementsClockTheme,
                elBarColor = settings.ElementsBarColor,
                elVAlign = settings.ElementsVAlign is "Top" or "Bottom" ? settings.ElementsVAlign : "Center",
                elAccent = settings.ElementsAccent,
                elCard = settings.ElementsCard,
                elAuto = settings.ElementsAutoColor,
                pageLocal = ApiActive,
                rotateFirstMs = firstMs,
                imageUri = effectiveMode == "Image" ? MediaSource.ImageUri(settings.ImagePath) : "",
                imageFit = settings.ImageFit,
                panorama = PanoramaInfo(settings, _screenDeviceName),
                background = palette.Background,
                wave = palette.WaveColor,
                peak = palette.PeakColor,
                glow = palette.GlowColor,
                highlight = palette.HighlightColor,
                speed = settings.WaveSpeed,
                glowIntensity = settings.GlowIntensity,
                lineThickness = settings.LineThickness,
                performanceMode = WallpaperHostEngine.EffectivePerformanceMode(settings),
                audioEnabled = settings.AudioEnabled,
                autoMuted = WallpaperHostEngine.Instance.AutoMuted,
                audioVolume = settings.AudioVolume,
                audioBassGain = settings.AudioBassGain,
                audioMidGain = settings.AudioMidGain,
                audioTrebleGain = settings.AudioTrebleGain,
                weatherSim = settings.WeatherSimulation,
                timeSim = settings.TimeSimulation,
                weatherGlass = settings.WeatherGlass,
                signatureWeatherCard = settings.WeatherInfoCard && !SystemInformation.HighContrast,
                weatherSpatialMode = WallpaperSettings.NormalizeSpatialPreference(settings.WeatherSpatialMode),
                rainLandscapeIntensity = Math.Clamp(settings.RainLandscapeIntensity, 0, 200) / 100.0,
                rainGlassIntensity = Math.Clamp(settings.RainGlassIntensity, 0, 200) / 100.0,
                weatherPhotoFocusX = Math.Clamp(settings.WeatherPhotoFocusX, 0, 100) / 100.0,
                weatherSkylinePreview = settings.WeatherSkylinePreview,
                weatherSkyEdits = VerifiedSkylineEdits(settings),
                weatherLandmarks = settings.WeatherLandmarks,
                weatherLandmarkId = settings.WeatherLandmarkId,
                cityScenes = WallpaperSettings.IsWeatherMode(effectiveMode) ? LandmarkCatalog.Scenes.Select(city => new
                {
                    id = city.Id, name = city.Name, nameEn = city.NameEn, lat = city.Lat, lon = city.Lon,
                    terrain = city.Terrain, motif = city.Motif, file = city.File, lights = city.Lights, manualOnly = city.ManualOnly, skyMask = city.SkyMask
                }) : null,
                weatherLat = settings.WeatherLat,
                weatherLon = settings.WeatherLon,
                rotateMinutes = settings.RotateEveryMinutes,
                windSim = settings.WindSimulation,
                weatherInfo = settings.WeatherShowInfo && (WallpaperSettings.IsWeatherMode(effectiveMode) || effectiveMode == WallpaperSettings.AthensMode || settings.InfoOnAllModes)
                    && !(AppSettings.Peek().PresentationMonitorIds?.Any(id =>
                        id.Equals(_screenDeviceName, StringComparison.OrdinalIgnoreCase) ||
                        id.Equals(MonitorTopologyService.ForDevice(_screenDeviceName)?.Id, StringComparison.OrdinalIgnoreCase)) ?? false),
                infoX = Math.Clamp(settings.WeatherInfoX, 0, 100),
                infoY = Math.Clamp(settings.WeatherInfoY, 0, 100),
                infoScale = Math.Clamp(settings.WeatherInfoScale, 40, 250),
                fahrenheit = settings.WeatherFahrenheit,
                lang = MotionDesk.Services.LocalizationManager.CurrentLanguage,
                weatherCity = string.IsNullOrWhiteSpace(settings.WeatherCity) ? MotionDesk.Services.LocalizationManager.T("Wallpaper.WeatherLocationDefaultName") : settings.WeatherCity,
                condLabels = new Dictionary<string, string>
                {
                    ["Clear"] = MotionDesk.Services.LocalizationManager.T("Wallpaper.Sim.Clear"),
                    ["PartlyCloudy"] = MotionDesk.Services.LocalizationManager.T("Wallpaper.Sim.PartlyCloudy"),
                    ["Cloudy"] = MotionDesk.Services.LocalizationManager.T("Wallpaper.Sim.Cloudy"),
                    ["Drizzle"] = MotionDesk.Services.LocalizationManager.T("Wallpaper.Sim.Drizzle"),
                    ["Rain"] = MotionDesk.Services.LocalizationManager.T("Wallpaper.Sim.Rain"),
                    ["HeavyRain"] = MotionDesk.Services.LocalizationManager.T("Wallpaper.Sim.HeavyRain"),
                    ["Thunderstorm"] = MotionDesk.Services.LocalizationManager.T("Wallpaper.Sim.Thunderstorm"),
                    ["Snow"] = MotionDesk.Services.LocalizationManager.T("Wallpaper.Sim.Snow"),
                    ["Fog"] = MotionDesk.Services.LocalizationManager.T("Wallpaper.Sim.Fog")
                }
            });
        }

        // Current Windows wallpaper (polled by the "Desktop" mode so a slideshow / a changed wallpaper is picked up)
        public string GetDesktopWallpaperJson() => JsonSerializer.Serialize(DeskInfo());

        // lower-case keys on purpose: index.html reads d.uri / d.style / d.color (the record's PascalCase names did not match)
        private static object DeskInfo()
        {
            var i = MotionDesk.Services.DesktopWallpaperReader.Read();
            return new { uri = i.Uri, style = i.Style, color = i.Color, stamp = i.Stamp };
        }

        // Live weather for the "Weather" wallpaper mode (cached 10 min in WeatherService; the JS side polls every 10 min).
        public string GetWeatherJson()
        {
            var settings = WallpaperSettings.Load();
            return MotionDesk.Services.WeatherService.GetWallpaperWeatherCached(settings.WeatherLat, settings.WeatherLon);
        }

        // Starts a background refresh when the cached weather is missing or older than 10 minutes (returns immediately)
        public void RequestWeatherRefresh()
        {
            var settings = WallpaperSettings.Load();
            MotionDesk.Services.WeatherService.RequestWallpaperWeatherRefresh(settings.WeatherLat, settings.WeatherLon);
        }

        // The built-in Ancient Athens theme always uses Athens observations, not
        // the user's currently selected Weather city. The shared 10-minute cache
        // prevents unnecessary service requests and SSD writes.
        private const double AncientAthensLat = 37.9715;
        private const double AncientAthensLon = 23.7267;

        public string GetAncientAthensWeatherJson() =>
            MotionDesk.Services.WeatherService.GetWallpaperWeatherCached(AncientAthensLat, AncientAthensLon);

        public void RequestAncientAthensWeatherRefresh() =>
            MotionDesk.Services.WeatherService.RequestWallpaperWeatherRefresh(AncientAthensLat, AncientAthensLon);

        // Αν αυτή η οθόνη έχει "καρφιτσωμένο" δικό της βίντεο (ScreenVideoOverride), το
        // χρησιμοποιεί αντί για το κοινό playlist — έτσι υποστηρίζεται διαφορετικό βίντεο ανά
        // οθόνη χωρίς να χρειάζεται ξεχωριστό playlist/shuffle state ανά οθόνη.
        private string? PinnedVideoForThisScreen(WallpaperSettings settings)
        {
            if (_screenDeviceName != null && settings.ScreenVideoOverride.TryGetValue(_screenDeviceName, out var pinned) && File.Exists(pinned))
                return pinned;
            return null;
        }

        public string GetCurrentVideoUri()
        {
            var settings = WallpaperSettings.Load();
            if (WallpaperHostEngine.Instance.EffectiveMode(settings) != "Video") return string.Empty;

            string? path = PinnedVideoForThisScreen(settings) ?? settings.CurrentPlaylistFile();
            _lastServedSerial = settings.AdvanceSerial;
            return string.IsNullOrEmpty(path) ? string.Empty : new Uri(path).AbsoluteUri;
        }

        // Το κοινό playlist έχει ΕΝΑΝ δείκτη, αλλά υπάρχει ένα WallpaperBridge ανά οθόνη. Κάθε πραγματική προώθηση αυξάνει το AdvanceSerial·
        // μια οθόνη προχωράει το playlist ΜΟΝΟ αν είναι ακόμα στο serial που σέρβιρε η ίδια (αλλιώς άλλη οθόνη έχει ήδη προχωρήσει και
        // απλώς παίρνει το τρέχον). Έτσι δουλεύουν σωστά και οι επαναλήψεις ("παίξε κάθε βίντεο N φορές") που ΔΕΝ αλλάζουν αρχείο.
        private int _lastServedSerial = -1;

        // Καλείται από το JS όταν ένα βίντεο τελειώνει (advance), αποτυγχάνει να παιχτεί (skip) ή λήγει ο χρονιστής εναλλαγής.
        public string AdvanceVideo()
        {
            var settings = WallpaperSettings.Load();

            // Μια "καρφιτσωμένη" οθόνη δεν προχωράει ποτέ στο κοινό playlist — ξαναπαίζει το ίδιο βίντεο.
            var pinned = PinnedVideoForThisScreen(settings);
            if (pinned != null) return new Uri(pinned).AbsoluteUri;

            if (_lastServedSerial < 0 || settings.AdvanceSerial == _lastServedSerial)
            {
                settings.AdvancePlaylist();
                settings.AdvanceSerial++;
                settings.LastRotateUtc = DateTime.UtcNow;
                settings.Save();
            }
            _lastServedSerial = settings.AdvanceSerial;

            string? path = settings.CurrentPlaylistFile();
            return string.IsNullOrEmpty(path) ? string.Empty : new Uri(path).AbsoluteUri;
        }
    }

    public sealed class WavePalette
    {
        public string Name { get; set; } = string.Empty;
        public string Background { get; set; } = "#05070d";
        public string WaveColor { get; set; } = "#0b3d91";
        public string PeakColor { get; set; } = "#00d2ff";
        public string GlowColor { get; set; } = "#00e5ff";
        public string HighlightColor { get; set; } = "#ffffff";
    }

    // Προκαθορισμένες παλέτες, εμπνευσμένες από το Windows 11 "Bloom" wallpaper — ξεχωριστές
    // για Light και Dark θέμα, ώστε το "Follow Windows" να επιλέγει αυτόματα τη σωστή ομάδα.
    public static class WavePalettes
    {
        public static readonly WavePalette[] Light =
        {
            new() { Name = "Ice Blue / Cyan",  Background = "#eaf6ff", WaveColor = "#bfe4ff", PeakColor = "#3aa0ff", GlowColor = "#00d2ff", HighlightColor = "#ffffff" },
            new() { Name = "Aqua / Emerald",   Background = "#eafaf3", WaveColor = "#bdeedd", PeakColor = "#12b886", GlowColor = "#37e6b0", HighlightColor = "#ffffff" },
            new() { Name = "Pearl / Violet",   Background = "#f3eefc", WaveColor = "#ddc8f7", PeakColor = "#8a5cf6", GlowColor = "#c084fc", HighlightColor = "#ffffff" },
        };

        public static readonly WavePalette[] Dark =
        {
            new() { Name = "Windows Blue / Cyan", Background = "#050b18", WaveColor = "#0b3d91", PeakColor = "#00d2ff", GlowColor = "#00e5ff", HighlightColor = "#ffffff" },
            new() { Name = "Deep Blue / Purple",  Background = "#07081a", WaveColor = "#1c2a6b", PeakColor = "#7c5cff", GlowColor = "#b18cff", HighlightColor = "#ffffff" },
            new() { Name = "Cyan / Magenta",      Background = "#05100f", WaveColor = "#0a4d4a", PeakColor = "#ff3ec9", GlowColor = "#00f5d4", HighlightColor = "#ffffff" },
            new() { Name = "Indigo / Orange",     Background = "#080714", WaveColor = "#241a5e", PeakColor = "#ff9f43", GlowColor = "#ffcf86", HighlightColor = "#ffffff" },
            // Δύο νέες, "τεχνολογικές" παλέτες — ταιριάζουν ιδιαίτερα με το νέο στυλ TechGrid,
            // αλλά διαθέσιμες και στα Ribbons/Aurora αφού η παλέτα είναι ανεξάρτητη από το στυλ.
            new() { Name = "Matrix Green",        Background = "#020a05", WaveColor = "#0a3d1e", PeakColor = "#39ff6a", GlowColor = "#7dffb0", HighlightColor = "#ccffdd" },
            new() { Name = "Cyber Neon",          Background = "#0a0018", WaveColor = "#2a0a4d", PeakColor = "#ff2ec4", GlowColor = "#00e5ff", HighlightColor = "#ffffff" },
        };

        public static IEnumerable<string> AllNames => Light.Concat(Dark).Select(p => p.Name).Distinct();

        public static WavePalette Resolve(string name, bool light)
        {
            var group = light ? Light : Dark;
            return group.FirstOrDefault(p => p.Name == name) ?? group[0];
        }
    }

    public sealed class WallpaperScheduleRule
    {
        public bool Enabled { get; set; }
        public int StartMinutes { get; set; }      // minutes after local midnight
        public int EndMinutes { get; set; }        // exclusive; a window with End <= Start wraps past midnight
        public string Mode { get; set; } = "Waves";

        public bool Contains(int minutes) =>
            StartMinutes == EndMinutes ? true
            : StartMinutes < EndMinutes ? minutes >= StartMinutes && minutes < EndMinutes
            : minutes >= StartMinutes || minutes < EndMinutes;
    }

    public sealed class WallpaperElement
    {
        public string Id { get; set; } = "";
        public bool Enabled { get; set; }
        public int X { get; set; } = 50;          // centre, % of the screen
        public int Y { get; set; } = 50;
        public int Scale { get; set; } = 100;     // %

        public static readonly (string Id, int X, int Y)[] Catalog =
        {
            ("analog", 14, 22), ("cpu", 14, 52), ("ram", 14, 72), ("gpu", 14, 90), ("network", 86, 22), ("disks", 86, 50), ("battery", 86, 72),
        };
    }

    // Editor records normalized skyline rows for one exact image asset.  The file SHA-256
    // is checked by the host before forwarding the edit to WebView2.
    public sealed class WallpaperSkylineEdit
    {
        public string Sha256 { get; set; } = string.Empty;
        public int Width { get; set; } = 512;
        public int Height { get; set; }
        public List<int> Rows { get; set; } = new();
    }

    public sealed class WallpaperSettings
    {
        /// <summary>The catalog merged with what the user saved: every known element is present, in catalog order.</summary>
        public void EnsureElements()
        {
            var merged = new List<WallpaperElement>();
            foreach (var (id, x, y) in WallpaperElement.Catalog)
                merged.Add(Elements.FirstOrDefault(e => e.Id == id) ?? new WallpaperElement { Id = id, X = x, Y = y });
            Elements = merged;
        }

        public const string AthensMode = "Ancient Athens";
        public string AthensPhase { get; set; } = "Auto";

        public static bool IsWeatherMode(string? mode) => NormalizeMode(mode) == "Weather";

        public static string NormalizeMode(string? mode) => mode switch
        {
            "Weather 2" => "Weather",
            "Application" => "Desktop",
            "Waves" or "Particles" or "Weather" or AthensMode or "Video" or "Image" or "Page" or "Desktop" => mode,
            _ when StudioWallpaperCatalog.Find(mode) != null => mode!,
            _ => "Waves"
        };

        public string Mode { get; set; } = "Waves"; // "Waves" | "Video" | "Particles" | "Weather" | "Desktop" (the normal Windows wallpaper, so the info overlay works over it)
        // "Page" mode: a website (https://…), a YouTube link or a local .html file / folder with index.html. "Image" mode: a GIF / PNG / JPG file.
        public string PageSource { get; set; } = string.Empty;
        public string ImagePath { get; set; } = string.Empty;
        public string ImageFit { get; set; } = "Cover";   // Cover | Contain
        // #32/#33: explicit pair only; other displays stay independent.
        public string PanoramaFirstMonitor { get; set; } = string.Empty;
        public string PanoramaSecondMonitor { get; set; } = string.Empty;
        public int PanoramaBezelGapPx { get; set; } = 0; // extra image pixels hidden between the two screens (0..400)
        // Wallpaper elements: the widget pieces (clock, CPU, memory, ...) the user shows on top of ANY wallpaper mode, see wallpaper/elements.js.
        public List<WallpaperElement> Elements { get; set; } = new();
        public string ElementsAccent { get; set; } = "#00d2ff";
        public string ElementsClockTheme { get; set; } = "Classic";   // Classic | Minimal | Neon | Mono | Retro (same names as the desktop clock widget)
        public string ElementsBarColor { get; set; } = "";            // "" = same as the accent colour
        public bool ElementsCard { get; set; } = true;          // frosted card behind every element
        public bool ElementsAutoColor { get; set; } = true;     // without a card: the text turns dark / light with the colour of the wallpaper behind it
        public string ElementsSide { get; set; } = "Left";      // Left | Right: the elements are stacked in a column on that edge of the screen
        public string ElementsVAlign { get; set; } = "Center";  // Top | Center | Bottom
        public Dictionary<string, string> PageProperties { get; set; } = new();   // "<page>|<key>" -> value, see WallpaperManifest
        public DateTime? LastRotateUtc { get; set; }                               // when the playlist last advanced (the rotation timer survives restarts)
        // Only the built-in Studio scenes use this setting; legacy local page API unchanged.
        public int StudioPointerStrength { get; set; } = 50;
        public string WaveStyle { get; set; } = "Ribbons"; // "Ribbons" | "Aurora" — παραλλαγές ΜΕΣΑ στο Waves mode
        public string VideoPath { get; set; } = string.Empty; // legacy single-video field, kept for back-compat
        public List<string> VideoPaths { get; set; } = new();
        // Ζητήθηκε ρητά "να επιλέγει ο χρήστης 1 ή περισσότερα βίντεο για να αναπαράγονται" —
        // ένα βίντεο μπορεί να είναι ΦΟΡΤΩΜΕΝΟ στη βιβλιοθήκη (VideoPaths) χωρίς να συμμετέχει
        // στην ενεργή αναπαραγωγή/shuffle. Άδειο σύνολο = όλα ενεργά (προεπιλογή/παλιά συμπεριφορά).
        public HashSet<string> DisabledVideoPaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public bool Shuffle { get; set; } = false;
        public int CurrentVideoIndex { get; set; } = 0;
        // Shuffle "σακούλα": τα βίντεο που έχουν ήδη παιχτεί στον τρέχοντα κύκλο. Αποθηκεύεται στο JSON
        // (το WallpaperSettings φορτώνεται από την αρχή σε κάθε κλήση, άρα μνήμη μόνο σε πεδίο δεν αρκεί).
        public List<string> ShuffleHistory { get; set; } = new();

        // "Weather" mode: the scene follows the real time of day + live weather of this location (default: Athens, like the weather widget).
        public string WeatherCity { get; set; } = string.Empty;
        // Where the place name came from and the full hierarchy (shown in the settings); the online lookup is OPT-IN and runs only when "Use my location" is pressed.
        public string WeatherPlaceSource { get; set; } = string.Empty;
        public string WeatherPlaceDetail { get; set; } = string.Empty;
        public bool WeatherReverseGeocode { get; set; } = false;
        public double WeatherLat { get; set; } = 37.9838;
        public double WeatherLon { get; set; } = 23.7275;
        // Ζητήθηκε ρητά: αν ο χρήστης δεν έχει ορίσει ποτέ πόλη, ο καιρός δείχνει σιωπηλά τον
        // προεπιλεγμένο (Αθήνα) χωρίς καμία ένδειξη ότι δεν είναι η πραγματική του τοποθεσία —
        // ρωτάμε μία φορά, όχι σε κάθε επίσκεψη της σελίδας.
        public bool WeatherLocationPrompted { get; set; } = false;
        // "Auto" = live. Otherwise a fixed scene (handy for previews/offline): Clear|PartlyCloudy|Cloudy|Drizzle|Rain|HeavyRain|Thunderstorm|Snow|Fog
        public string WeatherSimulation { get; set; } = "Auto";
        // "Auto" = live. Otherwise Dawn|Day|Dusk|Night
        public string TimeSimulation { get; set; } = "Auto";
        // "Auto" = live wind. Otherwise Calm|LightBreeze|FreshBreeze|Strong|Gale (Beaufort 1/3/5/7/9) — drives waves and cloud speed
        public string WindSimulation { get; set; } = "Auto";
        public bool WeatherGlass { get; set; } = true;   // raindrops on a window pane while it rains
        // 2.5D = depth-separated sky parallax; 3D also adds GPU perspective weather particles.
        // Missing fields in old profiles retain their historical Off behavior.
        // Fresh profiles use Auto, resolved at runtime by the existing renderer.
        public string WeatherSpatialMode { get; set; } = "Off";
        internal static string NormalizeSpatialPreference(string? value) =>
            value is "Auto" or "2.5D" or "3D" ? value : "Off";
        internal static WallpaperSettings FreshDefaults(string performanceMode) =>
            new() { PerformanceMode = performanceMode, WeatherSpatialMode = "Auto" };
        public int RainLandscapeIntensity { get; set; } = 100; // 0..200 percent, independent of actual weather data
        public int RainGlassIntensity { get; set; } = 100;     // 0..200 percent; 0 disables window droplets
        public int WeatherPhotoFocusX { get; set; } = 50;     // 0..100, subject placement in portrait photo crop
        public bool WeatherSkylinePreview { get; set; } = false;
        public Dictionary<string, WallpaperSkylineEdit> WeatherSkylineEdits { get; set; } = new(StringComparer.OrdinalIgnoreCase); // temporary visualisation while adjusting a photo
        public string WeatherLandmarkId { get; set; } = "Auto";   // Auto (nearest to the weather location) | Off | a landmark id, independent of the location
        public bool WeatherLandmarks { get; set; } = true;   // the best-known landmark of the weather location on the horizon (landmarks.js)

        // Clock / date / temperature overlay of the Weather mode. Position is the CENTRE of the block, in % of the screen
        // (default: horizontally centred, in the upper third so it sits in the sky and not on the horizon/desktop icons).
        public bool WeatherShowInfo { get; set; } = true;
        public bool InfoOnAllModes { get; set; } = true;     // the overlay also appears over videos / Waves / Particles / the Windows wallpaper
        public string InfoFont { get; set; } = "Segoe UI Light";
        public int WeatherInfoX { get; set; } = 50;
        public int WeatherInfoY { get; set; } = 34;
        public int WeatherInfoScale { get; set; } = 100;  // % of the default size
        public bool WeatherFahrenheit { get; set; } = false;
        public bool WeatherInfoCard { get; set; } = false;   // show the clock/weather block as a glass card instead of plain letters (position/size sliders apply to both)

        // Playlist behaviour
        public bool IncludeSubfolders { get; set; } = false;   // "Add folder" also scans sub-folders
        public int RepeatPerVideo { get; set; } = 1;            // each video plays N times before the next one (1..10)
        public int RotateEveryMinutes { get; set; } = 0;        // 0 = switch when the video ends; N = switch every N minutes
        public int RepeatsDone { get; set; } = 0;               // internal: how many times the current video already repeated
        public int AdvanceSerial { get; set; } = 0;             // internal: incremented on every real advance (lets several screens share one playlist)

        // Time-of-day schedule: switch the wallpaper MODE automatically (e.g. calm waves in the morning, weather at night)
        public bool ScheduleEnabled { get; set; } = false;
        public List<WallpaperScheduleRule> Schedule { get; set; } = new();

        // Ήχος wallpaper video — ζητήθηκε ρητά, πραγματικό DSP (Web Audio API μέσα στο
        // wallpaper/index.html) πάνω στον ΔΙΚΟ ΜΑΣ ήχο του video wallpaper (όχι system-wide, βλ.
        // σχόλιο στο ShowAudioEnhancement για το γιατί system-wide δεν είναι εφικτό εδώ χωρίς
        // driver-level component). Προεπιλογή ΣΙΓΗ (AudioEnabled=false) — το wallpaper video ήταν
        // πάντα σιωπηλό μέχρι τώρα, δεν αλλάζουμε τη συμπεριφορά υπαρχόντων χρηστών χωρίς ρητή
        // ενεργοποίηση.
        public bool AudioEnabled { get; set; } = false;
        public double AudioVolume { get; set; } = 0.8;   // 0 - 1
        public double AudioBassGain { get; set; } = 0;   // dB, -12..+12
        public double AudioMidGain { get; set; } = 0;    // dB, -12..+12
        public double AudioTrebleGain { get; set; } = 0; // dB, -12..+12

        public string PerformanceMode { get; set; } = "Balanced";
        public string ThemeMode { get; set; } = "Follow"; // Follow | Light | Dark
        public string PaletteName { get; set; } = "Windows Blue / Cyan";
        public double WaveSpeed { get; set; } = 1.0;      // 0.3 - 2.0
        public double GlowIntensity { get; set; } = 1.0;  // 0 - 2.0
        public double LineThickness { get; set; } = 1.0;  // 0.5 - 2.0

        // Screen.DeviceName -> "καρφιτσωμένο" βίντεο σε ΜΙΑ συγκεκριμένη οθόνη, ανεξάρτητο από
        // το κοινό playlist/shuffle των υπόλοιπων — ζητήθηκε ρητά "διαφορετικό βίντεο ανά οθόνη".
        // Οθόνες χωρίς entry εδώ συνεχίζουν να μοιράζονται το κανονικό playlist.
        public Dictionary<string, string> ScreenVideoOverride { get; set; } = new();

        public static readonly string[] SupportedVideoExtensions =
        {
            ".mp4", ".m4v", ".webm", ".mov", ".ogv", ".ogg",
            ".avi", ".mkv", ".wmv", ".mpeg", ".mpg", ".m2ts", ".ts"
        };

        private static string ConfigPath => Path.Combine(AppPaths.AppDataFolder, "wallpaper.json");

        public static WallpaperSettings Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var loaded = JsonSerializer.Deserialize<WallpaperSettings>(MotionDesk.Services.AtomicFile.ReadAllText(ConfigPath));
                    if (loaded != null)
                    {
                        loaded.Mode = NormalizeMode(loaded.Mode);
                        loaded.WeatherSpatialMode = NormalizeSpatialPreference(loaded.WeatherSpatialMode);
                        loaded.Schedule ??= new();
                        loaded.Schedule.RemoveAll(rule => rule == null);
                        foreach (var rule in loaded.Schedule) rule.Mode = NormalizeMode(rule.Mode);
                        loaded.NormalizePlaylist();
                        loaded.MigrateLegacyVideoPath();
                        return loaded;
                    }
                }
            }
            // Confirmed crash: IOException (π.χ. το αρχείο κλειδωμένο στιγμιαία από άλλο write —
            // πραγματικό σενάριο, όχι μόνο σε δοκιμές: antivirus scan, OneDrive sync, ή απλά δύο
            // threads που διαβάζουν/γράφουν σχεδόν ταυτόχρονα, αφού το WallpaperSettings.Load()
            // καλείται συχνότατα σε όλη την εφαρμογή) ΔΕΝ πιανόταν εδώ, μόνο JsonException — μια
            // στιγμιαία κλειδωμένη ανάγνωση κατά την ΕΚΚΙΝΗΣΗ (μέσα στον constructor του
            // MainWindow, πριν καν ξεκινήσει το Application.Run) έριχνε unhandled exception που
            // τερμάτιζε ολόκληρη την εφαρμογή αμέσως. Fail-soft όπως και το AppSettings.Load().
            catch (JsonException) { }
            catch (IOException) { }

            // Never opt a damaged/unreadable existing profile into new effects.
            return File.Exists(ConfigPath) || File.Exists(ConfigPath + ".bak")
                ? new WallpaperSettings { PerformanceMode = AppSettings.Load().WallpaperPerformanceMode }
                : FreshDefaults(AppSettings.Load().WallpaperPerformanceMode);
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            MotionDesk.Services.AtomicFile.WriteAllText(ConfigPath, JsonSerializer.Serialize(this));
        }

        internal void NormalizePlaylist()
        {
            VideoPaths = (VideoPaths ?? new()).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            DisabledVideoPaths = new HashSet<string>((DisabledVideoPaths ?? new()).Where(p => !string.IsNullOrWhiteSpace(p)), StringComparer.OrdinalIgnoreCase);
            ShuffleHistory = (ShuffleHistory ?? new()).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            RepeatPerVideo = Math.Clamp(RepeatPerVideo, 1, 10);
            RepeatsDone = Math.Clamp(RepeatsDone, 0, RepeatPerVideo - 1);
        }

        private void MigrateLegacyVideoPath()
        {
            if (!string.IsNullOrEmpty(VideoPath) && !VideoPaths.Contains(VideoPath, StringComparer.OrdinalIgnoreCase))
            {
                VideoPaths.Insert(0, VideoPath);
            }
        }

        internal List<string> PlayableVideos()
        {
            var disabled = new HashSet<string>(DisabledVideoPaths ?? new(), StringComparer.OrdinalIgnoreCase);
            return (VideoPaths ?? new()).Where(p => File.Exists(p) && !disabled.Contains(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public string? CurrentPlaylistFile()
        {
            var playable = PlayableVideos();
            if (playable.Count == 0) return null;

            if (CurrentVideoIndex < 0 || CurrentVideoIndex >= playable.Count) CurrentVideoIndex = 0;
            return playable[CurrentVideoIndex];
        }

        public void SetVideoEnabled(string path, bool enabled)
        {
            var current = CurrentPlaylistFile();
            DisabledVideoPaths = new HashSet<string>(DisabledVideoPaths ?? new(), StringComparer.OrdinalIgnoreCase);
            if (enabled) DisabledVideoPaths.Remove(path);
            else DisabledVideoPaths.Add(path);
            KeepCurrentVideo(current);
        }

        // Ενεργοποίηση/απενεργοποίηση ΟΛΩΝ των βίντεο της βιβλιοθήκης με μία κίνηση.
        public void SetAllVideosEnabled(bool enabled)
        {
            var current = CurrentPlaylistFile();
            if (enabled) DisabledVideoPaths.Clear();
            else foreach (var p in VideoPaths) DisabledVideoPaths.Add(p);
            KeepCurrentVideo(current);
        }

        // Ο δείκτης CurrentVideoIndex αναφέρεται στη λίστα των ΕΝΕΡΓΩΝ βίντεο: όταν αυτή αλλάζει (checkbox/αφαίρεση)
        // οι θέσεις μετακινούνται και το τρέχον βίντεο άλλαζε "μόνο του". Ξαναδείχνουμε το ίδιο αρχείο αν παραμένει ενεργό.
        public void KeepCurrentVideo(string? current)
        {
            var playable = PlayableVideos();
            var idx = current == null ? -1 : playable.FindIndex(p => string.Equals(p, current, StringComparison.OrdinalIgnoreCase));
            CurrentVideoIndex = idx >= 0 ? idx : 0;
            if (idx < 0) RepeatsDone = 0;
        }

        /// <summary>2.6.0: one step BACK in the playlist (the "Previous" button). Keeps the shuffle history consistent and resets the repeat counter.</summary>
        public void PreviousInPlaylist()
        {
            var playable = PlayableVideos();
            if (playable.Count == 0) { CurrentVideoIndex = 0; return; }
            RepeatsDone = 0;
            ShuffleHistory.Clear();
            if (CurrentVideoIndex < 0 || CurrentVideoIndex >= playable.Count) CurrentVideoIndex = 0;
            CurrentVideoIndex = (CurrentVideoIndex + playable.Count - 1) % playable.Count;
        }

        public void AdvancePlaylist()
        {
            var playable = PlayableVideos();
            if (playable.Count == 0) { CurrentVideoIndex = 0; ShuffleHistory.Clear(); RepeatsDone = 0; return; }

            if (CurrentVideoIndex < 0 || CurrentVideoIndex >= playable.Count) { CurrentVideoIndex = 0; RepeatsDone = 0; }
            // "Play each video N times": stay on the same file until the repeat counter is used up
            int repeat = Math.Clamp(RepeatPerVideo, 1, 10);
            if (RepeatsDone >= 0 && RepeatsDone < repeat - 1) { RepeatsDone++; return; }
            RepeatsDone = 0;

            if (Shuffle && playable.Count > 1)
            {
                // Τυχαία σειρά ΧΩΡΙΣ επανάληψη μέσα στον κύκλο: παίζουν όλα τα ενεργά βίντεο μία φορά πριν ξαναπαίξει κάποιο
                // (πριν: καθαρά τυχαία επιλογή με επανάληψη, κάποια βίντεο μπορούσαν να παίζουν συνέχεια και άλλα σχεδόν ποτέ).
                var current = CurrentPlaylistFile();
                if (current != null && !ShuffleHistory.Contains(current, StringComparer.OrdinalIgnoreCase)) ShuffleHistory.Add(current);
                var candidates = playable.Where(p => !ShuffleHistory.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList();
                if (candidates.Count == 0)
                {
                    ShuffleHistory.Clear();
                    if (current != null) ShuffleHistory.Add(current);
                    candidates = playable.Where(p => !string.Equals(p, current, StringComparison.OrdinalIgnoreCase)).ToList();
                }
                var pick = candidates[Random.Shared.Next(candidates.Count)];
                CurrentVideoIndex = playable.IndexOf(pick);
            }
            else
            {
                ShuffleHistory.Clear();
                CurrentVideoIndex = (CurrentVideoIndex + 1) % playable.Count;
            }
        }

        public void AddVideoFiles(IEnumerable<string> paths)
        {
            foreach (var p in paths)
            {
                if (!string.IsNullOrWhiteSpace(p) && SupportedVideoExtensions.Contains(Path.GetExtension(p).ToLowerInvariant()) && !VideoPaths.Contains(p, StringComparer.OrdinalIgnoreCase))
                    VideoPaths.Add(p);
            }
        }

        public int RemoveMissingVideos()
        {
            var current = CurrentPlaylistFile();
            int removed = VideoPaths.RemoveAll(p => !File.Exists(p));
            DisabledVideoPaths.RemoveWhere(p => !File.Exists(p));
            ShuffleHistory.RemoveAll(p => !File.Exists(p));
            if (removed > 0) KeepCurrentVideo(current);
            return removed;
        }

        public int AddVideoFolder(string folderPath)
        {
            if (!Directory.Exists(folderPath)) return 0;

            var found = Directory.EnumerateFiles(folderPath, "*.*", IncludeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                .Where(f => SupportedVideoExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .ToList();

            int before = VideoPaths.Count;
            AddVideoFiles(found);
            return VideoPaths.Count - before;
        }
    }

    // Ζωντανή επιφάνεια εργασίας πίσω από τα εικονίδια: είτε ένα βίντεο (ή playlist βίντεο)
    // είτε τα procedural, theme-aware "Opsis Waves" — ένα ΚΑΙ ΜΟΝΟ engine (WebView2/Canvas)
    // χειρίζεται και τις δύο περιπτώσεις, ώστε να μην υπάρχουν πολλαπλά ασύνδετα rendering paths.
    public sealed class WallpaperWindow : Form
    {
        private WebView2? _webView;
        private WallpaperBridge? _bridge;
        private bool _initializing;
        private bool _retiring;
        private System.Windows.Forms.Timer? _reattachTimer;
        private System.Windows.Forms.Timer? _settleTimer;
        private int _settleAttemptsLeft;
        private bool _attachInFlight;
        private IntPtr _verifiedParent;
        private bool CanAttach => !_retiring && !IsDisposed && !Disposing && AllowReveal;
        private bool OwnsVerifiedParent => IsHandleCreated &&
            WallpaperInterop.IsAttachedTo(Handle, _verifiedParent);
        internal bool NeedsDesktopRebuild => WallpaperPlacementPolicy.NeedsHostRebuild(
            IsDisposed, IsAttached, _attachInFlight, !IsDisposed && OwnsVerifiedParent);

        public Screen TargetScreen { get; }
        // True μόλις το SetParent προς το WorkerW πετύχει έστω μία φορά — από εκεί και πέρα ένα
        // Show()/Hide() δεν το ξανα-βγάζει μπροστά από τα εικονίδια (το SetParent είναι μόνιμο),
        // οπότε ο caller (WallpaperHostEngine.Enable) μπορεί να το ξανα-δείξει απευθείας χωρίς να
        // περάσει ξανά από όλο το attach dance.
        public bool IsAttached { get; private set; }

        // The window is attached behind the icons while still HIDDEN; it is shown only when the page reports its first frame (or after a
        // 4 s safety timeout) — otherwise the black form background flashes over the user's wallpaper while WebView2 starts.
        private bool _contentReady;
        private bool _wantShow;
        private int _readyRetries;
        private int _navigationGeneration;
        private bool _readyRefreshInFlight;
        public event Action? Revealed;      // raised when the window has been shown (the engine then retires the windows it replaces)
        private System.Windows.Forms.Timer? _revealTimeout;

        // Σηκώνει ΜΑΖΙ, στο ίδιο tick, το Form (Show) ΚΑΙ το ίδιο το WebView2 control
        // (Visible=true — είχε μείνει σκόπιμα false από το InitializeWebViewAsync). Ο στόχος είναι
        // να μην υπάρχει καθόλου χρονικό παράθυρο όπου ο parent είναι ορατός αλλά το WebView2
        // περιεχόμενο ακόμη όχι (αυτό ακριβώς παρατηρήθηκε ως μαύρο flash στην πρώτη εμφάνιση του
        // animated wallpaper) — σε συνδυασμό με το ότι BackColor/DefaultBackgroundColor είναι πλέον
        // ταυτόσημα με το πραγματικό CSS background της σελίδας (#05070d, όχι καθαρό μαύρο), ώστε
        // ακόμη κι αν ένα frame του parent προλάβει να ζωγραφιστεί πριν «κολλήσει» το WebView2 από
        // πάνω, να είναι οπτικά αδιάκριτο από το πραγματικό σκοτεινό σκηνικό αντί για έντονο μαύρο.
        private void ShowRevealed()
        {
            if (!CanAttach || !IsAttached || !OwnsVerifiedParent)
            {
                if (CanAttach) InvalidateAttachmentAndRetry();
                return;
            }
            if (!_contentReady) return;
            if (_webView != null) _webView.Visible = true;
            Show();
            KeepBehindIcons();
            Revealed?.Invoke();
        }

        /// <summary>Όσο είναι false (wallpaper ΑΠΕΝΕΡΓΟΠΟΙΗΜΕΝΟ) το παράθυρο ΔΕΝ εμφανίζεται ποτέ, ακόμη κι αν ένα attach που ήταν σε εξέλιξη τελειώσει αργότερα.</summary>
        public bool AllowReveal { get; set; } = true;

        /// <summary>Άμεση απόκρυψη + ακύρωση εκκρεμούς εμφάνισης/επανάληψης attach (Disable).</summary>
        public void HideAndCancelReveal()
        {
            AllowReveal = false;
            _wantShow = false;
            _revealTimeout?.Stop();
            _reattachTimer?.Stop();
            StopSettleRecheck();
            if (!IsDisposed && Visible) Hide();
        }

        private void RevealWhenReady()
        {
            if (!CanAttach) { _wantShow = false; return; }
            if (!IsAttached || !OwnsVerifiedParent) { InvalidateAttachmentAndRetry(); return; }
            if (Visible) { KeepBehindIcons(); return; }     // never BringToFront: as a child of the desktop it would cover the icons
            if (_contentReady) { ShowRevealed(); return; }
            if (!_wantShow) _readyRetries = 0;
            _wantShow = true;
            if (_revealTimeout == null)
            {
                _revealTimeout = new System.Windows.Forms.Timer { Interval = 4000 };
                _revealTimeout.Tick += (_, _) =>
                {
                    _revealTimeout?.Stop();
                    if (!_wantShow || !CanAttach || Visible) return;
                    if (!IsAttached || !OwnsVerifiedParent) { InvalidateAttachmentAndRetry(); return; }
                    if (_contentReady) { _wantShow = false; ShowRevealed(); return; }
                    // A non-null browser object does not prove that the local scene has drawn.
                    // Keep the native desktop or previous verified generation visible.
                    if (_readyRetries >= 3)
                    {
                        MotionDesk.Services.AttachLog.Write($"[{TargetScreen.DeviceName}] first-frame budget exhausted; native fallback retained");
                        return;
                    }
                    _readyRetries++;
                    if (_webView?.CoreWebView2 == null)
                    {
                        if (!_initializing) _ = InitializeWebViewAsync();
                    }
                    else if (!_readyRefreshInFlight) _ = RequestReadyRefreshAsync();
                    _revealTimeout?.Start();
                };
            }
            _revealTimeout.Stop(); _revealTimeout.Start();
        }

        private async Task RequestReadyRefreshAsync()
        {
            _readyRefreshInFlight = true;
            try { await RefreshWebViewAsync(); }
            finally { _readyRefreshInFlight = false; }
        }

        private void MarkContentReady()
        {
            _contentReady = true;
            if (!AllowReveal) { _wantShow = false; return; }
            if (_wantShow && !IsDisposed && !Visible) { _wantShow = false; _revealTimeout?.Stop(); ShowRevealed(); }
        }

        public WallpaperWindow(Screen targetScreen)
        {
            TargetScreen = targetScreen;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            Bounds = targetScreen.Bounds;
            // Ταυτόσημο με το CSS background του index.html (#05070d), όχι καθαρό μαύρο — βλ. σχόλιο
            // στο ShowRevealed.
            BackColor = Color.FromArgb(5, 7, 13);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // WS_EX_LAYERED εδώ (στο CreateParams, όχι αργότερα μέσω SetWindowLongPtr) —
                // επιβεβαιωμένο σε δύο ανεξάρτητα, ενεργά open-source projects που κάνουν
                // ακριβώς την ίδια δουλειά με τον ίδιο μηχανισμό μας (WebView2 + WorkerW):
                // rocksdanister/lively ("Note: Godot fails to apply WS_EX_LAYERED if attached
                // after SetParent") και bbabcock1990/tool-animated-wallpapers ("WS_EX_LAYERED
                // is required so DWM composites the window correctly when hosted under the
                // desktop icons on the raised desktop, otherwise it renders solid black").
                // Ισχύει σε ΚΑΘΕ διάταξη desktop (όχι μόνο raised) — ακίνδυνο no-op όταν δεν
                // χρειάζεται, μαζί με SetLayeredWindowAttributes(alpha=255) πριν το SetParent.
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_LAYERED;
                return cp;
            }
        }

        // ΚΡΙΣΙΜΟ: η προηγούμενη εκδοχή έκανε Show() πρώτα και ξεκινούσε το attach ΜΕΣΑ στο
        // OnShown — δηλαδή το παράθυρο γινόταν ορατό ως κανονικό, πλήρους-οθόνης, ΜΠΡΟΣΤΑ από
        // την επιφάνεια εργασίας για όσο διαρκούσε το (πλέον ασύγχρονο) attach, πριν καν προλάβει
        // να μπει πίσω από τα εικονίδια. Αυτό ακριβώς ήταν το bug "συμπεριφέρεται σαν προστασία
        // οθόνης / μαύρη οθόνη που αναβοσβήνει πριν φανεί η επιφάνεια εργασίας" — ένα regression
        // από το προηγούμενο πέρασμα (η ασύγχρονη εκδοχή έλυσε το πάγωμα του UI thread, αλλά
        // άνοιξε αυτό το ορατό "flash"). Διόρθωση: ΠΟΤΕ Show()/Visible=true πριν επιβεβαιωθεί ότι
        // το SetParent πέτυχε — το BeginAttach() παρακάτω ξεκινά μόνο το attach (η πρόσβαση στο
        // Handle αναγκάζει τη δημιουργία του native handle χωρίς να κάνει το Form ορατό), και το
        // TryAttachAsync είναι το ΜΟΝΟ σημείο που καλεί Show(), αφού πρώτα έχει ήδη γίνει
        // SendToBack πίσω από τα εικονίδια.
        private void KeepBehindIcons() => WallpaperInterop.KeepBehindIcons(Handle);
        public void EnsureBehindIcons() { if (!IsDisposed && IsHandleCreated) KeepBehindIcons(); }

        public void BeginAttach() => _ = TryAttachAsync();

        internal void ResumeReveal()
        {
            if (!CanAttach) return;
            if (IsAttached && OwnsVerifiedParent) RevealWhenReady();
            else BeginAttach();
        }

        private void ScheduleAttachRetry()
        {
            if (!CanAttach) return;
            _reattachTimer ??= new System.Windows.Forms.Timer { Interval = 1000 };
            _reattachTimer.Tick -= ReattachTick;
            _reattachTimer.Tick += ReattachTick;
            _reattachTimer.Start();
        }

        private void StopSettleRecheck()
        {
            var timer = _settleTimer;
            _settleTimer = null;
            if (timer != null) { timer.Stop(); timer.Dispose(); }
        }

        private void InvalidateAttachmentAndRetry()
        {
            IsAttached = false;
            _verifiedParent = IntPtr.Zero;
            _wantShow = false;
            _revealTimeout?.Stop();
            StopSettleRecheck();
            if (!IsDisposed && Visible) Hide();
            ScheduleAttachRetry();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!_initializing) _ = InitializeWebViewAsync();
        }

        // Αν το SetParent αποτύχει (π.χ. η Explorer μόλις επανεκκινήθηκε και δεν έχει ακόμη
        // φτιάξει το WorkerW), ΔΕΝ αφήνουμε το μαύρο, πλήρους-οθόνης wallpaper window ως κανονικό
        // top-level παράθυρο -> θα έκρυβε ΟΛΑ τα εικονίδια της επιφάνειας εργασίας (αυτό ήταν το
        // αναφερόμενο bug). Το κρατάμε ΑΟΡΑΤΟ (ποτέ δεν έγινε Show() ακόμη) μέχρι να πετύχει το
        // attach, με retry κάθε δευτερόλεπτο.
        //
        // Παλαιότερο bug fix (παραμένει): το WallpaperInterop.AttachToDesktop περιέχει ένα retry
        // loop με SendMessageTimeout(...,1000ms) × έως 8 προσπάθειες + Thread.Sleep — δηλαδή μέχρι
        // και ~8.5 δευτερόλεπτα blocking στην ΠΡΩΤΗ ενεργοποίηση wallpaper μιας συνεδρίας.
        // Τρέχει σε background thread (Task.Run) — τα Win32 calls δεν έχουν thread-affinity
        // περιορισμό (λειτουργούν πάνω σε HWNDs, όχι σε managed Controls).
        private async Task TryAttachAsync()
        {
            if (!CanAttach || _attachInFlight) return;
            _reattachTimer?.Stop();
            StopSettleRecheck();
            _attachInFlight = true;
            IntPtr handle = IntPtr.Zero;
            bool attached = false;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                handle = Handle;
                Rectangle bounds = TargetScreen.Bounds;
                attached = await Task.Run(() => WallpaperInterop.AttachToDesktop(handle, bounds));
            }
            catch (Exception ex) { MotionDesk.Services.RotatingLogger.WriteException("Wallpaper attach", ex); }
            finally { _attachInFlight = false; }

            if (!CanAttach) return;
            _verifiedParent = attached && IsHandleCreated && Handle == handle
                ? WallpaperInterop.ReadLiveParent(handle) : IntPtr.Zero;
            IsAttached = _verifiedParent != IntPtr.Zero;
            MotionDesk.Services.AttachLog.Write($"[{TargetScreen.DeviceName}] attach {(IsAttached ? "OK" : "FAILED (retrying every 1s)")} in {sw.ElapsedMilliseconds} ms");
            if (!IsAttached) { InvalidateAttachmentAndRetry(); return; }
            RevealWhenReady();
            if (IsAttached && CanAttach) BeginSettleRecheck();
        }

        // Retain the existing finite settle budget. A failed readback invalidates the
        // attachment instead of leaving a stale success flag or revealing an unsafe window.
        private void BeginSettleRecheck()
        {
            StopSettleRecheck();
            _settleAttemptsLeft = 14;
            var timer = new System.Windows.Forms.Timer { Interval = 1500 };
            _settleTimer = timer;
            timer.Tick += async (_, _) =>
            {
                if (!ReferenceEquals(_settleTimer, timer)) return;
                if (!CanAttach) { StopSettleRecheck(); return; }
                if (_attachInFlight) return;
                timer.Stop();
                if (_settleAttemptsLeft <= 0) { StopSettleRecheck(); return; }
                int attempt = 14 - --_settleAttemptsLeft;
                _attachInFlight = true;
                IntPtr handle = IntPtr.Zero;
                bool ok = false;
                try
                {
                    handle = Handle;
                    Rectangle bounds = TargetScreen.Bounds;
                    ok = await Task.Run(() => WallpaperInterop.AttachToDesktop(handle, bounds));
                }
                catch (Exception ex) { MotionDesk.Services.RotatingLogger.WriteException("Wallpaper settle re-check", ex); }
                finally { _attachInFlight = false; }
                if (!CanAttach || !ReferenceEquals(_settleTimer, timer)) return;
                _verifiedParent = ok && IsHandleCreated && Handle == handle
                    ? WallpaperInterop.ReadLiveParent(handle) : IntPtr.Zero;
                IsAttached = _verifiedParent != IntPtr.Zero;
                MotionDesk.Services.AttachLog.Write($"[{TargetScreen.DeviceName}] settle re-check ({attempt}/14) {(IsAttached ? "OK" : "FAILED")}");
                if (!IsAttached) { InvalidateAttachmentAndRetry(); return; }
                KeepBehindIcons();
                if (_settleAttemptsLeft > 0) timer.Start();
                else StopSettleRecheck();
            };
            timer.Start();
        }

        private async void ReattachTick(object? sender, EventArgs e)
        {
            _reattachTimer?.Stop();
            await TryAttachAsync();
        }

        public Task RefreshAsync() => RefreshWebViewAsync();

        // Ακριβές "στιγμιότυπο" του ΠΡΑΓΜΑΤΙΚΑ αποδομένου wallpaper (waves/video + το overlay
        // ρολογιού κ.λπ.) για χρήση ως εικόνα οθόνης κλειδώματος — όχι ξαναζωγραφισμένο αντίγραφο,
        // αλλά literal screenshot του WebView2 μέσω της επίσημης CapturePreview API.
#if SIGNATURE_COMPOSITION_PREVIEW
        private Bitmap? _signatureFrame;
        private bool _signatureCaptureBusy;
        private long _signatureNextCapture;
        private long _signatureEpoch;
        private long _signatureFrameAt;
        private bool _signatureNavigationReady;
        private Rectangle _signatureScreen;
        private void InvalidateSignatureFrame()
        {
            unchecked { _signatureEpoch++; }
            _signatureFrame?.Dispose(); _signatureFrame=null;
            _signatureFrameAt=0; _signatureScreen=Rectangle.Empty;
        }

        private bool CanCaptureSignature(Rectangle screen) => !_retiring && !IsDisposed && !Disposing && Visible && !_paused &&
            _signatureNavigationReady && TargetScreen.Bounds==screen && !AppActivity.IsPausedFor(TargetScreen) &&
            GlassService.Enabled && !AppSettings.Peek().Glass.ReducedEffects;

        // One bounded in-memory image per wallpaper window, never a desktop screenshot.
        // Called on the wallpaper UI thread. Capture is demand-driven and rate-limited.
        internal async Task<Bitmap?> CaptureSignatureCropAsync(Rectangle desktopBounds)
        {
            var screen = TargetScreen.Bounds;
            if (!screen.Contains(desktopBounds) || desktopBounds.Width < 1 || desktopBounds.Height < 1) return null;
            if (!CanCaptureSignature(screen)) { InvalidateSignatureFrame(); return null; }
            long now = Environment.TickCount64;
            if (!_signatureCaptureBusy && now >= _signatureNextCapture && _webView?.CoreWebView2 is { } core &&
                screen.Width <= 4096 && screen.Height <= 4096 && (long)screen.Width * screen.Height <= 8388608)
            {
                _signatureCaptureBusy = true;
                var epoch=_signatureEpoch;
                var view=_webView;
                int interval = GlassService.Level == GlassLevel.Full && GlassPaneBinder.SignatureDiagnostics?.AdaptiveTier == Opsis.UI.GlassTier.High ? 500 : 2000;
                _signatureNextCapture = now + interval;
                var captureWatch = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    using var stream = new MemoryStream();
                    await core.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, stream);
                    if (epoch!=_signatureEpoch || !ReferenceEquals(_webView,view) || !CanCaptureSignature(screen) || stream.Length > 48L * 1024 * 1024) return null;
                    stream.Position = 0;
                    using var decoded = Image.FromStream(stream);
                    double fit = Math.Min(1d, 1280d / Math.Max(decoded.Width, decoded.Height));
                    var next = new Bitmap(Math.Max(1,(int)(decoded.Width*fit)), Math.Max(1,(int)(decoded.Height*fit)));
                    try { using var g = Graphics.FromImage(next); g.DrawImage(decoded, 0, 0, next.Width, next.Height); }
                    catch { next.Dispose(); throw; }
                    _signatureFrame?.Dispose();
                    _signatureFrame = next; _signatureFrameAt=Environment.TickCount64; _signatureScreen=screen;
                }
                catch (Exception) { InvalidateSignatureFrame(); }
                finally { _signatureCaptureBusy = false; _signatureNextCapture = Math.Max(_signatureNextCapture, Environment.TickCount64 + Math.Clamp(captureWatch.ElapsedMilliseconds * 3, 100, 4000)); }
            }
            if (!CanCaptureSignature(screen)) { InvalidateSignatureFrame(); return null; }
            // Another pane may ask while the first capture is still running.
            // A cache miss or expired cached image must not cancel that capture.
            if (_signatureFrame is not { } frame || _signatureScreen!=screen || Environment.TickCount64-_signatureFrameAt>5000) return null;
            var source = new RectangleF(
                (desktopBounds.X-screen.X) * frame.Width/(float)screen.Width,
                (desktopBounds.Y-screen.Y) * frame.Height/(float)screen.Height,
                desktopBounds.Width * frame.Width/(float)screen.Width,
                desktopBounds.Height * frame.Height/(float)screen.Height);
            double scale = Math.Min(1d, 1024d / Math.Max(desktopBounds.Width, desktopBounds.Height));
            var crop = new Bitmap(Math.Max(1,(int)(desktopBounds.Width*scale)), Math.Max(1,(int)(desktopBounds.Height*scale)));
            try
            {
                using var g = Graphics.FromImage(crop);
                g.DrawImage(frame, new RectangleF(0,0,crop.Width,crop.Height), source, GraphicsUnit.Pixel);
                return crop;
            }
            catch { crop.Dispose(); return null; }
        }
#endif
        public async Task<bool> CapturePngAsync(string filePath, Func<bool>? canCommit = null)
        {
            var webView = _webView;
            if (_retiring || webView == null || IsDisposed || Disposing) return false;
            Microsoft.Web.WebView2.Core.CoreWebView2? core = null;
            try
            {
                core = webView.CoreWebView2;
                if (core == null) return false;
                // Η πραγματική οθόνη κλειδώματος των Windows δείχνει ήδη τη δική της ώρα/ημερομηνία —
                // το ενσωματωμένο overlay ώρας/καιρού του wallpaper (#wxInfo) θα το διπλασίαζε στο
                // στιγμιότυπο. Κρύβεται ΜΟΝΟ για τη λήψη και ξαναεμφανίζεται αμέσως μετά μέσω της
                // ίδιας της λογικής της σελίδας (updateWeatherInfo), ώστε να μην αλλάξει τίποτα στο
                // ζωντανό wallpaper που βλέπει ο χρήστης.
                try { await core.ExecuteScriptAsync("(function(){var e=document.getElementById('wxInfo'); if(e) e.style.display='none';})();"); } catch (Exception) { }

                await using var stream = new MemoryStream();
                await core.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, stream);
                return await PublishSnapshotAsync(stream, filePath, () =>
                    !IsDisposed && !Disposing && ReferenceEquals(_webView, webView) && (canCommit?.Invoke() ?? true));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Wallpaper CapturePngAsync failed: {ex}");
                return false;
            }
            finally
            {
                try
                {
                    if (core != null && !_retiring && !IsDisposed && !Disposing && ReferenceEquals(_webView, webView))
                        await core.ExecuteScriptAsync("if (typeof updateWeatherInfo === 'function') updateWeatherInfo();");
                }
                catch (Exception) { }
            }
        }

        // Do not truncate the current lock-screen image before a capture succeeds.
        // Compare equal bytes without allocating a second full-size image.
        internal static async Task<bool> PublishSnapshotAsync(MemoryStream image, string path, Func<bool> canCommit)
        {
            if (image.Length == 0 || !canCommit()) return false;
            if (image.TryGetBuffer(out var bytes) && File.Exists(path))
            {
                try
                {
                    await using var existing = new FileStream(path, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete, 65536, useAsync: true);
                    if (existing.Length == image.Length)
                    {
                        var buffer = new byte[65536];
                        int offset = 0;
                        bool same = true;
                        while (offset < bytes.Count)
                        {
                            int read = await existing.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, bytes.Count - offset)));
                            if (read == 0 || !buffer.AsSpan(0, read).SequenceEqual(bytes.AsSpan(offset, read)))
                            { same = false; break; }
                            offset += read;
                        }
                        if (same) return canCommit();
                    }
                }
                catch (IOException) { /* atomic publication below reports actual failure */ }
            }
            if (!canCommit()) return false;
            string staged = path + "." + Guid.NewGuid().ToString("N") + ".capture";
            try
            {
                image.Position = 0;
                await using (var file = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true))
                {
                    await image.CopyToAsync(file);
                    await file.FlushAsync();
                }
                if (!canCommit()) return false;
                File.Move(staged, path, overwrite: true);
                return true;
            }
            finally
            {
                try { File.Delete(staged); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        // Αυτόματη παύση όταν μια άλλη εφαρμογή είναι πλήρους οθόνης (ζητήθηκε ρητά στο
        // roadmap) — καθαρά εξοικονόμηση CPU/μπαταρίας, αφού το wallpaper έτσι κι αλλιώς δεν
        // είναι ορατό πίσω από ένα fullscreen παράθυρο.
        private bool _paused;
        private System.Windows.Forms.Timer? _apiTimer;
        private int _apiTick;
        private bool _apiBusy;
        private void UpdateApiTimers()
        {
            SetApiPump(!_paused && Visible && _bridge?.ApiActive == true);
            UpdatePointerTimer();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
#if SIGNATURE_COMPOSITION_PREVIEW
            if(!Visible) InvalidateSignatureFrame();
#endif
            UpdateApiTimers();
        }

        private void SetApiPump(bool on)
        {
            if (IsDisposed) return;
            if (!on || _bridge?.WantsAudio != true) _bridge?.PauseSpectrum();
            if (!on) { _apiTimer?.Stop(); return; }
            if (_apiTimer == null)
            {
                _apiTimer = new System.Windows.Forms.Timer { Interval = 100 };
                _apiTimer.Tick += async (_, _) =>
                {
                    var core = _webView?.CoreWebView2;
                    var bridge = _bridge;
                    if (IsDisposed || Disposing || core == null || bridge == null || !bridge.ApiActive || _paused || !Visible || _apiBusy) return;
                    _apiBusy = true;
                    _apiTick++;
                    try
                    {
                        if (bridge.WantsAudio) await core.ExecuteScriptAsync("window.opsisPush&&window.opsisPush({opsis:true,type:'audio',bands:" + bridge.BuildAudioJson() + "})");
                        if (IsDisposed || Disposing || _paused || !Visible || !ReferenceEquals(_bridge, bridge) ||
                            !ReferenceEquals(_webView?.CoreWebView2, core) || !bridge.ApiActive) return;
                        if (!bridge.WantsAudio || _apiTick % 10 == 0)
                            await core.ExecuteScriptAsync("window.opsisPush&&window.opsisPush({opsis:true,type:'system',data:" + bridge.BuildSystemJson() + "})");
                    }
                    catch (Exception) { }
                    finally { _apiBusy = false; }
                };
            }
            _apiTimer.Interval = _bridge?.WantsAudio == true ? 100 : 1000;
            _apiTimer.Start();
        }

        // Pointer API for local web wallpapers ("subscribe pointer"): the page lives behind the icons and gets no mouse input from Windows, so Opsis
        // reads the cursor (position on THIS screen, buttons, and whether it is over the empty desktop) and sends it as messages.
        private System.Windows.Forms.Timer? _pointerTimer;
        private int _lastPx = -1, _lastPy = -1, _lastBtn = -1;
        private bool _lastOverDesktop, _lastStudioPointer;
        private bool _pointerBusy;
        internal static (int X, int Y, int Buttons) DesktopPointerSample(bool overDesktop, int x, int y, int buttons) =>
            overDesktop ? (x, y, buttons) : (0, 0, 0);
        private void ResetPointerSample()
        {
            _lastPx = _lastPy = _lastBtn = -1;
            _lastOverDesktop = _lastStudioPointer = false;
        }
        private void UpdatePointerTimer()
        {
            bool on = !_paused && Visible && (_bridge is { WantsStudioPointer: true } ||
                _bridge is { WantsPointer: true, ApiActive: true });
            if (!on) { _pointerTimer?.Stop(); ResetPointerSample(); return; }
            _pointerTimer ??= new System.Windows.Forms.Timer { Interval = 33 };
            _pointerTimer.Tick -= PointerTick; _pointerTimer.Tick += PointerTick;
            _pointerTimer.Start();
        }
        private async void PointerTick(object? sender, EventArgs e)
        {
            if (_pointerBusy || IsDisposed || Disposing || _bridge == null) return;
            bool studio = _bridge.WantsStudioPointer && !_bridge.ApiActive;
            bool local = _bridge.WantsPointer && _bridge.ApiActive;
            if (!studio && !local) return;
            var core = _webView?.CoreWebView2;
            if (core == null || _paused || !Visible || RuntimeSessionPolicy.IsTerminating) return;
            var b = TargetScreen.Bounds;
            bool overDesktop = GetCursorPos(out var pt) && b.Contains(pt.X, pt.Y) &&
                IsDesktopSurface(WindowFromPoint(pt)) && !MonitorTopologyService.IsPresentationDisplay();
            if (studio && (SystemInformation.HighContrast || !SystemInformation.UIEffectsEnabled ||
                AppSettings.Peek().Glass?.ReducedEffects == true)) overDesktop = false;
            int px = overDesktop ? (pt.X - b.X) * 10000 / Math.Max(1, b.Width) : 0;
            int py = overDesktop ? (pt.Y - b.Y) * 10000 / Math.Max(1, b.Height) : 0;
            int btn = overDesktop && local ? (((GetAsyncKeyState(0x01) & 0x8000) != 0 ? 1 : 0) | ((GetAsyncKeyState(0x02) & 0x8000) != 0 ? 2 : 0)) : 0;
            (px, py, btn) = DesktopPointerSample(overDesktop, px, py, btn);
            if (px == _lastPx && py == _lastPy && btn == _lastBtn && overDesktop == _lastOverDesktop && studio == _lastStudioPointer) return;
            _lastPx = px; _lastPy = py; _lastBtn = btn; _lastOverDesktop = overDesktop; _lastStudioPointer = studio;
            _pointerBusy = true;
            try
            {
                await core.ExecuteScriptAsync("window.opsisPush&&window.opsisPush({opsis:true,type:'" + (studio ? "studio-pointer" : "pointer") + "',x:" + (px / 10000.0).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)
                    + ",y:" + (py / 10000.0).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + ",left:" + ((btn & 1) != 0 ? "true" : "false")
                    + ",right:" + ((btn & 2) != 0 ? "true" : "false") + ",overDesktop:" + (overDesktop ? "true" : "false") + "})");
            }
            catch (Exception) { _lastPx = _lastPy = _lastBtn = -1; }
            finally { _pointerBusy = false; }
        }
        private static bool IsDesktopSurface(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            var sb = new System.Text.StringBuilder(64); GetClassName(h, sb, 64);
            return sb.ToString() is "SysListView32" or "SHELLDLL_DefView" or "WorkerW" or "Progman";
        }
        [StructLayout(LayoutKind.Sequential)] private struct PT { public int X, Y; }
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out PT p);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(PT p);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);

        internal Microsoft.Web.WebView2.Core.CoreWebView2? MusicRenderer => _webView?.CoreWebView2;

        public async Task RunScriptAsync(string js)
        {
            if (_webView?.CoreWebView2 == null) return;
            try { await _webView.CoreWebView2.ExecuteScriptAsync(js); } catch (Exception) { }
        }

        public async Task PushPropertiesAsync()
        {
            if (_webView?.CoreWebView2 == null) return;
            try { await _webView.CoreWebView2.ExecuteScriptAsync("window.opsisSendProps&&window.opsisSendProps()"); } catch (Exception) { }
        }

        internal async Task<object> AuditFramesAsync()
        {
            var core = _webView?.CoreWebView2;
            JsonElement? frames = null;
            if (core != null && !_paused && Visible)
            {
                try
                {
                    var json = await core.ExecuteScriptAsync("window.opsisFrameStats?.()").WaitAsync(TimeSpan.FromSeconds(1));
                    frames = JsonSerializer.Deserialize<JsonElement>(json);
                }
                catch (Exception) { }
            }
            return new { monitor = TargetScreen.DeviceName, paused = _paused, frames };
        }

        public int BrowserProcessId { get { try { return (int)(_webView?.CoreWebView2?.BrowserProcessId ?? 0); } catch (Exception) { return 0; } } }

        public async Task SetPausedAsync(bool paused)
        {
            if (_paused != paused) UiResourceAudit.Mark(paused ? "wallpaper-paused" : "wallpaper-resumed", TargetScreen.DeviceName);
            _paused = paused;
#if SIGNATURE_COMPOSITION_PREVIEW
            if(paused) InvalidateSignatureFrame();
#endif
            UpdateApiTimers();
            // θυμόμαστε την κατάσταση ώστε να εφαρμοστεί και μετά από (re)navigation
            if (_webView?.CoreWebView2 == null) return;
            var core = _webView.CoreWebView2;
            try
            {
                // Πρώτα ξυπνάμε ένα ενδεχομένως suspended WebView2 — αλλιώς το script δεν εκτελείται.
                if (!paused) { try { core.Resume(); } catch { } }
                await core.ExecuteScriptAsync($"window.motionDeskSetPaused?.({(paused ? "true" : "false")});");
                // Σε κρυμμένο παράθυρο (wallpaper απενεργοποιημένο) το TrySuspend παγώνει πλήρως τη
                // διεργασία rendering (0% CPU/GPU, λιγότερη RAM). Απαιτεί IsVisible=false — αν το
                // παράθυρο είναι ακόμα ορατό (π.χ. fullscreen pause) απλώς επιστρέφει false, χωρίς βλάβη.
                if (_paused && paused && !Visible) await core.TrySuspendAsync();
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }

        private async Task InitializeWebViewAsync()
        {
            if (_initializing || _retiring || IsDisposed || Disposing) return;
            _initializing = true;
            try
            {
                // Ίδιο χρώμα με το Form.BackColor (#05070d, βλ. constructor) αντί για καθαρό μαύρο —
                // βλ. σχόλιο στο ShowRevealed. Visible=false: το ίδιο το WebView2 control μένει
                // κρυφό μέχρι το ShowRevealed, ώστε να μην ξεκινήσει να compositάρει πριν προλάβει
                // να ζωγραφιστεί το πρώτο πραγματικό frame (prepareFirstFrame στο index.html).
                _webView = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor, Visible = false };
                Controls.Add(_webView);
                var webView = _webView;
                var environment = await WebView2Support.CreateEnvironmentAsync();
                if (_retiring || IsDisposed || Disposing || !ReferenceEquals(_webView, webView)) return;
                await webView.EnsureCoreWebView2Async(environment);
                if (_retiring || IsDisposed || Disposing || !ReferenceEquals(_webView, webView) || webView.CoreWebView2 == null) return;
                string htmlPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "widgets", "wallpaper", "index.html");
                WebView2Support.Harden(_webView.CoreWebView2, htmlPath,
                    address => BrowserNavigationPolicy.IsWallpaperFrame(address, _bridge?.ApiActive == true));
                _bridge = new WallpaperBridge(TargetScreen.DeviceName)
                {
                    ContentReady = () =>
                    {
                        int generation = _navigationGeneration;
                        if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(() =>
                        {
                            if (CanAttach && ReferenceEquals(_webView, webView) && generation == _navigationGeneration)
                                MarkContentReady();
                        }));
                    }
                };
                _bridge.ApiChanged = on => { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(UpdateApiTimers)); };
                _bridge.SubscriptionChanged = () =>
                {
                    if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(() =>
                    {
                        if (_retiring || IsDisposed || Disposing) return;
                        // The first sample of a new subscription must be delivered
                        // even if the pointer has not moved since the previous page.
                        ResetPointerSample();
                        UpdateApiTimers();
                    }));
                };
                _webView.CoreWebView2.AddHostObjectToScript("wallpaper", _bridge);
                // Μετά από κάθε φόρτωση σελίδας ξαναεφαρμόζουμε την κατάσταση παύσης — αλλιώς ένα
                // νέο/ανανεωμένο παράθυρο (π.χ. rebuild λόγω αλλαγής οθονών ενώ τρέχει fullscreen
                // παιχνίδι) θα έπαιζε κανονικά πίσω από το παιχνίδι.
                _webView.CoreWebView2.NavigationStarting += (_, e) =>
                {
                    if (e.Cancel || !ReferenceEquals(_webView, webView) || !CanAttach) return;
                    _navigationGeneration++;
                    _contentReady = false;
                    _wantShow = false;
                    _revealTimeout?.Stop();
                    if (Visible) Hide();
                    if (IsAttached) RevealWhenReady();
                };
                _webView.CoreWebView2.NavigationCompleted += (_, _) => { if (_paused) _ = SetPausedAsync(true); };
#if SIGNATURE_COMPOSITION_PREVIEW
                _webView.CoreWebView2.NavigationStarting += (_, _) =>
                { if(ReferenceEquals(_webView,webView)){_signatureNavigationReady=false; InvalidateSignatureFrame();} };
                _webView.CoreWebView2.NavigationCompleted += (_, e) =>
                { if(ReferenceEquals(_webView,webView)){_signatureNavigationReady=e.IsSuccess; InvalidateSignatureFrame();} };
#endif
                if (File.Exists(htmlPath)) _webView.CoreWebView2.Navigate(new Uri(htmlPath).AbsoluteUri);
                else MotionDesk.Services.AttachLog.Write($"[{TargetScreen.DeviceName}] wallpaper page MISSING: {htmlPath}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Wallpaper WebView2 initialization failed: {ex}");
                MotionDesk.Services.AttachLog.Write($"[{TargetScreen.DeviceName}] WebView2 init FAILED: {ex.GetType().Name}: {ex.Message} (runtime={WebView2Support.GetRuntimeVersion() ?? "MISSING"})");
                // Καθάρισε το μισο-φτιαγμένο control ώστε η επόμενη προσπάθεια να ξεκινά καθαρά.
                if (!_retiring && !IsDisposed && !Disposing && _webView != null)
                {
                    ReleaseWebView();
                }
            }
            finally { _initializing = false; }
        }

        private async Task RefreshWebViewAsync()
        {
            if (_webView?.CoreWebView2 == null) return;
            try { await _webView.CoreWebView2.ExecuteScriptAsync("window.motionDeskRefresh?.();"); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }

        private void ReleaseWebView()
        {
            var view = _webView;
            _webView = null; // invalidate pending async continuations before disposal
#if SIGNATURE_COMPOSITION_PREVIEW
            _signatureNavigationReady=false; InvalidateSignatureFrame();
#endif
            if (view == null) return;
            Controls.Remove(view); // prevent a second dispose through Form.Dispose
            try { if (!view.IsDisposed) view.Dispose(); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.Runtime.InteropServices.COMException)
            {
                MotionDesk.Services.RotatingLogger.WriteException("Wallpaper WebView2 retirement", ex);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_retiring)
            {
                _retiring = true;
                _reattachTimer?.Stop();
                _reattachTimer?.Dispose();
                _reattachTimer = null;
                _settleTimer?.Stop();
                _settleTimer?.Dispose();
                _settleTimer = null;
                _revealTimeout?.Stop();
                _revealTimeout?.Dispose();
                _revealTimeout = null;
                _apiTimer?.Stop(); _apiTimer?.Dispose(); _apiTimer = null;
                _pointerTimer?.Stop(); _pointerTimer?.Dispose(); _pointerTimer = null;
                var bridge = _bridge;
                _bridge = null;
                try { bridge?.Dispose(); }
                finally { ReleaseWebView(); }
#if SIGNATURE_COMPOSITION_PREVIEW
                InvalidateSignatureFrame();
#endif
            }
            base.Dispose(disposing);
        }

        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
    }

    // Ένα WallpaperWindow ανά οθόνη, ώστε το video/waves να καλύπτει σωστά (cover) κάθε
    // monitor αντί να τεντώνεται σε ολόκληρο το virtual desktop σαν μία μεγάλη εικόνα.
    public sealed class WallpaperHostEngine
    {
        private static WallpaperHostEngine? _instance;
        public static WallpaperHostEngine Instance => _instance ??= new WallpaperHostEngine();

        private readonly List<WallpaperWindow> _windows = new();
        private List<WallpaperWindow> _retiringWindows = new();     // παλιά παράθυρα που περιμένουν να εμφανιστεί το αντικαταστάτης τους (rebuild)
        private bool _enabled;
        // "Overlay-only": the animated wallpaper is OFF but the clock/date/temperature overlay is ON -> the windows run in "Desktop" mode
        // (the normal Windows wallpaper + the overlay). IsEnabled stays false: the user still sees the wallpaper as switched off.
        private bool _overlayOnly;
        private bool _musicSceneRequested;
        private volatile bool _exiting;
        // _enabled is the user's requested state (also used by workspace save).
        // Session admission changes actual rendering, never that preference.
        private bool _sessionAnimationAllowed = true;
        private bool AnimationActive => AllowsAnimatedScene(_enabled, _sessionAnimationAllowed);
        private bool Active => !_exiting && (AnimationActive || _overlayOnly);
        internal static bool AllowsAnimatedScene(bool requested, bool allowed) => requested && allowed;
        internal static void ReconcileSessionIfCreated() => _instance?.ReconcileSession();
        internal static void ReconcileIndependentOverlayIfCreated() => _instance?.UpdateOverlayOnly();

        private void ReconcileSession()
        {
            if (_exiting) return;
            bool allowed = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AnimatedWallpaper);
            if (_sessionAnimationAllowed == allowed) return;
            _sessionAnimationAllowed = allowed;
            if (!allowed)
            {
                DisposeTimer(ref _scheduleTimer);
                // No retained animated renderer may survive a suspension.
                // Recreate only the still-requested independent overlay scene.
                _overlayOnly = false;
                ReleaseInactiveScene();
                UpdateOverlayOnly();
            }
            else
            {
                EnsureScheduleTimer();
                // Evaluate the current time slot before revealing the resumed scene.
                ScheduleTick(refreshScene: false);
                if (_enabled) ActivateRequestedScene();
                else UpdateOverlayOnly();
            }
            StateChanged?.Invoke();
        }
        internal static void StopForExit() => _instance?.CloseForExit();
        internal static bool HasActiveScene => _instance?.Active == true;
        internal static bool IsEnabledIfCreated => _instance?.AnimationActive == true;
        internal static bool IsRunningIfCreated => _instance?.IsRunning == true;
        internal static void RefreshOptionalIfCreated() => _instance?.RefreshOptionalWatchers();
        private int _perfPushQueued;
        internal static void QueuePerfIfCreated()
        {
            var host = _instance;
            if (host == null || !host.Active || Interlocked.Exchange(ref host._perfPushQueued, 1) != 0) return;
            try
            {
                host._ui.Post(_ =>
                {
                    Interlocked.Exchange(ref host._perfPushQueued, 0);
                    if (host.Active) host.PushPerf();
                }, null);
            }
            catch (Exception ex)
            {
                Interlocked.Exchange(ref host._perfPushQueued, 0);
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        internal static bool NeedsScene(bool wallpaper, bool weatherOverlay, bool musicOverlay) =>
            wallpaper || weatherOverlay || musicOverlay;
        internal static bool NeedsAutoMute(bool wallpaper, bool audio, bool autoMute) =>
            wallpaper && audio && autoMute;
        internal static bool NeedsLockScreenSync(bool active, bool enabled, string? path) =>
            active && enabled && !string.IsNullOrEmpty(path);
        internal static bool NeedsSchedule(bool enabled, bool hasRules) => enabled && hasRules;
        public string EffectiveMode(WallpaperSettings settings) => !AnimationActive && _overlayOnly ? "Desktop" : WallpaperSettings.NormalizeMode(settings.Mode);
        private System.Windows.Forms.Timer? _fullscreenCheckTimer;
        private System.Windows.Forms.Timer? _lockScreenSyncTimer;

        // Auto-mute: while another application plays sound the wallpaper's own audio (if the user enabled it) is faded out.
        private System.Windows.Forms.Timer? _autoMuteTimer;
        private MotionDesk.Services.OtherAudioDetector? _otherAudio;
        public bool AutoMuted { get; private set; }
        private void EnsureAutoMuteWatcher()
        {
            if (_autoMuteTimer != null) return;
            _autoMuteTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            _autoMuteTimer.Tick += (_, _) =>
            {
                try
                {
                    bool want = false;
                    if (Active && !UserPaused && _windows.Any(w => !w.IsDisposed && w.Visible && !AppActivity.IsPausedFor(w.TargetScreen)) && MotionDesk.Services.AppSettings.Peek().AutoMuteWhenOtherAudio && WallpaperSettings.Load().AudioEnabled)
                        want = (_otherAudio ??= new MotionDesk.Services.OtherAudioDetector()).IsOtherAppPlaying();
                    else if (_otherAudio != null)
                    {
                        var detector = _otherAudio; _otherAudio = null;
                        detector.Dispose();
                    }
                    if (want == AutoMuted) return;
                    AutoMuted = want;
                    foreach (var w in _windows) _ = w.RunScriptAsync("window.opsisAutoMute&&window.opsisAutoMute(" + (want ? "true" : "false") + ")");
                }
                catch (Exception) { }
            };
            _autoMuteTimer.Start();
        }
        private ExplorerRestartWatcher? _explorerWatcher;
        private bool _sceneWatchersAttached;
        private System.Threading.Timer? _displayDebounce;
        private readonly SynchronizationContext _ui;

        // IsEnabled = ο χρήστης/η εκκίνηση ΖΗΤΗΣΕ wallpaper (σταθερό από το Enable() ως το Disable()). Πριν απαιτούσε και ορατό
        // παράθυρο — το attach πίσω από τα εικονίδια είναι ασύγχρονο, οπότε στο άνοιγμα της εφαρμογής ο πίνακας έδειχνε "ανενεργό"
        // και διορθωνόταν αργότερα. Το IsRunning ισχύει όταν υπάρχει πράγματι ορατό wallpaper window.
        public bool IsEnabled => _enabled;
        /// <summary>Raised (on the calling thread) after Enable()/Disable(), so the Wallpaper page can keep its Enable/Disable buttons and status in step with the tray, profiles and the schedule.</summary>
        public event Action? StateChanged;
        public bool IsRunning => AnimationActive && _windows.Any(w => !w.IsDisposed && w.Visible);

        private WallpaperHostEngine()
        {
            // Το SystemEvents καλεί τους handlers από ΔΙΚΟ ΤΟΥ thread (όχι το UI thread) — το RebuildWindows()
            // /RefreshAllAsync() πειράζουν Forms/WebView2 και ΠΡΕΠΕΙ να τρέχουν στο UI thread. Καταγράφουμε
            // το UI SynchronizationContext εδώ (ο constructor τρέχει στο UI thread) και κάνουμε Post.
            _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _sessionAnimationAllowed = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AnimatedWallpaper);
        }

        private void AttachSceneWatchers()
        {
            if (_sceneWatchersAttached || !Active) return;
            _explorerWatcher = new ExplorerRestartWatcher();
            _explorerWatcher.ExplorerRestarted += OnExplorerRestarted;
            AppActivity.FullscreenChanged += OnActivityChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            _sceneWatchersAttached = true;
            AppActivity.RequestRefresh();
        }

        private void DetachSceneWatchers()
        {
            if (_sceneWatchersAttached)
            {
                AppActivity.FullscreenChanged -= OnActivityChanged;
                SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
                SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                _sceneWatchersAttached = false;
            }
            if (_explorerWatcher != null)
            {
                _explorerWatcher.ExplorerRestarted -= OnExplorerRestarted;
                _explorerWatcher.Dispose();
                _explorerWatcher = null;
            }
            _displayDebounce?.Dispose(); _displayDebounce = null;
            DisposeTimer(ref _explorerRebuildDelay);
            AppActivity.RequestRefresh();
        }

        private static void DisposeTimer(ref System.Windows.Forms.Timer? timer)
        {
            timer?.Stop(); timer?.Dispose(); timer = null;
        }

        private void RefreshOptionalWatchers()
        {
            if (_exiting) return;
            var app = AppSettings.Peek();
            var settings = WallpaperSettings.Load();
            if (NeedsAutoMute(AnimationActive, settings.AudioEnabled, app.AutoMuteWhenOtherAudio)) EnsureAutoMuteWatcher();
            else
            {
                DisposeTimer(ref _autoMuteTimer);
                _otherAudio?.Dispose(); _otherAudio = null;
                if (AutoMuted)
                {
                    AutoMuted = false;
                    foreach (var window in _windows)
                        if (!window.IsDisposed) _ = window.RunScriptAsync("window.opsisAutoMute&&window.opsisAutoMute(false)");
                }
            }
            if (_sessionAnimationAllowed && NeedsLockScreenSync(Active, app.LockScreenFollowsWallpaper, app.LockScreenSnapshotPath)) EnsureLockScreenSync();
            else DisposeTimer(ref _lockScreenSyncTimer);
        }

        private void ReleaseInactiveScene()
        {
            if (Active) return;
            DisposeTimer(ref _fullscreenCheckTimer);
            DisposeTimer(ref _refreshDebounce);
            DisposeTimer(ref _retirementTimer);
            DetachSceneWatchers();
            // The final consumer has gone: dispose, do not merely suspend hidden renderers.
            var windows = _windows.Concat(_retiringWindows).Distinct().ToArray();
            _windows.Clear(); _retiringWindows.Clear();
            _sceneGeneration++;
            RefreshOptionalWatchers();
            foreach (var window in windows)
            {
                try { if (!window.IsDisposed) { window.HideAndCancelReveal(); window.Dispose(); } }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            }
        }

        private System.Windows.Forms.Timer? _explorerRebuildDelay;
        private void OnActivityChanged(bool fullscreen)
        {
            if (!Active) return;
            foreach (var w in _windows.Concat(_retiringWindows).Distinct().ToArray())
                if (!w.IsDisposed) _ = w.SetPausedAsync(AppActivity.IsPausedFor(w.TargetScreen) || UserPaused);
        }

        private void OnDisplaySettingsChanged(object? sender, EventArgs args)
        {
            // Marshal once; the UI thread owns both the debounce and the windows.
            if (_exiting) return;
            _ui.Post(_ =>
            {
                if (!Active || _exiting) return;
                _displayDebounce?.Dispose();
                System.Threading.Timer? ticket = null;
                ticket = new System.Threading.Timer(__ => _ui.Post(___ =>
                {
                    if (!ReferenceEquals(_displayDebounce, ticket)) return;
                    _displayDebounce = null;
                    ticket!.Dispose();
                    if (Active && !_exiting && LayoutKey() != _layoutKey) RebuildWindows();
                }, null), null, System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
                _displayDebounce = ticket;
                ticket.Change(1200, System.Threading.Timeout.Infinite);
            }, null);
        }

        private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode is PowerModes.StatusChange or PowerModes.Resume) QueuePerfIfCreated();
        }

        private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
        {
            if (Active && (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Desktop))
                _ui.Post(_ => { if (Active) _ = RefreshAllAsync(); }, null);
        }

        private void OnExplorerRestarted()
        {
            if (!Active) return;
            if (_explorerRebuildDelay == null)
            {
                _explorerRebuildDelay = new System.Windows.Forms.Timer { Interval = 1500 };
                _explorerRebuildDelay.Tick += (_, _) =>
                {
                    _explorerRebuildDelay?.Stop();
                    if (Active) RebuildWindows();
                };
            }
            _explorerRebuildDelay.Stop();
            _explorerRebuildDelay.Start();
        }

        // Ελέγχει κάθε 2 δευτερόλεπτα αν το τρέχον foreground παράθυρο καλύπτει ολόκληρη μια
        // οθόνη (borderless fullscreen — παιχνίδι, video player κ.λπ.) και παύει/συνεχίζει το
        // rendering αναλόγως. Ζητήθηκε ρητά στο roadmap.
        private void EnsureFullscreenWatcher()
        {
            if (_exiting) return;
            if (_fullscreenCheckTimer != null) { _fullscreenCheckTimer.Start(); return; }
            _fullscreenCheckTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            _fullscreenCheckTimer.Tick += (_, _) =>
            {
                if (!Active) return;

                // Ασφαλιστική δικλείδα πέρα από το TaskbarCreated broadcast: αν το WorkerW στο
                // οποίο είμαστε reparented δεν υπάρχει πλέον (π.χ. μετά από sleep/resume ή reset
                // του GPU driver, όχι απαραίτητα πλήρη επανεκκίνηση της Explorer), τα windows μας
                // έχουν ήδη καταστραφεί σιωπηλά μαζί του. Rebuild πριν προλάβει ο χρήστης να το
                // παρατηρήσει ως "εξαφανίστηκε το wallpaper".
                if (_windows.Any(w => w.NeedsDesktopRebuild))
                {
                    RebuildWindows();
                    return;
                }

            };
            _fullscreenCheckTimer.Start();
        }

        // The WebView2 process tree is never suspended (3.0.1.3646). Its windows are children of the Explorer desktop and the runtime is shared with the widgets,
        // the main window and plugins, so a suspended browser froze Opsis shortly after start and could freeze Explorer. Pausing stays inside WebView2.

        public void EnsureStarted() => Enable();

        public void Enable()
        {
            if (_exiting) return;
            _enabled = true;
            if (!_sessionAnimationAllowed)
            {
                // Explicit requests during suspension update intent only.
                StateChanged?.Invoke();
                return;
            }
            // Αν υπάρχει ενεργό κινούμενο wallpaper, η εφαρμογή πρέπει να ξαναγυρίζει αυτόματα
            // στην επόμενη εκκίνηση των Windows — ίδια λογική με τα widgets/DeskContainers
            // (ζητήθηκε ρητά "όταν υπάρχει κινούμενο wallpaper όπως και με τα widgets"). Το
            // --background flag (StartupManager.SetStartup) φροντίζει ήδη ώστε αυτή η αυτόματη
            // εκκίνηση να μην αναδύει το κύριο παράθυρο — μόνο να επαναφέρει wallpaper/widgets/
            // DeskContainers στο παρασκήνιο.
            if (!StartupManager.IsStartupEnabled()) StartupManager.SetStartup(true);

            // Automatic decisions belong to the runtime profile, not the
            // persisted manual preference. Power/load changes never rewrite it.
            ActivateRequestedScene();
            StateChanged?.Invoke();
        }

        private void ActivateRequestedScene()
        {
            if (_exiting || !AnimationActive) return;
            bool wasOverlayOnly = _overlayOnly;
            _overlayOnly = false;
            AttachSceneWatchers();
            foreach (var w in _windows) w.AllowReveal = true;
            // A wallpaper window destroyed by its desktop host cannot be reused.
            bool freshlyBuilt = _windows.Count == 0 || _windows.Any(w => w.IsDisposed);
            if (freshlyBuilt)
            {
                // Το RebuildWindows() ήδη ξεκινάει BeginAttach() για κάθε νέο παράθυρο — αυτά θα
                // γίνουν Show() μόνα τους μόλις (και ΜΟΝΟ μόλις) πετύχει το attach πίσω από τα
                // εικονίδια. Αν εδώ καλούσαμε Show() απευθείας, θα ξαναεμφανιζόταν το ίδιο bug
                // ("μαύρη οθόνη σαν προστασία οθόνης, πριν φανεί η επιφάνεια εργασίας") — θα
                // δείχναμε το παράθυρο ΠΡΙΝ προλάβει να μπει πίσω από τα εικονίδια.
                RebuildWindows();
            }
            else
            {
                // Ήδη υπάρχοντα παράθυρα (π.χ. Disable -> Enable χωρίς αλλαγή mode): αν έχουν ήδη
                // επιτύχει attach μία φορά, το SetParent παραμένει — ασφαλές να τα ξαναδείξουμε
                // απευθείας. Όσα ακόμη περιμένουν attach (σπάνιο — π.χ. προηγούμενη αποτυχία σε
                // εξέλιξη) τα χειρίζεται ήδη μόνος του ο δικός τους reattach timer.
                foreach (var w in _windows)
                {
                    w.ResumeReveal();
                    _ = w.SetPausedAsync(AppActivity.IsPausedFor(w.TargetScreen) || UserPaused);
                }
            }
            EnsureFullscreenWatcher();
            RefreshOptionalWatchers();
            if (wasOverlayOnly && !freshlyBuilt) _ = RefreshAllAsync();   // switch the running windows from "Desktop" to the real mode
        }

        // Starts / stops the "overlay-only" state (see _overlayOnly). Called at startup, after Disable(), and whenever the overlay settings change.
        internal Microsoft.Web.WebView2.Core.CoreWebView2? GetMusicRenderer(string deviceName) =>
            _windows.FirstOrDefault(w => !w.IsDisposed && w.Visible && w.TargetScreen.DeviceName == deviceName)?.MusicRenderer;

        internal void SetMusicSceneRequested(bool requested)
        {
            if (_exiting || _musicSceneRequested == requested) return;
            _musicSceneRequested = requested;
            if (!AnimationActive) UpdateOverlayOnly();
        }

        public void UpdateOverlayOnly()
        {
            if (_exiting) return;
            bool weatherAllowed = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.IndependentWeatherOverlay);
            bool weatherRequested = false;
            if (!AnimationActive && weatherAllowed)
            {
                var s = WallpaperSettings.Load();
                weatherRequested = s.WeatherShowInfo && s.InfoOnAllModes;
            }
            bool want = !AnimationActive && NeedsScene(false, weatherRequested, _musicSceneRequested);
            bool changed = want != _overlayOnly;
            _overlayOnly = want;
            if (!Active)
            {
                ReleaseInactiveScene();
                return;
            }
            if (want)
            {
                AttachSceneWatchers();
                foreach (var w in _windows) w.AllowReveal = true;
                if (_windows.Count == 0) RebuildWindows();
                else if (changed) foreach (var w in _windows)
                {
                    if (w.IsDisposed) continue;
                    w.ResumeReveal();
                    _ = w.SetPausedAsync(AppActivity.IsPausedFor(w.TargetScreen) || UserPaused);
                }
                EnsureFullscreenWatcher();
                _ = RefreshAllAsync();
            }
            RefreshOptionalWatchers();
        }

        public void Disable()
        {
            if (_exiting) return;
            _enabled = false;
            // Old animated generations must not survive the user's OFF action.
            DisposeTimer(ref _retirementTimer);
            RetirePreviousWindows();
            // Weather/music may still need the same scene; only release it when all
            // consumers are gone. Do not stop pending attach of a surviving overlay.
            UpdateOverlayOnly();
            StateChanged?.Invoke();
        }

        // Full process shutdown only: never call Disable(), which intentionally keeps the
        // overlay-only clock/music scene alive and preserves the user's configuration.
        private void CloseForExit()
        {
            if (_exiting) return;
            _exiting = true;
            _enabled = _overlayOnly = _musicSceneRequested = false;
            void Cleanup(string label, Action action)
            {
                try { action(); }
                catch (Exception ex) { try { MotionDesk.Services.RotatingLogger.Write("Wallpaper exit " + label + ": " + ex.Message); } catch { } }
            }
            foreach (var timer in new[] { _fullscreenCheckTimer, _lockScreenSyncTimer, _autoMuteTimer, _scheduleTimer, _refreshDebounce })
                if (timer != null) Cleanup("timer", () => { timer.Stop(); timer.Dispose(); });
            Cleanup("scene watchers", DetachSceneWatchers);
            Cleanup("retirement timer", () => DisposeTimer(ref _retirementTimer));
            _sceneGeneration++;
            Cleanup("audio detector", () => { _otherAudio?.Dispose(); _otherAudio = null; });
            foreach (var window in _windows.Concat(_retiringWindows).Distinct().ToArray())
                Cleanup("window", () => { if (!window.IsDisposed) window.Dispose(); });
            _windows.Clear();
            _retiringWindows.Clear();
        }

        private string _layoutKey = "";
        private int _sceneGeneration;
        private System.Windows.Forms.Timer? _retirementTimer;
        private static string LayoutKey() => string.Join("|", Screen.AllScreens.Select(sc => $"{sc.DeviceName}:{sc.Bounds}"));

        // Prefer the newest visible, attached generation on each still connected
        // display. Hidden / superseded / removed-display windows never accumulate.
        internal static int[] SelectRetainedRenderers((string Device, bool Visible)[] candidates, string[] connected)
        {
            var displays = new HashSet<string>(connected, StringComparer.OrdinalIgnoreCase);
            var retained = new List<int>();
            for (int i = 0; i < candidates.Length; i++)
                if (candidates[i].Visible && displays.Remove(candidates[i].Device)) retained.Add(i);
            return retained.ToArray();
        }

        private static void DisposeRetiredWindow(WallpaperWindow window)
        {
            try
            {
                if (!window.IsDisposed) { window.HideAndCancelReveal(); window.Dispose(); }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }

        private void RetirePreviousWindows(string? deviceName = null)
        {
            foreach (var w in _retiringWindows.ToArray())
            {
                if (deviceName != null && !string.Equals(w.TargetScreen.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase)) continue;
                _retiringWindows.Remove(w);
                DisposeRetiredWindow(w);
            }
            if (_retiringWindows.Count == 0) DisposeTimer(ref _retirementTimer);
        }

        private void RebuildWindows()
        {
            if (!Active) return;
            var screens = Screen.AllScreens;
            _layoutKey = LayoutKey();
            int generation = ++_sceneGeneration;
            var old = _windows.Concat(_retiringWindows).Where(w => !w.IsDisposed).Distinct().ToArray();
            _windows.Clear();
            var retainedIndices = SelectRetainedRenderers(
                old.Select(w => (w.TargetScreen.DeviceName, w.IsAttached && w.Visible)).ToArray(),
                screens.Select(s => s.DeviceName).ToArray()).ToHashSet();
            _retiringWindows = old.Where((w,i) => retainedIndices.Contains(i)).ToList();
            for (int i = 0; i < old.Length; i++)
            {
                if (retainedIndices.Contains(i)) old[i].AllowReveal = false;
                else DisposeRetiredWindow(old[i]);
            }

            // Do not renew the deadline on repeated rebuilds: even continuous
            // Explorer/display churn cannot preserve an old generation indefinitely.
            if (_retiringWindows.Count == 0) DisposeTimer(ref _retirementTimer);
            else if (_retirementTimer == null)
            {
                _retirementTimer = new System.Windows.Forms.Timer { Interval = 10_000 };
                _retirementTimer.Tick += (_, _) => { DisposeTimer(ref _retirementTimer); RetirePreviousWindows(); };
                _retirementTimer.Start();
            }
            foreach (var screen in screens)
            {
                var window = new WallpaperWindow(screen);
                string deviceName = screen.DeviceName;
                window.Revealed += () => { if (generation == _sceneGeneration) RetirePreviousWindows(deviceName); };
                _windows.Add(window);
                window.BeginAttach();
            }
        }

        // Public: ζητήθηκε ρητά έξω από αυτή την κλάση (AddWallpaperVideosAsync/AddVideosAsync
        // στο MainWindow/TrayApplicationContext) — αφού προσθέτουν αρχεία απευθείας στο
        // WallpaperSettings (όχι μέσω SetVideo/AddVideoFolder), χρειάζονται να ζητήσουν ρητά
        // motionDeskRefresh() στο ήδη-τρέχον WebView2, αλλιώς ένα ήδη ανοιχτό wallpaper window
        // (π.χ. σε λειτουργία Waves) δεν μαθαίνει ΠΟΤΕ ότι το Mode/playlist άλλαξε σε Video —
        // ακριβώς το bug "το .wmv μετατράπηκε επιτυχώς αλλά δεν παίζει το βίντεο".
        public void RefreshAll() => _ = RefreshAllAsync();
        public void RefreshElements() { foreach (var w in _windows) _ = w.RunScriptAsync("window.opsisApplyElements&&window.opsisApplyElements()"); }
        /// <summary>The performance profile of the wallpaper as the page needs it (fps cap, render scale, layers, glow).</summary>
        internal Task<object[]> AuditFramesAsync() =>
            Task.WhenAll(_windows.Where(w => !w.IsDisposed).Select(w => w.AuditFramesAsync()));

        internal static string EffectivePerformanceMode(WallpaperSettings settings)
        {
            var app = AppSettings.Peek();
            if (!app.AutoPerformanceMode)
                return settings.PerformanceMode is "High" or "Balanced" or "Low Power" or "Battery"
                    ? settings.PerformanceMode : "Balanced";
            // Existing power recommendation remains the safety ceiling;
            // the existing feature governor supplies the current quality tier.
            var recommended = PerformanceModeManager.GetRecommendedMode();
            var tier = PerformanceProfile.ForFeature(PerfFeature.Wallpaper).Tier;
            return ResolveAutomaticPerformanceMode(recommended, tier);
        }

        internal static string ResolveAutomaticPerformanceMode(string recommended, HardwareTier tier) =>
            recommended is "Battery" or "Low Power" ? recommended :
            tier switch { HardwareTier.Low => "Low Power", HardwareTier.High => "High", _ => "Balanced" };

        internal static object PerfObject(string? monitorId = null, WallpaperSettings? settings = null)
        {
            var p = MotionDesk.Services.PerformanceProfile.ForFeature(MotionDesk.Services.PerfFeature.Wallpaper);
            string mode = EffectivePerformanceMode(settings ?? WallpaperSettings.Load());
            // Apply the power ceiling to real budgets, even on a High-tier PC.
            if (mode is "Low Power" or "Battery") p = PerformanceProfile.For(HardwareTier.Low);
            // Every monitor gets its own render budget; the JavaScript adaptive
            // governor lives in that monitor's dedicated WebView2 page.
            int maxPixels = p.WallpaperPixelBudget;
            bool reduced = MotionDesk.Services.AppSettings.Peek().Glass?.ReducedEffects == true ||
                !System.Windows.Forms.SystemInformation.UIEffectsEnabled || System.Windows.Forms.SystemInformation.HighContrast;
            return new { adaptive = PerformanceGovernor.Enabled && !reduced && PerformanceProfile.FeatureOverride(PerfFeature.Wallpaper) == null,
                monitorId = monitorId ?? "unknown", pixelBudget = maxPixels, tier = p.Tier.ToString(),
                performanceMode = mode, allow3D = p.Allow3D,
                fps = p.WallpaperFps, renderScale = p.RenderScale, layers = p.WaveLayers, glowBlur = p.GlowBlur,
                glow = p.GlowBlur > 0, shading = p.Shading, targetFps = p.WallpaperFps, reducedMotion = reduced };
        }

        /// <summary>Dynamic scaling: pushes the new profile to the running pages without reloading them.</summary>
        public void PushPerf()
        {
            foreach (var w in _windows.Where(w => !w.IsDisposed))
            {
                string json = JsonSerializer.Serialize(PerfObject(w.TargetScreen.DeviceName));
                _ = w.RunScriptAsync("window.opsisSetPerf&&window.opsisSetPerf(" + json + ")");
            }
        }
        public void PushProperties() { foreach (var w in _windows) _ = w.PushPropertiesAsync(); }
        public Task RefreshAllAsync() => _exiting ? Task.CompletedTask : Task.WhenAll(_windows.Where(w => !w.IsDisposed).Select(w => w.RefreshAsync()));

        // MD roadmap item: ακριβές στιγμιότυπο του τρέχοντος wallpaper (waves/βίντεο + overlay) για
        // χρήση ως εικόνα οθόνης κλειδώματος — από την οθόνη με το WallpaperWindow που είναι όντως
        // ορατό αυτή τη στιγμή (Screen.PrimaryScreen όταν υπάρχει, αλλιώς το πρώτο διαθέσιμο).
#if SIGNATURE_COMPOSITION_PREVIEW
        internal async Task<Bitmap?> CaptureSignatureCropAsync(Rectangle bounds)
        {
            if (!Active || UserPaused) return null;
            if (bounds.Width < 1 || bounds.Height < 1) return null;
            var candidates = _windows.Where(w => !w.IsDisposed && w.Visible && w.TargetScreen.Bounds.IntersectsWith(bounds))
                .GroupBy(w => w.TargetScreen.DeviceName).Select(g => g.First()).ToArray();
            var target = candidates.FirstOrDefault(w => w.TargetScreen.Bounds.Contains(bounds));
            if (target != null)
            {
                var crop=await target.CaptureSignatureCropAsync(bounds);
                if(Active&&!UserPaused&&_windows.Contains(target)&&GlassService.Enabled&&!AppSettings.Peek().Glass.ReducedEffects)return crop;
                crop?.Dispose();return null;
            }
            // Composite only complete coverage; no pixels outside the wallpaper windows.
            var pieces = candidates.Select(w => (Window: w, Area: Rectangle.Intersect(bounds,w.TargetScreen.Bounds))).ToArray();
            if (pieces.Length < 2 || pieces.Sum(p => (long)p.Area.Width*p.Area.Height) != (long)bounds.Width*bounds.Height) return null;
            for (int i=0;i<pieces.Length;i++) for(int j=i+1;j<pieces.Length;j++)
                if (pieces[i].Area.IntersectsWith(pieces[j].Area)) return null;
            double scale = Math.Min(1d,1024d / Math.Max(bounds.Width,bounds.Height));
            var result = new Bitmap(Math.Max(1,(int)(bounds.Width*scale)),Math.Max(1,(int)(bounds.Height*scale)));
            bool completed = false;
            try
            {
                foreach (var piece in pieces)
                {
                    using var crop = await piece.Window.CaptureSignatureCropAsync(piece.Area);
                    if (crop == null || !Active || UserPaused || !_windows.Contains(piece.Window) ||
                        !GlassService.Enabled || AppSettings.Peek().Glass.ReducedEffects) return null;
                    using var g = Graphics.FromImage(result);
                    var dest = Rectangle.FromLTRB(
                        (int)Math.Round((piece.Area.Left-bounds.Left)*scale),(int)Math.Round((piece.Area.Top-bounds.Top)*scale),
                        Math.Min(result.Width,(int)Math.Round((piece.Area.Right-bounds.Left)*scale)),
                        Math.Min(result.Height,(int)Math.Round((piece.Area.Bottom-bounds.Top)*scale)));
                    if (dest.Width > 0 && dest.Height > 0) g.DrawImage(crop,dest);
                }
                completed = true; return result;
            }
            finally { if (!completed) result.Dispose(); }
        }
#endif
        private int _snapshotBusy;
        public Task<bool> CaptureSnapshotAsync(string filePath) => CaptureSnapshotCoreAsync(filePath, automatic: false);

        private async Task<bool> CaptureSnapshotCoreAsync(string filePath, bool automatic)
        {
            // One in-flight capture even if a WebView request never completes.
            // Never queue a second capture behind a hung renderer.
            if (!Active || Interlocked.CompareExchange(ref _snapshotBusy, 1, 0) != 0) return false;
            try
            {
                var target = _windows.FirstOrDefault(w => !w.IsDisposed && w.Visible && w.TargetScreen.Primary)
                          ?? _windows.FirstOrDefault(w => !w.IsDisposed && w.Visible);
                if (target == null) return false;
                int generation = _sceneGeneration;
                bool CanCommit()
                {
                    if (!Active || generation != _sceneGeneration) return false;
                    if (!automatic) return true;
                    if (!_sessionAnimationAllowed) return false;
                    var settings = AppSettings.Peek();
                    return settings.LockScreenFollowsWallpaper &&
                        string.Equals(settings.LockScreenSnapshotPath, filePath, StringComparison.OrdinalIgnoreCase);
                }
                if (!CanCommit()) return false;
                return await target.CapturePngAsync(filePath, CanCommit);
            }
            finally { Volatile.Write(ref _snapshotBusy, 0); }
        }

        // Κρατά την οθόνη κλειδώματος "ταιριαστή" με το ζωντανό wallpaper ΧΩΡΙΣ κανένα νέο UAC
        // prompt: το registry key δείχνει ήδη σε αυτό το ΙΔΙΟ αρχείο (ορίστηκε μία φορά elevated) —
        // ξαναγράφουμε απλώς τα bytes της ίδιας εικόνας, που δεν χρειάζεται δικαιώματα διαχειριστή.
        private void EnsureLockScreenSync()
        {
            if (_lockScreenSyncTimer != null) return;
            _lockScreenSyncTimer = new System.Windows.Forms.Timer { Interval = 600_000 }; // 10 λεπτά
            _lockScreenSyncTimer.Tick += async (_, _) =>
            {
                var s = AppSettings.Peek();
                if (!s.LockScreenFollowsWallpaper || string.IsNullOrEmpty(s.LockScreenSnapshotPath) || !Active) return;
                try { await CaptureSnapshotCoreAsync(s.LockScreenSnapshotPath, automatic: true); } catch (Exception) { }
            };
            _lockScreenSyncTimer.Start();
        }

        public void SetMode(string mode)
        {
            var settings = WallpaperSettings.Load();
            settings.Mode = WallpaperSettings.NormalizeMode(mode);
            UiResourceAudit.Mark("wallpaper-mode", settings.Mode);
            settings.Save();
            Enable();
            _ = RefreshAllAsync();
        }

        /// <summary>Activate a specific native scene in one settings write; the live weather location stays independent.</summary>
        public void ActivateWeatherScene(string id)
        {
            if (id is LandmarkCatalog.Auto or LandmarkCatalog.Off || !LandmarkCatalog.IsValid(id))
                throw new ArgumentException("Unknown native weather scene.", nameof(id));
            var settings = WallpaperSettings.Load();
            settings.Mode = "Weather";
            settings.WeatherLandmarkId = id;
            settings.WeatherLandmarks = true;
            settings.Save();
            UiResourceAudit.Mark("wallpaper-mode", settings.Mode);
            Enable();
            _ = RefreshAllAsync();
        }

        public void SetAthensPhase(string phase)
        {
            var settings = WallpaperSettings.Load();
            settings.AthensPhase = phase;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetVideo(string path)
        {
            var settings = WallpaperSettings.Load();
            settings.AddVideoFiles(new[] { path });
            settings.Mode = "Video";
            settings.CurrentVideoIndex = settings.VideoPaths.IndexOf(path);
            settings.Save();
            Enable();
            _ = RefreshAllAsync();
        }

        public int AddVideoFolder(string folder)
        {
            if (!Directory.Exists(folder)) return 0;

            // Τα .wmv ΔΕΝ παίζουν στο WebView2 (δεν έχει decoder WMV3/VC-1) — πριν, ένας φάκελος με
            // .wmv τα πρόσθετε ως έχουν και δεν έπαιζαν ποτέ. Τα μετατρέπουμε πρώτα σε .webm (FFmpeg) στο
            // παρασκήνιο, ακριβώς όπως η προσθήκη μεμονωμένων αρχείων.
            var allFiles = Directory.EnumerateFiles(folder, "*.*", WallpaperSettings.Load().IncludeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                .Where(f => WallpaperSettings.SupportedVideoExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .ToList();
            var wmvFiles = allFiles.Where(f => string.Equals(Path.GetExtension(f), ".wmv", StringComparison.OrdinalIgnoreCase)).ToList();
            var playable = allFiles.Except(wmvFiles).ToList();

            var settings = WallpaperSettings.Load();
            settings.AddVideoFiles(playable);
            if (playable.Count > 0)
            {
                settings.Mode = "Video";
                settings.Save();
                Enable();
                _ = RefreshAllAsync();
            }

            if (wmvFiles.Count > 0) _ = ConvertAndAddWmvAsync(wmvFiles);
            return allFiles.Count;
        }

        private async Task ConvertAndAddWmvAsync(List<string> wmvFiles)
        {
            if (!WmvConversionService.IsFfmpegAvailable)
            {
WmvConversionService.PromptInstallFfmpeg(wmvFiles.Count);
                return;
            }

            var converted = new List<string>();
            foreach (var wmv in wmvFiles)
            {
                string? webm = await WmvConversionService.ConvertToWebmAsync(wmv);
                if (webm != null) converted.Add(webm);
            }
            if (converted.Count == 0) return;

            var settings = WallpaperSettings.Load();
            settings.AddVideoFiles(converted);
            settings.Mode = "Video";
            settings.Save();
            Enable();
            _ = RefreshAllAsync();
        }

        // ---- playlist options
        public void SetIncludeSubfolders(bool enabled)
        {
            var settings = WallpaperSettings.Load();
            settings.IncludeSubfolders = enabled;
            settings.Save();
        }

        public void SetPlaybackOptions(int repeatPerVideo, int rotateEveryMinutes)
        {
            var settings = WallpaperSettings.Load();
            settings.RepeatPerVideo = Math.Clamp(repeatPerVideo, 1, 10);
            settings.RotateEveryMinutes = Math.Clamp(rotateEveryMinutes, 0, 120);
            settings.RepeatsDone = 0;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public int RemoveMissingVideos()
        {
            var settings = WallpaperSettings.Load();
            int removed = settings.RemoveMissingVideos();
            if (removed > 0) { settings.Save(); _ = RefreshAllAsync(); }
            return removed;
        }

        // ---- time-of-day schedule (mode switching)
        private System.Windows.Forms.Timer? _scheduleTimer;
        private int _lastScheduleRule = -2;

        public void SetSchedule(bool enabled, List<WallpaperScheduleRule> rules)
        {
            var settings = WallpaperSettings.Load();
            settings.ScheduleEnabled = enabled;
            settings.Schedule = rules;
            settings.Save();
            _lastScheduleRule = -2;       // re-evaluate immediately
            EnsureScheduleTimer();
            ScheduleTick();
        }

        public void ApplyScheduleNow() { EnsureScheduleTimer(); ScheduleTick(); }

        public void EnsureScheduleTimer()
        {
            if (_exiting || !_sessionAnimationAllowed) return;
            var settings = WallpaperSettings.Load();
            if (!NeedsSchedule(settings.ScheduleEnabled, settings.Schedule.Any(r => r.Enabled)))
            {
                DisposeTimer(ref _scheduleTimer);
                _lastScheduleRule = -2;
                return;
            }
            if (_scheduleTimer != null) return;
            _scheduleTimer = new System.Windows.Forms.Timer { Interval = 60_000 };
            _scheduleTimer.Tick += (_, _) => ScheduleTick();
            _scheduleTimer.Start();
        }

        // Applies a rule only when the ACTIVE rule changes (so a manual mode change stays until the next boundary), and never turns
        // the wallpaper on by itself.
        private void ScheduleTick(bool refreshScene = true)
        {
            if (_exiting || !_sessionAnimationAllowed) return;
            try
            {
                var settings = WallpaperSettings.Load();
                if (!settings.ScheduleEnabled || VirtualWorkspaces.OverridesSchedule) { _lastScheduleRule = -2; return; }
                var now = DateTime.Now; int minutes = now.Hour * 60 + now.Minute;
                int idx = settings.Schedule.FindIndex(r => r.Enabled && r.Contains(minutes));
                if (idx == _lastScheduleRule) return;
                _lastScheduleRule = idx;
                if (idx < 0) return;
                var rule = settings.Schedule[idx];
                if (string.Equals(settings.Mode, rule.Mode, StringComparison.Ordinal)) return;
                settings.Mode = rule.Mode;
                settings.Save();
                if (refreshScene && AnimationActive) _ = RefreshAllAsync();
            }
            catch (Exception) { /* a schedule tick must never throw into the UI loop */ }
        }

        // ---- "Weather" mode settings (each change refreshes the running wallpaper)
        /// <summary>Raised after the ONE shared weather place changed (the weather widget follows it).</summary>
        public static event Action? WeatherLocationChanged;

        public void SetWeatherLocation(string city, double lat, double lon, string source = "", string detail = "", bool followLocation = false)
        {
            var settings = WallpaperSettings.Load();
            settings.WeatherCity = city; settings.WeatherLat = lat; settings.WeatherLon = lon;
            settings.WeatherPlaceSource = source; settings.WeatherPlaceDetail = detail;
            if (followLocation) { settings.WeatherLandmarkId = LandmarkCatalog.Auto; settings.WeatherLandmarks = true; }
            settings.Save();
            try { WeatherLocationChanged?.Invoke(); } catch (Exception) { }
            _ = RefreshAllAsync();
        }

        public void SetWeatherReverseGeocode(bool on)
        {
            var settings = WallpaperSettings.Load();
            settings.WeatherReverseGeocode = on;
            settings.Save();
        }

        public void MarkWeatherLocationPrompted()
        {
            var settings = WallpaperSettings.Load();
            if (settings.WeatherLocationPrompted) return;
            settings.WeatherLocationPrompted = true;
            settings.Save();
        }

        public void SetWeatherSimulation(string sim)
        {
            var settings = WallpaperSettings.Load();
            settings.WeatherSimulation = sim;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetWindSimulation(string sim)
        {
            var settings = WallpaperSettings.Load();
            settings.WindSimulation = sim;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetTimeSimulation(string sim)
        {
            var settings = WallpaperSettings.Load();
            settings.TimeSimulation = sim;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetWeatherInfo(bool show, bool allModes, int x, int y, int scale, bool fahrenheit)
        {
            var settings = WallpaperSettings.Load();
            settings.WeatherShowInfo = show;
            settings.InfoOnAllModes = allModes;
            settings.WeatherInfoX = Math.Clamp(x, 0, 100);
            settings.WeatherInfoY = Math.Clamp(y, 0, 100);
            settings.WeatherInfoScale = Math.Clamp(scale, 40, 250);
            settings.WeatherFahrenheit = fahrenheit;
            settings.Save();
            UpdateOverlayOnly();
            _ = RefreshAllAsync();
        }

        public void SetWeatherBlock(bool show, bool card)
        {
            var settings = WallpaperSettings.Load();
            settings.WeatherShowInfo = show;
            settings.WeatherInfoCard = card;
            if (show) settings.InfoOnAllModes = true;   // as a wallpaper element it must also show over videos, images and the other modes
            settings.Save();
            UpdateOverlayOnly();
            _ = RefreshAllAsync();
        }

        public void SetInfoCard(bool card)
        {
            var settings = WallpaperSettings.Load();
            settings.WeatherInfoCard = card;
            settings.Save();
            UpdateOverlayOnly();
            _ = RefreshAllAsync();
        }

        public void SetInfoFont(string family)
        {
            var settings = WallpaperSettings.Load();
            settings.InfoFont = family;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetRainIntensity(bool glass, int percent)
        {
            var settings = WallpaperSettings.Load();
            percent = Math.Clamp(percent, 0, 200);
            if (glass)
            {
                if (settings.RainGlassIntensity == percent) return;
                settings.RainGlassIntensity = percent;
            }
            else
            {
                if (settings.RainLandscapeIntensity == percent) return;
                settings.RainLandscapeIntensity = percent;
            }
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetWeatherSpatialMode(string mode)
        {
            mode = WallpaperSettings.NormalizeSpatialPreference(mode);
            var settings = WallpaperSettings.Load();
            if (settings.WeatherSpatialMode == mode) return;
            settings.WeatherSpatialMode = mode;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetWeatherSkylinePreview(bool enabled)
        {
            var settings = WallpaperSettings.Load();
            if (settings.WeatherSkylinePreview == enabled) return;
            settings.WeatherSkylinePreview = enabled;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetWeatherPhotoFocus(int percentage)
        {
            var settings = WallpaperSettings.Load();
            percentage = Math.Clamp(percentage, 0, 100);
            if (settings.WeatherPhotoFocusX == percentage) return;
            settings.WeatherPhotoFocusX = percentage;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetWeatherGlass(bool enabled)
        {
            var settings = WallpaperSettings.Load();
            settings.WeatherGlass = enabled;
            settings.Save();
            _ = RefreshAllAsync();
        }

        /// <summary>The user's own choice of the landmark on the horizon: "Auto" (by location), "Off" or the id of any landmark, wherever the computer is.</summary>
        public void SetWeatherLandmark(string id)
        {
            if (!LandmarkCatalog.IsValid(id)) id = LandmarkCatalog.Auto;
            var settings = WallpaperSettings.Load();
            settings.WeatherLandmarkId = id; settings.WeatherLandmarks = id != LandmarkCatalog.Off;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetWeatherLandmarks(bool enabled)
        {
            var settings = WallpaperSettings.Load();
            settings.WeatherLandmarks = enabled;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetShuffle(bool shuffle)
        {
            var settings = WallpaperSettings.Load();
            settings.Shuffle = shuffle;
            settings.ShuffleHistory.Clear();
            settings.Save();
        }

        public void SetVideoEnabled(string path, bool enabled)
        {
            var settings = WallpaperSettings.Load();
            settings.SetVideoEnabled(path, enabled);
            settings.Save();
            _ = RefreshAllAsync();
        }

        // Ρυθμίσεις ήχου wallpaper video (πραγματικό DSP, βλ. σχόλιο στο WallpaperSettings) —
        // ζητήθηκε ρητά. RefreshAllAsync ώστε ένα ήδη ανοιχτό wallpaper window να ενημερώσει
        // αμέσως τον Web Audio γράφο του χωρίς επανεκκίνηση.
        public void SetAudioSettings(bool enabled, double volume, double bass, double mid, double treble)
        {
            var settings = WallpaperSettings.Load();
            settings.AudioEnabled = enabled;
            settings.AudioVolume = Math.Clamp(volume, 0, 1);
            settings.AudioBassGain = Math.Clamp(bass, -12, 12);
            settings.AudioMidGain = Math.Clamp(mid, -12, 12);
            settings.AudioTrebleGain = Math.Clamp(treble, -12, 12);
            settings.Save();
            RefreshOptionalWatchers();
            RefreshAllDebounced();
        }

        /// <summary>Drag and drop order of the video library (plan 2.1.9). The current video stays the current one; playback is not restarted.</summary>
        public void MoveVideo(int from, int insertBefore)
        {
            var settings = WallpaperSettings.Load();
            var current = settings.CurrentPlaylistFile();
            if (!PlaylistOrder.Move(settings.VideoPaths, from, insertBefore)) return;
            settings.KeepCurrentVideo(current);
            settings.Save();
        }

        public void RemoveVideo(string path)
        {
            var settings = WallpaperSettings.Load();
            var current = settings.CurrentPlaylistFile();
            settings.VideoPaths.Remove(path);
            // Το legacy VideoPath ξαναπροσθέτει το αρχείο στο playlist σε κάθε Load() (MigrateLegacyVideoPath) —
            // χωρίς αυτό, ένα βίντεο που αφαιρούσες "επέστρεφε" μόνο του.
            if (string.Equals(settings.VideoPath, path, StringComparison.OrdinalIgnoreCase)) settings.VideoPath = string.Empty;
            settings.DisabledVideoPaths.Remove(path);
            settings.ShuffleHistory.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            settings.KeepCurrentVideo(current);
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetAllVideosEnabled(bool enabled)
        {
            var settings = WallpaperSettings.Load();
            settings.SetAllVideosEnabled(enabled);
            settings.ShuffleHistory.Clear();
            settings.Save();
            _ = RefreshAllAsync();
        }

        /// <summary>2.6.0: the user pressed Pause in the video library (separate from the automatic pauses of AppActivity: fullscreen, lock, battery ...).</summary>
        public static bool UserPaused { get; private set; }

        public void TogglePause()
        {
            UserPaused = !UserPaused;
            foreach (var w in _windows) _ = w.SetPausedAsync(AppActivity.IsPausedFor(w.TargetScreen) || UserPaused);
            StateChanged?.Invoke();
        }

        public void PlayOrPauseWallpaper()
        {
            if (IsEnabled) TogglePause();
            else { UserPaused = false; Enable(); }
        }

        public void StopWallpaper()
        {
            UserPaused = false;
            if (IsEnabled) Disable();
        }

        internal static IReadOnlyList<string> AnimatedModes { get; } =
            [.. StudioWallpaperCatalog.Scenes.Select(scene => scene.Mode), "Weather", WallpaperSettings.AthensMode, "Waves", "Particles"];

        public void StepWallpaper(bool forward)
        {
            var settings = WallpaperSettings.Load();
            if (settings.Mode == "Video" && settings.PlayableVideos().Count > 0)
            {
                if (!IsEnabled) PlayOrPauseWallpaper();
                StepVideo(forward);
                return;
            }

            int current = -1;
            for (int i = 0; i < AnimatedModes.Count; i++)
                if (AnimatedModes[i] == settings.Mode) { current = i; break; }
            int next = current < 0 ? (forward ? 0 : AnimatedModes.Count - 1)
                : (current + (forward ? 1 : -1) + AnimatedModes.Count) % AnimatedModes.Count;
            SetMode(AnimatedModes[next]);
        }

        /// <summary>Next / previous video now: the shared playlist moves one step and every screen asks for the new current video (the serial makes AdvanceVideo serve it without advancing again).</summary>
        public void StepVideo(bool forward)
        {
            var s = WallpaperSettings.Load();
            if (forward) s.AdvancePlaylist(); else s.PreviousInPlaylist();
            s.AdvanceSerial++;
            s.LastRotateUtc = DateTime.UtcNow;
            s.Save();
            foreach (var w in _windows) _ = w.RunScriptAsync("if (typeof advanceVideo === 'function') advanceVideo();");
        }

        public void ClearVideo()
        {
            var settings = WallpaperSettings.Load();
            settings.VideoPaths.Clear();
            settings.ShuffleHistory.Clear();
            settings.VideoPath = string.Empty;
            settings.Mode = "Waves";
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetWaveStyle(string style)
        {
            var settings = WallpaperSettings.Load();
            settings.WaveStyle = style;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public void SetPalette(string paletteName)
        {
            var settings = WallpaperSettings.Load();
            settings.PaletteName = paletteName;
            settings.Save();
            _ = RefreshAllAsync();
        }

        // Καρφιτσώνει/ξεκαρφιτσώνει ένα συγκεκριμένο βίντεο σε μία οθόνη — ζητήθηκε ρητά
        // "διαφορετικό βίντεο ανά οθόνη" αντί για το ίδιο κοινό playlist παντού.
        public void SetScreenVideoOverride(string screenDeviceName, string? videoPath)
        {
            var settings = WallpaperSettings.Load();
            if (string.IsNullOrEmpty(videoPath)) settings.ScreenVideoOverride.Remove(screenDeviceName);
            else settings.ScreenVideoOverride[screenDeviceName] = videoPath;
            settings.Save();
            _ = RefreshAllAsync();
        }

        public string? GetScreenVideoOverride(string screenDeviceName) =>
            WallpaperSettings.Load().ScreenVideoOverride.TryGetValue(screenDeviceName, out var p) ? p : null;

        public void SetThemeMode(string themeMode)
        {
            var settings = WallpaperSettings.Load();
            settings.ThemeMode = themeMode;
            settings.Save();
            _ = RefreshAllAsync();
        }

        // Τα sliders (ταχύτητα/λάμψη/ένταση ήχου/EQ) καλούν τον setter σε ΚΑΘΕ βήμα της κίνησης — πριν, κάθε
        // βήμα έκανε refresh όλων των WebView2 (και ξανάρχιζε το video). Αποθηκεύουμε αμέσως αλλά κάνουμε ΕΝΑ
        // refresh όταν σταματήσει η κίνηση για ~150ms.
        private System.Windows.Forms.Timer? _refreshDebounce;

        private void RefreshAllDebounced()
        {
            if (!Active) return;
            if (_refreshDebounce == null)
            {
                _refreshDebounce = new System.Windows.Forms.Timer { Interval = 150 };
                _refreshDebounce.Tick += (_, _) => { _refreshDebounce!.Stop(); _ = RefreshAllAsync(); };
            }
            _refreshDebounce.Stop();
            _refreshDebounce.Start();
        }

        public void SetWaveTuning(double speed, double glow, double thickness)
        {
            var settings = WallpaperSettings.Load();
            settings.WaveSpeed = speed;
            settings.GlowIntensity = glow;
            settings.LineThickness = thickness;
            settings.Save();
            RefreshAllDebounced();
        }

        public void SetPerformanceMode(string mode)
        {
            if (string.IsNullOrWhiteSpace(mode)) mode = "Balanced";
            var settings = WallpaperSettings.Load();
            settings.PerformanceMode = mode;
            settings.Save();
            var app = AppSettings.Load();
            app.WallpaperPerformanceMode = mode;
            app.Save();
            _ = RefreshAllAsync();
        }
    }
}
