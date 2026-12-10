using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Diagnostics;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

// Uses the existing verified transfer and locked-handle execution. Never runs
// an unsigned URL or an ambiguous release asset; no background update checks.
internal static class FamilyInstallerService
{
    internal sealed record Release(string Tag, string Name, string Url, string Sha256, long Size);
    private const long MaxBytes = 1024L * 1024 * 1024;
    private static readonly HashSet<string> Repositories = new(StringComparer.Ordinal)
    { "OpsisNewsCrawler", "san-shmera", "GearWin", "Kombos", "OpsisMediaSuite" };
    internal static bool Supports(FamilyApp app) =>
        app.Owner == "gs-applabs" && Repositories.Contains(app.Repo) &&
        !string.IsNullOrEmpty(app.InstallerAssetPattern) && app.InstallerAssetPattern.Length <= 200;

    internal static Release? Parse(FamilyApp app, string json)
    {
        if (!Supports(app)) return null;
        if (json.Length > 2 * 1024 * 1024) return null;
        JsonDocument parsed;
        try { parsed = JsonDocument.Parse(json); }
        catch (JsonException) { return null; }
        using var doc = parsed;
        var root = doc.RootElement;
        try { PluginCapabilityManifest.RequireUniqueFields(root); }
        catch (InvalidDataException) { return null; }
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("prerelease", out var pre) || pre.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("tag_name", out var tagNode) || tagNode.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array ||
            assets.GetArrayLength() > 200) return null;
        string tag = tagNode.GetString() ?? "";
        if (!Regex.IsMatch(tag, @"\A[A-Za-z0-9._+-]{1,128}\z") || tag is "." or "..") return null;
        if (app.Repo == "san-shmera" && tag != "v2.0.0") return null;
        Regex pattern;
        try { pattern = new Regex(app.InstallerAssetPattern!, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); }
        catch (ArgumentException) { return null; }
        var candidates = new List<Release>();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in assets.EnumerateArray())
        {
            try { PluginCapabilityManifest.RequireUniqueFields(asset); }
            catch (InvalidDataException) { return null; }
            if (asset.ValueKind != JsonValueKind.Object || !asset.TryGetProperty("name", out var n) ||
                n.ValueKind != JsonValueKind.String) continue;
            string name = n.GetString() ?? "";
            if (!seenNames.Add(name)) return null;
            if (!Regex.IsMatch(name, @"\A[A-Za-z0-9._+-]{1,180}\.exe\z", RegexOptions.IgnoreCase)) continue;
            try { if (!pattern.IsMatch(name)) continue; }
            catch (RegexMatchTimeoutException) { return null; }
            string expectedUrl = $"https://github.com/{app.Owner}/{app.Repo}/releases/download/{Uri.EscapeDataString(tag)}/{Uri.EscapeDataString(name)}";
            if (!asset.TryGetProperty("browser_download_url", out var u) || u.ValueKind != JsonValueKind.String ||
                !string.Equals(u.GetString(), expectedUrl, StringComparison.Ordinal) ||
                !asset.TryGetProperty("size", out var sizeNode) || sizeNode.ValueKind != JsonValueKind.Number ||
                !sizeNode.TryGetInt64(out long size) ||
                size is <= 0 or > MaxBytes ||
                !asset.TryGetProperty("digest", out var digestNode) || digestNode.ValueKind != JsonValueKind.String) return null;
            var digest = UpdateCheckService.ParseDigest(digestNode.GetString());
            if (digest == null) return null;
            candidates.Add(new Release(tag, name, expectedUrl, digest, size));
        }
        return candidates.Count == 1 ? candidates[0] : null;
    }

    internal static async Task<Release?> FindAsync(FamilyApp app, CancellationToken ct)
    {
        if (!Supports(app)) return null;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Opsis-Family");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        string releasePath = app.Repo == "san-shmera" ? "tags/v2.0.0" : "latest";
        var json = await http.GetStringAsync($"https://api.github.com/repos/{app.Owner}/{app.Repo}/releases/{releasePath}", ct);
        return Parse(app, json);
    }

    internal sealed record InstallerReview(string PublisherMetadata, string SignatureStatus);

    // Keep the verified file locked through both approval and process creation.
    // SHA-256 proves the expected bytes; certificate metadata alone does not prove trust.
    internal static T? ReviewVerified<T>(string path, string digest,
        Func<InstallerReview, bool> approve, Func<T> launch, CancellationToken ct) where T : class
    {
        ct.ThrowIfCancellationRequested();
        using var locked = UpdateInstallerService.OpenVerified(path, digest, ct, MaxBytes);
        string publisher = "Unknown / Άγνωστος";
        try
        {
            using var cert = System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(path);
            publisher = cert.Subject;
        }
        catch (System.Security.Cryptography.CryptographicException) { }
        var review = new InstallerReview(publisher, AuthenticodeVerifier.VerifyOffline(path));
        ct.ThrowIfCancellationRequested();
        if (!approve(review)) return null;
        ct.ThrowIfCancellationRequested();
        return launch();
    }

    internal static async Task<int?> InstallAsync(Release release, IProgress<double>? progress,
        Func<InstallerReview, bool> approve, CancellationToken ct)
    {
        string root = Path.Combine(UpdateInstallerService.UpdateDir, "family");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(root);
        Directory.CreateDirectory(root);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(root);
        string stage = Path.Combine(root, Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Opsis-Family");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(15));
            await UpdateInstallerService.DownloadVerifiedPayloadAsync(http, release.Url, stage, release.Sha256, release.Size, progress, timeout.Token, expectedBytes: release.Size);
            if (new FileInfo(stage).Length != release.Size) throw new InvalidDataException("Installer size mismatch.");
            ct.ThrowIfCancellationRequested();
            var process = ReviewVerified(stage, release.Sha256, approve,
                () => Process.Start(new ProcessStartInfo(stage) { UseShellExecute = true, WorkingDirectory = root })
                    ?? throw new InvalidOperationException("Installer did not start."), ct);
            if (process == null) return null;
            using (process)
            {
                // User sees the regular sibling installer; never silently elevate
                // or force-close Opsis. Once started, don't cancel its own wizard.
                await process.WaitForExitAsync();
                return process.ExitCode;
            }
        }
        finally
        {
            try { File.Delete(stage); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
