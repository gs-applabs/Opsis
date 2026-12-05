using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>
/// Opt-in previous-binary recovery after a failed profile migration. Never
/// automatically runs a setup or treats a damaged JSON profile as authority.
/// A previous installer must already have been downloaded AND SHA-256 checked
/// by Opsis. No candidate means the app keeps its safe profile rollback only.
/// </summary>
internal static class VerifiedRollbackService
{
    private sealed record Candidate(string Version, string Sha256, string FileName);
    private static string Root => Path.Combine(AppPaths.AppDataFolder, "rollback");
    private static string Metadata => Path.Combine(Root, "candidate.json");
    private static string FailedProfile => Path.Combine(Root, "failed-profile.txt");
    private const long MaxBytes = 150L * 1024 * 1024;

    internal static bool ValidDigest(string? digest) => digest is { Length: 64 } && digest.All(Uri.IsHexDigit);
    internal static string ArchiveName(string version, string digest) => "OpsisSetup-" + version + "-" + digest.ToLowerInvariant() + ".exe";
    private static bool SafeExisting(string path)
    {
        try
        {
            UpdateInstallerService.ValidateLocalFileDestination(path);
            return File.Exists(path) && PackagePaths.IsExistingUnlinkedPath(Root, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { return false; }
    }

    // Use the same handle for the byte quota and read; never recover
    // executable authority from a backup or staging file.
    internal static byte[] ReadBoundedMetadata(string path, int maximum)
    {
        if (maximum is <= 0 or > 4096) throw new ArgumentOutOfRangeException(nameof(maximum));
        UpdateInstallerService.ValidateLocalFileDestination(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        UpdateInstallerService.ValidateLocalFileDestination(path);
        long length = stream.Length;
        if (length <= 0 || length > maximum) throw new InvalidDataException("Rollback metadata exceeds quota.");
        var bytes = new byte[(int)length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Rollback metadata changed during read.");
        return bytes;
    }

    private static string ReadBoundedText(string path, int maximum)
    {
        using var bytes = new MemoryStream(ReadBoundedMetadata(path, maximum), writable: false);
        using var reader = new StreamReader(bytes, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    internal static void ValidateMetadataDestination(string path, int maximum)
    {
        if (maximum is <= 0 or > 4096) throw new ArgumentOutOfRangeException(nameof(maximum));
        foreach (var destination in new[] { path, path + ".bak" })
        {
            UpdateInstallerService.ValidateLocalFileDestination(destination);
            if (File.Exists(destination) && new FileInfo(destination).Length > maximum)
                throw new InvalidDataException("Rollback metadata destination exceeds quota; existing bytes retained.");
        }
    }
    private static bool ValidArchiveName(string version, string digest, string? name) =>
        name == ArchiveName(version, digest) || name == "OpsisSetup-" + version + ".exe"; // read legacy metadata only

    internal static void ArchiveCurrentInstallerBeforeUpdate()
    {
        try
        {
            var source = Path.Combine(UpdateInstallerService.UpdateDir, "OpsisSetup.exe");
            var shaFile = source + ".sha256";
            if (!File.Exists(source) || !File.Exists(shaFile) ||
                !PackagePaths.IsExistingUnlinkedPath(UpdateInstallerService.UpdateDir, source) ||
                !PackagePaths.IsExistingUnlinkedPath(UpdateInstallerService.UpdateDir, shaFile) || new FileInfo(shaFile).Length > 4096) return;
            if (new FileInfo(source).Length is <= 0 or > MaxBytes) return;
            var digest = ReadBoundedText(shaFile, 4096).Trim();
            if (!ValidDigest(digest)) return;
            using var stream = UpdateInstallerService.OpenVerified(source, digest, maxBytes: MaxBytes);
            var version = FileVersionInfo.GetVersionInfo(source).ProductVersion;
            if (!string.Equals(version, AppVersion.Short, StringComparison.Ordinal)) return;
            MotionDesk.Containers.NativeMigration.RejectReparsePath(Root);
            Directory.CreateDirectory(Root);
            ValidateMetadataDestination(Metadata, 4096);
            var fileName = ArchiveName(AppVersion.Short, digest);
            var dest = Path.Combine(Root, fileName);
            var stage = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".part");
            try
            {
                UpdateInstallerService.ValidateLocalFileDestination(dest);
                if (!File.Exists(dest))
                {
                    using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { stream.CopyTo(output); output.Flush(flushToDisk: true); }
                    using (UpdateInstallerService.OpenVerified(stage, digest, maxBytes: MaxBytes)) { }
                    UpdateInstallerService.ValidateLocalFileDestination(dest);
                    File.Move(stage, dest, overwrite: false);
                }
                if (!SafeExisting(dest)) return;
                using (UpdateInstallerService.OpenVerified(dest, digest, maxBytes: MaxBytes)) { }
                // Content-addressed archive first, metadata last. Never overwrite
                // a previously recorded candidate before its replacement is complete.
                ValidateMetadataDestination(Metadata, 4096);
                AtomicFile.WriteAllText(Metadata, JsonSerializer.Serialize(new Candidate(AppVersion.Short, digest, fileName)));
            }
            finally { try { File.Delete(stage); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException)
        { RotatingLogger.Write("Rollback archive unavailable: " + ex.GetType().Name); }
    }

    internal static void NoteProfileFailed(string name)
    {
        if (!string.Equals(name, "Last Session", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            if (!TryGetVerifiedCandidate(out _, out _)) return;
            MotionDesk.Containers.NativeMigration.RejectReparsePath(Root);
            Directory.CreateDirectory(Root);
            ValidateMetadataDestination(FailedProfile, 128);
            AtomicFile.WriteAllText(FailedProfile, AppVersion.Short);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        { RotatingLogger.Write("Profile rollback marker unavailable: " + ex.GetType().Name); }
    }

    internal static bool TryConsumeOffer(out string setupPath, out string sha256)
    {
        setupPath = sha256 = string.Empty;
        try
        {
            if (!SafeExisting(FailedProfile) || new FileInfo(FailedProfile).Length > 128) return false;
            var failedAt = ReadBoundedText(FailedProfile, 128).Trim();
            UpdateInstallerService.ValidateLocalFileDestination(FailedProfile);
            File.Delete(FailedProfile); // prompt once; no repeating on every startup
            return failedAt == AppVersion.Short && TryGetVerifiedCandidate(out setupPath, out sha256);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) { return false; }
    }

    private static Candidate? ParseCandidate(byte[] bytes)
    {
        ReadOnlyMemory<byte> json = bytes;
        if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
            json = json.Slice(3);
        using var doc = JsonDocument.Parse(json);
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        return doc.RootElement.Deserialize<Candidate>();
    }

    private static bool TryGetVerifiedCandidate(out string setupPath, out string sha256)
    {
        setupPath = sha256 = string.Empty;
        try
        {
            if (!SafeExisting(Metadata) || new FileInfo(Metadata).Length > 4096) return false;
            // Do not recover executable authority from an arbitrary .bak or .tmp.
            var row = ParseCandidate(ReadBoundedMetadata(Metadata, 4096));
            if (row == null || row.Version == AppVersion.Short ||
                !Version.TryParse(row.Version, out var prior) || prior >= AppVersion.Number ||
                !ValidDigest(row.Sha256) || !ValidArchiveName(row.Version, row.Sha256, row.FileName)) return false;
            var candidate = Path.Combine(Root, row.FileName);
            if (!SafeExisting(candidate) || new FileInfo(candidate).Length is <= 0 or > MaxBytes) return false;
            using var fs = UpdateInstallerService.OpenVerified(candidate, row.Sha256, maxBytes: MaxBytes);
            if (!string.Equals(FileVersionInfo.GetVersionInfo(candidate).ProductVersion, row.Version, StringComparison.Ordinal)) return false;
            setupPath = candidate; sha256 = row.Sha256;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException)
        { return false; }
    }
}
