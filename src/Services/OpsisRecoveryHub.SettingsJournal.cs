using System.Security.Cryptography;
using System.Text.Json;

namespace MotionDesk.Services;

public static partial class OpsisRecoveryHub
{
    // One restore owner. This is a bounded write-ahead record for the existing
    // owned-settings restore, not a second backup/restore engine.
    private sealed record SettingsRestoreEntry(string RelativePath, string? BeforeSha256, string AfterSha256);
    private sealed record SettingsRestoreJournal(int Schema, string Id, string SafetySnapshotId,
        string Phase, SettingsRestoreEntry[] Entries);
    private static string SettingsJournalPath => Path.Combine(Root, "settings-restore-journal.json");
    private const int SettingsJournalLimit = 256 * 1024;
    private static string RestoreDigest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static SettingsRestoreJournal? ReadSettingsRestoreJournal()
    {
        string path = SettingsJournalPath;
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        FileStream opened;
        try { opened = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        using var stream = opened;
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        long length = stream.Length;
        if (length is <= 0 or > SettingsJournalLimit) throw new InvalidDataException("Invalid restore journal size.");
        var bytes = new byte[(int)length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Restore journal changed during read.");
        using var doc = JsonDocument.Parse(bytes);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Invalid restore journal root.");
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        foreach (var field in new[] { "Schema", "Id", "SafetySnapshotId", "Phase", "Entries" })
            if (!doc.RootElement.TryGetProperty(field, out _)) throw new InvalidDataException("Missing restore journal field.");
        var value = doc.RootElement.Deserialize<SettingsRestoreJournal>() ?? throw new InvalidDataException("Invalid restore journal.");
        if (value.Schema != 1 || !Guid.TryParseExact(value.Id, "N", out _) ||
            value.SafetySnapshotId is not { Length: >0 and <=60 } ||
            value.SafetySnapshotId.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') ||
            value.Phase is not ("Pending" or "Committed" or "RolledBack") ||
            value.Entries == null || value.Entries.Length > 600)
            throw new InvalidDataException("Unknown restore journal state.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var element in doc.RootElement.GetProperty("Entries").EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid restore journal entry.");
            PluginCapabilityManifest.RequireUniqueFields(element);
            foreach (var field in new[] { "RelativePath", "BeforeSha256", "AfterSha256" })
                if (!element.TryGetProperty(field, out _)) throw new InvalidDataException("Missing restore entry field.");
        }
        foreach (var entry in value.Entries)
        {
            if (entry == null || !IsAllowed(entry.RelativePath) || !seen.Add(entry.RelativePath) ||
                !VerifiedRollbackService.ValidDigest(entry.AfterSha256) ||
                (entry.BeforeSha256 != null && !VerifiedRollbackService.ValidDigest(entry.BeforeSha256)))
                throw new InvalidDataException("Invalid restore journal entry.");
        }
        return value;
    }

    private static void WriteSettingsRestoreJournal(SettingsRestoreJournal value)
    {
        string path = SettingsJournalPath;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value);
        if (bytes.Length > SettingsJournalLimit) throw new InvalidDataException("Restore journal quota exceeded.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        Directory.CreateDirectory(Root);
        // No stale .bak fallback for transactional intent. AtomicFile owns the
        // flushed replacement; a failed write/readback is never treated as success.
        AtomicFile.WriteRecoveryBytes(path, bytes, () => MotionDesk.Containers.NativeMigration.RejectReparsePath(path));
        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) throw new IOException("Restore journal readback failed.");
    }

    private static bool CurrentDigestMatches(string path, string? digest)
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        try { return digest != null ? RestoreDigest(ReadRestoreBytes(path)).Equals(digest, StringComparison.OrdinalIgnoreCase)
                                    : MissingRestoreFile(path); }
        catch (FileNotFoundException) { return digest == null; }
        catch (DirectoryNotFoundException) { return digest == null; }
    }

    private static bool MissingRestoreFile(string path)
    {
        try { _ = File.GetAttributes(path); return false; }
        catch (FileNotFoundException) { return true; }
        catch (DirectoryNotFoundException) { return true; }
    }

    private static void RollbackSettingsRestore(SettingsRestoreJournal intent)
    {
        var plan = new List<(SettingsRestoreEntry Entry, string Dest, byte[]? Prior)>();
        long total = 0;
        // Preflight ALL before-images and live states before compensating anything.
        foreach (var entry in intent.Entries)
        {
            string dest = SourceFor(entry.RelativePath);
            byte[]? prior = null;
            if (entry.BeforeSha256 != null)
            {
                string backup = Path.Combine(SnapshotsRoot, intent.SafetySnapshotId, "files",
                    entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                prior = ReadRestoreBytes(backup);
                total += prior.Length;
                if (total > 24 * 1024 * 1024 ||
                    !RestoreDigest(prior).Equals(entry.BeforeSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Restore journal safety copy failed verification.");
            }
            if (!CurrentDigestMatches(dest, entry.BeforeSha256) && !CurrentDigestMatches(dest, entry.AfterSha256))
                throw new IOException("Restore conflict; live file preserved: " + entry.RelativePath);
            plan.Add((entry, dest, prior));
        }
        int compensated = 0;
        foreach (var item in plan.AsEnumerable().Reverse())
        {
            if (CurrentDigestMatches(item.Dest, item.Entry.BeforeSha256)) continue;
            void VerifyAfter()
            {
                if (!CurrentDigestMatches(item.Dest, item.Entry.AfterSha256))
                    throw new IOException("Restore conflict before compensation: " + item.Entry.RelativePath);
            }
            VerifyAfter();
            if (item.Prior == null) File.Delete(item.Dest);
            else AtomicFile.WriteRecoveryBytes(item.Dest, item.Prior, VerifyAfter);
            if (!CurrentDigestMatches(item.Dest, item.Entry.BeforeSha256))
                throw new IOException("Restore compensation verification failed: " + item.Entry.RelativePath);
            if (++compensated == 1) SettingsRestoreCrashForTests("after-first-compensation");
        }
        foreach (var item in plan)
            if (!CurrentDigestMatches(item.Dest, item.Entry.BeforeSha256))
                throw new IOException("Restore final rollback verification failed: " + item.Entry.RelativePath);
        WriteSettingsRestoreJournal(intent with { Phase = "RolledBack" });
    }

    internal static void RecoverInterruptedSettingsRestore()
    {
        lock (Sync)
        {
            try
            {
                var journal = ReadSettingsRestoreJournal();
                if (journal?.Phase != "Pending") return;
                RollbackSettingsRestore(journal);
                RotatingLogger.Write("Interrupted owned-settings restore rolled back: " + journal.Id);
            }
            catch (Exception ex)
            {
                WindowsUpdateGuard.HoldForRecovery();
                RotatingLogger.Write("Owned-settings startup recovery blocked: " + ex.GetType().Name);
                throw;
            }
            finally { AppSettings.InvalidateReadCache(); }
        }
    }

    private static void SettingsRestoreCrashForTests(string stage)
    {
        if (AppSettings.IsIsolatedForTests() && Environment.GetEnvironmentVariable("OPSIS_E2E") == "1" &&
            Environment.GetEnvironmentVariable("OPSIS_SETTINGS_RESTORE_CRASH_STAGE") == stage)
            Environment.FailFast("OPSIS isolated settings restore crash: " + stage);
    }
}
