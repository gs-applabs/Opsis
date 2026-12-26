using System;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace MotionDesk.Services
{
    // Ελέγχει τα GitHub releases του project για νεότερη έκδοση. Η ίδια λογική με το self-update
    // του GearWin (ζητήθηκε ρητά, portαρισμένο μέσω του ήδη δουλεμένου/ζωντανά δοκιμασμένου port
    // στο OpsisNewsCrawler — UpdateChecker.cs/UpdateInstaller.cs εκεί): μόνο το δημόσιο releases API,
    // μόνο asset αυτού του ίδιου repo (https, github.com, ακριβές path/filename), επαλήθευση SHA-256
    // πριν τρέξει οτιδήποτε. Ποτέ δεν κατεβάζει/τρέχει τίποτα από μόνο του χωρίς κλικ του χρήστη.
    public static class UpdateCheckService
    {
        public const string Repository = "gs-applabs/Opsis";
        private const string SetupName = "OpsisSetup.exe";

        // The installer names development/release output using its compiled
        // four-part version. Accept that exact release identity as well as the
        // historical canonical asset; never accept an arbitrary EXE name.
        private static string? VersionedSetupName(string tag) =>
            TryParseStableReleaseTag(tag, out var version) ? "OpsisSetup-" + version.ToString() + ".exe" : null;

        internal static string? ResolveSetupAssetName(string? url, string tag)
        {
            if (IsReleaseAssetUrl(url, tag, SetupName)) return SetupName;
            var versioned = VersionedSetupName(tag);
            return versioned != null && IsReleaseAssetUrl(url, tag, versioned) ? versioned : null;
        }
        private static readonly string DownloadPrefix = $"https://github.com/{Repository}/releases/download/";
        // the account was renamed: GitHub redirects the old name, so older releases and links stay trusted too (this check only)
        private static readonly string OldDownloadPrefix = "https://github.com/giorstergiopoulos-design/Opsis/releases/download/";

        // Ζητήθηκε ρητά (v2.0 handoff, update mechanism βάσει GearWin): έλεγχος σε ΚΑΘΕ εκκίνηση και
        // μετά κάθε ~12 ώρες — αντικαθιστά το προηγούμενο "μία φορά τον μήνα".
        public static readonly TimeSpan AutoCheckInterval = TimeSpan.FromHours(12);
        private static readonly string LatestReleaseApi = $"https://api.github.com/repos/{Repository}/releases/latest";
        private static readonly HttpClient Http = CreateClient();

        public sealed record UpdateInfo(Version Version, string PageUrl, string? SetupUrl, string? ChecksumUrl, string? Sha256, string Tag)
        {
            // Optional for historical release metadata. When present it is an
            // exact payload length, not just a progress estimate.
            public long? SetupBytes { get; init; }
            public bool CanInstallAutomatically => SetupUrl is not null && (Sha256 is not null || ChecksumUrl is not null);
        }

        public sealed record CheckResult(bool Succeeded, UpdateInfo? Update);

        // A release can be changed between the visible offer and the explicit
        // install click. Never silently substitute a different package.
        internal static bool SameReviewedOffer(UpdateInfo reviewed,CheckResult current) =>
            current.Succeeded&&current.Update is {} fresh&&reviewed.CanInstallAutomatically&&fresh.CanInstallAutomatically&&
            reviewed.Version==fresh.Version&&reviewed.Tag==fresh.Tag&&reviewed.PageUrl==fresh.PageUrl&&
            reviewed.SetupUrl==fresh.SetupUrl&&reviewed.ChecksumUrl==fresh.ChecksumUrl&&
            string.Equals(reviewed.Sha256,fresh.Sha256,StringComparison.OrdinalIgnoreCase)&&reviewed.SetupBytes==fresh.SetupBytes;

        private static HttpClient CreateClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Opsis-UpdateCheck");
            c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return c;
        }

        public static Version CurrentVersion => AppVersion.Number;

        internal sealed record PluginRelease(string Tag, string PageUrl, string? AssetUrl, string? Sha256, long Size, Version? CrawlerProductVersion = null);
        internal const long MaxPluginPackageBytes = 512L * 1024 * 1024;

        // Crawler publishes a real product version separately from its pinned DLL ABI.
        // Never compare the contract assembly version (1.0.0.0) with a release tag.
        internal static Version? ReadCrawlerProductVersion(string? text)
        {
            if (text == null || !Regex.IsMatch(text, @"\Av?\d{1,5}\.\d{1,5}\.\d{1,5}(?:\.\d{1,5})?\z") ||
                !Version.TryParse(text.TrimStart('v'), out var v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        internal static async Task<PluginRelease> CheckPluginReleaseAsync(string repository, string? asset, CancellationToken ct)
        {
            if (!((repository == "gs-applabs/san-shmera" && asset == "Chronikologio-Plugin.zip") ||
                  (repository == "gs-applabs/OpsisMediaSuite" && asset == "MediaSuite-Plugin.zip") ||
                  (repository == "gs-applabs/OpsisNewsCrawler" && asset == "NewsCrawler-Plugin.zip")))
                throw new InvalidOperationException("Untrusted plugin release source.");
            var json = await Http.GetStringAsync($"https://api.github.com/repos/{repository}/releases/latest", ct);
            if (json.Length > 2 * 1024 * 1024) throw new InvalidDataException("Release metadata too large.");
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            PluginCapabilityManifest.RequireUniqueFields(root);
            if (root.GetProperty("draft").ValueKind != JsonValueKind.False ||
                root.GetProperty("prerelease").ValueKind != JsonValueKind.False)
                throw new InvalidDataException("Not a stable plugin release.");
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!Regex.IsMatch(tag, @"\A[A-Za-z0-9._+-]{1,128}\z") || tag is "." or "..")
                throw new InvalidDataException("Invalid release tag.");
            var page = $"https://github.com/{repository}/releases/tag/{Uri.EscapeDataString(tag)}";
            Version? crawlerVersion = repository == "gs-applabs/OpsisNewsCrawler"
                ? ReadCrawlerProductVersion(tag) ?? throw new InvalidDataException("Invalid Crawler product version.")
                : null;
            if (asset == null) return new PluginRelease(tag, page, null, null, 0, crawlerVersion);
            var assets = root.GetProperty("assets");
            if (assets.ValueKind != JsonValueKind.Array || assets.GetArrayLength() > 200)
                throw new InvalidDataException("Invalid release assets.");
            PluginRelease? found = null;
            foreach (var item in assets.EnumerateArray())
            {
                PluginCapabilityManifest.RequireUniqueFields(item);
                if (!string.Equals(item.GetProperty("name").GetString(), asset, StringComparison.OrdinalIgnoreCase)) continue;
                if (found != null) throw new InvalidDataException("Ambiguous plugin release asset.");
                var expectedUrl = $"https://github.com/{repository}/releases/download/{Uri.EscapeDataString(tag)}/{asset}";
                if (item.GetProperty("browser_download_url").GetString() != expectedUrl ||
                    item.GetProperty("name").GetString() != asset ||
                    !item.GetProperty("size").TryGetInt64(out long size) || size <= 0 || size > MaxPluginPackageBytes)
                    throw new InvalidDataException("Invalid plugin release asset.");
                var digest = item.TryGetProperty("digest", out var value) && value.ValueKind == JsonValueKind.String
                    ? ParseDigest(value.GetString()) : null;
                found = new PluginRelease(tag, page, digest == null ? null : expectedUrl, digest, size, crawlerVersion);
            }
            return found ?? new PluginRelease(tag, page, null, null, 0, crawlerVersion);
        }


        public static async Task<CheckResult> CheckAsync(CancellationToken ct = default)
        {
            try
            {
                var json = await Http.GetStringAsync(LatestReleaseApi, ct);
                return InterpretRelease(json, CurrentVersion);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                return new CheckResult(false, null); // offline, rate-limited, no releases yet…
            }
            catch (Exception) { return new CheckResult(false, null); }
        }

        // Keep transport errors and malformed metadata distinct from a valid current/older release.
        internal static CheckResult InterpretRelease(string json, Version current)
        {
            try
            {
                var release = Parse(json, new Version(0, 0));
                return release == null ? new CheckResult(false, null)
                    : new CheckResult(true, CompareProductVersions(release.Version, current) > 0 ? release : null);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
            {
                return new CheckResult(false, null);
            }
        }

        public static UpdateInfo? Parse(string json, Version current)
        {
            if (json.Length > 2 * 1024 * 1024) return null;
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                PluginCapabilityManifest.RequireUniqueFields(root);
                if (root.TryGetProperty("draft", out var draft) && draft.ValueKind != JsonValueKind.False) return null;
                if (root.TryGetProperty("prerelease", out var pre) && pre.ValueKind != JsonValueKind.False) return null;
                if (!root.TryGetProperty("tag_name", out var tagNode) || tagNode.ValueKind != JsonValueKind.String) return null;
                var tag = tagNode.GetString() ?? "";
                if (!Regex.IsMatch(tag, @"\A[A-Za-z0-9._+-]{1,128}\z") ||
                    !TryParseStableReleaseTag(tag, out var latest) || CompareProductVersions(latest, current) <= 0) return null;

                string page = $"https://github.com/{Repository}/releases";
                if (root.TryGetProperty("html_url", out var h))
                {
                    if (h.ValueKind != JsonValueKind.String) return null;
                    page = h.GetString() ?? "";
                }
                if (!IsReleasePageUrl(page, tag)) return null;

                string? setup = null, sum = null, digest = null, setupAssetName = null, sumAssetName = null;
                string? versionedName = VersionedSetupName(tag);
                long? setupBytes = null;
                bool setupSeen = false, sumSeen = false;
                if (root.TryGetProperty("assets", out var assets))
                {
                    if (assets.ValueKind != JsonValueKind.Array || assets.GetArrayLength() > 200) return null;
                    foreach (var asset in assets.EnumerateArray())
                    {
                        PluginCapabilityManifest.RequireUniqueFields(asset);
                        if (!asset.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String) return null;
                        var name = n.GetString();
                        bool isSetup = string.Equals(name, SetupName, StringComparison.OrdinalIgnoreCase) ||
                            (versionedName != null && string.Equals(name, versionedName, StringComparison.OrdinalIgnoreCase));
                        bool isChecksum = string.Equals(name, SetupName + ".sha256", StringComparison.OrdinalIgnoreCase) ||
                            (versionedName != null && string.Equals(name, versionedName + ".sha256", StringComparison.OrdinalIgnoreCase));
                        if (!isSetup && !isChecksum) continue;
                        if ((isSetup && setupSeen) || (!isSetup && sumSeen)) return null;
                        if (isSetup) setupSeen = true; else sumSeen = true;
                        if (!asset.TryGetProperty("browser_download_url", out var du) || du.ValueKind != JsonValueKind.String ||
                            !IsReleaseAssetUrl(du.GetString(), tag, name!)) return null;
                        if (asset.TryGetProperty("size", out var size))
                        {
                            if (size.ValueKind != JsonValueKind.Number || !size.TryGetInt64(out long bytes) ||
                                bytes <= 0 || bytes > (isSetup ? UpdateInstallerService.MaxSetupBytes : 4096L))
                                return null;
                            if (isSetup) setupBytes = bytes;
                        }
                        if (isSetup)
                        {
                            setup = du.GetString();
                            setupAssetName = name;
                            digest = ParseDigest(asset.TryGetProperty("digest", out var dg) && dg.ValueKind == JsonValueKind.String ? dg.GetString() : null);
                        }
                        else { sum = du.GetString(); sumAssetName = name; }
                    }
                }
                // A sidecar must belong to the selected installer, not merely the release.
                if (setupAssetName == null || sumAssetName != setupAssetName + ".sha256") sum = null;
                return new UpdateInfo(latest, page, setup, sum, digest, tag) { SetupBytes = setupBytes };
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException) { return null; }
        }

        internal static bool IsReleasePageUrl(string page, string tag)
        {
            string root = $"https://github.com/{Repository}/releases";
            return string.Equals(page, root, StringComparison.Ordinal) ||
                string.Equals(page, root + "/tag/" + Uri.EscapeDataString(tag), StringComparison.Ordinal);
        }

        // true ΜΟΝΟ για https://github.com/<αυτό το repo>/releases/download/... — τίποτα άλλο.
        public static bool IsTrustedDownloadUrl(string? url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host == "github.com"
            && string.IsNullOrEmpty(u.UserInfo) && (url!.StartsWith(DownloadPrefix, StringComparison.Ordinal) || url.StartsWith(OldDownloadPrefix, StringComparison.Ordinal));

        internal static bool IsReleaseAssetUrl(string? url, string tag, string asset)
        {
            if (!IsTrustedDownloadUrl(url) || string.IsNullOrWhiteSpace(tag) || tag.Contains('/') || tag.Contains('\\') ||
                !AllowedSetupAsset(tag, asset)) return false;
            string suffix = Uri.EscapeDataString(tag) + "/" + asset;
            return string.Equals(url, DownloadPrefix + suffix, StringComparison.Ordinal) ||
                string.Equals(url, OldDownloadPrefix + suffix, StringComparison.Ordinal);
        }

        private static bool AllowedSetupAsset(string tag, string asset)
        {
            if (asset == SetupName || asset == SetupName + ".sha256") return true;
            var versioned = VersionedSetupName(tag);
            return versioned != null && (asset == versioned || asset == versioned + ".sha256");
        }

        // "sha256:ABC..." -> "abc..." (64 hex digits), οτιδήποτε άλλο null.
        public static string? ParseDigest(string? digest)
        {
            if (string.IsNullOrWhiteSpace(digest) || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) return null;
            var hex = digest[7..].Trim().ToLowerInvariant();
            return Regex.IsMatch(hex, "^[0-9a-f]{64}$") ? hex : null;
        }

        // Stable updater accepts canonical three/four-part tags only; never strip
        // an RC/beta suffix to turn a pre-release into a stable executable.
        internal static bool TryParseStableReleaseTag(string tag, out Version version)
        {
            version = null!;
            if (string.IsNullOrEmpty(tag)) return false;
            string number = tag[0] is 'v' or 'V' ? tag[1..] : tag;
            return Regex.IsMatch(number, @"\A[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?\z") &&
                Version.TryParse(number, out version!) && version.ToString() == number;
        }

        internal static int CompareProductVersions(Version left, Version right)
        {
            static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
            return Normalize(left).CompareTo(Normalize(right));
        }

        internal static bool ShouldNotifyRelease(Version current, Version found, string? lastNotifiedTag, Version? acceptedInSession = null)
        {
            if (CompareProductVersions(found, current) <= 0 ||
                (acceptedInSession != null && CompareProductVersions(found, acceptedInSession) <= 0)) return false;
            return string.IsNullOrWhiteSpace(lastNotifiedTag) ||
                !TryParseStableReleaseTag(lastNotifiedTag, out var seen) || CompareProductVersions(found, seen) > 0;
        }

        public static bool TryParseVersion(string text, out Version version)
        {
            text = text.Trim().TrimStart('v', 'V');
            var dash = text.IndexOfAny(new[] { '-', '+' });
            if (dash >= 0) text = text[..dash];
            return Version.TryParse(text, out version!);
        }

        // Έλεγχος "due" χρησιμοποιημένος από το tray: επιστρέφει update όταν υπάρχει ΚΑΙ το όριο
        // (ή η πρώτη φορά) το επιτρέπει.
        public static async Task<UpdateInfo?> CheckIfDueAsync(CancellationToken ct = default)
        {
            var settings = AppSettings.Load();
            if (!settings.UpdateCheckEnabled) return null;
            var now = DateTime.UtcNow;
            if (settings.LastUpdateCheckUtc <= now && now - settings.LastUpdateCheckUtc < AutoCheckInterval) return null;
            var result = await CheckAsync(ct);
            ct.ThrowIfCancellationRequested();
            if (result.Succeeded)
            {
                if (!AppSettings.Peek().UpdateCheckEnabled) return null;
                AppSettings.Update(s => s.LastUpdateCheckUtc = DateTime.UtcNow);
            }
            return result.Update;
        }
    }
}
