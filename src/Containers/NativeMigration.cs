using System.Security.Cryptography;
using System.Text.Json;
using Opsis.Containers;

namespace MotionDesk.Containers
{
    /// <summary>Read-only legacy import. Prepare a durable immutable plan before
    /// publishing any snapshot, and commit the live layout last. Never replace
    /// an existing native layout or an unrelated snapshot.</summary>
    internal static class NativeMigration
    {
        private const string Owner = "OPSIS-NATIVE-MIGRATION-V1";
        private const string OwnerFile = "owner.txt";
        private const string ManifestFile = "manifest.json";
        private const int Version = 1;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();
        private sealed record SnapshotEntry(string Name, string Sha256);
        private sealed record Manifest(int Version, string LiveSha256, SnapshotEntry[] Snapshots, string Summary);

        public static string? ImportIfNeeded(ContainersStore store, string legacyRoot, IReadOnlyList<MonitorInfo> monitors, Action<string>? checkpoint = null)
        {
            string live = Path.GetFullPath(store.Path);
            string parent = Path.GetDirectoryName(live)!;
            string stage = Path.Combine(parent, "container-migration-v1");
            string manifestPath = Path.Combine(stage, ManifestFile);
            string snapDir = Path.Combine(parent, "container-snapshots");
            // A committed live layout always wins, including after a crash
            // between its publication and cleanup of the owned staging area.
            if (File.Exists(live))
            {
                FinishCommittedStage(live, stage, snapDir, manifestPath);
                return null;
            }
            RejectReparsePath(parent);
            RejectReparsePath(stage);
            RejectReparsePath(snapDir);
            RejectReparsePath(manifestPath);
            string customRoot = Path.Combine(parent, "deskcontainers");
            if (!File.Exists(manifestPath) && !Directory.Exists(Path.Combine(legacyRoot, "Profiles")) && !Directory.Exists(customRoot)) return null;

            // A second process may see an incomplete import. Do not let it
            // prepare or publish concurrently. No persistent lock handle.
            Directory.CreateDirectory(parent);
            string lockPath = Path.Combine(parent, "container-migration-v1.lock");
            RejectReparsePath(lockPath);
            using var migrationLock = new FileStream(lockPath,
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            if (File.Exists(live))
            {
                FinishCommittedStageLocked(live, stage, snapDir, manifestPath);
                return null;
            }
            Manifest plan;
            if (File.Exists(manifestPath))
            {
                RequireOwnedStage(stage);
                plan = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(manifestPath))
                    ?? throw new IOException("Missing native migration manifest.");
            }
            else
            {
                // Incomplete preparation has never published anything. Only
                // discard our recognized staging directory, not legacy data.
                if (Directory.Exists(stage))
                {
                    if (Directory.EnumerateFileSystemEntries(stage).Any()) RequireOwnedStage(stage);
                    DeleteOwnedStage(stage);
                }
                Directory.CreateDirectory(stage);
                WriteDurable(Path.Combine(stage, OwnerFile), System.Text.Encoding.UTF8.GetBytes(Owner));
                string importRoot = legacyRoot;
                if (!Directory.Exists(Path.Combine(legacyRoot, "Profiles")))
                {
                    importRoot = Path.Combine(stage, "empty-legacy");
                    Directory.CreateDirectory(Path.Combine(importRoot, "Profiles"));
                }
                else RejectReparsePath(legacyRoot);
                var (forkDocs, report) = LegacyImporter.Import(importRoot, monitors);
                var docs = forkDocs.ToList();
                // The original custom runtime is not started. Read its files into
                // the owned migration staging directory using the existing converter.
                // If a fork layout also exists, keep the custom layout as a separate
                // snapshot, never merge duplicate references into the active layout.
                int customCount = 0;
                if (Directory.Exists(customRoot))
                {
                    RejectReparsePath(customRoot);
                    string scratchRoot = Path.Combine(stage, "custom-import");
                    string scratchProfile = Path.Combine(scratchRoot, "Profiles", "Default");
                    var customFiles = Directory.EnumerateFiles(customRoot, "*_config.json").OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Take(1001).ToArray();
                    if (customFiles.Length > 1000) throw new IOException("Too many legacy custom container files.");
                    var states = new List<MotionDesk.Widgets.DeskContainerState>();
                    foreach (string file in customFiles)
                    {
                        RejectReparsePath(file);
                        using var stream = File.OpenRead(file);
                        if (stream.Length > 8 * 1024 * 1024) throw new IOException("Legacy custom container exceeds size limit.");
                        states.Add(JsonSerializer.Deserialize<MotionDesk.Widgets.DeskContainerState>(stream)
                            ?? throw new IOException("Invalid legacy custom container: " + Path.GetFileName(file)));
                    }
                    if (states.Count > 0)
                    {
                        Directory.CreateDirectory(scratchProfile);
                        string converted = MotionDesk.Services.ContainersMigration.Convert(states, Math.Max(1.0, GetDpiForSystem() / 96.0));
                        WriteDurable(Path.Combine(scratchProfile, "containers.json"), System.Text.Encoding.UTF8.GetBytes(converted));
                        var (customDocs, customReport) = LegacyImporter.Import(scratchRoot, monitors);
                        if (customDocs.Count == 0) throw new IOException("Legacy custom containers could not be imported; source retained.");
                        var models = customDocs.SelectMany(doc => doc.Containers).ToList();
                        using var convertedDoc = JsonDocument.Parse(converted);
                        var identities = convertedDoc.RootElement.EnumerateArray().Select(row =>
                            (Id: row.GetProperty("Id").GetString()!, Title: row.GetProperty("Title").GetString()!)).ToArray();
                        if (models.Count != states.Count || identities.Length != states.Count)
                            throw new IOException("Incomplete custom container migration; original data retained.");
                        var remaining = models.ToList();
                        for (int i = 0; i < identities.Length; i++)
                        {
                            var id = identities[i];
                            var model = remaining.FirstOrDefault(c => string.Equals(c.Id, id.Id, StringComparison.OrdinalIgnoreCase));
                            if (model == null)
                            {
                                var matches = remaining.Where(c => c.Title == id.Title).ToArray();
                                if (matches.Length != 1 || identities.Count(x => x.Title == id.Title) != 1)
                                    throw new IOException("Ambiguous custom container identity; original data retained.");
                                model = matches[0];
                            }
                            ApplyCustomPreferences(model, states[i]);
                            remaining.Remove(model);
                        }
                        customCount = customReport.Containers;
                        docs.AddRange(customDocs);
                    }
                }
                if (docs.Count == 0)
                {
                    DeleteOwnedStage(stage);
                    return "legacy import: nothing importable (" + string.Join("; ", report.Warnings) + ")";
                }
                var entries = new List<SnapshotEntry>();
                var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (Directory.Exists(snapDir))
                    foreach (var file in Directory.EnumerateFileSystemEntries(snapDir))
                        reserved.Add(Path.GetFileName(file));
                for (int i = 1; i < docs.Count; i++)
                {
                    // Let the existing snapshot serializer choose the actual
                    // filename, including sanitization. Try distinct names
                    // before publication, not by overwriting a user's file.
                    string scratch = Path.Combine(stage, "scratch");
                    bool saved = false;
                    for (int attempt = 0; attempt < 64; attempt++)
                    {
                        Directory.CreateDirectory(scratch);
                        string name = attempt == 0 ? docs[i].Profile : docs[i].Profile + $" (Legacy {i}-{attempt})";
                        ContainerSnapshots.Save(docs[i], scratch, name);
                        var files = Directory.GetFiles(scratch, "*", SearchOption.TopDirectoryOnly);
                        if (files.Length != 1 || !ValidSnapshotName(Path.GetFileName(files[0])))
                            throw new IOException("Unexpected legacy snapshot serializer output; original data retained.");
                        string fileName = Path.GetFileName(files[0]);
                        if (reserved.Add(fileName))
                        {
                            string payload = Payload(stage, entries.Count);
                            File.Move(files[0], payload, overwrite: false);
                            entries.Add(new SnapshotEntry(fileName, Hash(payload)));
                            saved = true;
                        }
                        DeleteOwnedStage(scratch);
                        if (saved) break;
                    }
                    if (!saved) throw new IOException("Could not allocate a unique legacy snapshot name.");
                }
                string stagedLive = Path.Combine(stage, "live.json");
                new ContainersStore(stagedLive).Save(docs[0]);
                plan = new Manifest(Version, Hash(stagedLive), entries.ToArray(),
                    $"legacy import: {report.Containers} containers, {report.Items} items, {report.Profiles} profile(s) ({entries.Count} as snapshots), {report.NotImported.Count} not carried; custom containers: {customCount}");
                // Manifest is the commit point for the preparation stage.
                // No snapshot is visible before this durable write completes.
                WriteDurable(manifestPath, JsonSerializer.SerializeToUtf8Bytes(plan));
                checkpoint?.Invoke("manifest");
            }

            ValidatePlan(stage, snapDir, plan);
            Directory.CreateDirectory(snapDir);
            for (int i = 0; i < plan.Snapshots.Length; i++)
            {
                var entry = plan.Snapshots[i];
                PublishStagedFile(Payload(stage, i), Path.Combine(snapDir, entry.Name),
                    entry.Sha256, Path.Combine(stage, "publish.tmp"));
                checkpoint?.Invoke("snapshot");
            }
            PublishStagedFile(Path.Combine(stage, "live.json"), live, plan.LiveSha256, Path.Combine(stage, "publish.tmp"));
            checkpoint?.Invoke("live");
            try { DeleteOwnedStage(stage); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Migration cleanup: " + ex.Message); }
            return plan.Summary;
        }

        // The 2.4.6-era fork used FILE_ATTRIBUTE_HIDDEN, unlike the native
        // engine's position journal. Read its active profile only, never
        // execute the old binary or modify the original legacy map.
        internal static string? RecoverLegacyHiddenOriginals(string legacyRoot, IEnumerable<string> desktopRoots)
        {
            string root = Path.GetFullPath(legacyRoot);
            if (!Directory.Exists(root)) return null;
            RejectReparsePath(root);
            string profiles = Path.Combine(root, "Profiles");
            if (!Directory.Exists(profiles)) return null;
            RejectReparsePath(profiles);
            string active = "Default";
            string options = Path.Combine(root, "ProfileOptions.json");
            if (File.Exists(options))
            {
                using var settings = JsonDocument.Parse(ReadLegacyRecoveryBytes(options));
                if (settings.RootElement.ValueKind != JsonValueKind.Object)
                    throw new IOException("Invalid legacy profile options.");
                var activeFields = settings.RootElement.EnumerateObject().Where(p => p.NameEquals("ActiveProfile")).ToArray();
                if (activeFields.Length > 1) throw new IOException("Ambiguous active legacy profile.");
                if (activeFields.Length == 1)
                    active = activeFields[0].Value.ValueKind == JsonValueKind.String
                        ? activeFields[0].Value.GetString() ?? "" : "";
            }
            if (string.IsNullOrWhiteSpace(active) || active != Path.GetFileName(active) ||
                active.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || active is "." or ".." ||
                active.EndsWith('.') || active.EndsWith(' '))
                throw new IOException("Invalid active legacy profile name.");
            string profile = Path.Combine(profiles, active);
            string journal = Path.Combine(profile, "hidden_originals.json");
            if (!File.Exists(journal)) return null;
            byte[] data = ReadLegacyRecoveryBytes(journal);
            string digest = Convert.ToHexString(SHA256.HashData(data));
            string receipt = Path.Combine(Path.GetDirectoryName(root)!, "legacy-hidden-originals-v1.receipt");
            RejectReparsePath(receipt);
            // A completed migration must never unhide a user's later changes.
            if (File.Exists(receipt))
            {
                string recorded = System.Text.Encoding.UTF8.GetString(ReadLegacyRecoveryBytes(receipt));
                if (recorded == active + "\n" + digest) return null;
                throw new IOException("Legacy hidden-original journal changed after recovery; manual review required.");
            }
            var desktops = desktopRoots.Where(p => !string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p))
                .Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            using var document = JsonDocument.Parse(data);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new IOException("Invalid legacy hidden-original journal.");
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int skipped = 0, count = 0;
            foreach (var item in document.RootElement.EnumerateObject())
            {
                if (++count > 10000 || !keys.Add(item.Name))
                    throw new IOException("Oversized or ambiguous legacy hidden-original journal.");
                if (item.Value.ValueKind != JsonValueKind.String ||
                    !Path.IsPathFullyQualified(item.Name) ||
                    item.Value.GetString() is not string original || !Path.IsPathFullyQualified(original))
                { skipped++; continue; }
                string shortcut = Path.GetFullPath(item.Name);
                string target = Path.GetFullPath(original);
                string relative = Path.GetRelativePath(profile, shortcut);
                if (Path.IsPathRooted(relative) || relative == "." || relative == ".." ||
                    relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                    !File.Exists(shortcut) || !desktops.Contains(Path.GetDirectoryName(target) ?? ""))
                { skipped++; continue; }
                RejectReparsePath(shortcut);
                RejectReparsePath(target);
                targets.Add(target);
            }
            // Validate the complete journal before changing any attributes.
            // Keep the original journal and write a separate durable receipt
            // only after all eligible items have been processed.
            int restored = 0;
            foreach (string target in targets)
            {
                RejectReparsePath(target);
                if (!File.Exists(target) && !Directory.Exists(target)) { skipped++; continue; }
                var attributes = File.GetAttributes(target);
                if ((attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) != 0)
                { skipped++; continue; }
                if ((attributes & FileAttributes.Hidden) == 0) continue;
                File.SetAttributes(target, attributes & ~FileAttributes.Hidden);
                if ((File.GetAttributes(target) & FileAttributes.Hidden) != 0)
                    throw new IOException("Legacy desktop original could not be restored.");
                restored++;
            }
            WriteDurable(receipt, System.Text.Encoding.UTF8.GetBytes(active + "\n" + digest));
            return $"legacy hidden originals: {restored} restored, {skipped} skipped; source journal retained";
        }

        private static byte[] ReadLegacyRecoveryBytes(string path)
        {
            RejectReparsePath(path);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is < 1 or > 8 * 1024 * 1024)
                throw new IOException("Legacy recovery file exceeds permitted size.");
            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new IOException("Legacy recovery file changed during read.");
            // Newtonsoft's old File.ReadAllText accepted UTF-8 BOM.
            return bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
                ? bytes[3..] : bytes;
        }

        // Preserve the exact old bytes before any typed settings serializer
        // rewrites the document. An interrupted archive never overwrites a
        // completed backup. The original source is not modified here.
        internal static void ArchiveSettingsBeforeRewrite(string dataRoot, string relativePath)
        {
            if (relativePath is not ("settings.json" or "wallpaper.json" or "deskstrip/config.json"))
                throw new ArgumentException("Unknown settings archive source.");
            string root = Path.GetFullPath(dataRoot);
            string source = Path.Combine(root, relativePath);
            if (!File.Exists(source)) return;
            string archive = Path.Combine(root, "legacy-settings-v1");
            string target = Path.Combine(archive, relativePath.Replace('/', '-'));
            RejectReparsePath(source);
            RejectReparsePath(target);
            if (File.Exists(target)) return;
            Directory.CreateDirectory(archive);
            string lockPath = Path.Combine(archive, "archive.lock");
            RejectReparsePath(lockPath);
            using var guard = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            if (File.Exists(target)) return;
            byte[] data;
            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (input.Length > 16 * 1024 * 1024) throw new IOException("Settings archive source exceeds size limit.");
                data = new byte[(int)input.Length];
                input.ReadExactly(data);
                if (input.ReadByte() != -1) throw new IOException("Settings archive source changed.");
            }
            WriteDurable(target, data);
            if (!string.Equals(Hash(target), Convert.ToHexString(SHA256.HashData(data)), StringComparison.Ordinal))
                throw new IOException("Settings archive verification failed.");
        }

        // Setup calls this as the original user. No legacy executable is
        // launched; the same read-only migration owner prepares the native store.
        internal static void PrepareInstalledUpgrade(string dataRoot, IReadOnlyList<MonitorInfo> monitors,
            IEnumerable<string> desktopRoots)
        {
            if (System.Threading.Mutex.TryOpenExisting(@"Global\OpsisContainers_Mutex_UniqueId_v2", out var legacyMutex))
            {
                legacyMutex.Dispose();
                throw new IOException("Old Containers still running.");
            }
            foreach (string file in new[] { "settings.json", "wallpaper.json", "deskstrip/config.json" })
                ArchiveSettingsBeforeRewrite(dataRoot, file);
            string legacy = Path.Combine(dataRoot, "containers");
            var restored = RecoverLegacyHiddenOriginals(legacy, desktopRoots);
            if (restored != null) MotionDesk.Services.RotatingLogger.Write(restored);
            var store = new ContainersStore(Path.Combine(dataRoot, "containers-native.json"));
            var imported = ImportIfNeeded(store, legacy, monitors);
            if (imported != null) MotionDesk.Services.RotatingLogger.Write(imported);
            // Do not discard the old binary if real layout files exist but
            // the importer could not publish a native layout.
            if (!File.Exists(store.Path))
            {
                string profiles = Path.Combine(legacy, "Profiles");
                string custom = Path.Combine(dataRoot, "deskcontainers");
                bool hasFiles = Directory.Exists(custom) && Directory.EnumerateFiles(custom, "*_config.json").Any();
                if (Directory.Exists(profiles))
                    foreach (var profile in Directory.EnumerateDirectories(profiles))
                    {
                        RejectReparsePath(profile);
                        string layout = Path.Combine(profile, "containers.json");
                        if (!File.Exists(layout)) continue;
                        using var document = JsonDocument.Parse(ReadLegacyRecoveryBytes(layout));
                        if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() > 0)
                            hasFiles = true;
                    }
                if (hasFiles) throw new IOException("Legacy layout exists but no native layout was published; retained for review.");
            }
            else
            {
                // A successfully returned importer is not enough if the native
                // store cannot subsequently be loaded.
                _ = store.Load();
            }
        }

        internal static void ApplyCustomPreferences(Container model, MotionDesk.Widgets.DeskContainerState state)
        {
            model.ExcludeFromQuickHide = state.ExcludeFromQuickHide;
            ContainerWindow.SetItemLabels(model, state.ShowLabels);
            model.Appearance.IconSize = Math.Clamp(state.IconPx, 16, 128);
            if (!string.IsNullOrWhiteSpace(state.TitleFontFamily)) model.TitleBar.FontFamily = state.TitleFontFamily;
            if (float.IsFinite(state.TitleFontSize)) model.TitleBar.FontSize = Math.Clamp(state.TitleFontSize, 6, 36);
            if (state.AccentColorArgb != 0)
                model.Appearance.FrameColor = "#" + (state.AccentColorArgb & 0xFFFFFF).ToString("X6");
            var extra = model.Extra ??= new();
            string? sort = state.SortMode switch
            {
                "None" => "manual", "Name" => "name", "ItemType" => "type", _ => null
            };
            if (sort != null) extra[ContainerWindow.SortKey] = JsonSerializer.SerializeToElement(sort);
            // Preserve non-equivalent historical values without silently
            // reactivating legacy automatic collection or routing.
            extra["opsisLegacyCustomPreferences"] = JsonSerializer.SerializeToElement(new
            {
                state.WindowOpacity, state.ShowLabels, state.SortMode, state.AutoCollectExtensions,
                state.PlaceNewIconsHereByDefault, state.AccentColorArgb,
                state.IconPx, state.TitleFontSize, state.TitleFontFamily
            });
        }

        private static void FinishCommittedStage(string live, string stage, string snapDir, string manifestPath)
        {
            if (!File.Exists(manifestPath)) return;
            try
            {
                string lockPath = Path.Combine(Path.GetDirectoryName(live)!, "container-migration-v1.lock");
                RejectReparsePath(lockPath);
                using var guard = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                FinishCommittedStageLocked(live, stage, snapDir, manifestPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            { System.Diagnostics.Debug.WriteLine("Committed migration cleanup deferred: " + ex.Message); }
        }

        private static void FinishCommittedStageLocked(string live, string stage, string snapDir, string manifestPath)
        {
            if (!File.Exists(manifestPath)) return;
            try
            {
                RequireOwnedStage(stage);
                RejectReparsePath(manifestPath);
                var plan = JsonSerializer.Deserialize<Manifest>(ReadLegacyRecoveryBytes(manifestPath))
                    ?? throw new IOException("Missing migration manifest.");
                ValidatePlan(stage, snapDir, plan);
                if (Hash(live) != plan.LiveSha256 ||
                    plan.Snapshots.Any(entry => !File.Exists(Path.Combine(snapDir, entry.Name)) ||
                        Hash(Path.Combine(snapDir, entry.Name)) != entry.Sha256))
                    return; // new layout or snapshot changed: preserve staging for review
                DeleteOwnedStage(stage);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            { System.Diagnostics.Debug.WriteLine("Committed migration cleanup deferred: " + ex.Message); }
        }

        private static string Payload(string stage, int index) => Path.Combine(stage, $"snapshot-{index:D6}.json");
        internal static bool ValidSnapshotName(string name) =>
            !string.IsNullOrWhiteSpace(name) && name == Path.GetFileName(name) &&
            name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
            name.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

        internal static string Hash(string path)
        {
            RejectReparsePath(path);
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        private static void ValidatePlan(string stage, string snapDir, Manifest plan)
        {
            RejectReparsePath(stage);
            RejectReparsePath(snapDir);
            if (plan.Version != Version || plan.Snapshots == null || plan.Snapshots.Length > 10000 ||
                !string.Equals(Hash(Path.Combine(stage, "live.json")), plan.LiveSha256, StringComparison.Ordinal))
                throw new IOException("Invalid or damaged native migration plan.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < plan.Snapshots.Length; i++)
            {
                var e = plan.Snapshots[i];
                if (e == null || !ValidSnapshotName(e.Name) || !names.Add(e.Name) ||
                    !string.Equals(Hash(Payload(stage, i)), e.Sha256, StringComparison.Ordinal))
                    throw new IOException("Invalid native migration snapshot.");
                string target = Path.Combine(snapDir, e.Name);
                RejectReparsePath(target);
                if (File.Exists(target) && !string.Equals(Hash(target), e.Sha256, StringComparison.Ordinal))
                    throw new IOException("A snapshot changed during migration: " + e.Name + ". Existing files preserved.");
                if (Directory.Exists(target)) throw new IOException("Snapshot destination is a directory: " + e.Name);
            }
        }

        // All bytes are verified before any rename. An interrupted or repeated
        // publication is a no-op if the exact content already exists.
        internal static void PublishStagedFile(string source, string destination, string expectedHash, string temp)
        {
            RejectReparsePath(destination);
            RejectReparsePath(temp);
            if (!string.Equals(Hash(source), expectedHash, StringComparison.Ordinal))
                throw new IOException("Migration payload failed integrity check.");
            if (File.Exists(destination))
            {
                if (string.Equals(Hash(destination), expectedHash, StringComparison.Ordinal)) return;
                throw new IOException("Migration destination already contains different data: " + Path.GetFileName(destination));
            }
            try
            {
                // Remove only the previous staging entry; never truncate through a link.
                if (File.Exists(temp)) File.Delete(temp);
                using (var input = File.OpenRead(source))
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    input.CopyTo(output);
                    output.Flush(flushToDisk: true);
                }
                if (!string.Equals(Hash(temp), expectedHash, StringComparison.Ordinal))
                    throw new IOException("Migration staging copy failed integrity check.");
                File.Move(temp, destination, overwrite: false);
            }
            finally
            {
                try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private static void WriteDurable(string path, byte[] bytes)
        {
            string tmp = path + ".tmp";
            RejectReparsePath(path);
            RejectReparsePath(tmp);
            if (File.Exists(tmp)) File.Delete(tmp);
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(flushToDisk: true); }
            File.Move(tmp, path, overwrite: false);
        }

        private static void RequireOwnedStage(string stage)
        {
            RejectReparsePath(Path.Combine(stage, OwnerFile));
            if ((File.GetAttributes(stage) & FileAttributes.ReparsePoint) != 0 ||
                !File.Exists(Path.Combine(stage, OwnerFile)) ||
                File.ReadAllText(Path.Combine(stage, OwnerFile)) != Owner)
                throw new IOException("Unrecognized native migration staging folder; no data removed.");
        }

        internal static void RejectReparsePath(string path)
        {
            for (string? current = Path.GetFullPath(path); current != null; current = Path.GetDirectoryName(current))
            {
                try
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Migration path contains a reparse point; original data retained: " + current);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
        }

        private static void ValidateCleanupTree(string directory)
        {
            RejectReparsePath(directory);
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Migration staging entry is a reparse point.");
                if ((attributes & FileAttributes.Directory) != 0) ValidateCleanupTree(entry);
            }
        }

        private static void DeleteOwnedStage(string directory)
        {
            // Preflight the entire tree before deleting any entry; keep the owner
            // marker until the end so a partial cleanup remains recognizable.
            ValidateCleanupTree(directory);
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                if (Path.GetFileName(entry).Equals(OwnerFile, StringComparison.OrdinalIgnoreCase)) continue;
                RejectReparsePath(entry);
                if (Directory.Exists(entry)) DeleteOwnedStage(entry);
                else File.Delete(entry);
            }
            string marker = Path.Combine(directory, OwnerFile);
            RejectReparsePath(marker);
            if (File.Exists(marker)) File.Delete(marker);
            Directory.Delete(directory);
        }
    }
}
