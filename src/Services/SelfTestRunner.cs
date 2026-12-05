using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace MotionDesk.Services
{
    // `--run-selftest` (v2.0 handoff, Φάση 1/9) — headless ελέγχος που ΔΕΝ αντικαθιστά unit tests
    // (δεν υπάρχει ξεχωριστό test project για το Opsis ακόμα), αλλά δίνει ένα γρήγορο, αυτόματο
    // "δεν έσπασε κάτι βασικό" πριν από ένα installer/zip (βλ. scripts/BuildAll.ps1 στο
    // _handoff/scripts, που καλεί αυτό το flag ΜΟΝΟ αν το βρει μέσα στον κώδικα). Exit code 0/1 +
    // JSON report στο %AppData%\Opsis\selftest-report.json.
    public static class SelfTestRunner
    {
        // This is a process-entry CLI, before the desktop host starts. Keep
        // the report destination contract but never run mutating checks in it.
        public static int Run()
        {
            string? requested = Environment.GetEnvironmentVariable("OPSIS_APPDATA");
            string? forcedTier = Environment.GetEnvironmentVariable("OPSIS_FORCE_TIER");
            string? scratch = null;
            try
            {
                string reportFolder = Path.GetFullPath(string.IsNullOrWhiteSpace(requested)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Opsis")
                    : requested);
                scratch = Directory.CreateTempSubdirectory("OpsisSelfTest-").FullName;
                Environment.SetEnvironmentVariable("OPSIS_APPDATA", scratch);
                Environment.SetEnvironmentVariable("OPSIS_FORCE_TIER", null);
                if (!string.Equals(Path.GetFullPath(AppPaths.AppDataFolder), Path.GetFullPath(scratch), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Self-test profile was already initialized outside the disposable directory.");
                return RunChecks(reportFolder);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Self-test setup or evidence write failed: " + ex.GetType().Name);
                return 1;
            }
            finally
            {
                Environment.SetEnvironmentVariable("OPSIS_APPDATA", requested);
                Environment.SetEnvironmentVariable("OPSIS_FORCE_TIER", forcedTier);
                if (scratch != null)
                    try { Directory.Delete(scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private static int RunChecks(string reportFolder)
        {
            var results = new List<(string Name, bool Passed, string Detail)>();

            results.Add(RunCheck("HardwareProfile.DetectAndOverrideRoundTrip", CheckHardwareProfile));
            results.Add(RunCheck("AtomicFile.CorruptedFileRecovery", CheckAtomicFileRecovery));
            results.Add(RunCheck("SafeMode.CounterRoundTrip", CheckSafeModeCounter));
            results.Add(RunCheck("WallpaperPackages.PreflightAndTransactionalImport", CheckWallpaperPackageSecurity));

            bool allPassed = results.TrueForAll(r => r.Passed);
            WriteReport(reportFolder, results, allPassed);
            foreach (var r in results)
                Console.WriteLine($"[{(r.Passed ? "PASS" : "FAIL")}] {r.Name}{(r.Detail.Length > 0 ? " - " + r.Detail : "")}");
            Console.WriteLine(allPassed ? "[+] Self-test passed" : "[-] Self-test FAILED");
            return allPassed ? 0 : 1;
        }

        private static (string, bool, string) RunCheck(string name, Func<string?> check)
        {
            try
            {
                var failureDetail = check();
                return (name, failureDetail == null, failureDetail ?? "");
            }
            catch (Exception ex) { return (name, false, $"threw {ex.GetType().Name}: {ex.Message}"); }
        }

        // Επιστρέφει null = OK, ή ένα μήνυμα περιγράφοντας το πρόβλημα.
        private static string? CheckHardwareProfile()
        {
            var before = HardwareProfileService.GetOverride();
            try
            {
                HardwareProfileService.SetOverride(HardwareTier.Low);
                if (HardwareProfileService.CurrentTier != HardwareTier.Low || HardwareProfileService.GetOverride() != HardwareTier.Low)
                    return "override to Low did not take effect or persist";

                HardwareProfileService.SetOverride(HardwareTier.High);
                if (HardwareProfileService.CurrentTier != HardwareTier.High || HardwareProfileService.GetOverride() != HardwareTier.High)
                    return "override to High did not take effect or persist";

                HardwareProfileService.SetOverride(null);
                if (HardwareProfileService.GetOverride() != null) return "auto override reset did not persist";
                var auto = HardwareProfileService.CurrentTier;
                if (auto != HardwareTier.Low && auto != HardwareTier.Balanced && auto != HardwareTier.High)
                    return "auto-detect returned an invalid tier";
                return null;
            }
            finally { HardwareProfileService.SetOverride(before); } // restore whatever the real setting was
        }

        private static string? CheckAtomicFileRecovery()
        {
            string dir = Path.Combine(Path.GetTempPath(), "OpsisSelfTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "settings.json");
                AtomicFile.WriteAllText(path, "{\"a\":1}");
                AtomicFile.WriteAllText(path, "{\"a\":2}"); // second write creates the .bak from the first
                File.WriteAllText(path, "{ this is not valid json"); // simulate corruption (crash mid-write)
                string recovered = AtomicFile.ReadAllText(path);
                if (recovered != "{\"a\":1}" || File.ReadAllText(path) != recovered)
                    return "backup contents or restored on-disk contents differ";
                return null;
            }
            finally { try { Directory.Delete(dir, recursive: true); } catch (Exception) { } }
        }

        private static string? CheckWallpaperPackageSecurity()
        {
            string root = Path.Combine(Path.GetTempPath(), "OpsisPackageTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string zipPath = Path.Combine(root, "trusted.zip");
                using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    using (var stream = new StreamWriter(zip.CreateEntry("bundle/index.html").Open())) stream.Write("<html>Test wallpaper</html>");
                    using (var stream = new StreamWriter(zip.CreateEntry("bundle/effect.js").Open())) stream.Write("// harmless test");
                }
                var preview = WallpaperPackages.Inspect(zipPath);
                if (preview.Files.Count != 2 || preview.ScriptCount != 2) return "unexpected wallpaper preview";
                string dest = Path.Combine(root, "installed");
                string index = WallpaperPackages.Import(zipPath, dest);
                if (!File.Exists(index) || !File.Exists(Path.Combine(Path.GetDirectoryName(index)!, "effect.js")))
                    return "the package was not fully imported";

                string unsafeZip = Path.Combine(root, "untrusted.zip");
                using (var zip = ZipFile.Open(unsafeZip, ZipArchiveMode.Create))
                {
                    using (var stream = new StreamWriter(zip.CreateEntry("index.html").Open())) stream.Write("<html></html>");
                    using (var stream = new StreamWriter(zip.CreateEntry("../escape.txt").Open())) stream.Write("not allowed");
                }
                try { WallpaperPackages.Import(unsafeZip, dest); return "unsafe package was accepted"; }
                catch (InvalidDataException) { /* expected: no partial folder created */ }
                if (File.Exists(Path.Combine(root, "escape.txt"))) return "ZIP path escaped its target";
                if (Directory.EnumerateDirectories(dest).Count() != 1) return "failed import left a partial folder";
                return null;
            }
            finally { try { Directory.Delete(root, recursive: true); } catch (Exception) { } }
        }

        private static string? CheckSafeModeCounter()
        {
            // The profile is disposable. Seed two prior failures, then verify
            // real startup admission, counter persistence, clean exit and recovery.
            string path = Path.Combine(AppPaths.AppDataFolder, "startup_counter.txt");
            File.WriteAllText(path, "2");
            SafeModeService.EvaluateAtStartup();
            if (!SafeModeService.IsSafeMode || SafeModeService.ConsecutiveFailedStartups != 2 ||
                File.ReadAllText(path).Trim() != "3")
                return "safe-mode admission or increment did not persist";
            SafeModeService.MarkCleanEarlyExit();
            if (File.ReadAllText(path).Trim() != "2")
                return "clean early exit lost prior failure count";
            SafeModeService.MarkStartupHealthy();
            if (File.ReadAllText(path).Trim() != "0") return "healthy counter reset did not persist";

            File.WriteAllText(path, "corrupt-counter");
            SafeModeService.EvaluateAtStartup();
            if (!SafeModeService.IsSafeMode || SafeModeService.ConsecutiveFailedStartups != 2 ||
                File.ReadAllText(path).Trim() != "3")
                return "corrupt counter did not trigger conservative recovery";

            File.WriteAllText(path, "2147483647");
            SafeModeService.EvaluateAtStartup();
            if (!SafeModeService.IsSafeMode || SafeModeService.ConsecutiveFailedStartups != int.MaxValue ||
                File.ReadAllText(path).Trim() != "2147483647")
                return "startup counter overflowed";
            SafeModeService.MarkStartupHealthy();
            return File.ReadAllText(path).Trim() == "0" ? null : "healthy reset after saturation failed";
        }

        private sealed class SelfTestReport
        {
            public DateTime RanAtUtc { get; set; }
            public bool Passed { get; set; }
            public List<SelfTestItem> Checks { get; set; } = new();
        }

        private sealed class SelfTestItem
        {
            public string Name { get; set; } = "";
            public bool Passed { get; set; }
            public string Detail { get; set; } = "";
        }

        private static void WriteReport(string reportFolder, List<(string Name, bool Passed, string Detail)> results, bool allPassed)
        {
            var report = new SelfTestReport { RanAtUtc = DateTime.UtcNow, Passed = allPassed };
            foreach (var (name, passed, detail) in results)
                report.Checks.Add(new SelfTestItem { Name = name, Passed = passed, Detail = detail });
            Directory.CreateDirectory(reportFolder);
            string path = Path.Combine(reportFolder, "selftest-report.json");
            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            AtomicFile.WriteAllText(path, json);
            if (!string.Equals(File.ReadAllText(path), json, StringComparison.Ordinal))
                throw new IOException("Self-test report readback failed.");
        }
    }
}
