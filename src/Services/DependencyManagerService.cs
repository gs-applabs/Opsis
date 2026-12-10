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
    public enum DependencyStatus { Installed, Missing, Checking }

    public sealed class DependencyInfo
    {
        private readonly object _checkGate = new();
        private Task<bool>? _pendingCheck;
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public string DescriptionKey { get; init; } = "";
        // Υπολογίζεται σε κάθε ανάγνωση — το All είναι static και αρχικοποιείται μία φορά, οπότε ένα σταθερό
        // string θα έμενε στη γλώσσα της πρώτης προσπέλασης ακόμη κι αν ο χρήστης άλλαζε γλώσσα.
        public string Description => LocalizationManager.T(DescriptionKey);
        public Func<bool> IsInstalled { get; init; } = () => false;

        public Task<bool> CheckInstalledAsync()
        {
            lock (_checkGate)
            {
                if (_pendingCheck is { IsCompleted: false }) return _pendingCheck;
                return _pendingCheck = Task.Run(() =>
                {
                    try { return IsInstalled(); }
                    catch (Exception ex)
                    {
                        RotatingLogger.Write($"Dependency detection for {Id}: {ex.Message}");
                        return false;
                    }
                });
            }
        }

        // WinGet package id για αυτόματη εγκατάσταση/ενημέρωση, ή null αν δεν υποστηρίζεται.
        public string? WingetId { get; init; }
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
                Id = "webview2",
                Name = "Microsoft Edge WebView2 Runtime",
                DescriptionKey = "Dependency.WebView2Desc",
                IsInstalled = IsWebView2Installed,
                WingetId = "Microsoft.EdgeWebView2Runtime"
            },
            new DependencyInfo
            {
                Id = "ffmpeg",
                Name = "FFmpeg",
                DescriptionKey = "Dependency.FfmpegDesc",
                IsInstalled = () => WmvConversionService.IsFfmpegAvailable,
                WingetId = "Gyan.FFmpeg"
            }
        };

        // Ίδιος ακριβώς έλεγχος με τη συνάρτηση IsWebView2Installed του installer.iss (Pascal
        // script) — το ίδιο registry key που γράφει το Evergreen bootstrapper.
        public static bool IsWebView2Installed()
        {
            try
            {
                const string keyPath = @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
                // A leftover registry key without a valid installed version is not a runtime.
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                    {
                        using var root = RegistryKey.OpenBaseKey(hive, view);
                        using var key = root.OpenSubKey(keyPath);
                        if (IsInstalledWebViewVersion(key?.GetValue("pv") as string)) return true;
                    }
                return false;
            }
            catch (System.Security.SecurityException) { return false; }
        }

        internal static bool IsInstalledWebViewVersion(string? value) =>
            Version.TryParse(value, out var version) && version.Major > 0;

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
            if (!All.Any(d => d.WingetId == wingetId))
                return (false, "Unknown package identifier");
            try
            {
                if (!await Task.Run(IsWingetAvailable, cancellationToken))
                    return (false, LocalizationManager.T("Dependency.WingetMissing"));
            }
            catch (OperationCanceledException) { return (false, "Cancelled by user"); }
            if (cancellationToken.IsCancellationRequested) return (false, "Cancelled by user");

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
                    return (proc.ExitCode == 0, string.IsNullOrWhiteSpace(stderr) ? stdout : stderr);
                }
                catch (OperationCanceledException)
                {
                    try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
                    using var stopDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    try { await proc.WaitForExitAsync(stopDeadline.Token); } catch { }
                    return (false, "Cancelled by user");
                }
            }
            catch (OperationCanceledException) { return (false, "Cancelled by user"); }
            catch (Exception ex) { return (false, ex.Message); }
        }
    }
}
