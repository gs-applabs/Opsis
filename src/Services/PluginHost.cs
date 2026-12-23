using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Win32;
using MotionDesk.UI;
using MotionDesk.Widgets;
using OpsisNewsCrawler.Plugin.Abstractions;

namespace MotionDesk.Services
{
    // Μηχανισμός plugin του Opsis - Desktop Customization.
    //
    // Ένα plugin είναι ένας φάκελος μέσα σε έναν από τους φακέλους "plugins" με ένα *Plugin.dll που περιέχει μια κλάση
    // που υλοποιεί IOpsisNewsCrawlerPlugin (το contract βρίσκεται στο libs\OpsisNewsCrawler.Plugin.Abstractions.dll).
    // Φάκελοι αναζήτησης (με αυτή τη σειρά):
    //   1. <φάκελος Opsis>\plugins\*\
    //   2. %AppData%\Opsis\plugins\*\
    //   3. κάθε διαδρομή στο HKCU\Software\Opsis\PluginPaths (την γράφει ο installer του plugin)
    // Κάθε plugin φορτώνεται σε δικό του AssemblyLoadContext ώστε οι εξαρτήσεις του να μη μπλέκονται με του Opsis·
    // μόνο το contract (και το framework) μοιράζονται. Ένα plugin που αποτυγχάνει ΠΟΤΕ δεν ρίχνει το Opsis —
    // το σφάλμα γράφεται στο plugins.log και το plugin παραλείπεται.
    public sealed class PluginHost
    {
        public static PluginHost Instance { get; } = new();

        private sealed class Loaded
        {
            public IOpsisNewsCrawlerPlugin Plugin = null!;
            public string Folder = "";
            public volatile bool Started;
            public volatile bool Retired;
            public volatile bool StopFailed;
            public volatile bool TrustRevoked;
            public readonly object Lifecycle = new();
            public bool Starting, Stopping, StopRequested;
            public Action<string>? NavigationHandler;
            public volatile TrayMenuSnapshot? TrayMenu;
        }

        private sealed record TrayMenuSnapshot(string Name, IReadOnlyList<PluginMenuItem> Items);
        private readonly List<Loaded> _plugins = new();
        // Plugins are started, approved (LoadFolder), removed and read from several threads and from timers: every read works on a SNAPSHOT taken under this lock, and every change happens
        // under it. Enumerating the live list while another thread changed it threw "Collection was modified" in the tray menu.
        private readonly object _gate = new();
        /// <summary>Runs a call into plugin code again (up to 3 times, a few ms apart) when it fails with "Collection was modified" - a plugin that is being started or stopped on another thread; any other error is passed on.</summary>
        internal static T Retry<T>(Func<T> call)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { return call(); }
                catch (InvalidOperationException ex) when (attempt < 3 && ex.Message.Contains("modified", StringComparison.OrdinalIgnoreCase))
                {
                    Log($"retry {attempt}: {ex.Message}");
                    System.Threading.Thread.Sleep(15 * attempt);
                }
            }
        }

        private Loaded[] Snap() { lock (_gate) return _plugins.ToArray(); }
        private void AddLoaded(Loaded l)
        {
            lock (_gate) _plugins.Add(l);
            UiResourceAudit.Mark("plugin-loaded", Path.GetFileName(l.Folder));
        }
        private void RemoveLoaded(Loaded l)
        {
            l.Retired = true;
            l.Started = false;
            lock (_gate) _plugins.Remove(l);
            DetachNavigation(l);
        }

        internal static bool MayDispatch(bool started, bool retired, bool stopFailed, bool allowed) =>
            started && !retired && !stopFailed && allowed;

        private bool CanDispatch(Loaded p) =>
            p.Started && !p.Retired && !p.StopFailed &&
            (p.Plugin is not IsolatedPluginWorker worker || worker.WorkerPid != 0) &&
            MayDispatch(p.Started, p.Retired, p.StopFailed, CanRun(p.Plugin.Id));

        private void AttachNavigation(Loaded p)
        {
            if (p.NavigationHandler != null || p.Retired) return;
            Action<string> handler = key => { if (CanDispatch(p)) NavigationRequested?.Invoke(key); };
            p.Plugin.NavigationRequested += handler;
            p.NavigationHandler = handler;
        }

        private static void DetachNavigation(Loaded p)
        {
            var handler = p.NavigationHandler;
            if (handler == null) return;
            try { p.Plugin.NavigationRequested -= handler; p.NavigationHandler = null; }
            catch (Exception ex)
            {
                p.StopFailed = true; // do not attach another handler or restart uncertain owner
                Log($"Plugin '{p.Plugin.Name}' navigation unsubscribe failed: {ex.Message}");
            }
        }

        // Close the host callback gate BEFORE calling plugin Stop, even if
        // Stop raises navigation synchronously or fails. Uncertain ownership
        // must never be treated as permission to start a second instance.
        private static bool TryStop(Loaded p, string reason)
        {
            lock (p.Lifecycle)
            {
                if (p.Starting) { p.StopRequested = true; return false; }
                if (p.Stopping || p.StopFailed) return false;
                if (!p.Started) { DetachNavigation(p); return !p.StopFailed; }
                p.Started = false;
                p.Stopping = true;
            }
            try { p.Plugin.Stop(); }
            catch (Exception ex)
            {
                p.StopFailed = true;
                Log($"Plugin '{p.Plugin.Name}' stop failed ({reason}); restart required: {ex.Message}");
            }
            finally
            {
                DetachNavigation(p);
                lock (p.Lifecycle) p.Stopping = false;
            }
            return !p.StopFailed;
        }
        private volatile bool _started, _shutdownRequested;
        private readonly object _hostLifecycle = new();
        private int _admissionBusy;
        private readonly HashSet<string> _attemptedFolders = new(StringComparer.OrdinalIgnoreCase);
        private bool _eventsAttached;

        // User decision 2026-12-20: the News Crawler that setup put under the protected Opsis folder keeps running while a Windows update
        // waits for review. It is told to hold its shell work (no reserved screen space, no second bar); every other plugin stays held.
        // An unreadable guard or a failed recovery (RuntimeHold) still holds it too.
        private readonly HashSet<string> _bundledCrawlers = new(StringComparer.OrdinalIgnoreCase);

        internal static bool HeldByWindowsGuard(bool reviewPending, bool runtimeHold, bool bundledCrawler) =>
            runtimeHold || reviewPending && !bundledCrawler;

        private bool Held(bool bundledCrawler) =>
            HeldByWindowsGuard(_compatibilitySuspended || WindowsUpdateGuard.RequiresReview, WindowsUpdateGuard.RuntimeHold, bundledCrawler);

        private bool IsKnownBundledCrawler(string folder)
        {
            lock (_bundledCrawlers) return _bundledCrawlers.Contains(PackageIdentity(folder));
        }

        private bool RememberBundledCrawler(string folder, bool trustedRoot)
        {
            bool isWorker;
            try { isWorker = PluginCapabilityManifest.ReadCompatibleWorker(folder) != null; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or InvalidOperationException or BadImageFormatException)
            { return false; }
            if (!IsBundledCrawlerPackage(folder, trustedRoot, isWorker)) return false;
            lock (_bundledCrawlers) _bundledCrawlers.Add(PackageIdentity(folder));
            return true;
        }

        private bool TryEnterAdmission() => !_shutdownRequested &&
            System.Threading.Interlocked.CompareExchange(ref _admissionBusy, 1, 0) == 0;
        private void LeaveAdmission() => System.Threading.Volatile.Write(ref _admissionBusy, 0);
        internal bool IsShutdown => _shutdownRequested;
        internal bool DiscoveryStarted => _started;

        // A noncollectible load can have executed constructors before failing.
        // Never repeat an attempted package within the same process.
        private bool LoadOnce(string folder)
        {
            if (_shutdownRequested || _globalHoldUntilRestart || Held(IsKnownBundledCrawler(folder)) || SafeModeService.IsSafeMode ||
                !AppSettings.Peek().PluginsEnabled || PackageExcluded(folder) || RejectReplacedPackage(folder) || RejectCrawlerPackage(folder) ||
                !_attemptedFolders.Add(PackageIdentity(folder))) return false;
            (FolderLoader ?? LoadFolderCore)(folder);
            return !_shutdownRequested;
        }

        // A failed Start may have created native windows, hooks or workers before throwing.
        // Attempt the same owner cleanup once; prohibit same-process restart if it is uncertain.
        internal static bool MayStartOwner(bool started, bool retired, bool failed, bool revoked, bool transitioning) =>
            !started && !retired && !failed && !revoked && !transitioning;

        // Only the SDK2 proxy is safe to operate outside the UI thread.
        // Legacy plugins still receive their established WinForms lifecycle.
        private static readonly System.Threading.SemaphoreSlim WorkerStarts = new(4,4);
        private void NotifyWorkerChanged(System.Threading.SynchronizationContext? context)
        {
            if (_shutdownRequested || context == null) return;
            try { context.Post(_ => { if (!_shutdownRequested) Changed?.Invoke(); }, null); }
            catch (Exception ex) { Log("Worker notification skipped: " + ex.GetType().Name); }
        }

        private async System.Threading.Tasks.Task StartWorkerAsync(Loaded p, bool testOnly,
            System.Threading.SynchronizationContext? context)
        {
            await WorkerStarts.WaitAsync().ConfigureAwait(false);
            try
            {
                await System.Threading.Tasks.Task.Run(() => StartReserved(p,testOnly)).ConfigureAwait(false);
                if (!testOnly && context != null && !_shutdownRequested)
                    context.Post(_ =>
                    {
                        if (!CanDispatch(p)) return;
                        PushLanguage(p.Plugin, publishSettings:false);
                        PushTheme(p.Plugin);
                        PushHardwareProfile(p.Plugin, publishSettings:false);
                    },null);
            }
            catch (Exception ex)
            {
                Log("SDK2 activation failed: " + ex.Message);
                if (!testOnly) PluginFailureQuarantine.RecordFailure(p.Plugin.Id);
            }
            finally
            {
                WorkerStarts.Release();
                NotifyWorkerChanged(context);
            }
        }

        private void RequestStop(Loaded p, string reason)
        {
            if (p.Plugin is not IsolatedPluginWorker) { TryStop(p,reason); return; }
            lock (p.Lifecycle)
            {
                if (p.Starting) { p.StopRequested = true; return; }
                if (p.Stopping || p.StopFailed || !p.Started) return;
                p.Started = false; // close dispatch before scheduling stop
                p.Stopping = true;
            }
            var context = System.Threading.SynchronizationContext.Current;
            _ = System.Threading.Tasks.Task.Run(() =>
            {
                try { p.Plugin.Stop(); }
                catch (Exception ex) { p.StopFailed = true; Log("SDK2 stop failed: " + ex.Message); }
                finally
                {
                    DetachNavigation(p);
                    lock (p.Lifecycle) p.Stopping = false;
                    NotifyWorkerChanged(context);
                }
            });
        }

        private void StartOwned(Loaded p, bool testOnly = false)
        {
            lock (p.Lifecycle)
            {
                if (_shutdownRequested || !MayStartOwner(p.Started, p.Retired, p.StopFailed, p.TrustRevoked, p.Starting || p.Stopping) ||
                    (!testOnly && (!CanRun(p.Plugin.Id) || PluginFailureQuarantine.IsQuarantined(p.Plugin.Id)))) return;
                p.Starting = true;
                p.StopRequested = false;
            }
            if (p.Plugin is IsolatedPluginWorker)
            {
                _ = StartWorkerAsync(p,testOnly,System.Threading.SynchronizationContext.Current);
                return;
            }
            StartReserved(p,testOnly);
        }

        private void StartReserved(Loaded p, bool testOnly)
        {
            bool enteredStart = false, succeeded = false;
            try
            {
                if (!testOnly && p.Plugin is not IsolatedPluginWorker)
                {
                    AttachNavigation(p);
                    PushLanguage(p.Plugin, publishSettings: false);
                    PushTheme(p.Plugin);
                    PushHardwareProfile(p.Plugin, publishSettings: false);
                    PushHostSettings(p.Plugin); // exactly one aggregate publication during activation
                }
                lock (p.Lifecycle)
                    if (_shutdownRequested || p.StopRequested || p.TrustRevoked || p.Retired ||
                        (!testOnly && !CanRun(p.Plugin.Id))) return;
                enteredStart = true;
                p.Plugin.Start();
                succeeded = true;
                CaptureTrayMenu(p);
            }
            finally
            {
                bool cleanup;
                lock (p.Lifecycle)
                {
                    cleanup = enteredStart && (!succeeded || _shutdownRequested || p.StopRequested || p.TrustRevoked || p.Retired ||
                        (!testOnly && !CanRun(p.Plugin.Id)));
                    p.Started = succeeded && !cleanup;
                    p.Starting = false;
                    p.Stopping = cleanup || !succeeded;
                }
                if (cleanup)
                {
                    try { p.Plugin.Stop(); }
                    catch (Exception ex) { p.StopFailed = true; Log($"Plugin '{p.Plugin.Name}' cleanup after activation failed: {ex.Message}"); }
                }
                if (cleanup || !succeeded)
                {
                    DetachNavigation(p);
                    lock (p.Lifecycle) p.Stopping = false;
                }
            }
        }

        /// <summary>Asked (on the UI thread) before an UNTRUSTED plugin folder is loaded for the first time; returning false skips it. Default: deny.</summary>

        private PluginTrust.Store? _trustStore;

        public IReadOnlyList<IOpsisNewsCrawlerPlugin> Plugins => Snap().Select(p => p.Plugin).ToList();
        public bool IsPluginActive(string id) =>
            Snap().Any(p => string.Equals(p.Plugin.Id, id, StringComparison.OrdinalIgnoreCase) && CanDispatch(p));

        /// <summary>Explicit, asynchronous data-only request to an active, approved SDK2 provider.
        /// No automatic global feed registration, background polling or URL execution.</summary>
        public bool HasIsolatedFeed(string id) =>
            Snap().Any(p=>SamePluginId(p.Plugin.Id,id) && p.Plugin is IsolatedPluginWorker { DeclaredFeedKey: not null });

        public async System.Threading.Tasks.Task<IReadOnlyList<PluginFeedItem>> ReadIsolatedFeedAsync(string id)
        {
            var owner=Snap().FirstOrDefault(p=>SamePluginId(p.Plugin.Id,id) && CanDispatch(p));
            if(owner?.Plugin is not IsolatedPluginWorker worker || worker.DeclaredFeedKey==null)
                throw new InvalidOperationException("No active SDK2 feed provider.");
            int pid=worker.WorkerPid;
            var items=await worker.ReadFeedAsync().ConfigureAwait(false);
            if(pid==0 || worker.WorkerPid!=pid || !CanDispatch(owner))
                throw new InvalidOperationException("SDK2 feed provider changed during request.");
            return items;
        }
        internal const string CurrentCrawlerId = "giorstergiopoulos.opsisnewscrawler";
        internal const string CurrentCrawlerDll = "OpsisNewsCrawler.OpsisPlugin.dll";
        internal const string CurrentCrawlerVersion = "0.31.0";
        internal static bool IsCurrentCrawlerProduct(string? version) =>
            UpdateCheckService.ReadCrawlerProductVersion(version?.Split('+')[0]) == new Version(0, 31, 0, 0);

        internal static bool IsCurrentCrawlerPackage(string dll)
        {
            try
            {
                if (!File.Exists(dll) || !PackagePaths.IsExistingUnlinkedPath(Path.GetDirectoryName(dll)!, dll) ||
                    new FileInfo(dll).Length is <= 0 or > 100L * 1024 * 1024) return false;
                var identity = AssemblyName.GetAssemblyName(dll);
                return string.Equals(identity.Name, Path.GetFileNameWithoutExtension(CurrentCrawlerDll), StringComparison.OrdinalIgnoreCase) &&
                    identity.Version == new Version(1, 0, 0, 0) &&
                    IsCurrentCrawlerProduct(System.Diagnostics.FileVersionInfo.GetVersionInfo(dll).ProductVersion);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or ArgumentException)
            { return false; }
        }

        // SDK2 remains a distinct execution contract, not a second Crawler owner.
        internal static bool IsCurrentCrawlerWorker(PluginCapabilityManifest.WorkerDeclaration worker) =>
            SamePluginId(worker.Id, CurrentCrawlerId) && IsCurrentCrawlerProduct(worker.Version);

        internal static bool IsCurrentCrawlerFolder(string folder)
        {
            try
            {
                var worker = PluginCapabilityManifest.ReadCompatibleWorker(folder);
                return worker != null ? IsCurrentCrawlerWorker(worker) :
                    IsCurrentCrawlerPackage(Path.Combine(folder, CurrentCrawlerDll));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or InvalidOperationException or BadImageFormatException)
            { return false; }
        }

        // The maintenance journal and runtime admission share the same product policy.
        // An unrelated package is not subject to the Crawler product pin.
        internal static bool IsSupportedReplacement(string target, string source)
        {
            var targetWorker = PluginCapabilityManifest.ReadCompatibleWorker(target);
            var sourceWorker = PluginCapabilityManifest.ReadCompatibleWorker(source);
            bool targetCrawler = targetWorker != null ? SamePluginId(targetWorker.Id, CurrentCrawlerId) :
                File.Exists(Path.Combine(target, CurrentCrawlerDll));
            bool sourceCrawler = sourceWorker != null ? SamePluginId(sourceWorker.Id, CurrentCrawlerId) :
                File.Exists(Path.Combine(source, CurrentCrawlerDll));
            if (!targetCrawler && !sourceCrawler) return true;
            return targetCrawler && sourceCrawler && IsCurrentCrawlerFolder(source);
        }

        internal static bool IsSupportedCrawlerRelease(Version version) =>
            version == UpdateCheckService.ReadCrawlerProductVersion(CurrentCrawlerVersion);

        internal static string? CurrentCrawlerFolder() => EnumerateCandidateFolders()
            .Select(x => x.Folder).FirstOrDefault(IsCurrentCrawlerFolder);

        // Executed inside the existing admission gate, including pending approval rechecks.
        private bool RejectCrawlerPackage(string folder)
        {
            PluginCapabilityManifest.WorkerDeclaration? worker;
            try { worker = PluginCapabilityManifest.ReadCompatibleWorker(folder); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or InvalidOperationException or BadImageFormatException)
            {
                Log("Plugin package declaration rejected: " + ex.Message);
                return true;
            }
            bool crawler = worker != null ? SamePluginId(worker.Id, CurrentCrawlerId) :
                File.Exists(Path.Combine(folder, CurrentCrawlerDll));
            if (!crawler) return false;
            if (!(worker != null ? IsCurrentCrawlerWorker(worker) : IsCurrentCrawlerPackage(Path.Combine(folder, CurrentCrawlerDll))) ||
                Snap().Any(p => SamePluginId(p.Plugin.Id, CurrentCrawlerId)))
            {
                Log("Crawler package skipped: unsupported product/ABI or existing owner.");
                return true;
            }
            return false;
        }

        private void DiscoverCurrentCrawlerForUser(string folder)
        {
            if (CanStartDeferred) { StartAll(); return; }
            if (!DiscoveryStarted || !CanRun(CurrentCrawlerId) ||
                Snap().Any(p => SamePluginId(p.Plugin.Id, CurrentCrawlerId))) return;
            var candidate = EnumerateCandidateFolders().FirstOrDefault(x =>
                string.Equals(x.Folder, folder, StringComparison.OrdinalIgnoreCase) && IsCurrentCrawlerFolder(x.Folder));
            if (candidate.Folder == null) return;
            var before = Snap().ToHashSet();
            if (ConsiderFolder(candidate.Folder, candidate.TrustedRoot))
            {
                foreach (var p in Snap().Where(p => !before.Contains(p))) Activate(p);
                Changed?.Invoke();
            }
        }

        // Explicit user consent only. Preserve unrelated settings and hash-bound approval;
        // never clear revocation, quarantine or a global safety hold through family navigation.
        internal string ActivateCurrentCrawlerForUser(Action<string> review)
        {
            var folder = CurrentCrawlerFolder();
            if (folder == null) return "not-installed";
            if (_shutdownRequested || _globalHoldUntilRestart) return "restart-required";
            if (!AppSettings.Peek().PluginsEnabled) return "global-disabled";
            if (CrawlerSafetyHoldReason() is { } hold)
            {
                Log("Crawler activation held: " + hold);
                return "held";
            }
            var loaded = Snap().FirstOrDefault(p => SamePluginId(p.Plugin.Id, CurrentCrawlerId));
            if (loaded is { TrustRevoked: true }) return "revoked";
            if (loaded is { StopFailed: true } || loaded is { Retired: true }) return "restart-required";
            if (PluginFailureQuarantine.IsQuarantined(CurrentCrawlerId)) return "quarantined";
            var settings = AppSettings.Load();
            settings.ExcludedPluginFolders.RemoveWhere(x => IsPackageExcluded(folder, new[] { x }));
            settings.Save();
            if (!IsPluginEnabled(CurrentCrawlerId)) SetPluginEnabled(CurrentCrawlerId, true);
            DiscoverCurrentCrawlerForUser(folder);
            if (PendingApprovals.Any(p => string.Equals(PackageIdentity(p.Folder), PackageIdentity(folder), StringComparison.OrdinalIgnoreCase)))
                review(folder);
            if (CurrentCrawlerPageKey() != null) return "active";
            return InstalledPackageState(folder);
        }

        internal string? CrawlerSafetyHoldReason()
        {
            if (SafeModeService.IsSafeMode) return "safe-mode";
            if (WindowsUpdateGuard.RestartRequired) return "compatibility-restart";
            if (WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) return "windows-review";
            if (_compatibilitySuspended) return "compatibility-restart";
            return null;
        }

        internal string? CurrentCrawlerPageKey()
        {
            var owner = Snap().FirstOrDefault(p => SamePluginId(p.Plugin.Id, CurrentCrawlerId) && CanDispatch(p));
            if (owner == null || !IsCurrentCrawlerProduct(owner.Plugin.Version)) return null;
            try { return Retry(() => owner.Plugin.GetNavigationItems().OrderBy(x => x.Order).Select(x => x.Key).FirstOrDefault()); }
            catch (Exception ex) { Log("Crawler navigation unavailable: " + ex.Message); return null; }
        }

        internal static bool HasInstalledEntrypoint(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name) ||
                !name.EndsWith("Plugin.dll", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                foreach (var (folder, _) in EnumerateCandidateFolders().Take(400))
                {
                    if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) continue;
                    var file = Path.Combine(folder, name);
                    if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0) return true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            return false;
        }
        internal static int WidgetProviderRank(string builtInId, string pluginId) =>
            string.Equals(builtInId, "calendar", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(pluginId, "chronikologio", StringComparison.OrdinalIgnoreCase) ? 0 : 1;

        // Ζητήθηκε ρητά: ξεχωριστό κουμπί ενεργοποίησης/απενεργοποίησης ΓΙΑ ΚΑΘΕ plugin (π.χ. το
        // News Crawler), όχι μόνο ο γενικός διακόπτης "Φόρτωση plugins" (AppSettings.PluginsEnabled)
        // που τα αφορά όλα μαζί. Ένα απενεργοποιημένο plugin παραμένει φορτωμένο (ώστε να φαίνεται
        // στη σελίδα About με το δικό του κουμπί) αλλά ΔΕΝ τρέχει (Start/Stop) και δεν συνεισφέρει
        // στοιχεία πλοήγησης/tray όσο είναι απενεργοποιημένο.
        internal static bool MayRunPlugin(bool globalEnabled, bool disabled, bool safeMode, bool compatibilityHeld) =>
            globalEnabled && !disabled && !safeMode && !compatibilityHeld;

        internal static bool SamePluginId(string? left, string? right) =>
            !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right) &&
            string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

        internal static bool IsDisabledId(IEnumerable<string> disabled, string id) =>
            disabled.Any(value => SamePluginId(value, id));

        internal static void SetDisabledId(HashSet<string> disabled, string id, bool isDisabled)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Plugin ID is required.", nameof(id));
            disabled.RemoveWhere(value => SamePluginId(value, id));
            if (isDisabled) disabled.Add(id);
        }

        private bool CanRun(string id)
        {
            if (_shutdownRequested) return false;
            var settings = AppSettings.Peek();
            if (Snap().Any(p => p.TrustRevoked && SamePluginId(p.Plugin.Id, id))) return false;
            bool bundled = SamePluginId(id, CurrentCrawlerId) &&
                Snap().Any(p => SamePluginId(p.Plugin.Id, id) && IsKnownBundledCrawler(p.Folder));
            return MayRunPlugin(settings.PluginsEnabled, IsDisabledId(settings.DisabledPluginIds, id),
                SafeModeService.IsSafeMode, _globalHoldUntilRestart || Held(bundled));
        }

        public bool IsPluginEnabled(string id) => !IsDisabledId(AppSettings.Peek().DisabledPluginIds, id);

        /// <summary>Revoke a SHA-bound approval and stop plugin callbacks. The DLL stays resident until restart.</summary>
        public bool RevokePluginTrust(string id)
        {
            var found = Snap().FirstOrDefault(p => SamePluginId(p.Plugin.Id, id));
            if (found == null) return false;
            // Close dispatch and stop before persisting revocation. A failed
            // settings write must not permit the resident instance to restart.
            found.TrustRevoked = true;
            RequestStop(found, "trust revoked");
            try { TrustStore.Revoke(Path.GetFileName(found.Folder)); }
            finally { SetPluginEnabled(id, false); }
            return true;
        }

        public string PluginPermissions(string id)
        {
            var found = Snap().FirstOrDefault(p => SamePluginId(p.Plugin.Id, id));
            return found == null ? "Unknown" : PluginCapabilityManifest.Summary(found.Folder);
        }

        // On-demand inspection of the current disk package, not the resident DLL.
        // One worker globally even when the About page is recreated.
        private int _publisherInspectionActive;
        internal async System.Threading.Tasks.Task<string> InspectPluginPublisherAsync(string id)
        {
            if (System.Threading.Interlocked.CompareExchange(ref _publisherInspectionActive, 1, 0) != 0)
                return "Another package inspection is running. / Εκτελείται άλλος έλεγχος πακέτου.";
            try
            {
                var found = Snap().FirstOrDefault(p => SamePluginId(p.Plugin.Id, id));
                if (found == null) return "Plugin no longer available / Το plugin δεν είναι πλέον διαθέσιμο.";
                string folder = found.Folder;
                return await System.Threading.Tasks.Task.Run(() =>
                {
                    var (publisher, signature) = PluginPublisherInfo.Inspect(folder);
                    return "Current files on disk; not a verification of loaded bytes or permission isolation. / Τρέχοντα αρχεία δίσκου, όχι έλεγχος φορτωμένου κώδικα ή απομόνωσης."
                        + Environment.NewLine + Environment.NewLine + "Publisher / Εκδότης:" + Environment.NewLine + publisher
                        + Environment.NewLine + Environment.NewLine + "Signature / Υπογραφή:" + Environment.NewLine + signature;
                });
            }
            finally { System.Threading.Interlocked.Exchange(ref _publisherInspectionActive, 0); }
        }

        private volatile bool _compatibilitySuspended;
        private volatile bool _globalHoldUntilRestart;

        public void SetPluginEnabled(string id, bool enabled)
        {
            if (enabled && (_shutdownRequested || _globalHoldUntilRestart || !AppSettings.Peek().PluginsEnabled || SafeModeService.IsSafeMode))
                throw new InvalidOperationException("Enable global plugins and restart Opsis before activating this plugin.");
            if (enabled && (_compatibilitySuspended || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold))
                throw new InvalidOperationException("Windows compatibility review and Opsis restart required before enabling plugins.");
            var p = Snap().FirstOrDefault(x => SamePluginId(x.Plugin.Id, id));
            if (enabled && p is { TrustRevoked: true })
                throw new InvalidOperationException("Trust was revoked. Restart Opsis and explicitly approve the package again.");
            if (enabled && p is { StopFailed: true })
                throw new InvalidOperationException("The previous plugin stop failed. Restart Opsis before activating it.");
            if (enabled && p != null)
            {
                lock (p.Lifecycle)
                    if (p.Stopping || p.Starting && p.StopRequested)
                        throw new InvalidOperationException("Plugin is still stopping. Try again after it has stopped.");
            }
            var settings = AppSettings.Load();
            SetDisabledId(settings.DisabledPluginIds, p?.Plugin.Id ?? id, !enabled);
            if (enabled) PluginFailureQuarantine.Clear(id);
            settings.Save();

            if (p != null)
            {
                try
                {
                    if (enabled) StartOwned(p);
                    else RequestStop(p, "toggle");
                }
                catch (Exception ex)
                {
                    Log($"Plugin '{p.Plugin.Name}' failed to {(enabled ? "start" : "stop")} after toggle: {ex.Message}");
                    if (PluginFailureQuarantine.RecordFailure(p.Plugin.Id))
                        Log($"Plugin '{p.Plugin.Name}' temporarily quarantined after repeated failures.");
                }
            }
            Changed?.Invoke();
        }

        /// <summary>Σταματά και αφαιρεί ένα plugin από τη λίστα αμέσως (η σελίδα About/tray το χάνουν
        /// στη στιγμή), και προγραμματίζει τη διαγραφή του φακέλου του. Μια πρώτη άμεση απόπειρα
        /// γίνεται εδώ (συνήθως αποτυγχάνει όσο το .dll είναι ακόμη φορτωμένο σε αυτή τη διεργασία —
        /// Windows file lock), αλλιώς ο φάκελος μένει σε ουρά και σαρώνεται καθαρά στην επόμενη
        /// εκκίνηση, πριν προλάβει να φορτωθεί οτιδήποτε (βλ. StartAll). Δεν χρειάζεται collectible
        /// AssemblyLoadContext για αυτό — πιο απλό και αξιόπιστο από το να βασιστούμε σε unload ενώ ο
        /// host κρατάει ήδη μόνιμες αναφορές (π.χ. η συνδρομή στο NavigationRequested παρακάτω).</summary>
        public bool UninstallPlugin(string id)
        {
            var p = Snap().FirstOrDefault(x => SamePluginId(x.Plugin.Id, id));
            if (p == null) return false;
            if (PluginPackageMaintenance.OwnsTransaction(p.Folder))
                throw new InvalidOperationException("Resolve the package maintenance archive before uninstalling.");

            // Registry discovery is not authority to delete someone else's directory.
            // Never remove a folder shared by another loaded plugin.
            if (!PluginTrust.IsManagedPackageFolder(p.Folder) ||
                Snap().Any(other => other != p && string.Equals(other.Folder, p.Folder, StringComparison.OrdinalIgnoreCase)))
            {
                SetPluginEnabled(id, false);
                Log("Plugin disabled; use its own installer to remove an external/shared package.");
                return false;
            }
            string fingerprint;
            try { fingerprint = PluginTrust.RemovalFingerprint(p.Folder); }
            catch (Exception ex) { Log("Plugin removal rejected: " + ex.GetType().Name); return false; }
            if (!TryStop(p, "uninstall"))
            {
                Changed?.Invoke();
                return false;
            }
            var settings = AppSettings.Load();
            // Keep disabled intent until removal has actually succeeded.
            SetDisabledId(settings.DisabledPluginIds, p.Plugin.Id, true);
            if (!settings.PendingPluginRemovals.Contains(p.Folder, StringComparer.OrdinalIgnoreCase))
                settings.PendingPluginRemovals.Add(p.Folder);
            settings.PendingPluginRemovalHashes[p.Folder] = fingerprint;
            try { settings.Save(); }
            catch
            {
                // Keep the resident owner visible; never start it automatically
                // after an uncertain persistence failure.
                p.TrustRevoked = true;
                Changed?.Invoke();
                throw;
            }
            RemoveLoaded(p);
            bool deletedNow = false;
            try
            {
                if (PluginTrust.CanRemovePackage(p.Folder, fingerprint))
                {
                    Directory.Delete(p.Folder, recursive: true);
                    deletedNow = true;
                    settings.PendingPluginRemovals.RemoveAll(x => string.Equals(x, p.Folder, StringComparison.OrdinalIgnoreCase));
                    settings.PendingPluginRemovalHashes.Remove(p.Folder);
                    SetDisabledId(settings.DisabledPluginIds, p.Plugin.Id, false);
                    settings.Save();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { Log("Plugin removal deferred: " + ex.GetType().Name); }
            Changed?.Invoke();
            return deletedNow;
        }

        /// <summary>Ένα plugin ζήτησε να εμφανιστεί μία από τις σελίδες του (π.χ. δεξί κλικ στη μπάρα ειδήσεων).</summary>
        public event Action<string>? NavigationRequested;

        /// <summary>Η λίστα στοιχείων του tray menu ή του sidebar μπορεί να έχει αλλάξει.</summary>
        public event Action? Changed;

        /// <summary>Φορτώνει και ξεκινά όλα τα plugin. Πρέπει να κληθεί στο UI thread.</summary>
        internal bool CanStartDeferred => !_shutdownRequested && !_started && !_globalHoldUntilRestart && !_compatibilitySuspended &&
            !WindowsUpdateGuard.RequiresReview && !WindowsUpdateGuard.RuntimeHold &&
            !SafeModeService.IsSafeMode && AppSettings.Peek().PluginsEnabled;

        public void StartAll()
        {
            lock (_hostLifecycle)
            {
                if (_shutdownRequested || _started || _globalHoldUntilRestart || WindowsUpdateGuard.RuntimeHold) return;
                _started = true;
            }
            if (!AppSettings.Peek().PluginsEnabled || SafeModeService.IsSafeMode) { _globalHoldUntilRestart = true; return; }
            // While a Windows update waits for review nothing is changed on disk and only the bundled Crawler is considered.
            bool review = _compatibilitySuspended || WindowsUpdateGuard.RequiresReview;
            if (!review)
            {
                try { PluginPackageMaintenance.ApplyPending(); }
                catch (Exception ex)
                {
                    Log("Plugin maintenance requires recovery; plugin loading held until restart: " + ex);
                    _globalHoldUntilRestart = true;
                    Changed?.Invoke();
                    return;
                }
                SweepPendingRemovals();
            }

            foreach (var (folder, trustedRoot) in EnumerateCandidateFolders())
            {
                try
                {
                    if (!RememberBundledCrawler(folder, trustedRoot) && review) continue;
                    ConsiderFolder(folder, trustedRoot);
                }
                catch (Exception ex) { Log($"Failed to load '{folder}': {ex}"); }
            }

            foreach (var p in Snap()) Activate(p);

            lock (_hostLifecycle)
            {
                if (!_shutdownRequested && !_eventsAttached)
                {
                    ThemeManager.Changed += OnThemeChanged;
                    LocalizationManager.Changed += OnLanguageChanged;
                    HardwareProfileService.ProfileChanged += OnHardwareChanged;
                    _eventsAttached = true;
                }
            }
            Changed?.Invoke();
        }

        // In-process DLLs cannot be unloaded safely. Prevent future host starts and
        // stop active plugins; full isolation is achieved on the next Opsis restart.
        public void SuspendForCompatibility()
        {
            if (_compatibilitySuspended) return;
            _compatibilitySuspended = true;
            foreach (var p in Snap())
            {
                // The bundled Crawler stays; it only has to hear that the shell is held.
                if (!WindowsUpdateGuard.RuntimeHold && IsKnownBundledCrawler(p.Folder)) PushCrawlerP0Environment(p.Plugin);
                else RequestStop(p, "compatibility hold");
            }
            Changed?.Invoke();
        }

        private void OnThemeChanged() { foreach (var p in Snap().Where(CanDispatch)) PushTheme(p.Plugin); }
        private void OnLanguageChanged() { foreach (var p in Snap().Where(CanDispatch)) PushLanguage(p.Plugin); }
        private void OnHardwareChanged(HardwareTier _) { foreach (var p in Snap().Where(CanDispatch)) PushHardwareProfile(p.Plugin); }

        // Global enable remains restart-based as advertised by Settings. Disable
        // is immediate; already loaded assemblies stay resident until restart.
        internal void HoldIfGloballyDisabled()
        {
            if (AppSettings.Peek().PluginsEnabled || _globalHoldUntilRestart) return;
            _globalHoldUntilRestart = true;
            StopAll();
            Changed?.Invoke();
        }

        public void StopAll()
        {
            lock (_hostLifecycle)
            {
                _shutdownRequested = true;
                if (_eventsAttached)
                {
                    ThemeManager.Changed -= OnThemeChanged;
                    LocalizationManager.Changed -= OnLanguageChanged;
                    HardwareProfileService.ProfileChanged -= OnHardwareChanged;
                    _eventsAttached = false;
                }
            }
            lock (_pending) _pending.Clear();
            foreach (var p in Snap())
            {
                RequestStop(p, "host shutdown");
            }
        }

        // Terminal shutdown only. StopAll retains nonblocking SDK2 behavior for
        // existing callers. UI-affine legacy Stop stays on its owning thread.
        // Wait for isolated work outside all lifecycle locks, including a start
        // already in progress. Never mark a timed-out owner as released.
        internal void StopAllForHost()
        {
            StopAll();
            bool Settled()
            {
                if (System.Threading.Volatile.Read(ref _admissionBusy) != 0) return false;
                foreach (var p in Snap())
                {
                    lock (p.Lifecycle)
                        if (p.Starting || p.Stopping) return false;
                }
                return true;
            }
            if (!System.Threading.SpinWait.SpinUntil(Settled, TimeSpan.FromSeconds(8)))
                throw new TimeoutException("Plugin owners did not drain within eight seconds.");
            var failures = Snap().Where(p => p.StopFailed || p.Started ||
                p.Plugin is IsolatedPluginWorker worker && worker.WorkerPid != 0).ToArray();
            if (failures.Length != 0)
                throw new InvalidOperationException("Plugin shutdown left " + failures.Length + " unconfirmed owner(s).");
        }

        // test hooks (InternalsVisibleTo Opsis.Tests): a host instance with plugins added by hand
        internal void AddForTest(IOpsisNewsCrawlerPlugin plugin, bool started)
        {
            var owner = new Loaded { Plugin = plugin, Started = started };
            if (started) CaptureTrayMenu(owner);
            AddLoaded(owner);
        }
        internal void StartAllForTest() { foreach (var p in Snap()) StartOwned(p, testOnly: true); }

        /// <summary>The desktop widget a started plugin offers to REPLACE a built-in one (for example "calendar"), or null. A plugin that fails is logged and skipped.</summary>
        public PluginWidget? FindWidgetReplacing(string builtInId)
        {
            foreach (var p in Snap().Where(CanDispatch)
                .OrderBy(p => WidgetProviderRank(builtInId, p.Plugin.Id))
                .ThenBy(p => p.Plugin.Id, StringComparer.OrdinalIgnoreCase).ToList())
            {
                if (p.Plugin is not IPluginWidgetProvider provider) continue;
                try
                {
                    var widget = provider.GetWidgets().FirstOrDefault(w => string.Equals(w.ReplacesBuiltIn, builtInId, StringComparison.OrdinalIgnoreCase));
                    if (widget != null) { Log($"Plugin '{p.Plugin.Name}': widget '{widget.Key}' replaces built-in '{builtInId}'"); return widget; }
                }
                catch (Exception ex)
                {
                    Log($"Plugin '{p.Plugin.Name}' widgets failed: {ex.Message}");
                    if (PluginFailureQuarantine.RecordFailure(p.Plugin.Id))
                    {
                        TryStop(p, "quarantine");
                        Log($"Plugin '{p.Plugin.Name}' quarantined after three failures; other plugins remain active.");
                    }
                }
            }
            return null;
        }

        // An additive widget belongs to a particular admitted provider, never to a
        // raw plugin key or a WebView path. Persist only the filesystem-safe identity.
        internal sealed record AdditionalWidget(string Id, string TitleEl, string TitleEn,
            Func<bool> IsAvailable, Func<System.Windows.Forms.Control?> Create);

        internal static string AdditionalWidgetId(string owner, string key) =>
            "plugin-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(owner.ToUpperInvariant() + "\0" + key.ToUpperInvariant()))).ToLowerInvariant();

        internal static bool IsAdditionalWidgetId(string? id) =>
            id != null && id.Length == 71 && id.StartsWith("plugin-", StringComparison.OrdinalIgnoreCase) &&
            id.Skip(7).All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'));

        internal IReadOnlyList<AdditionalWidget> GetAdditionalWidgets()
        {
            var results = new List<AdditionalWidget>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var owner in Snap().Where(CanDispatch).OrderBy(p => p.Plugin.Id, StringComparer.OrdinalIgnoreCase))
            {
                if (owner.Plugin is not IPluginWidgetProvider provider) continue;
                try
                {
                    if (!CanDispatch(owner)) continue;
                    foreach (var widget in provider.GetWidgets().Take(64))
                    {
                        if (!CanDispatch(owner)) break;
                        if (widget is null || !string.IsNullOrWhiteSpace(widget.ReplacesBuiltIn) ||
                            string.IsNullOrWhiteSpace(widget.Key) || widget.Key.Length > 96 ||
                            widget.Key.Any(char.IsControl) || widget.Key.Contains(':') || widget.CreateContent is null) continue;
                        var id = AdditionalWidgetId(owner.Plugin.Id, widget.Key);
                        if (!used.Add(id)) continue;
                        results.Add(new AdditionalWidget(id, widget.TitleEl, widget.TitleEn,
                            () => CanDispatch(owner), () =>
                            {
                                if (!CanDispatch(owner)) return null;
                                try
                                {
                                    var control = widget.CreateContent();
                                    if (CanDispatch(owner)) return control;
                                    control?.Dispose();
                                }
                                catch (Exception ex) { Log($"Additional widget '{id}' creation failed: {ex.Message}"); }
                                return null;
                            }));
                        if (results.Count >= 32) return results;
                    }
                }
                catch (Exception ex) { Log($"Plugin '{owner.Plugin.Name}' additional widgets failed: {ex.Message}"); }
            }
            return results;
        }

        internal AdditionalWidget? FindAdditionalWidget(string id) =>
            IsAdditionalWidgetId(id) ? GetAdditionalWidgets().FirstOrDefault(w =>
                string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase) && w.IsAvailable()) : null;

        /// <summary>Σελίδες των plugin για το sidebar, ταξινομημένες κατά Order. Ένα απενεργοποιημένο plugin δεν συνεισφέρει.</summary>
        public IReadOnlyList<PluginNavigationItem> GetNavigationItems()
        {
            var items = new List<PluginNavigationItem>();
            foreach (var p in Snap().Where(CanDispatch))
            {
                try { items.AddRange(Retry(() => p.Plugin.GetNavigationItems().ToList())); }
                catch (Exception ex) { Log($"Plugin '{p.Plugin.Name}' navigation failed: {ex.Message}"); }
            }
            return items.OrderBy(i => i.Order).ToList();
        }

        /// <summary>Tray items per plugin (plugin display name -> its items) so the tray menu can group them by plugin.</summary>
        /// <summary>The "welcome guide" and "Opsis family" entries belong to Opsis itself (one of each in the tray, wherever the plugins are hosted); a plugin copy would show them several times.</summary>
        internal static bool IsHostOwnedEntry(PluginMenuItem item)
        {
            if (item.IsSeparator) return false;
            var k = (item.Key ?? "").Trim().ToLowerInvariant();
            return k is "welcome" or "suite" or "family" || k.EndsWith(".welcome") || k.EndsWith(".suite") || k.EndsWith(".family");
        }

        internal static List<PluginMenuItem> WithoutHostOwned(IEnumerable<PluginMenuItem> items)
        {
            var list = items.Where(i => !IsHostOwnedEntry(i)).ToList();
            while (list.Count > 0 && list[^1].IsSeparator) list.RemoveAt(list.Count - 1);          // no dangling separators
            while (list.Count > 0 && list[0].IsSeparator) list.RemoveAt(0);
            return list;
        }

        private void CaptureTrayMenu(Loaded owner)
        {
            owner.TrayMenu = null;
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var items = WithoutHostOwned(owner.Plugin.GetTrayMenuItems())
                    .Select(item => item.IsSeparator ? item : item with
                    {
                        Invoke = () =>
                        {
                            if (CanDispatch(owner)) item.Invoke();
                        }
                    }).ToArray();
                owner.TrayMenu = new TrayMenuSnapshot(owner.Plugin.Name, Array.AsReadOnly(items));
            }
            catch (Exception ex) { Log($"Plugin tray snapshot '{owner.Folder}' failed: {ex.Message}"); }
            finally
            {
                if (elapsed.ElapsedMilliseconds > 100)
                    Log($"Plugin tray snapshot '{owner.Folder}' took {elapsed.ElapsedMilliseconds} ms");
            }
        }

        public IReadOnlyList<(string PluginName, IReadOnlyList<PluginMenuItem> Items)> GetTrayMenuGroups()
        {
            var groups = new List<(string, IReadOnlyList<PluginMenuItem>)>();
            foreach (var owner in Snap())
            {
                try
                {
                    if (owner.TrayMenu is { } menu && menu.Items.Count > 0 && CanDispatch(owner))
                        groups.Add((menu.Name, menu.Items));
                }
                catch (Exception ex) { Log($"Plugin tray admission '{owner.Folder}' failed: {ex.Message}"); }
            }
            return groups;
        }

        public IReadOnlyList<PluginMenuItem> GetTrayMenuItems() =>
            GetTrayMenuGroups().SelectMany(group => group.Items).ToArray();

        /// <summary>Πληροφορίες "Σχετικά" όλων των plugin (ιδιότητες, βοήθεια, οδηγίες, ιστορικό, άδεια) για τη σελίδα About,
        /// μαζί με το Id τους (ώστε η σελίδα About να μπορεί να βάλει το σωστό κουμπί ενεργό/ανενεργό δίπλα στο καθένα).
        /// Τα δείχνει ΟΛΑ, ακόμη και τα απενεργοποιημένα — αλλιώς δεν θα υπήρχε πώς να τα ξανα-ενεργοποιήσεις.</summary>
        // Metadata and runtime status are separate. A missing navigation tab
        // does not imply the package was uninstalled.
        internal string InstalledPackageState(string folder)
        {
            string identity = PackageIdentity(folder);
            var settings = AppSettings.Peek();
            if (IsPackageExcluded(identity, settings.ExcludedPluginFolders)) return "excluded";
            if (!settings.PluginsEnabled) return "global-disabled";
            if (SafeModeService.IsSafeMode || _globalHoldUntilRestart || Held(IsKnownBundledCrawler(identity))) return "held";
            if (PendingApprovals.Any(p => string.Equals(PackageIdentity(p.Folder), identity, StringComparison.OrdinalIgnoreCase)))
                return "approval";
            var loaded = Snap().FirstOrDefault(p => string.Equals(p.Folder, identity, StringComparison.OrdinalIgnoreCase));
            if (loaded != null)
            {
                if (loaded.TrustRevoked) return "revoked";
                if (PluginFailureQuarantine.IsQuarantined(loaded.Plugin.Id)) return "quarantined";
                if (!IsPluginEnabled(loaded.Plugin.Id)) return "disabled";
                return CanDispatch(loaded) ? "active" : "inactive";
            }
            return DiscoveryStarted ? "not-loaded" : "deferred";
        }

        public IReadOnlyList<(string Id, PluginAboutInfo Info)> GetAboutInfos()
        {
            var infos = new List<(string, PluginAboutInfo)>();
            foreach (var p in Snap())
            {
                try { infos.Add((p.Plugin.Id, Retry(() => p.Plugin.GetAboutInfo()))); }
                catch (Exception ex) { Log($"Plugin '{p.Plugin.Name}' about info failed: {ex.Message}"); }
            }
            return infos;
        }

        // Source admission is host-owned: a plugin cannot redirect the updater to arbitrary
        // repositories. Known legacy packages still have a release-page fallback.
        internal (string Repository, string? Asset, string Folder)? GetOfficialUpdateTarget(string id)
        {
            var entry = Snap().FirstOrDefault(p => string.Equals(p.Plugin.Id, id, StringComparison.OrdinalIgnoreCase));
            if (entry == null || entry.Retired || entry.TrustRevoked || entry.StopFailed) return null;
            (string Repository, string? Asset) known = id.ToLowerInvariant() switch
            {
                "chronikologio" => ("gs-applabs/san-shmera", "Chronikologio-Plugin.zip"),
                "opsis-media-suite" => ("gs-applabs/OpsisMediaSuite", "MediaSuite-Plugin.zip"),
                "giorstergiopoulos.opsisnewscrawler" => ("gs-applabs/OpsisNewsCrawler", "NewsCrawler-Plugin.zip"),
                _ => ("", null)
            };
            if (known.Repository.Length == 0) return null;
            if (entry.Plugin is IPluginUpdateSource source)
            {
                var declared = Retry(source.GetUpdateSource);
                if (!string.Equals(declared.Repository, known.Repository, StringComparison.Ordinal)) return null;
                if (known.Asset != null && !string.Equals(declared.AssetName, known.Asset, StringComparison.Ordinal)) return null;
            }
            return (known.Repository, known.Asset, entry.Folder);
        }

        public static string TitleOf(PluginNavigationItem item) =>
            LocalizationManager.CurrentLanguage == "el" ? item.TitleEl : item.TitleEn;

        private void PushLanguage(IOpsisNewsCrawlerPlugin plugin, bool publishSettings = true)
        {
            try { plugin.SetLanguage(LocalizationManager.CurrentLanguage); }
            catch (Exception ex) { Log($"Plugin '{plugin.Name}' SetLanguage failed: {ex.Message}"); }
            if (publishSettings) PushHostSettings(plugin);
        }

        /// <summary>Contract 1.0.0.0: the settings that belong to Opsis (language, theme, hardware tier, UI scale, "Opsis manages the updates of this plugin"), for a plugin that implements IPluginHostSettingsAware.</summary>
        internal static PluginHostSettings BuildHostSettings(IOpsisNewsCrawlerPlugin plugin)
        {
            bool dark = true; try { dark = ThemeManager.Current.IsDark; } catch (Exception) { }
            int scale = 100; try { scale = AppSettings.Load().UiScalePercent; } catch (Exception) { }
            return new PluginHostSettings(LocalizationManager.CurrentLanguage, dark, HardwareProfileService.CurrentTier.ToString(), scale, plugin is IPluginUpdateSource);
        }

        private void PushHostSettings(IOpsisNewsCrawlerPlugin plugin)
        {
            if (plugin is IPluginHostSettingsAware aware)
            {
                try { aware.SetHostSettings(BuildHostSettings(plugin)); }
                catch (Exception ex) { Log($"Plugin '{plugin.Name}' SetHostSettings failed: {ex.Message}"); }
            }
            // Optional Crawler-specific P0 bridge. A separate, exact ABI 1.0.0.0
            // DLL is not needed, so Chronikologio and other plugins are unchanged.
            PushCrawlerP0Environment(plugin);
        }

        /// <summary>Notify only active Crawler plugins when DeskStrip ownership changes.
        /// No polling, registry modifications, or callbacks to unrelated plugins.</summary>
        public void NotifyCrawlerP0EnvironmentChanged()
        {
            foreach (var entry in Snap().Where(CanDispatch))
                PushCrawlerP0Environment(entry.Plugin);
        }

        // Optional read-only augmentation of the native Weather widget. No ABI
        // changes, no network fetch, no new widget or activation of a stopped plugin.
        internal string[] ReadCrawlerWeatherWarnings(double latitude, double longitude)
        {
            if (!WeatherCoord.Plausible(latitude, longitude)) return Array.Empty<string>();
            var owner = Snap().FirstOrDefault(p => SamePluginId(p.Plugin.Id, CurrentCrawlerId) && CanDispatch(p));
            if (owner == null || !IsCurrentCrawlerProduct(owner.Plugin.Version)) return Array.Empty<string>();
            try
            {
                var method = owner.Plugin.GetType().GetMethod("ReadSharedWeatherWarnings",
                    BindingFlags.Instance | BindingFlags.Public, binder: null,
                    types: new[] { typeof(double), typeof(double) }, modifiers: null);
                if (method?.ReturnType != typeof(string[]) || !CanDispatch(owner)) return Array.Empty<string>();
                return NormalizeCrawlerWeatherWarnings(method.Invoke(owner.Plugin, new object[] { latitude, longitude }) as string[]);
            }
            catch (Exception) { return Array.Empty<string>(); }
        }

        internal static string[] NormalizeCrawlerWeatherWarnings(string[]? warnings) =>
            (warnings ?? Array.Empty<string>()).Take(6).Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => string.Concat(s.Where(c => !char.IsControl(c)).Take(280)).Trim())
                .Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).ToArray();

        private static readonly Func<double, double, System.Threading.Tasks.Task<string>> SharedCrawlerWeather =
            (latitude, longitude) => WeatherService.GetWallpaperWeatherJsonAsync(latitude, longitude);

        /// <summary>
        /// Integrates only the known Crawler plugin with Opsis' existing cached
        /// WeatherHub and shell guard. This is opt-in duck typing; an older
        /// Crawler simply lacks the method and continues to run unchanged.
        /// No location settings or credentials are passed: the Crawler asks
        /// for weather only for cities already in its own user configuration.
        /// </summary>
        private static void PushCrawlerP0Environment(IOpsisNewsCrawlerPlugin plugin)
        {
            if (!string.Equals(plugin.Id, "giorstergiopoulos.opsisnewscrawler",
                    StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                var signature = new[] {
                    typeof(bool), typeof(bool),
                    typeof(Func<double, double, System.Threading.Tasks.Task<string>>)
                };
                var setter = plugin.GetType().GetMethod("SetOpsisP0Environment",
                    BindingFlags.Instance | BindingFlags.Public,
                    binder: null, types: signature, modifiers: null);
                if (setter is null) return; // ABI-compatible older Crawler
                var safeMode = SafeModeService.IsSafeMode;
                // DeskStrip occupies screen edge. Yield control rather than
                // installing another Windows AppBar or fighting its z-order.
                bool shellHold = safeMode;
                try { shellHold |= DeskStripHostEngine.SessionPermitted && DeskStripHostEngine.Instance.GetSettings().StartEnabled; }
                catch (Exception) { shellHold = true; }
                // The 3800 host owns the guard directly. Keep the optional provider
                // ABI, but include runtime holds and restart requirements in the shell decision.
                shellHold |= WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold ||
                    WindowsUpdateGuard.RestartRequired;
                setter.Invoke(plugin, new object[] { safeMode, shellHold, SharedCrawlerWeather });
            }
            catch (Exception ex)
            {
                Log($"Crawler P0 optional integration unavailable: {ex.GetBaseException().Message}");
                // Never prevent other plugins or the Opsis tray from starting.
            }
        }

        // Handoff Φάση 6 (ελάχιστο): προαιρετική ικανότητα — καλείται ΜΟΝΟ αν το plugin υλοποιεί το
        // νέο, προαιρετικό IPluginProfileAware (δεν αγγίζει καθόλου το υποχρεωτικό
        // IOpsisNewsCrawlerPlugin contract, άρα κανένα υπάρχον plugin δεν σπάει).
        private void PushHardwareProfile(IOpsisNewsCrawlerPlugin plugin, bool publishSettings = true)
        {
            if (plugin is OpsisNewsCrawler.Plugin.Abstractions.IPluginProfileAware aware)
            {
                try { aware.SetHardwareProfile(HardwareProfileService.CurrentTier.ToString()); }
                catch (Exception ex) { Log($"Plugin '{plugin.Name}' SetHardwareProfile failed: {ex.Message}"); }
            }
            if (publishSettings) PushHostSettings(plugin);
        }

        private void PushTheme(IOpsisNewsCrawlerPlugin plugin)
        {
            try
            {
                var t = ThemeManager.Current;
                var opacity = Math.Clamp(AppSettings.Load().WindowOpacity, 0.3, 1.0);
                plugin.SetTheme(t.IsDark, t.Background.ToArgb(), t.Surface.ToArgb(), t.Border.ToArgb(),
                    t.TextPrimary.ToArgb(), t.TextMuted.ToArgb(), t.AccentCyan.ToArgb(), opacity);
            }
            catch (Exception ex) { Log($"Plugin '{plugin.Name}' SetTheme failed: {ex.Message}"); }
        }

        // Διαγράφει τους φακέλους plugin που σημειώθηκαν για αφαίρεση σε προηγούμενη συνεδρία, ΠΡΙΝ
        // φορτωθεί οτιδήποτε άλλο σε αυτή — τώρα κανένα .dll τους δεν είναι ακόμη φορτωμένο, οπότε η
        // διαγραφή πετυχαίνει αξιόπιστα.
        private static void SweepPendingRemovals()
        {
            var settings = AppSettings.Load();
            if (settings.PendingPluginRemovals.Count == 0) return;
            var remaining = new List<string>();
            foreach (var folder in settings.PendingPluginRemovals.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!settings.PendingPluginRemovalHashes.TryGetValue(folder, out var fingerprint) ||
                    !PluginTrust.CanRemovePackage(folder, fingerprint))
                {
                    Log("Discarded unverified/stale pending removal; files left intact.");
                    settings.PendingPluginRemovalHashes.Remove(folder);
                    continue;
                }
                try
                {
                    Directory.Delete(folder, recursive: true);
                    settings.PendingPluginRemovalHashes.Remove(folder);
                }
                catch (Exception ex) { Log($"Could not remove pending plugin folder '{folder}': {ex.Message}"); remaining.Add(folder); }
            }
            settings.PendingPluginRemovals = remaining;
            settings.Save();
        }

        // ---- discovery & loading ---------------------------------------------------------------

        // A folder of an untrusted root (user-writable) is loaded only after the user approved its exact content (see PluginTrust).
        // Start-up NEVER waits for that answer (a modal box at login, maybe hidden behind other windows, used to block the tray and left the plugin's page missing for good):
        // an unapproved folder goes to PendingApprovals and is asked about right after start-up (ResolvePending) or from the tray menu.
        private readonly List<PluginTrustRequest> _pending = new();
        internal PluginTrust.Store? TrustStoreOverride;          // tests
        internal Action<string>? FolderLoader;                   // tests
        private PluginTrust.Store TrustStore => TrustStoreOverride ?? (_trustStore ??= new PluginTrust.Store(Path.Combine(AppPaths.AppDataFolder, "plugin-trust.json")));

        /// <summary>Plugin folders found but not approved yet (user-writable location, content hash not in plugin-trust.json).</summary>
        public IReadOnlyList<PluginTrustRequest> PendingApprovals { get { lock (_pending) return _pending.ToList(); } }

        /// <summary>Loads a folder if its root is trusted or its exact content is approved; otherwise remembers it as pending. Returns true when it was loaded.</summary>
        internal static string PackageIdentity(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder) ||
                folder.StartsWith(@"\\", StringComparison.Ordinal) || folder.Length > 2048)
                throw new ArgumentException("Expected a local package folder.", nameof(folder));
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        }

        internal static bool IsPackageExcluded(string folder, IEnumerable<string>? excluded)
        {
            if (excluded == null) return false;
            string identity = PackageIdentity(folder);
            foreach (var candidate in excluded)
            {
                try { if (string.Equals(PackageIdentity(candidate), identity, StringComparison.OrdinalIgnoreCase)) return true; }
                catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { }
            }
            return false;
        }

        private static bool PackageExcluded(string folder) => IsPackageExcluded(folder, AppSettings.Peek().ExcludedPluginFolders);

        internal bool ConsiderFolder(string folder, bool trustedRoot)
        {
            if (!TryEnterAdmission()) return false;
            try { return ConsiderFolderCore(folder, trustedRoot); }
            finally { LeaveAdmission(); }
        }

        private bool ConsiderFolderCore(string folder, bool trustedRoot)
        {
            if (_shutdownRequested || _attemptedFolders.Contains(PackageIdentity(folder))) return false;
            if (PackageExcluded(folder)) { Log("Plugin package excluded by user: " + folder); return false; }
            if (RejectReplacedPackage(folder) || RejectCrawlerPackage(folder)) return false;
            var worker = PluginCapabilityManifest.ReadCompatibleWorker(folder);
            var requested = PluginCapabilityManifest.Read(folder); // malformed declaration fails before assembly loading
            // Protected legacy packages keep their established admission path.
            // A package explicitly requesting capabilities requires consent even there.
            if ((!trustedRoot || requested.Length > 0 || worker != null) && !IsBundledCrawlerPackage(folder, trustedRoot, worker != null))
            {
                string name = Path.GetFileName(folder), hash;
                try { hash = PluginTrust.HashFolder(folder); }
                catch (Exception ex) { Log($"Plugin '{folder}' skipped: trust check failed: {ex.Message}"); return false; }
                if (!TrustStore.IsApproved(name, hash, requested))
                {
                    RefreshPending(folder, name, hash);
                    Log($"Plugin '{name}' in '{folder}' is waiting for approval (sha256 {hash}); it is not loaded until the user approves it.");
                    return false;
                }
            }
            if (PackageExcluded(folder)) return false;
            return LoadOnce(folder);
        }

        // User decision 2026-12-11: the News Crawler that setup puts under the protected Opsis folder (writable by administrators only) needs no
        // second approval after every update. Any other folder, package or extra entrypoint is still asked about.
        internal static bool IsBundledCrawlerPackage(string folder, bool trustedRoot, bool isWorker)
        {
            if (!trustedRoot || isWorker) return false;
            try
            {
                var entrypoints = Directory.EnumerateFiles(folder, "*Plugin.dll").Take(2).ToArray();
                return entrypoints.Length == 1 && Path.GetFileName(entrypoints[0]).Equals(CurrentCrawlerDll, StringComparison.OrdinalIgnoreCase)
                    && IsCurrentCrawlerPackage(entrypoints[0]);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
        }

        private void RefreshPending(string folder, string name, string hash)
        {
            var (publisher, signature) = PluginPublisherInfo.Inspect(folder);
            var requested = PluginCapabilityManifest.Read(folder);
            var request = new PluginTrustRequest(name, folder, hash, publisher, signature,
                requested.Length == 0 ? "Not declared / Δεν δηλώθηκαν" : string.Join(", ", requested), Array.AsReadOnly(requested));
            lock (_pending)
            {
                if (_shutdownRequested) return;
                _pending.RemoveAll(p => string.Equals(PackageIdentity(p.Folder), PackageIdentity(folder), StringComparison.OrdinalIgnoreCase));
                _pending.Add(request);
            }
        }

        /// <summary>Asks about every pending plugin (on the UI thread, after start-up); the approved ones are loaded and started at once. Returns how many were approved.</summary>
        public int ResolvePending(Func<PluginTrustRequest, bool> ask) => ResolvePendingForFolder(ask, null);

        internal int ResolvePendingForFolder(Func<PluginTrustRequest, bool> ask, string? folder)
        {
            if (!TryEnterAdmission()) return 0;
            try { return ResolvePendingCore(ask, folder); }
            finally { LeaveAdmission(); }
        }

        private int ResolvePendingCore(Func<PluginTrustRequest, bool> ask, string? folder)
        {
            if (_shutdownRequested || _globalHoldUntilRestart || _compatibilitySuspended || WindowsUpdateGuard.RequiresReview || SafeModeService.IsSafeMode || !AppSettings.Peek().PluginsEnabled || WindowsUpdateGuard.RuntimeHold) return 0;
            int approved = 0;
            foreach (var req in PendingApprovals)
            {
                if (folder != null && !string.Equals(PackageIdentity(req.Folder), PackageIdentity(folder), StringComparison.OrdinalIgnoreCase))
                    continue;
                if (PackageExcluded(req.Folder) || RejectReplacedPackage(req.Folder) || RejectCrawlerPackage(req.Folder))
                {
                    lock (_pending) _pending.RemoveAll(p => string.Equals(p.Folder, req.Folder, StringComparison.OrdinalIgnoreCase));
                    continue;
                }
                try
                {
                    PluginCapabilityManifest.RequireCompatibleApi(req.Folder);
                    var currentCapabilities = PluginCapabilityManifest.Read(req.Folder);
                    string beforePrompt = PluginTrust.HashFolder(req.Folder);
                    if (!string.Equals(beforePrompt, req.Sha256, StringComparison.OrdinalIgnoreCase) ||
                        !currentCapabilities.SequenceEqual(PluginCapabilityManifest.NormalizeCapabilities(req.RequestedCapabilities)))
                    { RefreshPending(req.Folder, req.Name, beforePrompt); continue; }
                }
                catch (Exception ex) { Log($"Plugin '{req.Name}' preapproval validation failed: {ex.Message}"); continue; }
                bool yes;
                try { yes = ask(req); } catch (Exception ex) { Log($"Plugin '{req.Name}' approval prompt failed: {ex.Message}"); yes = false; }
                if (!yes) { Log($"Plugin '{req.Name}' not approved by the user (sha256 {req.Sha256})."); continue; }
                if (_shutdownRequested || _globalHoldUntilRestart || _compatibilitySuspended || WindowsUpdateGuard.RequiresReview || SafeModeService.IsSafeMode || !AppSettings.Peek().PluginsEnabled || WindowsUpdateGuard.RuntimeHold) break;
                try
                {
                    string currentHash = PluginTrust.HashFolder(req.Folder);
                    if (!string.Equals(currentHash, req.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        RefreshPending(req.Folder, req.Name, currentHash);
                        Log($"Plugin '{req.Name}' changed before approval completed; it requires a new approval.");
                        continue;
                    }
                    if (_shutdownRequested || _globalHoldUntilRestart || _compatibilitySuspended || WindowsUpdateGuard.RequiresReview || SafeModeService.IsSafeMode || !AppSettings.Peek().PluginsEnabled || WindowsUpdateGuard.RuntimeHold) break;
                    if (PackageExcluded(req.Folder) || RejectReplacedPackage(req.Folder) || RejectCrawlerPackage(req.Folder))
                    {
                        lock (_pending) _pending.RemoveAll(p => string.Equals(p.Folder, req.Folder, StringComparison.OrdinalIgnoreCase));
                        continue;
                    }
                    PluginCapabilityManifest.RequireCompatibleApi(req.Folder);
                    var granted = PluginCapabilityManifest.Read(req.Folder);
                    if (!granted.SequenceEqual(PluginCapabilityManifest.NormalizeCapabilities(req.RequestedCapabilities)))
                    { RefreshPending(req.Folder, req.Name, currentHash); continue; }
                    TrustStore.Approve(req.Name, req.Sha256, granted);
                    Log($"Plugin '{req.Name}' approved by the user (sha256 {req.Sha256}).");
                    var before = Snap().ToHashSet();
                    if (!LoadOnce(req.Folder)) continue;
                    foreach (var p in Snap().Where(p => !before.Contains(p))) Activate(p);
                    lock (_pending) _pending.RemoveAll(p => string.Equals(p.Folder, req.Folder, StringComparison.OrdinalIgnoreCase));
                    approved++;
                }
                catch (Exception ex) { Log($"Plugin '{req.Name}' failed to load after approval: {ex}"); }
            }
            if (approved > 0) Changed?.Invoke();
            return approved;
        }

        private void Activate(Loaded p)
        {
            try
            {
                StartOwned(p);
            }
            catch (Exception ex)
            {
                Log($"Plugin '{p.Plugin.Name}' failed to start: {ex}");
                if (PluginFailureQuarantine.RecordFailure(p.Plugin.Id))
                    Log($"Plugin '{p.Plugin.Name}' quarantined after three failures.");
            }
        }

        internal static IEnumerable<(string Folder, bool TrustedRoot)> EnumerateCandidateFolders()
        {
            // The install directory is trusted only when it is itself protected (Program Files); a per-user install or a dev build is not.
            string installPlugins = Path.Combine(AppContext.BaseDirectory, "plugins");
            bool installTrusted = PluginTrust.IsUnderProtectedInstall(AppContext.BaseDirectory);
            var locations = new List<(string Path, bool Trusted, bool MayBePlugin)>
            {
                (installPlugins, installTrusted, false),
                (Path.Combine(AppPaths.AppDataFolder, "plugins"), false, false),
                (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Opsis", "plugins"), false, false)
            };
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Opsis\PluginPaths");
                if (key != null)
                    foreach (var name in key.GetValueNames().OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Take(64))
                        if (key.GetValue(name) is string path && path.Length > 0) locations.Add((path, false, true));
            }
            catch (Exception) { }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (location, trusted, direct) in locations)
            {
                string root;
                try
                {
                    if (!Path.IsPathFullyQualified(location) || location.StartsWith(@"\\", StringComparison.Ordinal)) continue;
                    root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(location));
                }
                catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { continue; }
                string[] folders;
                try
                {
                    if (!Directory.Exists(root) || PackagePaths.IsLink(root)) continue;
                    folders = DiscoverPackageFolders(root, direct);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
                {
                    Log($"Plugin discovery skipped '{root}': {ex.Message}");
                    continue;
                }
                foreach (var folder in folders)
                {
                    if (seen.Count >= 400) yield break;
                    if (!seen.Add(folder) || !PackagePaths.IsExistingUnlinkedPath(root, folder)) continue;
                    if (RejectReplacedPackage(folder)) continue;
                    yield return (folder, trusted && PackagePaths.IsExistingUnlinkedPath(AppContext.BaseDirectory, folder));
                }
            }
        }

        // Bound directory allocation before sorting. Oversized roots fail closed rather than
        // choosing an arbitrary enumeration prefix that could change across restarts.
        internal static string[] DiscoverPackageFolders(string root, bool direct)
        {
            if (PackagePaths.IsLink(root)) return [];
            if (direct)
            {
                var files = Directory.EnumerateFiles(root).Take(10001).ToArray();
                if (files.Length > 10000) throw new InvalidDataException("Registered plugin root exceeds 10000 files.");
                if (files.Any(p => p.EndsWith("Plugin.dll", StringComparison.OrdinalIgnoreCase))) return [root];
            }
            var folders = Directory.EnumerateDirectories(root).Take(401).ToArray();
            if (folders.Length > 400) throw new InvalidDataException("Plugin root exceeds 400 package directories.");
            Array.Sort(folders, StringComparer.OrdinalIgnoreCase);
            return folders;
        }

        /// <summary>
        /// Plugins whose features were moved INTO Opsis (2.6.0): Opsis Appearance is now the built-in "Windows appearance" page, so an installed
        /// copy of the old plugin must not load (two engines would fight over the same Windows settings). Never asks for approval, never deletes anything.
        /// </summary>
        internal static readonly string[] ReplacedPluginDlls = { "OpsisAppearancePlugin.dll" };

        internal static bool IsReplacedByBuiltIn(string folder)
        {
            try { return ReplacedPluginDlls.Any(d => File.Exists(Path.Combine(folder, d))); }
            catch (Exception) { return false; }
        }

        private static bool RejectReplacedPackage(string folder)
        {
            if (!IsReplacedByBuiltIn(folder)) return false;
            Log($"Plugin folder '{Path.GetFileName(folder)}' skipped: its features are built into Opsis 2.6.0");
            return true;
        }

        internal void LoadFolder(string folder)
        {
            if (!TryEnterAdmission()) return;
            try { LoadOnce(folder); } finally { LeaveAdmission(); }
        }

        private void LoadFolderCore(string folder)
        {
            if (_shutdownRequested || PackageExcluded(folder) || RejectReplacedPackage(folder)) return;
            var worker = PluginCapabilityManifest.ReadCompatibleWorker(folder);
            var capabilities = PluginCapabilityManifest.Read(folder);
            if (worker != null)
            {
                var hash = PluginTrust.HashFolder(folder);
                if (!TrustStore.IsApproved(Path.GetFileName(folder),hash,capabilities))
                    throw new InvalidOperationException("SDK2 worker requires explicit hash-bound approval.");
                if (Snap().Any(p=>SamePluginId(p.Plugin.Id,worker.Id)))
                    throw new InvalidOperationException("SDK2 worker identity is already owned.");
                if (!_shutdownRequested) AddLoaded(new Loaded { Plugin=new IsolatedPluginWorker(folder,worker,hash),Folder=folder });
                return; // never load the worker DLL into the host
            }
            var entrypoints = Directory.EnumerateFiles(folder, "*Plugin.dll").Take(81).ToArray();
            if (entrypoints.Length > 80) throw new InvalidDataException("Plugin entrypoint quota exceeded.");
            foreach (var dll in entrypoints.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                if (_shutdownRequested) break;
                try { LoadEntrypoint(folder, dll); }
                catch (Exception ex) { Log($"Plugin entrypoint '{dll}' failed: {ex}"); }
            }
        }

        private void LoadEntrypoint(string folder, string dll)
        {
                if (_shutdownRequested || PackageExcluded(folder) || !PackagePaths.IsExistingUnlinkedPath(folder, dll)) return;
                if (new FileInfo(dll).Length > 100L * 1024 * 1024) throw new InvalidDataException("Plugin entrypoint exceeds size quota.");
                // #97: only known 1.0.0.0 plugin entrypoints are gated.
                // Unknown third-party plugins retain the established ABI policy.
                var fileName = Path.GetFileName(dll);
                if (fileName.Equals(CurrentCrawlerDll, StringComparison.OrdinalIgnoreCase) &&
                    (!IsCurrentCrawlerPackage(dll) || Snap().Any(p => SamePluginId(p.Plugin.Id, CurrentCrawlerId)))) return;
                if (fileName.Equals("OpsisNewsCrawler.OpsisPlugin.dll", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Equals("Chronikologio.OpsisPlugin.dll", StringComparison.OrdinalIgnoreCase))
                {
                    var identity = AssemblyName.GetAssemblyName(dll);
                    if (identity.Version != new Version(1, 0, 0, 0))
                    {
                        Log($"Plugin '{fileName}' skipped: ABI {identity.Version} (" + AppVersion.Short + " requires 1.0.0.0). Update this plugin before enabling it.");
                        return;
                    }
                }
                var context = new PluginLoadContext(dll);
                var assembly = context.LoadFromAssemblyPath(dll);
                foreach (var type in assembly.GetTypes())
                {
                    if (_shutdownRequested) break;
                    if (type.IsAbstract || !typeof(IOpsisNewsCrawlerPlugin).IsAssignableFrom(type)) continue;
                    if (Activator.CreateInstance(type) is not IOpsisNewsCrawlerPlugin plugin) continue;
                    if (string.IsNullOrWhiteSpace(plugin.Id) || plugin.Id.Length > 180 || plugin.Id.Any(char.IsControl))
                    {
                        Log("Plugin entrypoint rejected: invalid plugin identity.");
                        continue;
                    }

                    // Το ίδιο plugin μπορεί να βρεθεί σε δύο φακέλους (π.χ. η παλιά έκδοση που ήρθε
                    // bundled με τον installer του Opsis στο <app>\plugins, ΚΑΙ μια νεότερη που έγραψε
                    // ο δικός του αυτόματος updater στο %AppData%\Opsis\plugins). Ζητήθηκε ρητά να μην
                    // μένει "κολλημένη" η παλιά — κρατάμε πάντα τη ΝΕΟΤΕΡΗ έκδοση, όχι αυτή που απλά
                    // βρέθηκε πρώτη (ο παλιός κώδικας έκανε ακριβώς αυτό το λάθος: "first wins").
                    if (SamePluginId(plugin.Id, CurrentCrawlerId) &&
                        (!fileName.Equals(CurrentCrawlerDll, StringComparison.OrdinalIgnoreCase) ||
                         !IsCurrentCrawlerProduct(plugin.Version) ||
                         Snap().Any(p => SamePluginId(p.Plugin.Id, CurrentCrawlerId)))) continue;
                    var existing = Snap().FirstOrDefault(p => SamePluginId(p.Plugin.Id, plugin.Id));
                    if (existing != null)
                    {
                        if (!IsNewerVersion(plugin.Version, existing.Plugin.Version)) continue;
                        if (!TryStop(existing, "replacement")) continue;
                        RemoveLoaded(existing);
                    }
                    if (_shutdownRequested) break;
                    AddLoaded(new Loaded { Plugin = plugin, Folder = folder });
                }
        }

        internal static IOpsisNewsCrawlerPlugin CreateWorkerEntrypoint(string folder, PluginCapabilityManifest.WorkerDeclaration declaration)
        {
            string path=Path.Combine(folder,declaration.EntryPoint);
            if (!PackagePaths.IsExistingUnlinkedPath(folder,path) || new FileInfo(path).Length is <=0 or >100L*1024*1024)
                throw new InvalidDataException("Unsafe worker entrypoint.");
            var assembly=new PluginLoadContext(path).LoadFromAssemblyPath(path);
            var candidates=assembly.GetTypes().Where(t=>!t.IsAbstract && typeof(IOpsisNewsCrawlerPlugin).IsAssignableFrom(t)).ToArray();
            if(candidates.Length!=1 || Activator.CreateInstance(candidates[0]) is not IOpsisNewsCrawlerPlugin plugin ||
                !SamePluginId(plugin.Id,declaration.Id) || plugin.Version!=declaration.Version)
                throw new InvalidDataException("Worker identity mismatch.");
            return plugin;
        }

        private static bool IsNewerVersion(string candidate, string current)
        {
            if (System.Version.TryParse(candidate, out var c) && System.Version.TryParse(current, out var u)) return c > u;
            return string.CompareOrdinal(candidate, current) > 0; // fallback: ασυνήθιστη μορφή έκδοσης, τουλάχιστον σταθερή σύγκριση
        }

        internal static bool DependencyIdentityMatches(AssemblyName requested, AssemblyName available)
        {
            var token = requested.GetPublicKeyToken() ?? Array.Empty<byte>();
            return AssemblyName.ReferenceMatchesDefinition(requested, available) &&
                (requested.Version == null || available.Version != null && available.Version >= requested.Version) &&
                (token.Length == 0 || token.SequenceEqual(available.GetPublicKeyToken() ?? Array.Empty<byte>())) &&
                (string.IsNullOrEmpty(requested.CultureName) || string.Equals(requested.CultureName, available.CultureName, StringComparison.OrdinalIgnoreCase));
        }

        private static void RequireDependencyIdentity(AssemblyName requested, AssemblyName available)
        {
            if (!DependencyIdentityMatches(requested, available))
                throw new FileLoadException($"Plugin requires {requested.FullName}; available {available.FullName}. Update Opsis or the plugin.");
        }

        private sealed class PluginLoadContext : AssemblyLoadContext
        {
            private readonly AssemblyDependencyResolver _resolver;
            private readonly string _pluginDirectory;

            public PluginLoadContext(string pluginPath) : base(Path.GetFileNameWithoutExtension(pluginPath), isCollectible: false)
            {
                string assemblyPath = Path.GetFullPath(pluginPath);
                _pluginDirectory = Path.GetDirectoryName(assemblyPath)!;
                _resolver = new AssemblyDependencyResolver(assemblyPath);
            }

            protected override Assembly? Load(AssemblyName name)
            {
                // Το contract πρέπει να είναι το ίδιο Assembly instance με του host.
                // Το return null αφήνει την επίλυση στο default context και μπορεί να αποτύχει
                // όταν το contract δεν βρίσκεται στο probing path της εφαρμογής.
                var contractAssembly = typeof(IOpsisNewsCrawlerPlugin).Assembly;
                if (string.Equals(name.Name, contractAssembly.GetName().Name, StringComparison.OrdinalIgnoreCase))
                    return CompatibleHostAssembly(name, contractAssembly);

                // Opsis.UI must be shared as well: a separate copy inside every plugin's
                // AssemblyLoadContext creates independent OpsisTheme/GlassSettings statics.
                // The host owns theme, language and accessibility state for all plugins.
                var sharedUiAssembly = typeof(Opsis.UI.FlatButton).Assembly;
                if (string.Equals(name.Name, sharedUiAssembly.GetName().Name, StringComparison.OrdinalIgnoreCase))
                    return CompatibleHostAssembly(name, sharedUiAssembly);

                // Πρώτα χρησιμοποιούμε το .deps.json μέσω του AssemblyDependencyResolver.
                var path = _resolver.ResolveAssemblyToPath(name);
                if (path != null)
                {
                    if (!File.Exists(path) || !PackagePaths.IsExistingUnlinkedPath(_pluginDirectory, path))
                        throw new FileLoadException("Plugin dependency resolves outside its admitted package: " + name.Name);
                    RequireDependencyIdentity(name, AssemblyName.GetAssemblyName(path));
                    return LoadFromAssemblyPath(path);
                }

                // Fallback: αρκετά plugin distributions περιλαμβάνουν τις εξαρτήσεις δίπλα
                // στο *Plugin.dll, αλλά το .deps.json μπορεί να μην τις καταγράφει σωστά.
                if (!string.IsNullOrEmpty(name.Name))
                {
                    var candidate = Path.Combine(_pluginDirectory, name.Name + ".dll");
                    if (File.Exists(candidate))
                    {
                        if (!PackagePaths.IsExistingUnlinkedPath(_pluginDirectory, candidate))
                            throw new FileLoadException("Plugin dependency is linked or outside its package: " + name.Name);
                        // Έλεγχος ταυτότητας ώστε να μη φορτωθεί DLL άλλης έκδοσης με το ίδιο όνομα.
                        try
                        {
                            var candidateName = AssemblyName.GetAssemblyName(candidate);
                            RequireDependencyIdentity(name, candidateName);
                            return LoadFromAssemblyPath(candidate);
                        }
                        catch (BadImageFormatException)
                        {
                            // Δεν είναι managed assembly· αφήνουμε το runtime να συνεχίσει την επίλυση.
                        }
                    }
                }

                return null;
            }

            private static Assembly CompatibleHostAssembly(AssemblyName requested, Assembly host)
            {
                RequireDependencyIdentity(requested, host.GetName());
                return host;
            }

            protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
            {
                var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
                if (path == null) return IntPtr.Zero; // normal OS/framework resolution
                if (!File.Exists(path) || !PackagePaths.IsExistingUnlinkedPath(_pluginDirectory, path))
                    throw new DllNotFoundException("Plugin native dependency resolves outside its admitted package: " + unmanagedDllName);
                return LoadUnmanagedDllFromPath(path);
            }
        }

        private static void Log(string message) => RotatingLogger.WritePlugin(message);
    }
}
