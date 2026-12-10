using System.Reflection;
using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>One explicit, local user-owned plugin package transaction. No installer
/// execution, download, trust grant, or change to a loaded DLL. Journal authority is
/// the primary file only. Renames occur before discovery on a later process start.</summary>
internal static class PluginPackageMaintenance
{
    internal sealed record Plan(string Name, string OldHash, string NewHash, bool Pending, bool Reverse);
    private static readonly object Gate = new();
    private static bool _scheduledHere;
    private static string Plugins => Path.Combine(AppPaths.AppDataFolder, "plugins");
    private static string Root => Path.Combine(AppPaths.AppDataFolder, "plugin-maintenance");
    private static string Journal => Path.Combine(Root, "transaction.json");
    private static string Incoming => Path.Combine(Root, "incoming");
    private static string Previous => Path.Combine(Root, "previous");

    internal static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) &&
        name.Length <= 100 && name != "." && name != ".." && !name.EndsWith('.') && !name.EndsWith(' ') &&
        name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.') &&
        !System.Text.RegularExpressions.Regex.IsMatch(name.Split('.')[0].TrimEnd(),
            @"\A(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])\z",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static void RequireDirectory(string path)
    {
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
        for (string? ancestor = Path.GetFullPath(path); ancestor != null; ancestor = Path.GetDirectoryName(ancestor))
            if (PackagePaths.IsLink(ancestor)) throw new InvalidDataException("Linked package paths are not supported.");
        if (new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed)
            throw new InvalidDataException("Use a local fixed drive.");
    }

    private static void CheckWritable()
    {
        if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold)
            throw new InvalidOperationException("Compatibility review required.");
    }

    private static string Target(string name)
    {
        if (!ValidName(name)) throw new InvalidDataException("Invalid package name.");
        return Path.Combine(Plugins, name);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool Matches(string path, string hash)
    {
        if (!Directory.Exists(path)) return false;
        RequireDirectory(path);
        return Same(PluginTrust.RemovalFingerprint(path), hash);
    }
    private static bool Missing(string path) => !Directory.Exists(path) && !File.Exists(path);
    private static string[] Entries(string folder)
    {
        RequireDirectory(folder);
        var files = Directory.EnumerateFiles(folder, "*Plugin.dll").Take(81).ToArray();
        if (files.Length is < 1 or > 80) throw new InvalidDataException("Invalid package entrypoint count.");
        foreach (var file in files)
        {
            if (!PackagePaths.IsExistingUnlinkedPath(folder, file) || new FileInfo(file).Length > 100L * 1024 * 1024)
                throw new InvalidDataException("Unsafe package entrypoint.");
            var meta = AssemblyName.GetAssemblyName(file);
            if (OpsisPluginPackageAudit.Classify(Path.GetFileName(file), meta.Version) == "IncompatibleABI")
                throw new InvalidDataException("Incompatible package ABI: " + Path.GetFileName(file));
        }
        return files.Select(Path.GetFileName).Select(x => x!).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
    }
    private static Plan? ReadPlan()
    {
        if (!File.Exists(Journal)) return null;
        RequireDirectory(Root);
        if (!PackagePaths.IsExistingUnlinkedPath(Root, Journal) || new FileInfo(Journal).Length > 4096)
            throw new InvalidDataException("Unsafe package maintenance journal.");
        var plan = JsonSerializer.Deserialize<Plan>(File.ReadAllText(Journal));
        if (plan == null || !ValidName(plan.Name) || !VerifiedRollbackService.ValidDigest(plan.OldHash) ||
            !VerifiedRollbackService.ValidDigest(plan.NewHash) || Same(plan.OldHash, plan.NewHash))
            throw new InvalidDataException("Invalid package maintenance journal.");
        return plan;
    }
    internal static Plan? Status() { lock (Gate) return ReadPlan(); }

    private static void CheckRemoval(string target)
    {
        if (AppSettings.Peek().PendingPluginRemovals.Any(p => Same(p, target)))
            throw new InvalidOperationException("Package has a pending removal.");
    }

    internal static bool OwnsTransaction(string folder)
    {
        lock (Gate)
        {
            var plan = ReadPlan();
            return plan != null && Same(PluginHost.PackageIdentity(folder), Target(plan.Name));
        }
    }

    internal static bool CanStageOfficialReplacement(string folder)
    {
        var path = PluginHost.PackageIdentity(folder);
        var name = Path.GetFileName(path);
        return ValidName(name) && Same(path, Target(name)) &&
            PluginTrust.IsManagedPackageFolder(path, new[] { Plugins });
    }

    // Reuse the self-updater's verified download and the existing transactional
    // package journal. Nothing is loaded or approved by the online updater.
    internal static async Task StageOfficialReplacementAsync(string target,
        UpdateCheckService.PluginRelease release, IProgress<double>? progress, CancellationToken ct)
    {
        CheckWritable();
        if (release.CrawlerProductVersion is { } offered && !PluginHost.IsSupportedCrawlerRelease(offered))
            throw new InvalidDataException("This host does not support the offered Crawler product version.");
        if (!CanStageOfficialReplacement(target) || release.AssetUrl == null || release.Sha256 == null ||
            release.Size <= 0 || release.Size > UpdateCheckService.MaxPluginPackageBytes)
            throw new InvalidOperationException("Verified user-owned plugin replacement required.");
        string basePath = Path.Combine(UpdateInstallerService.UpdateDir, "plugin-download");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(basePath);
        Directory.CreateDirectory(basePath);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(basePath);
        string temporary = Path.Combine(basePath, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        RequireDirectory(temporary);
        try
        {
            string zip = Path.Combine(temporary, "package.zip");
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Opsis-PluginUpdate");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromMinutes(10));
            await UpdateInstallerService.DownloadVerifiedPayloadAsync(http, release.AssetUrl, zip, release.Sha256,
                release.Size, progress, deadline.Token, expectedBytes: release.Size);
            string extracted = Path.Combine(temporary, "extracted");
            Directory.CreateDirectory(extracted);
            // The archive remains locked against modification through extraction.
            await Task.Run(() =>
            {
                using var locked = UpdateInstallerService.OpenVerified(zip, release.Sha256, deadline.Token, release.Size);
                if (locked.Length != release.Size) throw new InvalidDataException("Plugin archive length mismatch.");
                locked.Position = 0;
                using var archive = new System.IO.Compression.ZipArchive(locked, System.IO.Compression.ZipArchiveMode.Read);
                ExtractOfficialArchive(archive, extracted, deadline.Token);
                string source = extracted;
                if (!Directory.EnumerateFiles(source, "*Plugin.dll").Any())
                {
                    var children = Directory.EnumerateDirectories(source).Take(2).ToArray();
                    if (children.Length != 1 || Directory.EnumerateFiles(source).Any())
                        throw new InvalidDataException("Plugin archive must contain one package folder.");
                    source = children[0];
                }
                if (release.CrawlerProductVersion is { } expected)
                {
                    const string dll = "OpsisNewsCrawler.OpsisPlugin.dll";
                    Version? Product(string folder)
                    {
                        string path = Path.Combine(folder, dll);
                        if (!File.Exists(path)) return null;
                        var raw = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductVersion?.Split('+')[0];
                        return UpdateCheckService.ReadCrawlerProductVersion(raw);
                    }
                    var installed = Product(target);
                    if (installed == null || expected <= installed || Product(source) != expected)
                        throw new InvalidDataException("Crawler package is not the verified newer product release.");
                }
                deadline.Token.ThrowIfCancellationRequested();
                Stage(target, source, deadline.Token);
            }, deadline.Token);
        }
        finally
        {
            try { Directory.Delete(temporary, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static void ExtractOfficialArchive(System.IO.Compression.ZipArchive archive, string destination, CancellationToken ct)
    {
        const long maxExpanded = 2L * 1024 * 1024 * 1024;
        if (archive.Entries.Count is < 1 or > 20000) throw new InvalidDataException("Invalid plugin archive entry count.");
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        var buffer = new byte[65536];
        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            string name = entry.FullName.Replace('\\', '/');
            bool directory = name.EndsWith('/');
            if (directory) name = name[..^1];
            var parts = name.Split('/');
            if (name.Length == 0 || name.Length > 512 || parts.Any(part =>
                string.IsNullOrEmpty(part) || part == "." || part == ".." ||
                part.EndsWith('.') || part.EndsWith(' ') ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                System.Text.RegularExpressions.Regex.IsMatch(part.Split('.')[0], @"\A(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])\z", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)))
                throw new InvalidDataException("Unsafe plugin archive path.");
            int unixType = (entry.ExternalAttributes >> 16) & 0xF000;
            if (unixType != 0 && unixType != 0x8000 && unixType != 0x4000 ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked or special plugin archive entry.");
            string output = Path.GetFullPath(Path.Combine(root, string.Join(Path.DirectorySeparatorChar.ToString(), parts)));
            if (!output.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !seen.Add(output))
                throw new InvalidDataException("Duplicate or escaping plugin archive path.");
            if (entry.Length < 0 || entry.Length > maxExpanded - total || (directory && entry.Length != 0))
                throw new InvalidDataException("Plugin archive expansion quota exceeded.");
            total += entry.Length;
            if (directory) { Directory.CreateDirectory(output); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            using var input = entry.Open();
            using var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            long remaining = entry.Length;
            while (remaining > 0)
            {
                ct.ThrowIfCancellationRequested();
                int read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                if (read == 0) throw new InvalidDataException("Truncated plugin archive entry.");
                file.Write(buffer, 0, read);
                remaining -= read;
            }
            if (input.ReadByte() != -1) throw new InvalidDataException("Plugin archive entry exceeds declared size.");
            file.Flush(flushToDisk: true);
        }
    }

    internal static void Stage(string targetFolder, string sourceFolder, CancellationToken ct = default)
    {
        lock (Gate)
        {
            CheckWritable();
            var target = PluginHost.PackageIdentity(targetFolder);
            var source = PluginHost.PackageIdentity(sourceFolder);
            string name = Path.GetFileName(target);
            if (!Same(target, Target(name)) || !PluginTrust.IsManagedPackageFolder(target, new[] { Plugins }))
                throw new InvalidOperationException("Only direct packages in the current Opsis user plugins folder are supported.");
            RequireDirectory(target);
            RequireDirectory(source);
            CheckRemoval(target);
            if (Same(source, target) || source.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                target.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                Same(source, Root) || source.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                Root.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Select a separate extracted package folder.");
            if (ReadPlan() != null || !Missing(Incoming) || !Missing(Previous))
                throw new InvalidOperationException("A previous transaction or archive must be resolved first.");
            if (!Entries(target).SequenceEqual(Entries(source), StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Replacement must contain the same entrypoint filenames.");
            if (PluginHost.IsReplacedByBuiltIn(source)) throw new InvalidDataException("Package superseded by built-in Opsis.");
            PluginCapabilityManifest.RequireCompatibleApi(source);
            if (!PluginHost.IsSupportedReplacement(target, source))
                throw new InvalidDataException("Replacement conflicts with this host's Crawler product policy.");
            _ = PluginCapabilityManifest.Read(source);
            string oldHash = PluginTrust.RemovalFingerprint(target);
            string newHash = PluginTrust.RemovalFingerprint(source);
            if (Same(oldHash, newHash)) throw new InvalidOperationException("Package contents are unchanged.");
            Directory.CreateDirectory(Root);
            RequireDirectory(Root);
            ct.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Incoming);
            try
            {
            // Copy only enumerated unlinked files, with a second total quota and
            // readback. A failed/interrupted stage is never discovered as a plugin.
            long total = 0;
            foreach (var file in PluginTrust.PluginFiles(source))
            {
                ct.ThrowIfCancellationRequested();
                if (!PackagePaths.IsExistingUnlinkedPath(source, file)) throw new InvalidDataException("Linked source file.");
                string dest = Path.Combine(Incoming, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                long remaining = input.Length;
                if (remaining > 2L * 1024 * 1024 * 1024 - total) throw new InvalidDataException("Package exceeds copy quota.");
                total += remaining;
                var buffer = new byte[65536];
                while (remaining > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    int n = input.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                    if (n == 0) throw new IOException("Package source changed during copy.");
                    output.Write(buffer, 0, n); remaining -= n;
                }
                if (input.ReadByte() != -1) throw new IOException("Package source grew during copy.");
                output.Flush(flushToDisk: true);
            }
            if (!Matches(Incoming, newHash) || !Matches(source, newHash) || !Matches(target, oldHash))
                throw new InvalidDataException("Package changed during staging.");
            CheckWritable();
            CheckRemoval(target);
            if (!PluginHost.IsSupportedReplacement(target, Incoming))
                throw new InvalidDataException("Staged package conflicts with this host's Crawler product policy.");
            ct.ThrowIfCancellationRequested();
            AtomicFile.WriteAllText(Journal, JsonSerializer.Serialize(new Plan(name, oldHash, newHash, true, false)));
            _scheduledHere = true;
            }
            catch
            {
                // A failed copy must not leave the maintenance engine permanently blocked.
                // Never delete a journal-owned or linked directory.
                if (!File.Exists(Journal) && Directory.Exists(Incoming) && !PackagePaths.IsLink(Incoming))
                {
                    try { RequireDirectory(Incoming); Directory.Delete(Incoming, recursive: true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                throw;
            }
        }
    }

    internal static void ScheduleRollback()
    {
        lock (Gate)
        {
            CheckWritable();
            var p = ReadPlan() ?? throw new InvalidOperationException("No verified previous package.");
            if (p.Pending) throw new InvalidOperationException("Restart to finish the pending operation first.");
            var live = Target(p.Name);
            CheckRemoval(live);
            string archive = p.Reverse ? Incoming : Previous;
            if (!Matches(live, p.NewHash) || !Matches(archive, p.OldHash))
                throw new InvalidDataException("Live or archived package changed; rollback refused.");
            if (!PluginHost.IsSupportedReplacement(live, archive))
                throw new InvalidDataException("Archived package is incompatible with the current host; retained without activation.");
            AtomicFile.WriteAllText(Journal, JsonSerializer.Serialize(new Plan(p.Name, p.NewHash, p.OldHash, true, !p.Reverse)));
            _scheduledHere = true;
        }
    }

    internal enum TransactionPhase { MoveLiveToArchive, PublishIncoming, Finalize, Refuse }
    // The existing journal remains the only transaction authority. Unknown or
    // ambiguous content cannot be treated as absent.
    internal static TransactionPhase ClassifyPhase(bool liveOld, bool liveNew, bool liveMissing,
        bool nextNew, bool nextMissing, bool archiveOld, bool archiveMissing)
    {
        if ((liveOld && (liveNew || liveMissing)) || (liveNew && liveMissing) ||
            (nextNew && nextMissing) || (archiveOld && archiveMissing)) return TransactionPhase.Refuse;
        if (liveOld && nextNew && archiveMissing) return TransactionPhase.MoveLiveToArchive;
        if (liveMissing && nextNew && archiveOld) return TransactionPhase.PublishIncoming;
        if (liveNew && archiveOld && nextMissing) return TransactionPhase.Finalize;
        return TransactionPhase.Refuse;
    }

    private static TransactionPhase InspectPhase(Plan p, string live, string next, string archive) =>
        ClassifyPhase(Matches(live, p.OldHash), Matches(live, p.NewHash), Missing(live),
            Matches(next, p.NewHash), Missing(next), Matches(archive, p.OldHash), Missing(archive));

    // Repeatable recovery after interruption between the two directory renames
    // or after publication but before journal completion. Never guess/delete.
    internal static void ApplyPending()
    {
        lock (Gate)
        {
            if (_scheduledHere) return;
            var p = ReadPlan();
            if (p == null || !p.Pending) return;
            CheckWritable();
            var live = Target(p.Name);
            CheckRemoval(live);
            RequireDirectory(Plugins);
            RequireDirectory(Root);
            string next = p.Reverse ? Previous : Incoming;
            string archive = p.Reverse ? Incoming : Previous;
            var phase = InspectPhase(p, live, next, archive);
            if (phase == TransactionPhase.MoveLiveToArchive)
            {
                // A staged package can become incompatible after a host update.
                // Recheck before disturbing the current package.
                if (!PluginHost.IsSupportedReplacement(live, next))
                    throw new InvalidDataException("Staged package is incompatible; live package retained.");
                CheckWritable(); CheckRemoval(live);
                Directory.Move(live, archive);
                phase = InspectPhase(p, live, next, archive);
            }
            if (phase == TransactionPhase.PublishIncoming)
            {
                if (!PluginHost.IsSupportedReplacement(archive, next))
                    throw new InvalidDataException("Staged package is incompatible; verified archive retained.");
                CheckWritable(); CheckRemoval(live);
                Directory.Move(next, live);
                phase = InspectPhase(p, live, next, archive);
            }
            if (phase != TransactionPhase.Finalize)
                throw new InvalidDataException("Unverified package transaction; no further changes made.");
            AtomicFile.WriteAllText(Journal, JsonSerializer.Serialize(p with { Pending = false }));
            // New content enters the normal user-writable SHA-bound trust path.
        }
    }

    internal static void ForgetArchive()
    {
        lock (Gate)
        {
            CheckWritable();
            var p = ReadPlan() ?? throw new InvalidOperationException("No verified archive.");
            if (p.Pending) throw new InvalidOperationException("Pending transaction cannot be cleared.");
            if (!Matches(Target(p.Name), p.NewHash)) throw new InvalidDataException("Live package changed.");
            string archive = p.Reverse ? Incoming : Previous;
            string empty = p.Reverse ? Previous : Incoming;
            if (!Missing(empty)) throw new InvalidDataException("Unexpected maintenance content.");
            if (!Missing(archive))
            {
                if (!Matches(archive, p.OldHash)) throw new InvalidDataException("Archive changed; deletion refused.");
                Directory.Delete(archive, recursive: true);
            }
            File.Delete(Journal); // no fallback to stale .bak
        }
    }
}
