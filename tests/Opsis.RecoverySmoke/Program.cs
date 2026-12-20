using System.Diagnostics;
using System.Text;
using System.Text.Json;
using MotionDesk.Services;

if (args.Length == 2 && args[0] == "--restore")
{
    OpsisRecoveryHub.RestoreOwnedSettings(args[1]);
    return;
}
if (args.Length == 1 && args[0] == "--recover")
{
    SafeModeService.EvaluateAtStartup();
    return;
}
string root = Path.Combine(Path.GetTempPath(), "opsis-3750-recovery-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
Environment.SetEnvironmentVariable("OPSIS_APPDATA", root);
Environment.SetEnvironmentVariable("OPSIS_E2E", "1");
try
{
    string settings = Path.Combine(root, "settings.json"), module = Path.Combine(root, "module-core.json");
    string journal = Path.Combine(root, "RecoveryHub", "settings-restore-journal.json");
    void Check(bool good, string description)
    {
        if (!good) throw new Exception(description);
        Console.WriteLine("PASS " + description);
    }
    string Phase()
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(journal));
        return doc.RootElement.GetProperty("Phase").GetString()!;
    }
    int Child(string? crash, params string[] command)
    {
        var launch = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        if (Path.GetFileNameWithoutExtension(launch.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            launch.ArgumentList.Add(System.Reflection.Assembly.GetEntryAssembly()!.Location);
        foreach (var arg in command) launch.ArgumentList.Add(arg);
        launch.Environment.Remove("OPSIS_SETTINGS_RESTORE_CRASH_STAGE");
        if (crash != null) launch.Environment["OPSIS_SETTINGS_RESTORE_CRASH_STAGE"] = crash;
        using var p = Process.Start(launch) ?? throw new IOException("Child did not start.");
        if (!p.WaitForExit(30000)) { p.Kill(true); throw new IOException("Child timed out."); }
        return p.ExitCode;
    }
    File.WriteAllText(settings, "{\"target\":1}");
    File.WriteAllText(module, "{\"target\":2}");
    var target = OpsisRecoveryHub.Snapshot("3750 interrupted restore fixture");
    // Make target ordering deterministic for a crash after the first replacement.
    target.Files = target.Files.OrderBy(x => x.RelativePath == "settings.json" ? 0 : 1).ToList();
    File.WriteAllText(Path.Combine(root,"RecoveryHub","snapshots",target.Id,"manifest.json"), JsonSerializer.Serialize(target));
    string manifestPath = Path.Combine(root,"RecoveryHub","snapshots",target.Id,"manifest.json");
    var validManifest = File.ReadAllText(manifestPath);
    Check(OpsisRecoveryHub.List().Any(x=>x.Id==target.Id), "valid snapshot is visible in recovery list");
    target.Files.Add(target.Files[0]);
    File.WriteAllText(manifestPath,JsonSerializer.Serialize(target));
    Check(!OpsisRecoveryHub.List().Any(x=>x.Id==target.Id), "duplicate destination manifest excluded from recovery list");
    Check(Child(null,"--restore",target.Id)!=0 && !File.Exists(journal), "duplicate destination rejected before restore intent");
    target.Files.RemoveAt(target.Files.Count-1);
    File.WriteAllText(manifestPath,validManifest);
    Check(OpsisRecoveryHub.List().Any(x=>x.Id==target.Id), "corrected snapshot visible again");
    File.WriteAllText(settings, "{\"before\":1}", new UTF8Encoding(true));
    byte[] before = File.ReadAllBytes(settings);
    File.Delete(module);
    Check(Child("after-first-replacement", "--restore", target.Id) != 0 && Phase() == "Pending" &&
        File.ReadAllText(settings) == "{\"target\":1}" && !File.Exists(module),
        "actual process crash after first replacement leaves durable intent");
    Check(Child("after-first-compensation", "--recover") != 0 && Phase() == "Pending" &&
        File.ReadAllBytes(settings).SequenceEqual(before) && !File.Exists(module),
        "actual process crash during compensation preserves retryable intent");
    Check(Child(null, "--recover") == 0 && Phase() == "RolledBack" &&
        File.ReadAllBytes(settings).SequenceEqual(before) && !File.Exists(module),
        "fresh process completes rollback and preserves original BOM and absent file");
    Check(Child(null, "--recover") == 0 && Phase() == "RolledBack", "startup recovery is idempotent");
    Check(Child("after-first-replacement", "--restore", target.Id) != 0 && Phase() == "Pending",
        "second isolated transaction interrupted");
    File.WriteAllText(settings, "{\"external\":true}");
    Check(Child(null, "--recover") != 0 && Phase() == "Pending" &&
        File.ReadAllText(settings) == "{\"external\":true}" && !File.Exists(module),
        "conflicting external edit blocks startup and remains untouched");
    File.WriteAllText(settings, "{\"target\":1}");
    Check(Child(null, "--recover") == 0 && Phase() == "RolledBack" && File.ReadAllBytes(settings).SequenceEqual(before),
        "resolved conflict allows verified retry");
    Check(Child(null, "--restore", target.Id) == 0 && Phase() == "Committed" &&
        File.ReadAllText(settings) == "{\"target\":1}" && File.ReadAllText(module) == "{\"target\":2}",
        "successful multi-file commit");
    Check(Child(null, "--recover") == 0 && Phase() == "Committed" &&
        File.ReadAllText(settings) == "{\"target\":1}", "committed restore is not replayed");
    // A corrupted journal is never interpreted as an absent/completed restore.
    var validJournal = File.ReadAllBytes(journal);
    var liveSettings = File.ReadAllBytes(settings);
    foreach (var bad in new[] { new byte[256 * 1024 + 1], Encoding.UTF8.GetBytes("[]"), Encoding.UTF8.GetBytes("{") })
    {
        File.WriteAllBytes(journal, bad);
        Check(Child(null, "--recover") != 0 && File.ReadAllBytes(journal).SequenceEqual(bad) &&
            File.ReadAllBytes(settings).SequenceEqual(liveSettings),
            "invalid or oversized restore intent blocks startup without touching live data");
    }
    File.WriteAllBytes(journal, validJournal);
    Check(Child(null, "--recover") == 0 && Phase() == "Committed", "restoring verified journal allows startup");
    var profileDir=Path.Combine(root,"profiles"); Directory.CreateDirectory(profileDir);
    var profileFile=Path.Combine(profileDir,"Recovery fixture.json");
    File.WriteAllText(profileFile,"{\"original\":true}");
    File.WriteAllText(profileFile+".bak","{\"backup\":true}");
    WorkspaceProfileService.DeleteReviewed("Recovery fixture");
    Check(!File.Exists(profileFile)&&!File.Exists(profileFile+".bak"),"reviewed deletion removes profile and backup");
    var profileSnapshot=OpsisRecoveryHub.List().First(x=>x.Reason=="Workspace profile: Recovery fixture");
    Check(profileSnapshot.Files.Count==2 && profileSnapshot.Files.All(x=>x.RelativePath.StartsWith("profiles/")),"profile recovery snapshot contains only selected profile and backup");
    File.WriteAllText(settings,"{\"unrelated\":true}");
    Check(Child(null,"--restore",profileSnapshot.Id)==0 && File.ReadAllText(profileFile)=="{\"original\":true}" &&
        File.ReadAllText(profileFile+".bak")=="{\"backup\":true}" && File.ReadAllText(settings)=="{\"unrelated\":true}","deleted workspace restores both copies without touching unrelated settings");
}
finally { Directory.Delete(root, true); }
