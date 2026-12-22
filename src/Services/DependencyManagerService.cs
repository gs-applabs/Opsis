using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace MotionDesk.Services
{
    // Κεντρικό σημείο για τα εξωτερικά dependencies της εφαρμογής — ζητήθηκε ρητά "να εμφανιζεται
    // η δυνατοτητα εγκαταστασης dependencies οπως το ffmpeg... δες ποια dependencies υπαρχουν και
    // βαλε και αυτες στον installer αλλα και στις ρυθμισεις της εφαρμογης". Ο installer (.iss) τα
    // εγκαθιστά μία φορά κατά την εγκατάσταση· αυτή η κλάση επιτρέπει ΚΑΙ μια δεύτερη, χειροκίνητη
    // εγκατάσταση/επανεγκατάσταση αργότερα μέσα από τη σελίδα Ρυθμίσεις, χωρίς επανεκτέλεση του
    // installer (π.χ. αν ο χρήστης παρέλειψε το FFmpeg την πρώτη φορά, ή το WebView2 Runtime
    // ενημερώθηκε/αφαιρέθηκε από τα Windows μετά την εγκατάσταση).
    public enum DependencyStatus { Installed, Missing, Checking, Unknown }

    public sealed class DependencyInfo
    {
        private readonly object _checkGate = new();
        private Task<DependencyStatus>? _pendingCheck;
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public string DescriptionKey { get; init; } = "";
        // Υπολογίζεται σε κάθε ανάγνωση — το All είναι static και αρχικοποιείται μία φορά, οπότε ένα σταθερό
        // string θα έμενε στη γλώσσα της πρώτης προσπέλασης ακόμη κι αν ο χρήστης άλλαζε γλώσσα.
        public string Description => LocalizationManager.T(DescriptionKey);
        public Func<bool> IsInstalled { get; init; } = () => false;

        public async Task<bool> CheckInstalledAsync() =>
            await CheckStatusAsync()==DependencyStatus.Installed;

        public Task<DependencyStatus> CheckStatusAsync()
        {
            lock (_checkGate)
            {
                if (_pendingCheck is { IsCompleted: false }) return _pendingCheck;
                return _pendingCheck = Task.Run(() =>
                {
                    try { return IsInstalled()?DependencyStatus.Installed:DependencyStatus.Missing; }
                    catch (Exception ex)
                    {
                        RotatingLogger.Write($"Dependency detection for {Id}: {ex.GetType().Name}");
                        return DependencyStatus.Unknown;
                    }
                });
            }
        }

        // WinGet package id για αυτόματη εγκατάσταση/ενημέρωση, ή null αν δεν υποστηρίζεται.
        public string? WingetId { get; init; }
        public string Capability { get; init; } = "";
    }

    public static class DependencyManagerService
    {
        // Οι δύο εξωτερικές εξαρτήσεις που ήδη ελέγχει/εγκαθιστά ο installer (installer.iss) —
        // εδώ αναπαράγονται τα ίδια ακριβώς κριτήρια ανίχνευσης ώστε η σελίδα Ρυθμίσεις να δείχνει
        // την ΠΡΑΓΜΑΤΙΚΗ τρέχουσα κατάσταση του συστήματος, όχι μόνο τη στιγμή της εγκατάστασης.
        public static readonly DependencyInfo[] All =
        {
            new DependencyInfo
            {
                Id = DependencyManifest.WebView2Id,
                Name = "Microsoft Edge WebView2 Runtime",
                DescriptionKey = "Dependency.WebView2Desc",
                IsInstalled = IsWebView2Installed,
                WingetId = DependencyManifest.WebView2Winget,
                Capability = DependencyManifest.WebView2Capability
            },
            new DependencyInfo
            {
                Id = DependencyManifest.FfmpegId,
                Name = "FFmpeg",
                DescriptionKey = "Dependency.FfmpegDesc",
                IsInstalled = () => WmvConversionService.IsFfmpegAvailable,
                WingetId = DependencyManifest.FfmpegWinget,
                Capability = DependencyManifest.FfmpegCapability
            }
        };

        // Registration alone is not certification; reject stale keys without a valid version.
        public static bool IsWebView2Installed()
        {
            const string keyPath = @"SOFTWARE\Microsoft\EdgeUpdate\Clients\" + DependencyManifest.WebView2Guid;
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view);
                    using var key = root.OpenSubKey(keyPath);
                    if (DependencyAdmission.IsRegisteredVersion(key?.GetValue("pv") as string)) return true;
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
                { RotatingLogger.Write("WebView2 registration probe: " + ex.Message); }
            }
            return false;
        }

        // Shared short-lived executable probe: no redirected pipes to fill while
        // waiting, and a timed-out child is terminated instead of being abandoned.
        internal static bool ProbeExecutable(string executable, string argument, int timeoutMilliseconds, params int[] acceptedExitCodes)
        {
            try
            {
                var psi = new ProcessStartInfo(executable, argument)
                    { UseShellExecute = false, CreateNoWindow = true };
                using var process = Process.Start(psi);
                if (process == null) return false;
                if (!process.WaitForExit(timeoutMilliseconds))
                {
                    try { process.Kill(entireProcessTree: true); process.WaitForExit(1000); } catch { }
                    return false;
                }
                return acceptedExitCodes.Contains(process.ExitCode);
            }
            catch { return false; }
        }

        public static bool IsWingetAvailable()
        {
            return ProbeExecutable("winget", "--version", 3000, 0);
        }

        // Τρέχει ένα "winget install" σιωπηλά για το δοσμένο package id. Επιστρέφει true μόνο αν
        // η διεργασία τερμάτισε με ExitCode 0. Ζητά αυτόματα αποδοχή των συμφωνιών πηγής/πακέτου
        // ώστε να μην κολλήσει περιμένοντας διαδραστική επιβεβαίωση.
        public static async Task<(bool Success, string Output)> InstallViaWingetAsync(string wingetId, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested) return (false, "Cancelled by user");
            var dependency = All.SingleOrDefault(d => d.WingetId == wingetId);
            if (dependency == null) return (false, "Unknown package identifier");
            try
            {
                if (!await Task.Run(IsWingetAvailable, cancellationToken))
                    return (false, LocalizationManager.T("Dependency.WingetMissing"));
            }
            catch (OperationCanceledException) { return (false, "Cancelled by user"); }

            var psi = new ProcessStartInfo("winget")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var a in new[] { "install", "--id", wingetId, "-e", "--silent", "--accept-package-agreements", "--accept-source-agreements" })
                psi.ArgumentList.Add(a);

            try
            {
                using var proc = Process.Start(psi);
                if (proc == null) return (false, LocalizationManager.T("Dependency.WingetStartFailed"));
                // Ταυτόχρονη ανάγνωση: η διαδοχική (πρώτα stdout, μετά stderr) μπλόκαρε αν γέμιζε πρώτα το stderr.
                var stdoutTask = proc.StandardOutput.ReadToEndAsync();
                var stderrTask = proc.StandardError.ReadToEndAsync();
                try
                {
                    await proc.WaitForExitAsync(cancellationToken);
                    string stdout = await stdoutTask;
                    string stderr = await stderrTask;
                    WmvConversionService.ResetDetection();
                    string output = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
                    if (proc.ExitCode != 0) return (false, output);
                    bool detected = await Task.Run(dependency.IsInstalled, cancellationToken);
                    return detected ? (true, output) : (false, output + Environment.NewLine +
                        "Installation returned success, but the dependency is not detected. Restart or verify manually.");
                }
                catch (OperationCanceledException)
                {
                    try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
                    using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    try { await proc.WaitForExitAsync(cleanup.Token); } catch { }
                    return (false, "Cancelled by user");
                }
            }
            catch (OperationCanceledException) { return (false, "Cancelled by user"); }
            catch (Exception ex) { return (false, ex.Message); }
        }
    }
}
