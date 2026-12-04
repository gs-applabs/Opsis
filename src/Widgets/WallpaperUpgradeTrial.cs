using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace MotionDesk.Widgets;

/// <summary>Explicit session-only preview of an independently reviewed local WebM.
/// A ticket is not a signature or production authorization. No settings are written.</summary>
internal sealed class WallpaperUpgradeTrial : IDisposable
{
    private readonly FileStream _lease;
    internal string Mode { get; }
    internal string OriginalPath { get; }
    internal string CandidatePath { get; }
    internal string WallpaperId { get; }
    internal string Collection { get; }
    internal string Profile { get; }
    internal string Uri => new System.Uri(CandidatePath).AbsoluteUri;

    private WallpaperUpgradeTrial(FileStream lease, string mode, string original, string candidate,
        string id, string collection, string profile)
    {
        _lease = lease; Mode = mode; OriginalPath = original; CandidatePath = candidate;
        WallpaperId = id; Collection = collection; Profile = profile;
    }

    private static string LocalFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
            throw new InvalidDataException("A local absolute file is required.");
        string full = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(full)!).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new InvalidDataException("A local drive is required.");
        if (!File.Exists(full)) throw new FileNotFoundException("Trial file not found.", full);
        if ((File.GetAttributes(full) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new InvalidDataException("Linked or nonregular files are not allowed.");
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(full)!); dir != null; dir = dir.Parent)
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked directories are not allowed.");
        return full;
    }

    private static bool Sha(string value) =>
        value.Length == 64 && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    internal static WallpaperUpgradeTrial Open(string ticketPath)
    {
        ticketPath = LocalFile(ticketPath);
        if (!ticketPath.EndsWith("-TRIAL.json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select an explicit -TRIAL.json ticket.");
        using var ticket = new FileStream(ticketPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (ticket.Length is <= 0 or > 16384) throw new InvalidDataException("Invalid ticket size.");
        using var doc = JsonDocument.Parse(ticket, new JsonDocumentOptions { MaxDepth = 8 });
        var root = doc.RootElement;
        var required = new HashSet<string>(StringComparer.Ordinal)
        {
            "schema","scope","collection","wallpaperId","mode","originalPath","originalFingerprint",
            "candidatePath","candidateSHA256","candidateBytes","profile","bundleFingerprint","productionEligible"
        };
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Any(p => !required.Remove(p.Name)) || required.Count != 0)
            throw new InvalidDataException("Invalid or duplicate trial fields.");
        string S(string key) => root.GetProperty(key).GetString() ?? throw new InvalidDataException("Missing trial field.");
        string mode = S("mode"), collection = S("collection"), id = S("wallpaperId"), expected = S("candidateSHA256");
        if (root.GetProperty("schema").GetInt32() != 1 || S("scope") != "desktop-session-trial-only" ||
            root.GetProperty("productionEligible").ValueKind != JsonValueKind.False ||
            mode is not ("Page" or "Image" or "Video") || collection is not ("standard" or "add-on") ||
            id.Length is < 1 or > 80 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ||
            !Sha(expected) || !Sha(S("originalFingerprint")) || !Sha(S("bundleFingerprint")))
            throw new InvalidDataException("Unsupported trial identity.");
        var p = root.GetProperty("profile").EnumerateArray().Select(v => v.GetInt32()).ToArray();
        if (p.Length != 3 || (p[0],p[1],p[2]) is not ((960,540,24) or (1280,720,30) or (1920,1080,30) or (1920,1080,60) or (3840,2160,60)))
            throw new InvalidDataException("Unsupported trial profile.");
        long bytes = root.GetProperty("candidateBytes").GetInt64();
        if (bytes is <= 0 or > 512L*1024*1024) throw new InvalidDataException("Invalid candidate size.");
        string original = LocalFile(S("originalPath")), candidate = LocalFile(S("candidatePath"));
        if (!candidate.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) || SamePath(original,candidate))
            throw new InvalidDataException("A separate WebM candidate is required.");
        // On Windows retain a read-only lease denying writes/deletion for the preview lifetime.
        // This is a trusted-local trial, not a sandbox against malicious concurrent directory changes.
        var lease = new FileStream(candidate, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (lease.Length != bytes || lease.Length < 4 || lease.ReadByte()!=0x1a || lease.ReadByte()!=0x45 ||
                lease.ReadByte()!=0xdf || lease.ReadByte()!=0xa3)
                throw new InvalidDataException("Candidate length or EBML header mismatch.");
            lease.Position=0;
            if (!Convert.ToHexString(SHA256.HashData(lease)).Equals(expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Candidate SHA-256 mismatch.");
            lease.Position=0;
            return new WallpaperUpgradeTrial(lease,mode,original,candidate,id,collection,$"{p[0]} × {p[1]} / {p[2]} FPS");
        }
        catch { lease.Dispose(); throw; }
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(a,b,OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    internal bool Matches(string mode, string? original, bool hasPinnedVideo)
    {
        if (mode != Mode || string.IsNullOrEmpty(original) || (mode == "Video" && hasPinnedVideo)) return false;
        try { return SamePath(OriginalPath, LocalFile(original)); }
        catch (Exception) { return false; }
    }

    public void Dispose() => _lease.Dispose();
}
