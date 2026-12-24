using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MotionDesk.Services;

// R45-OPS-02: tags and collections are profile metadata. Temporary profile and files only.
internal static class ExplorerCollectionChecks
{
    internal static int Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "opsis-collections-" + Guid.NewGuid().ToString("N"));
        var previous = Environment.GetEnvironmentVariable("OPSIS_APPDATA");
        Environment.SetEnvironmentVariable("OPSIS_APPDATA", Path.Combine(root, "profile"));
        var (volumeOf, roots) = (ExplorerCollections.VolumeOfRoot, ExplorerCollections.Roots);
        int failures = 0, passed = 0;
        void Check(bool ok, string what)
        {
            if (ok) passed++; else { failures++; Console.WriteLine("FAIL " + what); }
        }
        bool Refused<T>(Action action) where T : Exception { try { action(); return false; } catch (T) { return true; } }
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "files"));
            var report = Path.Combine(root, "files", "report.txt");
            var photo = Path.Combine(root, "files", "photo.txt");
            File.WriteAllText(report, "r"); File.WriteAllText(photo, "p");
            var stamp = File.GetLastWriteTimeUtc(report);
            var attributes = File.GetAttributes(report);

            ExplorerCollections.SetTags(report, [" work ", "Taxes", "work"]);
            ExplorerCollections.SetTags(photo, ["work"]);
            Check(ExplorerCollections.TagsFor(report.ToUpperInvariant()).SequenceEqual(["Taxes", "work"]), "tags are normalized and survive reread");
            Check(File.ReadAllText(report) == "r" && File.GetLastWriteTimeUtc(report) == stamp && File.GetAttributes(report) == attributes &&
                  Directory.GetFiles(Path.Combine(root, "files")).Length == 2, "tagging changes no file");
            Check(ExplorerCollections.AllTags().SequenceEqual(["Taxes", "work"]), "all tags listed once");

            var both = new ExplorerCollections.Collection("Both", ["work", "taxes"], true, "");
            ExplorerCollections.Save(both);
            ExplorerCollections.Save(new("Any", ["work", "taxes"], false, ""));
            Check(ExplorerCollections.Saved().Select(c => c.Name).SequenceEqual(["Any", "Both"]), "saved queries survive reread");
            Check(ExplorerCollections.Query(both).Select(m => m.Path).SequenceEqual([report]), "match every tag");
            Check(ExplorerCollections.Query(ExplorerCollections.Saved()[0]).Length == 2, "match any tag");
            Check(ExplorerCollections.Query(new("q", [], false, "PHOTO")).Single().Path == photo, "name filter");
            ExplorerCollections.Delete("any");
            Check(ExplorerCollections.Saved().Length == 1 && ExplorerCollections.Query(both).Single().Available, "delete keeps files and tags");

            Check(Refused<ArgumentException>(() => ExplorerCollections.SetTags(@"\\server\share\a.txt", ["x"])), "network path refused");
            Check(Refused<ArgumentException>(() => ExplorerCollections.Save(new("Empty", [], false, ""))), "empty query refused");
            Check(Refused<ArgumentException>(() => ExplorerCollections.SetTags(report, [new string('x', 41)])), "long tag refused");

            ExplorerCollections.SetTags(photo, []);
            Check(ExplorerCollections.TagsFor(photo).Length == 0 && File.Exists(photo), "removing tags keeps the file");

            // Removable drive: same volume under another letter, then absent.
            var drive = Path.GetPathRoot(root)!;
            ExplorerCollections.VolumeOfRoot = r => r.Equals(@"X:\", StringComparison.OrdinalIgnoreCase) ? "AAAA0001" : "";
            ExplorerCollections.SetTags(@"X:\" + report[drive.Length..], ["usb"]);
            ExplorerCollections.VolumeOfRoot = r => r.Equals(drive, StringComparison.OrdinalIgnoreCase) ? "AAAA0001" : "";
            ExplorerCollections.Roots = () => [drive];
            var moved = ExplorerCollections.Query(new("usb", ["usb"], false, "")).Single();
            Check(moved.Available && moved.Path == report, "removable drive followed by volume serial");
            ExplorerCollections.VolumeOfRoot = _ => "";
            var absent = ExplorerCollections.Query(new("usb", ["usb"], false, "")).Single();
            Check(!absent.Available && absent.Path.StartsWith(@"X:\", StringComparison.Ordinal), "absent drive stays listed as unavailable");
            (ExplorerCollections.VolumeOfRoot, ExplorerCollections.Roots) = (volumeOf, roots);
            Check(ExplorerCollections.VolumeOfRoot(drive).Length == 8, "real volume serial is readable");

            var store = Path.Combine(AppPaths.AppDataFolder, "explorer-collections.json");
            File.WriteAllText(store, "{broken");
            Check(Refused<System.Text.Json.JsonException>(() => ExplorerCollections.SetTags(report, ["x"])) &&
                  File.ReadAllText(store) == "{broken", "damaged index is reported and left unchanged");

            var rows = string.Join(",", Enumerable.Range(0, 10000).Select(i =>
                $"{{\"Path\":\"Q:\\\\bulk\\\\item{i}.txt\",\"Volume\":\"\",\"Tags\":[\"t{i % 10}\"]}}"));
            File.WriteAllText(store, "{\"Schema\":1,\"Files\":[" + rows + "],\"Collections\":[]}");
            var clock = Stopwatch.StartNew();
            int found = ExplorerCollections.Query(new("bulk", ["t3"], false, "")).Length;
            clock.Stop();
            Console.WriteLine($"10000 indexed items, {found} matches in {clock.ElapsedMilliseconds} ms");
            Check(found == 1000 && clock.ElapsedMilliseconds < 3000, "indexed query stays responsive");
        }
        catch (Exception ex) { failures++; Console.WriteLine("FAIL " + ex); }
        finally
        {
            (ExplorerCollections.VolumeOfRoot, ExplorerCollections.Roots) = (volumeOf, roots);
            Environment.SetEnvironmentVariable("OPSIS_APPDATA", previous);
            try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        Console.WriteLine($"Explorer collections: {passed} passed, {failures} failed");
        return failures == 0 ? 0 : 1;
    }
}
