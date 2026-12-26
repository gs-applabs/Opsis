using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.UI;
using OpsisNewsCrawler.Plugin.Abstractions;

namespace MotionDesk.Widgets
{
    public class TrayApplicationContext : ApplicationContext
    {
        private MotionDesk.Containers.ContainerHost? _nativeContainers;
        private Opsis.Containers.PipeServer? _controlPipe;
        private readonly NotifyIcon _trayIcon = null!;
        private Icon? _ownedTrayIcon;
        private string _appliedTrayStyle="Original";
        private static readonly string[] TrayStyles = { "Original", "Information", "Shield", "Warning", "Question" };
        internal static bool ValidTrayStyle(string? style) => TrayStyles.Contains(style) ||
            style is { Length:71 } && style.StartsWith("Custom:",StringComparison.Ordinal) && style.AsSpan(7).ToString().All(char.IsAsciiHexDigit);
        private MainWindow? _mainWindow;
        private readonly HotkeyManager _hotkeys = new(); // inert legacy compatibility object; tray is recovery entry
        private HotkeyManager? _optionalHotkeys;
        private bool _desktopServicesReady;
        private readonly bool _containersOnly;
        private bool _startupCompleted;
        private bool _pluginsDeferredAtStartup;
        private HotkeyManager? _containerHotkeys;
        private System.Windows.Forms.Timer? _startupHealthyTimer, _pluginApprovalTimer;
        private DockWindowRestorer? _dockRestorer;
        private readonly CoreRefreshSignal _optionalRefreshSignal = new();
        private void NavigatePlugin(string key) => ShowMainWindow("plugin:" + key);
        private ToolStripMenuItem _wallpaperToggleItem = null!;
        private bool _wallpaperEnabled;
        // E2 (v2.0 handoff PHASE0_REPORT): η μετάφραση της taskbar (GlassBlur.SetTaskbarTranslucency)
        // εφαρμοζόταν ΜΟΝΟ μία φορά στο Program.cs, στην εκκίνηση του Opsis — ποτέ ξανά αν η ίδια η
        // Explorer επανεκκινήσει (crash, "Restart Explorer" από Task Manager, Windows theme service).
        // Ξεχωριστό instance από αυτό που ήδη χρησιμοποιεί το wallpaper (WallpaperWindow) — αυτό εδώ
        // πρέπει να ζει όσο ζει η ίδια η εφαρμογή, ανεξάρτητα από το αν το wallpaper είναι ενεργό.
        private ExplorerRestartWatcher? _taskbarWatcher;
        private readonly HotCornersService _hotCorners;
        private readonly System.Windows.Forms.Timer _experienceTimer = new() { Interval = 60_000 };
        private long _lastEnduranceSample = -300_000;
        private long _lastExperienceSafetyCheck = Environment.TickCount64;
        private const int ExperienceSafetyIntervalMs = 15 * 60_000;
        internal static int ExperienceCadenceMs(bool automations, bool taskbar, bool reviewPending) =>
            automations || taskbar || reviewPending ? 60_000 : ExperienceSafetyIntervalMs;

        private void RefreshExperienceCadence()
        {
            if (SafeModeService.IsSafeMode || !_experienceTimer.Enabled) return;
            var settings = AppSettings.Peek();
            // The Windows-update safety check remains unconditional and is
            // never postponed by a settings change. Optional work has demand.
            long untilSafety = ExperienceSafetyIntervalMs - (Environment.TickCount64 - _lastExperienceSafetyCheck);
            int next = (int)Math.Clamp(untilSafety, 1000L,
                ExperienceCadenceMs(RuntimeSessionPolicy.Allows(SessionBackgroundService.ScheduledAutomations,
                    settings.OpsisAutomationsEnabled, SafeModeService.IsSafeMode), RuntimeSessionPolicy.Allows(SessionBackgroundService.ReplacementTaskbar, settings.ReplaceWindowsTaskbar, SafeModeService.IsSafeMode), WindowsUpdateGuard.RequiresReview));
            if (_experienceTimer.Interval != next) _experienceTimer.Interval = next;
        }
        private bool _compatibilityIsolationApplied;
        private System.Threading.CancellationTokenSource? _releaseCheckCancellation;
        private long _nextReleaseProbe;
        private UpdateCheckService.UpdateInfo? _pendingReleaseNotification;
        private long _pendingReleaseExpiresAt;
        private Version? _lastAcceptedRelease;
        private bool _compatibilityIsolationComplete;
        private readonly HashSet<string> _isolatedOwners = new(StringComparer.Ordinal);

        private int _exitStarted;
        private readonly int _uiThreadId = Environment.CurrentManagedThreadId;
        private readonly System.Threading.SynchronizationContext _exitUi = new WindowsFormsSynchronizationContext();
        public static event Action? ExitRequested;
        public static void RequestExit() => ExitRequested?.Invoke();

        /// <summary>Lets any window ("Settings…" in its own right-click menu) open a page of the main window.</summary>
        public static Action<string>? OpenPage;

        public TrayApplicationContext(string? desktopAction = null, bool containersOnly = false)
            : this(desktopAction, containersOnly, System.Threading.CancellationToken.None) { }

        internal TrayApplicationContext(string? desktopAction, bool containersOnly, System.Threading.CancellationToken cancellation,
            StartupSplashPresentation? intro = null)
        {
            _containersOnly = containersOnly;
            using var startup = new CoreStartupScope(cancellation,
                (name, ex) => RotatingLogger.Write("Tray startup rollback " + name + ": " + ex.Message),
                onRecoveryFailure: WindowsUpdateGuard.HoldForRecovery);
            startup.Own("mandatory hotkeys", _hotkeys.Dispose);
            startup.Own("experience timer", _experienceTimer.Dispose);
            void TrackTray()
            {
                startup.Own("tray icon and menu", () =>
                {
                    if (_trayIcon != null)
                    {
                        _trayIcon.Visible = false;
                        _trayIcon.ContextMenuStrip?.Dispose();
                        _trayIcon.Dispose();
                    }
                    _ownedTrayIcon?.Dispose(); _ownedTrayIcon = null;
                });
            }
            if (_containersOnly)
            {
                // Same native host, single-instance lock and tray owner; do not
                // enter the normal optional-service startup or shutdown paths.
                _hotCorners = new HotCornersService(() => { });
                var menu = new ContextMenuStrip();
                menu.Items.Add(BuildContainersTrayMenu());
                menu.Items.Add(MainWindow.StudioText("Return to normal startup (exit)", "Επιστροφή σε κανονική εκκίνηση (έξοδος)"), null, (_, _) =>
                {
                    var saved = AppSettings.Load();
                    saved.ContainersOnlyStartup = false;
                    saved.Save();
                    QueueExit();
                });
                menu.Items.Add(LocalizationManager.T("Common.Exit"), null, (_, _) => QueueExit());
                OpsisTrayMenu.Attach(menu);
                startup.Start("exit subscription", () => ExitRequested += QueueExit, () => ExitRequested -= QueueExit);
                _trayIcon = new NotifyIcon
                {
                    Icon = MotionDesk.UI.AppWindowIcon.Value,
                    Text = "Opsis - Containers only",
                    ContextMenuStrip = menu,
                    Visible = true
                };
                TrackTray();
                startup.Own("hot corners", _hotCorners.Dispose);
                try
                {
                    bool review = WindowsUpdateGuard.EvaluateStartup();
                    DesktopIconVisibilityEngine.Instance.RecoverBeforeHostStartup();
                    ThemeManager.UiContext = _exitUi;
                    var saved = AppSettings.Load();
                    WidgetSnapEngine.EnableGridSnap = saved.GridSnap;
                    WidgetSnapEngine.SnapThreshold = Math.Clamp(saved.SnapThreshold, 5, 50);
                    WidgetSnapEngine.GridSize = Math.Clamp(saved.GridSize, 5, 100);
                    if (!review && !WindowsUpdateGuard.RuntimeHold && !SafeModeService.IsSafeMode)
                    {
                        startup.StartOrdered(
                            new("native containers", ["activity monitor"], StartNativeContainers, StopNativeContainers),
                            new("activity monitor", [], () => AppActivity.Start(() => _nativeContainers?.HasActivityRules == true), AppActivity.Stop));
                        AppActivity.RequestRefresh();
                    }
                    if (_nativeContainers != null)
                    {
                        _startupHealthyTimer = new System.Windows.Forms.Timer { Interval = 30000 };
                        _startupHealthyTimer.Tick += (_, _) =>
                        {
                            _startupHealthyTimer?.Stop();
                            _startupHealthyTimer?.Dispose();
                            _startupHealthyTimer = null;
                            SafeModeService.MarkStartupHealthy();
                        };
                        startup.Start("startup health timer", () => _startupHealthyTimer.Start(),
                    () => { _startupHealthyTimer?.Stop(); _startupHealthyTimer?.Dispose(); _startupHealthyTimer = null; });
                    }
                    else ShowPrivateBalloon(8000, "OPSIS", MainWindow.StudioText("Native Containers unavailable. Use normal startup for recovery.", "Τα Native Containers δεν είναι διαθέσιμα. Χρησιμοποιήστε την κανονική εκκίνηση για ανάκτηση."), ToolTipIcon.Warning);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (!startup.IsClosed) { RotatingLogger.Write("Containers-only startup: " + ex.Message); }
                _startupCompleted = _nativeContainers != null;
                startup.Commit();
                return;
            }
            startup.Start("navigation callback", () => OpenPage = p => { try { ShowMainWindow(p); } catch (Exception) { } }, () => OpenPage = null);
            _hotCorners = new HotCornersService(() => ShowMainWindow("Personalization"));
            startup.Own("hot corners", _hotCorners.Dispose);
            // Safe mode (v2.0 handoff, Φάση 1 §S): αν ενεργό, παραλείπονται plugins/wallpaper/
            // "Last Session" παρακάτω — μόνο το βασικό UI. Ο μετρητής crash μηδενίζεται μετά από
            // 30s επιτυχούς λειτουργίας (one-shot timer πιο κάτω), όχι αμέσως, ώστε ένα crash λίγο
            // μετά την εκκίνηση να εξακολουθεί να μετράει.
            bool safeMode = SafeModeService.IsSafeMode;
            bool reducedStartup = AppSettings.Peek().ReducedStartup;
            bool reviewRequired = false;
            try
            {
                reviewRequired = WindowsUpdateGuard.EvaluateStartup();
                if (reviewRequired)
                    RotatingLogger.Write("New Windows build detected. Opsis shell replacement held for compatibility review.");
            }
            catch (Exception e) { RotatingLogger.Write("Windows compatibility guard failed: " + e.Message); reviewRequired = true; }
            intro?.Advance(StartupSplash.Stage.Compatibility);
            if (safeMode)
            {
                RotatingLogger.Write("Starting in SAFE MODE - plugins/wallpaper/last-session skipped.");
                new SafeModeBanner().Show();
            }
            _startupHealthyTimer = new System.Windows.Forms.Timer { Interval = 30000 };
            _startupHealthyTimer.Tick += (_, _) =>
            {
                _startupHealthyTimer?.Stop();
                _startupHealthyTimer?.Dispose();
                _startupHealthyTimer = null;
                if (System.Threading.Volatile.Read(ref _exitStarted) == 0) SafeModeService.MarkStartupHealthy();
            };
            startup.Start("startup health timer", () => _startupHealthyTimer.Start(),
                    () => { _startupHealthyTimer?.Stop(); _startupHealthyTimer?.Dispose(); _startupHealthyTimer = null; });

            // Plugin (π.χ. News Crawler): ξεκινούν πριν χτιστεί το μενού ώστε να προσθέσουν τα δικά τους στοιχεία.
            // Dock monitor fingerprint and window return (opt-in); never captures user files.
            startup.Start("application exit subscription", () => Application.ApplicationExit += OnApplicationExit,
                () => Application.ApplicationExit -= OnApplicationExit);
            startup.Start("plugin navigation", () => PluginHost.Instance.NavigationRequested += NavigatePlugin,
                () => PluginHost.Instance.NavigationRequested -= NavigatePlugin);
            // Plugins from user-writable folders run code inside Opsis: ask once, show the content hash, remember the approval (plugin-trust.json).
            // (the approval question is NOT asked while starting: see PluginHost.ConsiderFolder / ResolvePending)
            if (!safeMode)
            {
                if (!reviewRequired)
                {
                    var startupSettings = AppSettings.Peek();
                    _pluginsDeferredAtStartup = startupSettings.PluginsEnabled && (startupSettings.DeferPluginsUntilRequested || reducedStartup);
                    if (!_pluginsDeferredAtStartup)
                    {
                        startup.StartOrdered(
                            new("plugin approval", ["plugins"], SchedulePluginApproval,
                                () => { _pluginApprovalTimer?.Stop(); _pluginApprovalTimer?.Dispose(); _pluginApprovalTimer = null; }),
                            new("plugins", [], PluginHost.Instance.StartAll, PluginHost.Instance.StopAll));
                    }
                    else RotatingLogger.Write("Plugin discovery and assembly loading deferred until explicitly requested.");
                }
                else
                {
                    RotatingLogger.Write("Optional plugins held until Windows build compatibility review and Opsis restart.");
                    // plugins.log is where one looks when a plugin is missing: say why there too.
                    RotatingLogger.WritePlugin("A Windows update is waiting for review (Recovery & safety): only the bundled News Crawler is loaded, with its taskbar integration held. Approve, then restart Opsis.");
                    var heldSettings = AppSettings.Peek();
                    _pluginsDeferredAtStartup = false;
                    if (heldSettings.PluginsEnabled && !heldSettings.DeferPluginsUntilRequested && !reducedStartup)
                        startup.Start("bundled crawler", PluginHost.Instance.StartAll, PluginHost.Instance.StopAll);
                }
                if (!reviewRequired)
                {
                    var appearance = MotionDesk.Appearance.AppearanceService.Instance;
                    startup.StartOptional("appearance", () =>
                    {
                        if (!RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AppearanceAutomatic))
                            appearance.SetSessionAllowed(false);
                        appearance.Start();
                    }, appearance.Stop);
                }
            }
            intro?.Advance(StartupSplash.Stage.Plugins);
            // Start-up before the other start-up apps: switched on ONCE after the first run when Start with Windows is on (Settings can turn it off; never repeated)
            try
            {
                var early = AppSettings.Load();
                if (!reducedStartup && !safeMode && !reviewRequired && !early.StartEarlyInitialized)
                {
                    early.StartEarlyInitialized = true; early.Save();
                    if (StartupManager.IsStartupEnabled()) System.Threading.Tasks.Task.Run(() => StartupTask.Set(true));
                }
            }
            catch (Exception) { }

            // Δημιουργία Context Menu για το Tray Icon — ομαδοποιημένο σε: παράθυρο, DeskZones,
            // wallpaper, γρήγορα προφίλ, γρήγορες ρυθμίσεις, έξοδος.
            ContextMenuStrip contextMenu = new ContextMenuStrip();
            // Grouped by function / plugin: window, Wallpaper, DeskContainers, desktop tools, workspace profiles, one submenu per plugin, exit.
            contextMenu.Items.Add(LocalizationManager.T("Tray.Open"), null, (s, e) => ShowMainWindow());
            contextMenu.Items.Add(LocalizationManager.T("Tray.CommandPalette"), null, (s, e) => { ShowMainWindow(); _mainWindow?.OpenCommandPalette(); });
            contextMenu.Items.Add(LocalizationManager.T("Tray.Settings"), null, (s, e) => ShowMainWindow("Settings"));
            contextMenu.Items.Add(MainWindow.StudioText("Recovery & safety", "Ανάκτηση & ασφάλεια"), null, (_, _) => ShowMainWindow("RecoverySafety"));
            contextMenu.Items.Add(LocalizationManager.T("Tray.ToggleLightDark"), null, (s, e) => { try { var a = MotionDesk.Appearance.AppearanceService.Instance; a.Backup(); a.Engine.SetDark(!a.Engine.IsDark); } catch (Exception) { } });
            // Opsis' own help entries: ONE welcome guide and ONE family window for the whole suite (plugins do not offer them when hosted: PluginHost.IsHostOwnedEntry)
            contextMenu.Items.Add(LocalizationManager.T("Tray.Welcome"), null, (s, e) => FamilyWindows.ShowWelcome());
            contextMenu.Items.Add(LocalizationManager.T("Tray.Family"), null, (s, e) => FamilyWindows.ShowFamily());
            // These are reversible, session-only filters over the saved
            // preferences. They do not silently change startup/profile data.
            contextMenu.Items.Add(BuildSessionBackgroundMenu());
            contextMenu.Items.Add(BuildSessionDesktopMenu());
            var startDeferredPlugins = new ToolStripMenuItem(MainWindow.StudioText("Load saved plugins now", "Φόρτωση αποθηκευμένων plugins τώρα"));
            startDeferredPlugins.Visible = _pluginsDeferredAtStartup;
            startDeferredPlugins.Click += (_, _) =>
            {
                if (!_pluginsDeferredAtStartup || _compatibilityIsolationApplied ||
                    System.Threading.Volatile.Read(ref _exitStarted) != 0 || !PluginHost.Instance.CanStartDeferred) return;
                // Untrusted packages still follow the existing approval path.
                if (MessageBox.Show(MainWindow.StudioText("Discover and load plugins using the existing trust rules? Disabled plugins may still have their DLL loaded for management.",
                    "Να γίνει αναζήτηση και φόρτωση plugins με τους υπάρχοντες κανόνες εμπιστοσύνης; Τα απενεργοποιημένα plugins ενδέχεται να φορτώσουν DLL για διαχείριση."),
                    "OPSIS", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                try
                {
                    if (!PluginHost.Instance.CanStartDeferred || _compatibilityIsolationApplied ||
                        System.Threading.Volatile.Read(ref _exitStarted) != 0) return;
                    PluginHost.Instance.StartAll();
                    _pluginsDeferredAtStartup = false;
                    startDeferredPlugins.Visible = false;
                    UpdatePluginApprovalItem();
                    SchedulePluginApproval();
                    _mainWindow?.RefreshPluginNavigation();
                }
                catch (Exception ex)
                {
                    RotatingLogger.Write("Deferred plugin startup: " + ex.Message);
                    MessageBox.Show(ex.Message, "OPSIS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            contextMenu.Items.Add(startDeferredPlugins);
            contextMenu.Opening += (_, _) =>
            {
                startDeferredPlugins.Visible = _pluginsDeferredAtStartup;
                startDeferredPlugins.Enabled = !_compatibilityIsolationApplied && PluginHost.Instance.CanStartDeferred;
            };
            // plugins that are installed but not approved yet (user-writable folder): one click asks again
            _pluginApprovalItem = new ToolStripMenuItem { Visible = false };
            _pluginApprovalItem.Click += (s, e) => AskPluginApproval();
            contextMenu.Items.Add(_pluginApprovalItem);
            contextMenu.Opening += (s, e) => UpdatePluginApprovalItem();
            // A safety hold removes every plugin entry below; say so instead of letting them vanish.
            var pluginHoldItem = new ToolStripMenuItem { Visible = false };
            pluginHoldItem.Click += (_, _) => ShowMainWindow("RecoverySafety");
            contextMenu.Items.Add(pluginHoldItem);
            contextMenu.Opening += (_, _) =>
            {
                var label = PluginHoldLabel(AppSettings.Peek().PluginsEnabled ? PluginHost.Instance.CrawlerSafetyHoldReason() : null);
                pluginHoldItem.Visible = label != null;
                if (label is { } text) pluginHoldItem.Text = MainWindow.StudioText(text.En, text.El);
            };
            contextMenu.Items.Add(new ToolStripSeparator());

            // ---- Wallpaper
            var wallpaperMenu = new ToolStripMenuItem(LocalizationManager.T("Tray.GroupWallpaper"));
            _wallpaperToggleItem = new ToolStripMenuItem(LocalizationManager.T("Tray.WallpaperToggle"));
            _wallpaperToggleItem.Click += (s, e) => ToggleWallpaper();
            wallpaperMenu.DropDownItems.Add(_wallpaperToggleItem);
            wallpaperMenu.DropDownItems.Add(LocalizationManager.T("Tray.WallpaperAddVideo"), null, (s, e) => ChooseWallpaperVideo());
            wallpaperMenu.DropDownItems.Add(LocalizationManager.T("Tray.WallpaperAddFolder"), null, (s, e) => ChooseWallpaperFolder());
            wallpaperMenu.DropDownItems.Add(LocalizationManager.T("Tray.WallpaperSettings"), null, (s, e) => ShowMainWindow("Wallpaper"));
            contextMenu.Items.Add(wallpaperMenu);

            // ---- DeskContainers (items and state come from the engine through the bridge)
            if (AppSettings.Load().UseNativeContainers) contextMenu.Items.Add(BuildContainersTrayMenu());

            // ---- Desktop tools
            var desktopMenu = new ToolStripMenuItem(LocalizationManager.T("Tray.GroupDesktop"));
            desktopMenu.DropDownItems.Add(LocalizationManager.T("Tray.DeskZonesEdit"), null, (s, e) => AddDeskZone());
            desktopMenu.DropDownItems.Add("DeskFlip  (Ctrl+Alt+F)", null, (s, e) => DeskFlipEngine.Show());
            desktopMenu.DropDownItems.Add(MainWindow.StudioText("DeskFlip reverse (Ctrl+Alt+Shift+J)", "DeskFlip αντίστροφα (Ctrl+Alt+Shift+J)"), null, (_, _) => DeskFlipEngine.ShowReverse());
            var restoreFlip = new ToolStripMenuItem(MainWindow.StudioText("Restore Windows Alt+Tab", "Επαναφορά Alt+Tab Windows"));
            restoreFlip.Click += (_, _) => DeskFlipEngine.DisableAltTab();
            desktopMenu.DropDownItems.Add(restoreFlip);
            var restoreWin = new ToolStripMenuItem(MainWindow.StudioText("Restore Windows Win+Tab", "Επαναφορά Win+Tab Windows"));
            restoreWin.Click += (_, _) => DeskFlipEngine.DisableWinTab();
            desktopMenu.DropDownItems.Add(restoreWin);
            desktopMenu.DropDownOpening += (_, _) => { restoreFlip.Enabled = DeskFlipEngine.AltTabEnabled; restoreWin.Enabled = DeskFlipEngine.WinTabEnabled; };
            ToolStripMenuItem gridSnapItem = new ToolStripMenuItem(LocalizationManager.T("Tray.GridSnap"));
            gridSnapItem.Checked = WidgetSnapEngine.EnableGridSnap;
            gridSnapItem.Click += (s, e) => {
                WidgetSnapEngine.EnableGridSnap = !gridSnapItem.Checked;
                gridSnapItem.Checked = WidgetSnapEngine.EnableGridSnap;
            };
            desktopMenu.DropDownItems.Add(gridSnapItem);
            desktopMenu.DropDownItems.Add(new ToolStripSeparator());
            desktopMenu.DropDownItems.Add("OPSIS: " + (LocalizationManager.CurrentLanguage.StartsWith("el") ? "Αποθήκευση θέσεων εικονιδίων" : "Capture desktop icon positions"), null, (_, _) =>
            {
                var count=DesktopIconVisibilityEngine.CapturePositionsForUndo();
                MessageBox.Show(count>0 ? $"Captured {count} icon positions for undo." : "No positions captured (desktop unavailable or auto-arrange enabled).", "OPSIS");
            });
            desktopMenu.DropDownItems.Add("OPSIS: " + (LocalizationManager.CurrentLanguage.StartsWith("el") ? "Αναίρεση μετακίνησης εικονιδίων" : "Undo desktop icon move"), null, (_, _) =>
            {
                var count=DesktopIconVisibilityEngine.UndoLastBulkMove();
                MessageBox.Show(count>0 ? $"Restored {count} icon positions." : "There is no usable icon move snapshot.", "OPSIS");
            });
            contextMenu.Items.Add(desktopMenu);

            // ---- Workspace profiles (Work / Gaming / Focus keep their names in every language: they are profile ids)
            var profilesMenu = new ToolStripMenuItem(LocalizationManager.T("Tray.QuickProfile"));
            profilesMenu.DropDownItems.Add("Work", null, (s, e) => ApplyProfile("Work"));
            profilesMenu.DropDownItems.Add("Gaming", null, (s, e) => ApplyProfile("Gaming"));
            profilesMenu.DropDownItems.Add("Focus", null, (s, e) => ApplyProfile("Focus"));
            contextMenu.Items.Add(profilesMenu);

            // ---- Plugins: one submenu per plugin, rebuilt every time the menu opens (a plugin approved or started after start-up appears without a restart)
            _pluginMenuHost = contextMenu;
            _pluginMenuIndex = contextMenu.Items.Count;
            RebuildPluginMenu();
            contextMenu.Opening += (s, e) => RebuildPluginMenu();

            contextMenu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem startupItem = new ToolStripMenuItem(LocalizationManager.T("Tray.Startup"));
            startupItem.Checked = StartupManager.IsStartupEnabled();
            startupItem.Click += (s, e) => {
                bool newState = !startupItem.Checked;
                StartupManager.SetStartup(newState);
                startupItem.Checked = newState;
            };
            contextMenu.Items.Add(startupItem);
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(LocalizationManager.T("Common.Exit"), null, (s, e) => QueueExit());
            // Επιτρέπει σε ΟΠΟΙΟΔΗΠΟΤΕ άλλο κομμάτι της εφαρμογής (π.χ. το κουμπί "Λήψη & εγκατάσταση"
            // στη σελίδα About) να ζητήσει τον ΙΔΙΟ, πλήρη καθαρισμό εξόδου αντί για ένα γυμνό
            // Application.Exit() που θα παρέκαμπτε το save session/plugin stop/hotkey dispose — ίδιο
            // μοτίβο με το host.RequestExit()/ExitRequested του ήδη δουλεμένου OpsisNewsCrawler.
            startup.Start("exit subscription", () => ExitRequested += QueueExit, () => ExitRequested -= QueueExit);

            // Αρχικοποίηση NotifyIcon — στατικό εικονίδιο (η "ζωντανή" λάμψη μετακόμισε στο
            // λογότυπο του sidebar μέσα στο κύριο παράθυρο, όχι πλέον στο tray).
            _trayIcon = new NotifyIcon()
            {
                Icon = MotionDesk.UI.AppWindowIcon.Value,
                ContextMenuStrip = contextMenu,
                Text = "Opsis - Desktop Customization " + AppVersion.Label,
                Visible = true
            };

            TrackTray();
            _trayIcon.DoubleClick += (s, e) => ShowMainWindow();
            // Once per start while the review is pending: without this the only trace was a line in the log.
            if (reviewRequired && !safeMode && AppSettings.Peek().PluginsEnabled)
                ShowPrivateBalloon(10000, "OPSIS", MainWindow.StudioText(
                    "Windows was updated, so other plugins are paused and News Crawler runs without its taskbar integration. Right-click the Opsis icon to review and approve, then restart Opsis.",
                    "Τα Windows ενημερώθηκαν, γι' αυτό τα υπόλοιπα plugins είναι σε αναμονή και ο News Crawler τρέχει χωρίς ενσωμάτωση στη γραμμή εργασιών. Δεξί κλικ στο εικονίδιο Opsis για έλεγχο και έγκριση και μετά επανεκκίνηση του Opsis."), ToolTipIcon.Warning);
            // Reuse the current NotifyIcon; no added background process or timer.
            var trayStudio = new ToolStripMenuItem("Opsis tray icon / Εικονίδιο Opsis");
            foreach (var option in TrayStyles)
            {
                var entry = new ToolStripMenuItem(option);
                entry.Click += (_, _) =>
                {
                    try
                    {
                        OpsisModCore.SetOption("control.opsis-center", "tray-icon", option);
                        ApplyTrayIconStyle();
                    }
                    catch (Exception ex) { MessageBox.Show(ex.Message, "Opsis"); }
                };
                trayStudio.DropDownItems.Add(entry);
            }
            var customTray = new ToolStripMenuItem("Custom icon / Προσαρμοσμένο εικονίδιο…");
            customTray.Click += (_, _) =>
            {
                using var picker=new OpenFileDialog { Filter="Windows icon (*.ico)|*.ico", CheckFileExists=true, Multiselect=false };
                if(picker.ShowDialog()!=DialogResult.OK) return;
                try
                {
                    string digest=ShellAssetPack.StoreTrayIcon(picker.FileName);
                    using var preview=ShellAssetPack.ReadTrayIcon(digest);
                    OpsisModCore.SetOption("control.opsis-center","tray-icon","Custom:"+digest);
                    ApplyTrayIconStyle();
                }
                catch(Exception ex) { MessageBox.Show(ex.Message,"Opsis"); }
            };
            trayStudio.DropDownItems.Add(customTray);
            trayStudio.DropDownOpening += (_, _) =>
            {
                foreach(var entry in trayStudio.DropDownItems.OfType<ToolStripMenuItem>())
                    entry.Checked = ReferenceEquals(entry,customTray) ? _appliedTrayStyle.StartsWith("Custom:",StringComparison.Ordinal) :
                        string.Equals(entry.Text,_appliedTrayStyle,StringComparison.Ordinal);
            };
            trayStudio.DropDownItems.Add("Windows taskbar / notification area", null, (_, _) => TaskbarViewProfiles.OpenWindowsTaskbarSettings());
            contextMenu.Items.Insert(1, trayStudio);
            _pluginMenuIndex++; // preserve insertion point after adding the icon studio
            OpsisTrayMenu.Attach(contextMenu);
            ApplyTrayIconStyle();

            startup.Start("settings subscription", () => AppSettings.SettingsSaved += QueueOptionalRefresh,
                () => AppSettings.SettingsSaved -= QueueOptionalRefresh);
            startup.Start("optional service setup", RefreshOptionalServices, () =>
            {
                CompleteCleanupSteps(() => _dockRestorer?.Dispose(), () => { _alertTimer?.Stop(); _alertTimer?.Dispose(); _alertTimer = null; },
                    () => MotionDesk.Services.DiscordPresence.Instance.Stop());
            });

            MainWindow.RegisterDesktopHotkeys(_hotkeys,
                () => { if (_mainWindow is { IsDisposed: false } window) window.ToggleGamingMode(); else MainWindow.ToggleGamingWithoutWindow(); },
                () => ShowMainWindow(), false);
            if (!safeMode && !reviewRequired)
            {
                ZoneSnapEngine.AllowOwnWindow = h => _mainWindow is { IsDisposed: false, IsHandleCreated: true } window && window.Handle == h;
                if (RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.ZoneSnap))
                    startup.Start("zone snap", ZoneSnapEngine.Start, () => { ZoneSnapEngine.Stop(); ZoneSnapEngine.AllowOwnWindow = null; });
            }
            // 2.4.6.1: ενημέρωση χρήστη αν κάποια global συντόμευση ήταν ήδη πιασμένη (δεν θα δουλέψει).


            // Fences-style: διπλό-κλικ σε κενό σημείο της επιφάνειας εργασίας κρύβει/επαναφέρει
            // όλα τα εικονίδια εκτός του Ο Υπολογιστής μου/φάκελος χρήστη/Πίνακας Ελέγχου/Κάδος
            // Ανακύκλωσης — ζητήθηκε ρητά. Τρέχει σε όλη τη διάρκεια ζωής της εφαρμογής, εκτός αν ο
            // χρήστης το απενεργοποίησε ρητά (DeskZones page, "AppSettings.QuickHideDoubleClickEnabled").
            startup.Start("taskbar watcher", ReconcileTaskbarWatcher, StopTaskbarWatcher);

            // Always recover desktop icon journals before starting native containers, even in reduced/safe mode.
            DesktopIconVisibilityEngine.Instance.RecoverBeforeHostStartup();
            ThemeManager.UiContext = _exitUi;
            startup.Start("activity monitor", () => AppActivity.Start(() => _nativeContainers?.HasActivityRules == true), AppActivity.Stop);
            _desktopServicesReady = !reviewRequired;
            startup.Start("desktop service reconciliation", ReconcileDesktopServices, () =>
            {
                _desktopServicesReady = false;
                CompleteCleanupSteps(_hotCorners.Stop, WindowRulesEngine.Instance.Stop, MotionDesk.UI.OpsisCursorFx.Stop,
                    StopOptionalHotkeys, DesktopIconVisibilityEngine.Instance.Stop);
            });
            // No background thread or I/O during idle except a once-per-minute rule check.
            // Build fingerprint is read only every 15 minutes; no Windows file hashing in the timer.
            if (!safeMode)
            {
                try
                {
                    if (!reviewRequired && RuntimeSessionPolicy.Allows(SessionBackgroundService.ScheduledAutomations,
                        AppSettings.Peek().OpsisAutomationsEnabled, SafeModeService.IsSafeMode))
                        OpsisAutomationStudio.ExecuteDue(true);
                }
                catch (Exception e) { RotatingLogger.Write("Automation startup: " + e.Message); }
                _experienceTimer.Tick += (_, _) =>
                {
                    try
                    {
                        var settings = AppSettings.Peek();
                        long now = Environment.TickCount64;
                        if (now - _lastEnduranceSample >= 300_000)
                        {
                            _lastEnduranceSample = now;
                            SampleEndurance();
                        }
                        if (now - _lastExperienceSafetyCheck >= ExperienceSafetyIntervalMs)
                        {
                            _lastExperienceSafetyCheck = now;
                            if (WindowsUpdateGuard.EvaluateStartup()) IsolateShellForUpdate();
                            // Opsis-only accent; no work for disabled accent extraction.
                            if (RuntimeSessionPolicy.Allows(SessionBackgroundService.PeriodicWallpaperAccent,
                                settings.WallpaperAccentEnabled, SafeModeService.IsSafeMode))
                            {
                                try { WallpaperAccentEngine.RefreshIfChanged(); }
                                catch (Exception e) { RotatingLogger.WriteRecurring(RotatingLogger.RecurringSource.WallpaperAccent, "Wallpaper accent refresh: " + e.Message); }
                            }
                        }
                        if (WindowsUpdateGuard.RequiresReview) IsolateShellForUpdate();
                        else if (!_compatibilityIsolationApplied)
                        {
                            if (RuntimeSessionPolicy.Allows(SessionBackgroundService.ReplacementTaskbar, settings.ReplaceWindowsTaskbar, SafeModeService.IsSafeMode)) ReplacementTaskbar.RefreshSettings();
                            if (RuntimeSessionPolicy.Allows(SessionBackgroundService.ScheduledAutomations,
                                settings.OpsisAutomationsEnabled, SafeModeService.IsSafeMode)) OpsisAutomationStudio.ExecuteDue(false);
                        }
                    }
                    catch (Exception e) { RotatingLogger.WriteRecurring(RotatingLogger.RecurringSource.Experience, "Opsis experience check: " + e.Message); }
                    finally { RefreshExperienceCadence(); }
                    CheckReleaseNotifications();
                };
                startup.Start("experience timer start", _experienceTimer.Start, _experienceTimer.Stop);
                RefreshExperienceCadence();
                _exitUi.Post(_ => CheckReleaseNotifications(), null);
            }
            startup.Start("desktop toolbar", DesktopToolbar.RefreshSettings, DesktopToolbar.Stop);
            if (!reviewRequired) startup.Start("shell engine", ShellEngine.Resume, ShellEngine.Suspend);

            if (!safeMode && RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.VirtualWorkspaceWallpaper))
                startup.Start("virtual workspaces", VirtualWorkspaces.Start, VirtualWorkspaces.Stop);
            startup.Start("auto tile", AutoTileService.RefreshSettings, AutoTileService.Stop);
            // Discord already reconciled by RefreshOptionalServices above.
            startup.Start("desktop menu pipe", RefreshDesktopMenuPipe, () => { _controlPipe?.Dispose(); _controlPipe = null; });
            if (!safeMode && !reducedStartup && !reviewRequired)
            {
                try
                {
                    bool enabled = AppSettings.Peek().DesktopMenuEnabled;
                    if (enabled != DesktopMenu.IsRegistered()) DesktopMenu.Apply(enabled);
                }
                catch (Exception ex) { RotatingLogger.Write("Desktop menu setup failed: " + ex.Message); }
            }
            if (!safeMode) startup.StartOptional("music overlay", StudioMusic.Start, StudioMusic.Stop);
            if (!safeMode && !reviewRequired)
                startup.StartOrdered(
                    new("replacement taskbar", ["desk strip"], ReplacementTaskbar.RefreshSettings, ReplacementTaskbar.Stop),
                    new("desk strip", [], () => DeskStripHostEngine.Instance.RestoreStartupSelection(), DeskStripHostEngine.CloseForExitIfCreated));
            if (!safeMode && AppSettings.Load().UseNativeContainers) startup.Start("native containers", StartNativeContainers, StopNativeContainers);
            intro?.Advance(StartupSplash.Stage.Desktop);
            // Include the seven native-container registrations in the same conflict summary.
            var failedHotkeys = HotkeyManager.TakeFailureSummary();
            if (failedHotkeys.Length > 0)
                ShowPrivateBalloon(8000, "Opsis", string.Format(LocalizationManager.T("Hotkey.Conflict"), failedHotkeys), ToolTipIcon.Warning);

            // Restore lightweight persistent preferences before showing the manager.
            var appSettings = AppSettings.Load();
            WidgetSnapEngine.EnableGridSnap = appSettings.GridSnap;
            WidgetSnapEngine.SnapThreshold = Math.Clamp(appSettings.SnapThreshold, 5, 50);
            WidgetSnapEngine.GridSize = Math.Clamp(appSettings.GridSize, 5, 100);
            _wallpaperEnabled = !safeMode && WallpaperHostEngine.Instance.IsEnabled;

            if (!safeMode && !reviewRequired)
            {
                startup.Own("wallpaper runtime", WallpaperHostEngine.StopForExit);
                // Reduced startup must not change the saved wallpaper selection
                // or schedule merely because the normal host was constructed.
                if (RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AnimatedWallpaper))
                {
                    WallpaperHostEngine.Instance.ApplyScheduleNow();
                    if (appSettings.StartWallpaperWithWindows)
                    {
                        WallpaperHostEngine.Instance.Enable();
                        _wallpaperEnabled = true;
                    }
                }
                if (RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.IndependentWeatherOverlay))
                    WallpaperHostEngine.Instance.UpdateOverlayOnly();
                if (!reducedStartup) CheckLockScreenFollowsWallpaper();
            }

            // The tray owns startup restoration and desktop shortcuts. The management
            // window and its Dashboard are constructed only when explicitly opened.
            WorkspaceProfileService.ExitSaveDone = false;
            WorkspaceProfileService.RestoreStartupSession(reducedStartup);
            if (!safeMode && !reviewRequired && !reducedStartup) MotionDesk.UI.OpsisCustomWidgetWindow.RestoreStartupWidgets();
            if (!safeMode && !reviewRequired)
            {
                startup.StartOptional("profile automation", AutomationService.StartForHost, AutomationService.StopForHost);
            }
            AppActivity.RequestRefresh();
            _wallpaperEnabled = WallpaperHostEngine.Instance.IsEnabled;
            _wallpaperToggleItem.Checked = _wallpaperEnabled;
            startup.Start("wallpaper notification", () => WallpaperHostEngine.Instance.StateChanged += OnWallpaperStateChanged,
                () => WallpaperHostEngine.Instance.StateChanged -= OnWallpaperStateChanged);
            intro?.Advance(StartupSplash.Stage.Workspace);
            bool launchedInBackground = desktopAction != null || Environment.GetCommandLineArgs().Any(a => a.Equals("--background", StringComparison.OrdinalIgnoreCase));
            if (launchedInBackground)
            {
                if (!safeMode && desktopAction != null && AppSettings.Peek().DesktopMenuEnabled) DesktopMenu.Run(desktopAction);
            }
            else
            {
                // "--page <key>": ανοίγει κατευθείαν σε μια σελίδα (χρήσιμο για δοκιμές και συντομεύσεις), π.χ. --page plugin:OpsisNewsCrawler
                var cmd = Environment.GetCommandLineArgs();
                int pageArg = Array.FindIndex(cmd, a => a.Equals("--page", StringComparison.OrdinalIgnoreCase));
                ShowMainWindow(pageArg >= 0 && pageArg + 1 < cmd.Length ? cmd[pageArg + 1] : null);
            }
            startup.Commit();
            _startupCompleted = true;
            // Program owns the runtime splash; report Ready only after its outer scope commits.
        }

        // Only used by the gated published-executable VM diagnostic.
        internal void ScheduleContainersOnlyVmReport(string reportPath)
        {
            var timer = new System.Windows.Forms.Timer { Interval = 750 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                timer.Dispose();
                try
                {
                    bool passed = _containersOnly && _nativeContainers != null &&
                        MotionDesk.Containers.ContainerHost.Current == _nativeContainers &&
                        !HotkeyManager.GlobalKeyboardEnabled && _hotkeys.Handle == IntPtr.Zero &&
                        _containerHotkeys == null && _mainWindow == null &&
                        _optionalHotkeys == null && _controlPipe == null && _dockRestorer == null &&
                        _alertTimer == null && _taskbarWatcher == null && _pluginApprovalTimer == null &&
                        !_experienceTimer.Enabled && RuntimeSessionPolicy.Allowed == SessionBackgroundService.None;
                    File.WriteAllText(reportPath, passed ? "PASS actual native-only tray startup" : "FAIL native-only startup state");
                    Environment.ExitCode = passed ? 0 : 1;
                }
                catch (Exception ex) { RotatingLogger.Write("Native-only VM diagnostic: " + ex.Message); Environment.ExitCode = 1; }
                finally { PerformExit(); }
            };
            timer.Start();
        }

        // Disposable VM observation only; never initiates widget restoration.
        internal void ScheduleWidgetStartupVmReport(string reportPath)
        {
            var timer = new System.Windows.Forms.Timer { Interval = 1200 };
            timer.Tick += (_, _) =>
            {
                timer.Stop(); timer.Dispose();
                try
                {
                    var names = MotionDesk.UI.OpsisCustomWidgetWindow.VisibleSavedWidgetNames();
                    bool liveTransitions = false;
                    if (!_containersOnly && RuntimeSessionPolicy.Allowed == SessionBackgroundService.All && names.Length > 0)
                    {
                        var custom = SessionBackgroundService.All & ~(SessionBackgroundService.Widgets | SessionBackgroundService.UsageAlerts);
                        bool dockBefore = _dockRestorer != null;
                        bool hotkeysBefore = _optionalHotkeys != null;
                        bool watcherBefore = _taskbarWatcher != null;
                        bool automationBefore = AutomationService.TimerActiveIfCreated;
                        bool discordBefore = DiscordPresence.Instance.ActivityDemand;
                        void VerifyRestricted(SessionBackgroundService expected)
                        {
                            if (RuntimeSessionPolicy.Allowed != expected || _alertTimer != null ||
                                MotionDesk.UI.OpsisCustomWidgetWindow.VisibleSavedWidgetNames().Length != 0)
                                throw new InvalidOperationException("Live restricted session did not suspend expected owners.");
                            if (expected == SessionBackgroundService.None &&
                                (_dockRestorer != null || _optionalHotkeys != null || _taskbarWatcher != null ||
                                 AutomationService.TimerActiveIfCreated || DiscordPresence.Instance.ActivityDemand ||
                                 DeskFlipEngine.AltTabEnabled || DeskFlipEngine.WinTabEnabled))
                                throw new InvalidOperationException("Live suspension retained an optional owner.");
                        }
                        ApplySessionMask(custom, failOnError: true);
                        VerifyRestricted(custom);
                        ApplySessionMask(SessionBackgroundService.None, failOnError: true);
                        VerifyRestricted(SessionBackgroundService.None);
                        ApplySessionMask(custom, failOnError: true);
                        VerifyRestricted(custom);
                        ApplySessionMask(SessionBackgroundService.All, failOnError: true);
                        if (RuntimeSessionPolicy.Allowed != SessionBackgroundService.All ||
                            !names.SequenceEqual(MotionDesk.UI.OpsisCustomWidgetWindow.VisibleSavedWidgetNames()) ||
                            (AppSettings.Peek().UsageAlertsEnabled && _alertTimer?.Enabled != true))
                            throw new InvalidOperationException("Live full session did not restore expected owners.");
                        for (int repeat = 0; repeat < 2; repeat++)
                        {
                            ApplySessionMask(custom, failOnError: true);
                            VerifyRestricted(custom);
                            ApplySessionMask(SessionBackgroundService.None, failOnError: true);
                            VerifyRestricted(SessionBackgroundService.None);
                            ApplySessionMask(SessionBackgroundService.All, failOnError: true);
                            if (RuntimeSessionPolicy.Allowed != SessionBackgroundService.All ||
                                !names.SequenceEqual(MotionDesk.UI.OpsisCustomWidgetWindow.VisibleSavedWidgetNames()) ||
                                (AppSettings.Peek().UsageAlertsEnabled && _alertTimer?.Enabled != true) ||
                                (_dockRestorer != null) != dockBefore || (_optionalHotkeys != null) != hotkeysBefore ||
                                (_taskbarWatcher != null) != watcherBefore ||
                                AutomationService.TimerActiveIfCreated != automationBefore ||
                                DiscordPresence.Instance.ActivityDemand != discordBefore ||
                                _pendingSessionReconcile != SessionBackgroundService.None)
                                throw new InvalidOperationException("Repeated full session did not restore expected owners.");
                        }
                        liveTransitions = true;
                    }
                    File.WriteAllText(reportPath, System.Text.Json.JsonSerializer.Serialize(new
                    {
                        names, processId = Environment.ProcessId, liveTransitions,
                        lifecycleCycles = liveTransitions ? 3 : 0,
                        pendingSessionReconcile = (int)_pendingSessionReconcile,
                        containersOnly = _containersOnly,
                        nativeHost = _nativeContainers != null && MotionDesk.Containers.ContainerHost.Current == _nativeContainers,
                        allowedMask = (int)RuntimeSessionPolicy.Allowed,
                        pluginsDeferred = _pluginsDeferredAtStartup,
                        pluginDiscoveryStarted = !_containersOnly && PluginHost.Instance.DiscoveryStarted,
                        pluginApprovalActive = _pluginApprovalTimer?.Enabled == true,
                        keyboardOwnersAbsent = !HotkeyManager.GlobalKeyboardEnabled && _hotkeys.Handle == IntPtr.Zero && _containerHotkeys == null && _optionalHotkeys == null,
                        minimalOwnersAbsent = _mainWindow == null && _optionalHotkeys == null &&
                            _controlPipe == null && _dockRestorer == null && _alertTimer == null &&
                            _taskbarWatcher == null && _pluginApprovalTimer == null && !_experienceTimer.Enabled
                    }));
                    Environment.ExitCode = 0;
                }
                catch (Exception ex) { RotatingLogger.Write("Widget startup VM diagnostic: " + ex.Message); Environment.ExitCode = 1; }
                finally { PerformExit(); }
            };
            timer.Start();
        }

        // One startup path for full and future reduced runtime modes.
        private void StartNativeContainers()
        {
            if (_nativeContainers != null || System.Threading.Volatile.Read(ref _exitStarted) != 0) return;
            try
            {
                var nativeStore = new Opsis.Containers.ContainersStore(Path.Combine(AppPaths.AppDataFolder, "containers-native.json"));
                try
                {
                    var mons = Screen.AllScreens.Select(sc => new Opsis.Containers.MonitorInfo(sc.DeviceName, sc.Bounds, sc.Primary)).ToList();
                    var note = MotionDesk.Containers.NativeMigration.ImportIfNeeded(nativeStore, Path.Combine(AppPaths.AppDataFolder, "containers"), mons);
                    if (note != null) RotatingLogger.Write(note);
                }
                catch (Exception ex)
                {
                    RotatingLogger.Write("native containers: legacy import failed; host not started: " + ex.Message);
                    throw;
                }
                var host = _nativeContainers = new MotionDesk.Containers.ContainerHost(nativeStore, DesktopMenu.ContainerPipeName);
                host.PersistenceFailed += recovery => ShowPrivateBalloon(10000, "OPSIS",
                    recovery != null
                        ? MainWindow.StudioText("Container save failed. Unsaved models exported to container-recovery; see log.",
                            "Αποτυχία αποθήκευσης Containers. Οι μη αποθηκευμένες αλλαγές εξήχθησαν στον φάκελο container-recovery· δείτε το log.")
                        : MainWindow.StudioText("Container save and recovery export failed. Check disk access and the log.",
                            "Απέτυχε η αποθήκευση και η εξαγωγή ανάκτησης Containers. Ελέγξτε τον δίσκο και το log."),
                    ToolTipIcon.Warning);
                if(!HotkeyManager.GlobalKeyboardEnabled)return;
                var containerKeys = _containerHotkeys = new HotkeyManager();
                // global hotkeys of the native containers: Ctrl+Alt+Shift+H = hide / show all, Ctrl+Alt+Shift+N = new container at the cursor (neither is a Windows default)
                containerKeys.RegisterCtrlAltShift(Keys.H, () => host.ToggleAll());
                containerKeys.RegisterCtrlAltShift(Keys.Space, host.TogglePeek);
                containerKeys.RegisterCtrlAltShift(Keys.N, () => host.NewContainerAtCursor());
                containerKeys.RegisterCtrl(Keys.Oemtilde, () => host.ShowSpotSearch());                              // Spot Search (Ctrl+`), as in the old engine
                containerKeys.RegisterCtrlAltShift(Keys.F, () => host.FocusNext());                                    // focus-container hotkey
                containerKeys.RegisterCtrlAltShift(Keys.OemCloseBrackets, () => host.CycleSnapshot(1));            // next / previous layout snapshot = profile hotkeys
                containerKeys.RegisterCtrlAltShift(Keys.OemOpenBrackets, () => host.CycleSnapshot(-1));
            }
            catch (Exception ex)
            {
                try { _containerHotkeys?.Dispose(); } catch { }
                _containerHotkeys = null;
                try { _nativeContainers?.Dispose(); } catch { }
                _nativeContainers = null;
                RotatingLogger.Write("native containers failed to start: " + ex.Message);
            }
        }

        private void StopNativeContainers()
        {
            try { _containerHotkeys?.Dispose(); }
            finally
            {
                _containerHotkeys = null;
                try { _nativeContainers?.Dispose(); }
                finally { _nativeContainers = null; AppActivity.RequestRefresh(); }
            }
        }

        private ContextMenuStrip? _pluginMenuHost;
        private int _pluginMenuIndex;
        private readonly List<ToolStripItem> _pluginMenuItems = new();

        private IReadOnlyList<(string PluginName, IReadOnlyList<PluginMenuItem> Items)>? _lastPluginMenuGroups;
        private string? _lastPluginMenuLanguage;

        // Menu Opening is a UI callback: never retry with Thread.Sleep or enumerate plugin code here.
        private void RebuildPluginMenu()
        {
            if (_pluginMenuHost == null) return;
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var groups = PluginHost.Instance.GetTrayMenuGroups();
                string language = LocalizationManager.CurrentLanguage;
                if (_lastPluginMenuGroups != null && language == _lastPluginMenuLanguage &&
                    _lastPluginMenuGroups.SequenceEqual(groups)) return;
                _lastPluginMenuGroups = null;
                foreach (var old in _pluginMenuItems) { _pluginMenuHost.Items.Remove(old); old.Dispose(); }
                _pluginMenuItems.Clear();
                int at = Math.Min(_pluginMenuIndex, _pluginMenuHost.Items.Count);
                if (groups.Count > 0)
                {
                    var sep = new ToolStripSeparator(); _pluginMenuHost.Items.Insert(at++, sep); _pluginMenuItems.Add(sep);
                    foreach (var (pluginName, items) in groups)
                    {
                        var sub = new ToolStripMenuItem(pluginName);
                        foreach (var pluginMenu in items)
                        {
                            if (pluginMenu.IsSeparator) { sub.DropDownItems.Add(new ToolStripSeparator()); continue; }
                            var invoke = pluginMenu.Invoke;
                            sub.DropDownItems.Add(language == "el" ? pluginMenu.TitleEl : pluginMenu.TitleEn, null,
                                (s, e) => { try { invoke(); } catch (Exception ex) { RotatingLogger.Write("Plugin menu item failed: " + ex.Message); } });
                        }
                        _pluginMenuHost.Items.Insert(at++, sub); _pluginMenuItems.Add(sub);
                    }
                }
                _lastPluginMenuGroups = groups;
                _lastPluginMenuLanguage = language;
            }
            catch (Exception ex) { RotatingLogger.Write("Tray plugin menu failed: " + ex.Message); }
            finally
            {
                if (elapsed.ElapsedMilliseconds > 100)
                    RotatingLogger.Write($"Tray plugin menu opening took {elapsed.ElapsedMilliseconds} ms");
            }
        }

        private ToolStripMenuItem? _pluginApprovalItem;

        /// <summary>Tray wording for a plugin safety hold (reasons of <see cref="PluginHost.CrawlerSafetyHoldReason"/>); null when nothing is held.</summary>
        internal static (string En, string El)? PluginHoldLabel(string? reason) => reason switch
        {
            "windows-review" => ("⚠ Windows update: review to resume all plugins…", "⚠ Ενημέρωση Windows: έλεγχος για να συνεχίσουν όλα τα plugins…"),
            "compatibility-restart" => ("⚠ Plugins paused — restart Opsis", "⚠ Plugins σε αναμονή — επανεκκινήστε το Opsis"),
            "safe-mode" => ("⚠ Plugins paused: Safe Mode", "⚠ Plugins σε αναμονή: ασφαλής λειτουργία"),
            _ => null
        };

        private void UpdatePluginApprovalItem()
        {
            if (_pluginApprovalItem == null) return;
            int n = PluginHost.Instance.PendingApprovals.Count;
            _pluginApprovalItem.Visible = n > 0;
            _pluginApprovalItem.Text = string.Format(OpsisStrings.T("ui.pending.plugins"), n);
        }

        // A few seconds after start-up (never while the tray / main window are being built): ask once about every plugin that waits for approval.
        private void SchedulePluginApproval()
        {
            if (PluginHost.Instance.PendingApprovals.Count == 0) return;
            if (_pluginApprovalTimer != null || System.Threading.Volatile.Read(ref _exitStarted) != 0) return;
            _pluginApprovalTimer = new System.Windows.Forms.Timer { Interval = 4000 };
            _pluginApprovalTimer.Tick += (_, _) =>
            {
                _pluginApprovalTimer?.Stop();
                _pluginApprovalTimer?.Dispose();
                _pluginApprovalTimer = null;
                if (System.Threading.Volatile.Read(ref _exitStarted) == 0) AskPluginApproval();
            };
            _pluginApprovalTimer.Start();
        }

        private void IsolateShellForUpdate()
        {
            if (_compatibilityIsolationComplete) return;
            _compatibilityIsolationApplied = true;
            bool failed = false;
            void Hold(Action action, string name)
            {
                if (_isolatedOwners.Contains(name)) return;
                if (CoreStartupScope.TryCleanup(name, action,
                    (owner, ex) => RotatingLogger.Write("Windows update isolation " + owner + ": " + ex.Message)))
                    _isolatedOwners.Add(name);
                else failed = true;
            }
            Hold(ReplacementTaskbar.Stop, "taskbar");
            Hold(ShellEngine.Suspend, "shell engine");
            Hold(DeskStripHostEngine.CloseForExitIfCreated, "desk strip");
            Hold(WindowRulesEngine.Instance.Stop, "window rules");
            Hold(AutoTileService.Stop, "auto tile");
            Hold(AutomationService.SuspendIfCreated, "profile automations");
            Hold(ZoneSnapEngine.Stop, "zone hooks");
            Hold(StopTaskbarWatcher, "appearance Explorer watcher");
            Hold(DesktopIconVisibilityEngine.Instance.Stop, "quick hide mouse hook");
            Hold(StopOptionalHotkeys, "optional hotkeys");
            Hold(_hotCorners.Stop, "hot corners");
            Hold(MotionDesk.UI.OpsisCursorFx.Stop, "cursor effects");
            Hold(() => MotionDesk.Appearance.AppearanceService.Instance.Stop(), "appearance");
            Hold(PluginHost.Instance.SuspendForCompatibility, "plugins");
            _compatibilityIsolationComplete = !failed;
            RotatingLogger.Write(failed
                ? "Windows update isolation incomplete; failed owners will be retried on the existing safety cadence."
                : "Windows update isolation applied. Preferences preserved; restart after explicit approval.");
        }

        private void AskPluginApproval()
        {
            if (WindowsUpdateGuard.RequiresReview || _compatibilityIsolationApplied) return;
            // a hidden top-most owner so the box is never lost behind other windows (it used to appear behind the desktop at login and was never answered)
            using var owner = new Form { TopMost = true, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, Opacity = 0, Size = new System.Drawing.Size(1, 1), StartPosition = FormStartPosition.CenterScreen };
            owner.Show();
            ReviewPendingPlugins(owner);
            UpdatePluginApprovalItem();
            _mainWindow?.RefreshPluginNavigation();
        }

        // Both About and the tray use the same permission-by-permission consent.
        internal static int ReviewPendingPlugins(IWin32Window owner, string? folder = null)
        {
            return PluginHost.Instance.ResolvePendingForFolder(req =>
            {
                if (MessageBox.Show(owner,
                string.Format(LocalizationManager.T("Plugin.TrustBody"), req.Name, req.Folder, req.Sha256.Substring(0, 16))
                + Environment.NewLine + Environment.NewLine
                + "Publisher / Εκδότης: " + req.Publisher
                + Environment.NewLine + "Signature / Υπογραφή: " + req.SignatureStatus
                + Environment.NewLine + "Requested capabilities / Δηλωμένες δυνατότητες: " + req.Capabilities
                + Environment.NewLine + Environment.NewLine
                + "⚠ In-process plugins are not sandboxed. / Τα DLL plugins εκτελούνται χωρίς sandbox.",
                LocalizationManager.T("Plugin.TrustTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
                foreach (string capability in req.RequestedCapabilities ?? Array.Empty<string>())
                {
                    if (MessageBox.Show(owner,
                        req.Name + ": " + capability + Environment.NewLine +
                        "Approve this declared capability? Denial keeps the entire plugin disabled. This is not an OS permission sandbox." + Environment.NewLine +
                        "Έγκριση δηλωμένης δυνατότητας; Η άρνηση εμποδίζει τη φόρτωση ολόκληρου του plugin. Δεν αποτελεί απομόνωση δικαιωμάτων Windows.",
                        LocalizationManager.T("Plugin.TrustTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
                }
                return true;
            }, folder);
        }

        // Reuse the existing tray cadence. A single cancellable network request
        // is admitted when due; failures have a monotonic 15-minute retry floor.
        private static void SampleEndurance()
        {
            try
            {
                using var process = System.Diagnostics.Process.GetCurrentProcess();
                RotatingLogger.Write($"Endurance: pid={process.Id} privateBytes={process.PrivateMemorySize64} workingSet={process.WorkingSet64} handles={process.HandleCount} threads={process.Threads.Count} managedBytes={GC.GetTotalMemory(false)}");
            }
            catch (Exception ex) { RotatingLogger.Write("Endurance sample unavailable: " + ex.GetType().Name); }
        }

        private bool ReleaseNotificationsAllowed() =>
            !_containersOnly && !SafeModeService.IsSafeMode && !WindowsUpdateGuard.RequiresReview &&
            !WindowsUpdateGuard.RuntimeHold && System.Threading.Volatile.Read(ref _exitStarted) == 0 &&
            Environment.GetEnvironmentVariable("OPSIS_E2E") != "1" && AppSettings.Peek().UpdateCheckEnabled;

        private async void CheckReleaseNotifications()
        {
            if (!ReleaseNotificationsAllowed())
            {
                _pendingReleaseNotification = null;
                return;
            }
            if (_releaseCheckCancellation != null || Environment.TickCount64 < _nextReleaseProbe ||
                MonitorTopologyService.IsPresentationDisplay()) return;
            _nextReleaseProbe = Environment.TickCount64 + ExperienceSafetyIntervalMs;
            using var cancellation = new System.Threading.CancellationTokenSource();
            _releaseCheckCancellation = cancellation;
            try
            {
                // A successfully fetched release can be temporarily refused by
                // the presentation boundary. Keep it until the existing
                // check interval expires; do not make a new request per retry.
                if (_pendingReleaseNotification != null && Environment.TickCount64 >= _pendingReleaseExpiresAt)
                    _pendingReleaseNotification = null;
                if (_pendingReleaseNotification == null)
                {
                    var found = await UpdateCheckService.CheckIfDueAsync(cancellation.Token);
                    if (cancellation.IsCancellationRequested || !ReleaseNotificationsAllowed()) return;
                    _pendingReleaseNotification = found;
                    _pendingReleaseExpiresAt = Environment.TickCount64 + (long)UpdateCheckService.AutoCheckInterval.TotalMilliseconds;
                }
                if (_pendingReleaseNotification is not { } update) return;
                if (!ReleaseNotificationsAllowed() || cancellation.IsCancellationRequested)
                {
                    _pendingReleaseNotification = null;
                    return;
                }
                var settings = AppSettings.Load();
                if (!settings.UpdateCheckEnabled ||
                    !UpdateCheckService.ShouldNotifyRelease(UpdateCheckService.CurrentVersion, update.Version,
                        settings.LastNotifiedUpdateTag, _lastAcceptedRelease))
                {
                    _pendingReleaseNotification = null;
                    return;
                }
                if (!ShowPrivateBalloon(5000, "OPSIS",
                    string.Format(LocalizationManager.T("About.UpdateNewer"), update.Version), ToolTipIcon.Info))
                    return;

                // Only an accepted submission consumes this event. Retain the
                // in-memory version even if settings persistence later fails.
                _lastAcceptedRelease = update.Version;
                _pendingReleaseNotification = null;
                AppSettings.Update(s =>
                {
                    if (UpdateCheckService.ShouldNotifyRelease(UpdateCheckService.CurrentVersion,
                        update.Version, s.LastNotifiedUpdateTag))
                        s.LastNotifiedUpdateTag = update.Tag;
                });
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex) { RotatingLogger.Write("Release notification: " + ex.GetType().Name); }
            finally { _releaseCheckCancellation = null; }
        }

        // Privacy boundary for our own Windows toast/balloon messages. Windows and
        // third-party application notifications are outside Opsis' control.
        // True is accepted submission, not proof of on-screen display.
        private bool ShowPrivateBalloon(int timeout, string title, string message, ToolTipIcon icon)
        {
            if (System.Threading.Volatile.Read(ref _exitStarted) != 0 ||
                MonitorTopologyService.IsPresentationDisplay() || !_trayIcon.Visible) return false;
            _trayIcon.ShowBalloonTip(timeout, title, message, icon);
            return true;
        }

        private void ShowMainWindow(string? page = null)
        {
            if (System.Threading.Volatile.Read(ref _exitStarted) != 0) return;
            if (_mainWindow == null || _mainWindow.IsDisposed)
            {
                _mainWindow = new MainWindow(hostedByTray: true);
                _mainWindow.FormClosed += (s, e) => _mainWindow = null;
                _mainWindow.Show();
            }
            else
            {
                if (_mainWindow.WindowState == FormWindowState.Minimized)
                    _mainWindow.WindowState = FormWindowState.Normal;

                _mainWindow.Show();
                _mainWindow.BringToFront();
                _mainWindow.Activate();
            }

            if (page != null) _mainWindow.NavigateTo(page);
        }

        // "Auto-detect failure" για το MD roadmap item "lock screen matches wallpaper, με
        // self-heal": ΧΩΡΙΣ Scheduled Task (ρητή απόφαση του χρήστη — ένα scheduled task που
        // ξανατρέχει με highest privileges σε κάθε logon μοιάζει με τεχνική persistence που
        // χρησιμοποιεί και malware). Αντ' αυτού, σε κάθε κανονική εκκίνηση του Opsis με τα Windows,
        // αν η ρύθμιση είναι ενεργή αλλά το πραγματικό registry key δεν ταιριάζει πλέον με το
        // αναμενόμενο αρχείο (π.χ. το επανέφερε ένα Windows update ή το άλλαξε ο χρήστης από το
        // Settings app), ρωτάμε με pop-up αν θέλει να το ξαναενεργοποιήσει — ποτέ σιωπηλή επανα-ανύψωση.
        private async void CheckLockScreenFollowsWallpaper()
        {
            var settings = AppSettings.Load();
            if (!settings.LockScreenFollowsWallpaper || string.IsNullOrEmpty(settings.LockScreenSnapshotPath)) return;
            if (LockScreenEngine.MatchesExpected(settings.LockScreenSnapshotPath)) return;
            if (!File.Exists(settings.LockScreenSnapshotPath)) return;

            var choice = MessageBox.Show(
                LocalizationManager.T("Dialog.LockScreenDriftedBody"),
                LocalizationManager.T("Dialog.LockScreenDriftedTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (choice != DialogResult.Yes)
            {
                settings.LockScreenFollowsWallpaper = false;
                settings.Save();
                return;
            }

            string error = string.Empty;
            string path = settings.LockScreenSnapshotPath;
            bool ok = await Task.Run(() => LockScreenEngine.TrySetLockScreenImageElevated(path, out error));
            if (!ok && error != "cancelled")
            {
                // Μη κρίσιμο αν αποτύχει ξανά — ο χρήστης το είδε ήδη και το ενέκρινε, απλά δεν
                // ξαναενοχλούμε σε αυτή τη συνεδρία.
            }
        }

        private void ApplyProfile(string name)
        {
            WorkspaceProfileService.Load(name);
            ShowPrivateBalloon(1500, "Opsis", string.Format(LocalizationManager.T("Tray.ProfileAppliedFormat"), name), ToolTipIcon.Info);
        }

        private void OnWallpaperStateChanged()
        {
            _wallpaperEnabled = WallpaperHostEngine.Instance.IsEnabled;
            _wallpaperToggleItem.Checked = _wallpaperEnabled;
        }

        private void ToggleWallpaper()
        {
            _wallpaperEnabled = !WallpaperHostEngine.Instance.IsEnabled;
            _wallpaperToggleItem.Checked = _wallpaperEnabled;

            if (_wallpaperEnabled)
                WallpaperHostEngine.Instance.Enable();
            else
                WallpaperHostEngine.Instance.Disable();
        }

        private void ChooseWallpaperVideo()
        {
            using var dialog = new OpenFileDialog
            {
                Filter = LocalizationManager.T("Filter.Video") + "|" + LocalizationManager.T("Filter.AllFiles"),
                Title = LocalizationManager.T("Wallpaper.AddVideoTitleTray"),
                Multiselect = true
            };

            if (dialog.ShowDialog() == DialogResult.OK)
                _ = AddVideosAsync(dialog.FileNames);
        }

        // Τα .wmv μετατρέπονται αυτόματα σε .webm μέσω FFmpeg (WmvConversionService) πριν
        // προστεθούν — ο ενσωματωμένος player (WebView2/Chromium) δεν έχει decoder για τον παλιό
        // codec WMV3/VC-1. Βλ. αναλυτικό σχόλιο στο WmvConversionService.
        private async Task AddVideosAsync(string[] fileNames)
        {
            var wmvFiles = fileNames.Where(f => string.Equals(Path.GetExtension(f), ".wmv", StringComparison.OrdinalIgnoreCase)).ToArray();
            var finalPaths = fileNames.Except(wmvFiles).ToList();

            if (wmvFiles.Length > 0)
            {
                if (!WmvConversionService.IsFfmpegAvailable)
                {
WmvConversionService.PromptInstallFfmpeg(wmvFiles.Length);
                }
                else
                {
                    foreach (var wmv in wmvFiles)
                    {
                        string? webm = await WmvConversionService.ConvertToWebmAsync(wmv);
                        if (webm != null) finalPaths.Add(webm);
                    }
                }
            }

            if (finalPaths.Count == 0) return;
            var settings = WallpaperSettings.Load();
            settings.AddVideoFiles(finalPaths.ToArray());
            settings.Mode = "Video";
            settings.Save();
            if (!_wallpaperEnabled) ToggleWallpaper();
            WallpaperHostEngine.Instance.Enable();
            // Βλ. αναλυτικό σχόλιο στο MainWindow.AddWallpaperVideosAsync — χωρίς αυτό, ένα ήδη
            // ανοιχτό wallpaper window δεν μαθαίνει ποτέ ότι το Mode/playlist άλλαξε.
            _ = WallpaperHostEngine.Instance.RefreshAllAsync();
        }

        private System.Windows.Forms.Timer? _alertTimer;
        private int _cpuHighTicks, _ramHighTicks;
        private DateTime _lastAlertUtc = DateTime.MinValue;

        // Called every 5 s: CPU or memory >= 90% for 12 consecutive ticks (one minute) -> one tray balloon, then a 10-minute pause
        internal static (bool DockRestore, bool UsageAlerts) SelectOptionalServices(AppSettings settings, bool safeMode) =>
            SelectOptionalServices(settings, safeMode, RuntimeSessionPolicy.Allowed);

        internal static (bool DockRestore, bool UsageAlerts) SelectOptionalServices(AppSettings settings, bool safeMode,
            SessionBackgroundService allowed) =>
            (RuntimeSessionPolicy.Allows(allowed, SessionBackgroundService.DockRestore, settings.RestoreWindowsAfterDocking, safeMode),
             RuntimeSessionPolicy.Allows(allowed, SessionBackgroundService.UsageAlerts, settings.UsageAlertsEnabled, safeMode));

        private ToolStripMenuItem BuildSessionBackgroundMenu()
        {
            string T(string en, string el) => MainWindow.StudioText(en, el);
            var menu = new ToolStripMenuItem(T("Background services · this session", "Υπηρεσίες παρασκηνίου · αυτή η συνεδρία"));
            var hint = new ToolStripMenuItem(T("Allow only if enabled in saved settings", "Επιτρέπονται μόνο αν είναι ενεργές στις ρυθμίσεις")) { Enabled = false };
            menu.DropDownItems.Add(hint);
            var entries = new (SessionBackgroundService Flag, string Title, Func<AppSettings, bool> Saved)[]
            {
                (SessionBackgroundService.DockRestore, T("Restore windows after docking", "Επαναφορά παραθύρων μετά από σύνδεση οθόνης"), s => s.RestoreWindowsAfterDocking),
                (SessionBackgroundService.UsageAlerts, T("CPU/RAM alerts", "Ειδοποιήσεις CPU/RAM"), s => s.UsageAlertsEnabled),
                (SessionBackgroundService.DiscordPresence, T("Discord presence", "Παρουσία Discord"), s => s.DiscordPresenceEnabled),
                (SessionBackgroundService.ScheduledAutomations, T("Automations (scheduled and profile rules)", "Αυτοματισμοί (χρονοπρόγραμμα και κανόνες προφίλ)"), s => s.OpsisAutomationsEnabled || AutomationService.HasEnabledRules),
                (SessionBackgroundService.PeriodicWallpaperAccent, T("Periodic wallpaper accent", "Περιοδική ανανέωση χρώματος φόντου"), s => s.WallpaperAccentEnabled)
            };
            var items = new List<(ToolStripMenuItem Item, SessionBackgroundService Flag, Func<AppSettings, bool> Saved)>();
            foreach (var entry in entries)
            {
                var item = new ToolStripMenuItem(entry.Title);
                item.Click += (_, _) =>
                {
                    if (SafeModeService.IsSafeMode || System.Threading.Volatile.Read(ref _exitStarted) != 0) return;
                    ToggleSessionService(entry.Flag);
                };
                items.Add((item, entry.Flag, entry.Saved));
                menu.DropDownItems.Add(item);
            }
            menu.DropDownItems.Add(new ToolStripSeparator());
            var allow = new ToolStripMenuItem(T("Use saved selections", "Χρήση αποθηκευμένων επιλογών"));
            var pause = new ToolStripMenuItem(T("Suspend these five services", "Αναστολή αυτών των πέντε υπηρεσιών"));
            void Change(SessionBackgroundService mask)
            {
                if (SafeModeService.IsSafeMode || System.Threading.Volatile.Read(ref _exitStarted) != 0) return;
                ApplySessionMask(mask);
            }
            allow.Click += (_, _) => Change(RuntimeSessionPolicy.ReplaceBackground(RuntimeSessionPolicy.Allowed, true));
            pause.Click += (_, _) => Change(RuntimeSessionPolicy.ReplaceBackground(RuntimeSessionPolicy.Allowed, false));
            menu.DropDownItems.Add(allow); menu.DropDownItems.Add(pause);
            menu.DropDownOpening += (_, _) =>
            {
                var s = AppSettings.Peek();
                bool safe = SafeModeService.IsSafeMode;
                var mask = RuntimeSessionPolicy.Allowed;
                foreach (var (item, flag, saved) in items)
                {
                    item.Checked = (mask & flag) != 0;
                    item.Enabled = !safe;
                    item.ToolTipText = safe ? T("Safe mode", "Ασφαλής λειτουργία") :
                        !saved(s) ? T("Off in saved settings", "Ανενεργή στις αποθηκευμένες ρυθμίσεις") :
                        (mask & flag) == 0 ? T("Suspended for this session", "Σε αναστολή για αυτή τη συνεδρία") :
                        T("Allowed for this session; other safety checks still apply", "Επιτρέπεται στη συνεδρία· ισχύουν οι έλεγχοι ασφαλείας");
                }
                bool retry = (_pendingSessionReconcile & SessionBackgroundService.Background) != 0;
                allow.Enabled = !safe && (retry || (mask & SessionBackgroundService.Background) != SessionBackgroundService.Background);
                pause.Enabled = !safe && (retry || (mask & SessionBackgroundService.Background) != SessionBackgroundService.None);
            };
            return menu;
        }

        // A temporary preset uses the existing admission mask and existing owners.
        // Never overwrite persistent feature choices or container layout.
        private SessionBackgroundService? _beforeReducedSession;

        // Failed owners must be retried even when the requested mask is unchanged.
        private SessionBackgroundService _pendingSessionReconcile;
        private void ToggleSessionService(SessionBackgroundService flag) =>
            ApplySessionMask(RuntimeSessionPolicy.ToggleSelection(RuntimeSessionPolicy.Allowed, flag));

        private void ApplySessionMask(SessionBackgroundService desired, bool failOnError = false)
        {
            if (SafeModeService.IsSafeMode || System.Threading.Volatile.Read(ref _exitStarted) != 0) return;
            desired = RuntimeSessionPolicy.Normalize(desired);
            var changed = RuntimeSessionPolicy.ReconcileMask(RuntimeSessionPolicy.Allowed, desired, _pendingSessionReconcile);
            if (changed == SessionBackgroundService.None) return;
            RuntimeSessionPolicy.SetAllowed(desired);
            _pendingSessionReconcile = SessionBackgroundService.None;
            // Existing tray remains the sole owner of these runtime services.
            var batch = new CoreReconcileBatch((int)changed);
            void Apply(SessionBackgroundService flag, Action reconcile)
            {
                batch.Apply((int)flag, flag.ToString(), reconcile, ex =>
                    RotatingLogger.Write("Session preset " + flag + ": " + ex.Message));
                _pendingSessionReconcile |= (SessionBackgroundService)batch.FailedMask;
            }
            bool held = _compatibilityIsolationApplied || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold;
            Apply(SessionBackgroundService.DesktopToolbar, DesktopToolbar.RefreshSettings);
            Apply(SessionBackgroundService.VirtualWorkspaceWallpaper, VirtualWorkspaces.ReconcileSession);
            Apply(SessionBackgroundService.AnimatedWallpaper, WallpaperHostEngine.ReconcileSessionIfCreated);
            Apply(SessionBackgroundService.IndependentWeatherOverlay, WallpaperHostEngine.ReconcileIndependentOverlayIfCreated);
            Apply(SessionBackgroundService.DeskStrip | SessionBackgroundService.ReplacementTaskbar, () =>
            {
                // Yield first, then reconcile the dock and re-admit the overlay
                // with updated reservations. Both existing owners retry together.
                ReplacementTaskbar.Stop();
                DeskStripHostEngine.ReconcileSessionIfCreated();
                ReplacementTaskbar.RefreshSettings();
            });
            Apply(SessionBackgroundService.Widgets, WidgetHostEngine.ReconcileSessionIfCreated);
            Apply(SessionBackgroundService.MusicVisualizer, StudioMusic.ReconcileSession);
            Apply(SessionBackgroundService.AppearanceAutomatic, () =>
            {
                var svc = MotionDesk.Appearance.AppearanceService.Instance;
                if (svc.Started) svc.SetSessionAllowed(!held && RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AppearanceAutomatic));
                ReconcileTaskbarWatcher();
            });
            Apply(SessionBackgroundService.AutoTile, AutoTileService.RefreshSettings);
            Apply(SessionBackgroundService.AdaptiveSampling, PerformanceGovernor.ReconcileSession);

            Apply(SessionBackgroundService.ZoneSnap, () =>
            {
                if (!held && RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.ZoneSnap)) ZoneSnapEngine.Start();
                else ZoneSnapEngine.Stop();
            });
            Apply(SessionBackgroundService.HotCorners | SessionBackgroundService.WindowRules |
                SessionBackgroundService.CursorEffects | SessionBackgroundService.DesktopHotkeys |
                SessionBackgroundService.AutoTile | SessionBackgroundService.QuickHideMouseHook, () => ReconcileDesktopServicesCore(true));
            Apply(SessionBackgroundService.Background, () => RefreshSessionBackgroundServicesCore(true));
            // Follow-up failures must remain retryable even for a same-mask
            // request; do not silently lose them after publishing admission.
            Apply(changed, RefreshExperienceCadence);
            Apply(changed, AppActivity.RequestRefresh);
            var failures = batch.Failures;
            if (failures.Count > 0 && failOnError)
                throw new InvalidOperationException("Session reconciliation failed: " + string.Join(", ", failures));
            if (failures.Count > 0)
                MessageBox.Show(MainWindow.StudioText("Some services could not reconcile; restart may be required: ",
                    "Ορισμένες υπηρεσίες δεν μπόρεσαν να αλλάξουν κατάσταση· ίσως απαιτείται επανεκκίνηση: ")
                    + string.Join(", ", failures), "OPSIS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private ToolStripMenuItem BuildSessionDesktopMenu()
        {
            string T(string en, string el) => MainWindow.StudioText(en, el);
            var menu = new ToolStripMenuItem(T("Desktop services · this session", "Υπηρεσίες επιφάνειας εργασίας · αυτή η συνεδρία"));
            var reduced = new ToolStripMenuItem(T("Suspend 22 optional service groups", "Αναστολή 22 προαιρετικών ομάδων υπηρεσιών"));
            var restore = new ToolStripMenuItem(T("Restore previous session selections", "Επαναφορά προηγούμενων επιλογών συνεδρίας"));
            var full = new ToolStripMenuItem(T("Allow all saved selections", "Επιτρέπονται όλες οι αποθηκευμένες επιλογές"));
            reduced.ToolTipText = T("Keeps containers, recovery UI, plugins and other ungated services unchanged. Not an isolated containers-only mode.",
                "Διατηρεί containers, ανάκτηση, plugins και άλλες μη ελεγχόμενες υπηρεσίες. Δεν είναι αποκλειστική λειτουργία containers.");
            var preserved = new ToolStripMenuItem(T("Last Session preserved (reduced startup)", "Η τελευταία συνεδρία διατηρείται (μειωμένη εκκίνηση)"))
            { Enabled = false, Visible = false, ToolTipText = T("Automatic workspace restore/save is skipped for this session. Named profiles remain available.",
                "Η αυτόματη επαναφορά/αποθήκευση χώρου παραλείπεται. Τα ονομαστικά προφίλ παραμένουν διαθέσιμα.") };
            menu.DropDownItems.Add(preserved);
            menu.DropDownOpening += (_, _) => preserved.Visible = WorkspaceProfileService.PreservesLastSession;
            reduced.Click += (_, _) =>
            {
                if (SafeModeService.IsSafeMode || (RuntimeSessionPolicy.Allowed == SessionBackgroundService.None && _pendingSessionReconcile == SessionBackgroundService.None)) return;
                if (RuntimeSessionPolicy.Allowed != SessionBackgroundService.None) _beforeReducedSession ??= RuntimeSessionPolicy.Allowed;
                ApplySessionMask(SessionBackgroundService.None);
            };
            restore.Click += (_, _) =>
            {
                if (_beforeReducedSession is not { } previous || SafeModeService.IsSafeMode) return;
                ApplySessionMask(previous);
                if (_pendingSessionReconcile == SessionBackgroundService.None) _beforeReducedSession = null;
            };
            full.Click += (_, _) =>
            {
                if (SafeModeService.IsSafeMode) return;
                ApplySessionMask(SessionBackgroundService.All);
                if (_pendingSessionReconcile == SessionBackgroundService.None) _beforeReducedSession = null;
            };
            menu.DropDownItems.Add(reduced);
            menu.DropDownItems.Add(restore);
            menu.DropDownItems.Add(full);
            menu.DropDownItems.Add(new ToolStripSeparator());
            var weatherOverlay = new ToolStripMenuItem(T("Allow independent weather/clock overlay", "Επιτρέπεται ανεξάρτητο overlay καιρού/ρολογιού"));
            weatherOverlay.Click += (_, _) => ToggleSessionService(SessionBackgroundService.IndependentWeatherOverlay);
            menu.DropDownItems.Add(weatherOverlay);
            var toolbar = new ToolStripMenuItem(T("Allow desktop toolbar", "Επιτρέπεται η γραμμή εργαλείων επιφάνειας εργασίας"));
            var workspaces = new ToolStripMenuItem(T("Allow automatic virtual desktop wallpapers", "Αυτόματα φόντα εικονικών επιφανειών εργασίας"));
            toolbar.Click += (_, _) => ToggleSessionService(SessionBackgroundService.DesktopToolbar);
            workspaces.Click += (_, _) => ToggleSessionService(SessionBackgroundService.VirtualWorkspaceWallpaper);
            menu.DropDownItems.Add(toolbar);
            menu.DropDownItems.Add(workspaces);
            var wallpaper = new ToolStripMenuItem(T("Allow animated wallpaper (keep independent overlays)", "Κινούμενο φόντο (διατήρηση ανεξάρτητων overlays)"));
            var dock = new ToolStripMenuItem(T("Allow DeskStrip", "Επιτρέπεται το DeskStrip"));
            var widgets = new ToolStripMenuItem(T("Allow widgets (retain layout)", "Επιτρέπονται τα widgets (διατήρηση διάταξης)"));
            var music = new ToolStripMenuItem(T("Allow music visualizer", "Επιτρέπεται το μουσικό visualizer"));
            var appearance = new ToolStripMenuItem(T("Allow automatic appearance and live effects", "Αυτόματη εμφάνιση και ζωντανά εφέ"));
            var autoTile = new ToolStripMenuItem(T("Allow automatic window tiling", "Αυτόματη διάταξη παραθύρων"));
            var adaptive = new ToolStripMenuItem(T("Allow adaptive performance sampling", "Δειγματοληψία προσαρμοστικής απόδοσης"));
            var taskbar = new ToolStripMenuItem(T("Allow Opsis replacement taskbar", "Επιτρέπεται η taskbar του Opsis"));
            var zones = new ToolStripMenuItem(T("Allow automatic zone snapping", "Επιτρέπεται η αυτόματη προσκόλληση σε ζώνες"));
            var shellOptions = new[] {
                (SessionBackgroundService.HotCorners, new ToolStripMenuItem(T("Allow hot corners", "Επιτρέπονται οι ενεργές γωνίες"))),
                (SessionBackgroundService.WindowRules, new ToolStripMenuItem(T("Allow window rules", "Επιτρέπονται οι κανόνες παραθύρων"))),
                (SessionBackgroundService.CursorEffects, new ToolStripMenuItem(T("Allow cursor effects", "Επιτρέπονται τα εφέ δείκτη"))),
                (SessionBackgroundService.DesktopHotkeys, new ToolStripMenuItem(T("Allow DeskFlip (in-app only)", "Επιτρέπεται το DeskFlip (εντός εφαρμογής)"))),
                (SessionBackgroundService.QuickHideMouseHook, new ToolStripMenuItem(T("Allow desktop double-click Quick Hide", "Επιτρέπεται η απόκρυψη με διπλό κλικ στην επιφάνεια")))
            };
            wallpaper.Click += (_, _) => ToggleSessionService(SessionBackgroundService.AnimatedWallpaper);
            dock.Click += (_, _) => ToggleSessionService(SessionBackgroundService.DeskStrip);
            widgets.Click += (_, _) => ToggleSessionService(SessionBackgroundService.Widgets);
            music.Click += (_, _) => ToggleSessionService(SessionBackgroundService.MusicVisualizer);
            appearance.Click += (_, _) =>
            {
                if (WindowsUpdateGuard.RequiresReview || _compatibilityIsolationApplied) return;
                ToggleSessionService(SessionBackgroundService.AppearanceAutomatic);
            };
            autoTile.Click += (_, _) =>
            {
                if (WindowsUpdateGuard.RequiresReview || _compatibilityIsolationApplied) return;
                ToggleSessionService(SessionBackgroundService.AutoTile);
            };
            adaptive.Click += (_, _) => ToggleSessionService(SessionBackgroundService.AdaptiveSampling);
            menu.DropDownItems.Add(wallpaper); menu.DropDownItems.Add(dock); menu.DropDownItems.Add(widgets); menu.DropDownItems.Add(music); menu.DropDownItems.Add(appearance);
            taskbar.Click += (_, _) =>
            {
                if (WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold || _compatibilityIsolationApplied) return;
                ToggleSessionService(SessionBackgroundService.ReplacementTaskbar);
            };
            zones.Click += (_, _) =>
            {
                if (WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold || _compatibilityIsolationApplied) return;
                ToggleSessionService(SessionBackgroundService.ZoneSnap);
            };
            menu.DropDownItems.Add(autoTile); menu.DropDownItems.Add(adaptive); menu.DropDownItems.Add(taskbar); menu.DropDownItems.Add(zones);
            foreach (var (flag, item) in shellOptions)
            {
                item.Click += (_, _) => { if (!WindowsUpdateGuard.RequiresReview && !WindowsUpdateGuard.RuntimeHold && !_compatibilityIsolationApplied) ToggleSessionService(flag); };
                menu.DropDownItems.Add(item);
            }
            var retryPending = new ToolStripMenuItem(T("Retry pending service transitions", "Επανάληψη εκκρεμών μεταβάσεων υπηρεσιών"));
            retryPending.Click += (_, _) => ApplySessionMask(RuntimeSessionPolicy.Allowed);
            menu.DropDownItems.Add(retryPending);
            menu.DropDownOpening += (_, _) =>
            {
                bool presetAllowed = !SafeModeService.IsSafeMode && System.Threading.Volatile.Read(ref _exitStarted) == 0;
                bool retry = _pendingSessionReconcile != SessionBackgroundService.None;
                retryPending.Enabled = presetAllowed && retry;
                reduced.Enabled = presetAllowed && (retry || RuntimeSessionPolicy.Allowed != SessionBackgroundService.None);
                restore.Enabled = presetAllowed && _beforeReducedSession.HasValue;
                full.Enabled = presetAllowed && (retry || RuntimeSessionPolicy.Allowed != SessionBackgroundService.All);
                weatherOverlay.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.IndependentWeatherOverlay);
                weatherOverlay.Enabled = presetAllowed;
                toolbar.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.DesktopToolbar);
                workspaces.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.VirtualWorkspaceWallpaper);
                toolbar.Enabled = workspaces.Enabled = presetAllowed;
                wallpaper.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AnimatedWallpaper);
                dock.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.DeskStrip);
                widgets.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.Widgets);
                music.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.MusicVisualizer);
                appearance.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AppearanceAutomatic) && !MotionDesk.Appearance.AppearanceService.Instance.AutomaticSessionSuspended;
                appearance.Enabled = !SafeModeService.IsSafeMode && !WindowsUpdateGuard.RequiresReview && !_compatibilityIsolationApplied && MotionDesk.Appearance.AppearanceService.Instance.Started && MotionDesk.Appearance.AppearanceService.Instance.EngineActive;
                autoTile.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AutoTile);
                autoTile.Enabled = !SafeModeService.IsSafeMode && !WindowsUpdateGuard.RequiresReview && !_compatibilityIsolationApplied;
                adaptive.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AdaptiveSampling);
                adaptive.Enabled = !SafeModeService.IsSafeMode;
                taskbar.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.ReplacementTaskbar);
                taskbar.Enabled = !SafeModeService.IsSafeMode && !WindowsUpdateGuard.RequiresReview && !WindowsUpdateGuard.RuntimeHold && !_compatibilityIsolationApplied;
                zones.Checked = RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.ZoneSnap);
                zones.Enabled = !SafeModeService.IsSafeMode && !WindowsUpdateGuard.RequiresReview && !WindowsUpdateGuard.RuntimeHold && !_compatibilityIsolationApplied;
                foreach (var (flag, item) in shellOptions)
                { item.Checked = RuntimeSessionPolicy.IsPermitted(flag); item.Enabled = zones.Enabled; }
                wallpaper.Enabled = dock.Enabled = widgets.Enabled = music.Enabled = !SafeModeService.IsSafeMode;
            };
            return menu;
        }

        private void QueueOptionalRefresh() =>
            _optionalRefreshSignal.Request(_exitUi,
                () => System.Threading.Volatile.Read(ref _exitStarted) == 0,
                RefreshOptionalServices, ex => System.Diagnostics.Debug.WriteLine(ex));

        private void StopOptionalHotkeys()
        {
            var keys = _optionalHotkeys;
            _optionalHotkeys = null;
            CompleteCleanupSteps(() => keys?.Dispose(), DeskFlipEngine.RestoreWindowsShortcuts, DeskFlipEngine.CloseOverlay);
        }

        internal static void CompleteCleanupSteps(params Action[] steps)
        {
            var failures = new List<Exception>();
            foreach (var step in steps)
            {
                try { step(); } catch (Exception ex) { failures.Add(ex); }
            }
            if (failures.Count > 0) throw new AggregateException("Cleanup steps failed.", failures);
        }

        private void ReconcileDesktopServices() => ReconcileDesktopServicesCore(false);

        private void ReconcileDesktopServicesCore(bool reportFailures)
        {
            if (!_desktopServicesReady || System.Threading.Volatile.Read(ref _exitStarted) != 0) return;
            bool held = _compatibilityIsolationApplied || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold;
            var failures = new List<Exception>();
            void Apply(Action action, string name)
            {
                try { action(); }
                catch (Exception ex) { failures.Add(ex); RotatingLogger.Write("Desktop service " + name + ": " + ex.Message); }
            }
            void Report()
            {
                if (reportFailures && failures.Count > 0) throw new AggregateException("Desktop service reconciliation failed.", failures);
            }
            if (held || SafeModeService.IsSafeMode)
            {
                Apply(_hotCorners.Stop, "hot corners");
                Apply(WindowRulesEngine.Instance.Stop, "window rules");
                Apply(MotionDesk.UI.OpsisCursorFx.Stop, "cursor effects");
                Apply(StopOptionalHotkeys, "hotkeys");
                Apply(DesktopIconVisibilityEngine.Instance.Stop, "quick hide mouse hook");
                Report();
                return;
            }
            Apply(_hotCorners.ReconcileSession, "hot corners");
            Apply(DesktopIconVisibilityEngine.Instance.ReconcileSession, "quick hide mouse hook");
            Apply(WindowRulesEngine.Instance.ReconcileSession, "window rules");
            Apply(MotionDesk.UI.OpsisCursorFx.ReconcileSession, "cursor effects");
            Apply(() =>
            {
                if (!RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.DesktopHotkeys)) { StopOptionalHotkeys(); return; }
                DeskFlipEngine.ReconcileAltTab();
                DeskFlipEngine.ReconcileWinTab();
                if (!HotkeyManager.GlobalKeyboardEnabled)
                {
                    if (_optionalHotkeys != null) StopOptionalHotkeys();
                    return;
                }
                if (_optionalHotkeys != null) return;
                var keys = new HotkeyManager();
                try
                {
                    MainWindow.RegisterOptionalDesktopHotkeys(keys, () => { if (_mainWindow is { IsDisposed: false } window) window.ToggleGamingMode(); else MainWindow.ToggleGamingWithoutWindow(); });
                    keys.RegisterCtrlAlt('F', () => DeskFlipEngine.Show());
                    // Ctrl+Alt+Shift+F belongs to Native Containers.
                    keys.RegisterCtrlAltShift(DeskFlipEngine.ReverseShortcutKey, DeskFlipEngine.ShowReverse);
                    keys.RegisterCtrlAltShift(Keys.K, DesktopLauncher.Open);
                    _optionalHotkeys = keys;
                }
                catch { keys.Dispose(); throw; }
            }, "hotkeys");
            Report();
        }

        internal static bool NeedsTaskbarWatcher(bool permitted, bool compatibilityHeld, bool exiting) =>
            permitted && !compatibilityHeld && !exiting;

        private void OnTaskbarExplorerRestarted()
        {
            if (!NeedsTaskbarWatcher(RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AppearanceAutomatic),
                _compatibilityIsolationApplied || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold,
                System.Threading.Volatile.Read(ref _exitStarted) != 0)) return;
            try { GlassBlur.SetTaskbarTranslucency(WindowsSystemSettings.GetTransparencyEffectsEnabled()); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }

        private void StopTaskbarWatcher()
        {
            var watcher = _taskbarWatcher;
            if (watcher == null) return;
            watcher.ExplorerRestarted -= OnTaskbarExplorerRestarted;
            watcher.Dispose();
            _taskbarWatcher = null;
        }

        private void ReconcileTaskbarWatcher()
        {
            bool desired = NeedsTaskbarWatcher(RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AppearanceAutomatic),
                _compatibilityIsolationApplied || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold,
                System.Threading.Volatile.Read(ref _exitStarted) != 0);
            if (!desired) { StopTaskbarWatcher(); return; }
            if (_taskbarWatcher != null) return;
            var watcher = new ExplorerRestartWatcher();
            watcher.ExplorerRestarted += OnTaskbarExplorerRestarted;
            _taskbarWatcher = watcher;
        }

        private void RefreshOptionalServices()
        {
            if (RuntimeSessionPolicy.IsTerminating) return;
            ReconcileDesktopServices();
            RefreshSessionBackgroundServices();
            BackdropContrast.Refresh();
            WallpaperHostEngine.RefreshOptionalIfCreated();
            RefreshDesktopMenuPipe();
            PluginHost.Instance.HoldIfGloballyDisabled();
            AppActivity.RequestRefresh();
        }

        private void RefreshSessionBackgroundServices() => RefreshSessionBackgroundServicesCore(false);

        private void RefreshSessionBackgroundServicesCore(bool reportFailures)
        {
            var failures = new List<Exception>();
            void Apply(Action action)
            {
                try { action(); }
                catch (Exception ex) { failures.Add(ex); RotatingLogger.Write("Background reconciliation: " + ex.Message); }
            }
            var desired = SelectOptionalServices(AppSettings.Peek(), SafeModeService.IsSafeMode);
            try
            {
                if (desired.DockRestore) _dockRestorer ??= new DockWindowRestorer();
                else { _dockRestorer?.Dispose(); _dockRestorer = null; }
            }
            catch (Exception ex) { failures.Add(ex); RotatingLogger.Write("Dock restoration reconciliation: " + ex.Message); }
            try
            {
                if (desired.UsageAlerts && _alertTimer == null)
                {
                    var timer = new System.Windows.Forms.Timer { Interval = 5000 };
                    try
                    {
                        timer.Tick += (_, _) => UsageAlertTick();
                        timer.Start();
                        _alertTimer = timer;
                    }
                    catch { timer.Dispose(); throw; }
                }
                else if (!desired.UsageAlerts && _alertTimer != null)
                {
                    _alertTimer.Dispose(); _alertTimer = null;
                    _cpuHighTicks = _ramHighTicks = 0;
                }
            }
            catch (Exception ex) { failures.Add(ex); RotatingLogger.Write("Usage alerts reconciliation: " + ex.Message); }
            Apply(() => DiscordPresence.Instance.Apply());
            Apply(() =>
            {
                if (_compatibilityIsolationApplied) AutomationService.SuspendIfCreated();
                else AutomationService.ReconcileIfCreated();
            });
            Apply(RefreshExperienceCadence);
            Apply(AppActivity.RequestRefresh);
            if (reportFailures && failures.Count > 0) throw new AggregateException("Background reconciliation failed.", failures);
        }

        internal static bool NeedsDesktopMenuPipe(bool enabled, bool safeMode) => enabled && !safeMode;

        private void RefreshDesktopMenuPipe()
        {
            if (RuntimeSessionPolicy.IsTerminating) return;
            try
            {
                bool desired = NeedsDesktopMenuPipe(AppSettings.Peek().DesktopMenuEnabled, SafeModeService.IsSafeMode);
                if (desired && _controlPipe == null)
                {
                    var pipe = new Opsis.Containers.PipeServer(DesktopMenu.PipeName, new DesktopMenu.Api());
                    try { pipe.Start(); _controlPipe = pipe; }
                    catch { pipe.Dispose(); throw; }
                }
                else if (!desired && _controlPipe != null)
                {
                    var pipe = _controlPipe; _controlPipe = null; pipe.Dispose();
                }
            }
            catch (Exception ex) { RotatingLogger.Write("Desktop menu pipe: " + ex.Message); }
        }

        private void UsageAlertTick()
        {
            try
            {
                if (!RuntimeSessionPolicy.Allows(SessionBackgroundService.UsageAlerts, AppSettings.Peek().UsageAlertsEnabled, SafeModeService.IsSafeMode))
                { _cpuHighTicks = _ramHighTicks = 0; return; }
                var m = SystemMonitorService.Instance.GetSnapshot();
                double ramPct = m.TotalMemoryMb > 0 ? (m.TotalMemoryMb - m.AvailableMemoryMb) / m.TotalMemoryMb * 100.0 : 0;
                _cpuHighTicks = m.CpuPercent >= 90 ? _cpuHighTicks + 1 : 0;
                _ramHighTicks = ramPct >= 90 ? _ramHighTicks + 1 : 0;
                if (DateTime.UtcNow - _lastAlertUtc < TimeSpan.FromMinutes(10)) return;
                if (_ramHighTicks >= 12)
                {
                    _lastAlertUtc = DateTime.UtcNow; _ramHighTicks = 0;
                    var top = TopProcessesService.TopByMemory(1).FirstOrDefault();
                    ShowPrivateBalloon(8000, LocalizationManager.T("Alert.Title"), string.Format(LocalizationManager.T("Alert.RamHigh"), top.Name ?? "?"), ToolTipIcon.Warning);
                }
                else if (_cpuHighTicks >= 12)
                {
                    _lastAlertUtc = DateTime.UtcNow; _cpuHighTicks = 0;
                    ShowPrivateBalloon(8000, LocalizationManager.T("Alert.Title"), LocalizationManager.T("Alert.CpuHigh"), ToolTipIcon.Warning);
                }
            }
            catch (Exception) { /* an alert must never break the tray */ }
        }

        // Κοινός, πλήρης καθαρισμός εξόδου — καλείται ΚΑΙ από το μενού "Έξοδος" ΚΑΙ από ένα
        // self-update install (μέσω RequestExit/ExitRequested) ώστε και στις δύο περιπτώσεις να
        // αποθηκεύεται η συνεδρία και να σταματούν σωστά τα plugins/hotkeys πριν το Application.Exit().
        // DeskContainers group of the tray menu. The engine publishes its state (profiles, switches, hidden containers) in bridge\state.json;
        // the submenu is rebuilt every time it opens, and every entry sends a command to the engine through the bridge.
        // The tray menu of the NEW native DeskContainers (UseNativeContainers): same group, entries talk to the in-process host instead of the WPF engine.
        private void FillNativeContainersMenu(ToolStripMenuItem menu, MotionDesk.Containers.ContainerHost host)
        {
            string T(string key) => LocalizationManager.T(key);
            menu.DropDownItems.Add(T("DCM.BackupNow"), null, (s, e) => { try { host.Backup(true); } catch (Exception) { } });
            menu.DropDownItems.Add(T("DCM.NewContainer"), null, (s, e) => host.NewContainerAtCursor());
            menu.DropDownItems.Add(T("DCX.NewNote"), null, (s, e) => host.NewContainerAtCursor("Note"));
            menu.DropDownItems.Add(T("DCM.NewPortal"), null, (s, e) => host.NewContainerAtCursor("Portal"));
            menu.DropDownItems.Add(MainWindow.StudioText("Preview containers", "Προσωρινή εμφάνιση containers"), null, (_, _) => host.TogglePeek());
            menu.DropDownItems.Add(new ToolStripSeparator());
            var list = host.Containers();
            var focus = new ToolStripMenuItem(T("DCM.FocusContainer")) { Enabled = list.Any(c => !c.Hidden) };
            var hidden = new ToolStripMenuItem(T("DCM.HiddenContainers")) { Enabled = list.Any(c => c.Hidden) };
            foreach (var c in list)
            {
                string id = c.Id; string title = string.IsNullOrWhiteSpace(c.Title) ? id[..Math.Min(6, id.Length)] : c.Title;
                if (c.Hidden) hidden.DropDownItems.Add(title, null, (s, e) => host.SetHidden(id, false));
                else focus.DropDownItems.Add(title, null, (s, e) => host.Focus(id));
            }
            menu.DropDownItems.Add(focus); menu.DropDownItems.Add(hidden);
            var snaps = new ToolStripMenuItem(T("DCM.Snapshots"));
            snaps.DropDownItems.Add(T("DCM.SaveSnapshot"), null, (s, e) => host.SaveSnapshot("Layout " + DateTime.Now.ToString("yyyy-MM-dd HH.mm")));
            var names = host.SnapshotNames();
            if (names.Count > 0) snaps.DropDownItems.Add(new ToolStripSeparator());
            foreach (var n in names) { string name = n; snaps.DropDownItems.Add(name, null, (s, e) => host.LoadSnapshot(name)); }
            menu.DropDownItems.Add(snaps);
            menu.DropDownItems.Add(new ToolStripSeparator());
            menu.DropDownItems.Add(T("DCM.QuickHide") + " / " + T("DCM.QuickShow"), null, (s, e) => host.ToggleAll());
            menu.DropDownItems.Add(T("DCM.RestoreIcons"), null, (s, e) => { DesktopIconVisibilityEngine.Instance.RestoreIfHidden(); });
            if (!_containersOnly) menu.DropDownItems.Add(T("DCM.OpenSettingsPage"), null, (s, e) => ShowMainWindow("DeskContainers"));
        }

        private ToolStripMenuItem BuildContainersTrayMenu()
        {
            string T(string key) => LocalizationManager.T(key);
            var menu = new ToolStripMenuItem(T("DCM.GroupTitle"));
            void Fill()
            {
                var previous = menu.DropDownItems.Cast<ToolStripItem>().ToArray();
                menu.DropDownItems.Clear();
                foreach (var old in previous) old.Dispose();
                try
                {
                    if (MotionDesk.Containers.ContainerHost.Current is { } native)
                    {
                        FillNativeContainersMenu(menu, native);
                        return;
                    }
                }
                catch (Exception ex) { RotatingLogger.Write("DeskContainers tray submenu: " + ex.Message); }
                if (!_containersOnly) menu.DropDownItems.Add(T("DCM.OpenSettingsPage"), null, (_, _) => ShowMainWindow("DeskContainers"));
                else menu.DropDownItems.Add(new ToolStripMenuItem(MainWindow.StudioText("Native host unavailable", "Μη διαθέσιμος εγγενής πυρήνας")) { Enabled = false });
            }
            menu.DropDownOpening += (s, e) => Fill();
            Fill();
            return menu;
        }

        private void OnApplicationExit(object? sender, EventArgs e)
        {
            Application.ApplicationExit -= OnApplicationExit;
            AppSettings.SettingsSaved -= QueueOptionalRefresh;
            var restorer = _dockRestorer;
            _dockRestorer = null;
            CompleteCleanupSteps(BackdropContrast.Stop, () => restorer?.Dispose());
        }

        internal bool ShutdownSucceeded { get; private set; }
        internal void ShutdownFromHost() => PerformExit();
        private void QueueExit() => _exitUi.Post(_ => PerformExit(), null);

        private void PerformExit()
        {
            if (Environment.CurrentManagedThreadId != _uiThreadId)
            {
                _exitUi.Post(_ => PerformExit(), null);
                return;
            }
            if (System.Threading.Interlocked.Exchange(ref _exitStarted, 1) != 0) return;
            ExitRequested -= QueueExit;
            OpenPage = null;
            // Revoke future session work before releasing its owners.
            RuntimeSessionPolicy.BeginShutdown();
            _optionalRefreshSignal.Close();
            _pendingSessionReconcile = SessionBackgroundService.None;
            _desktopServicesReady = false;
            // Keep UI-affine cleanup on its owning thread; do not move WinForms plugin Stop to Task.Run.
            bool earlyCleanCandidate = _startupCompleted && _startupHealthyTimer != null;
            bool shutdownFailed = false;
            void Step(string name, Action action)
            {
                HangTrace.Mark("shutdown begin: " + name);
                System.Diagnostics.Trace.WriteLine("Opsis shutdown begin: " + name);
                try { RotatingLogger.Write("Shutdown begin: " + name); } catch { }
                try
                {
                    if (!CoreStartupScope.TryCleanup(name, action,
                        (step, ex) => RotatingLogger.Write("Shutdown error: " + step + ": " + ex.Message)))
                        shutdownFailed = true;
                }
                finally { HangTrace.Mark("shutdown end: " + name); try { RotatingLogger.Write("Shutdown end: " + name); } catch { } }
            }
            Step("startup timer", () => { _startupHealthyTimer?.Stop(); _startupHealthyTimer?.Dispose(); _startupHealthyTimer = null; });
            Step("release check", () => _releaseCheckCancellation?.Cancel());
            if (_containersOnly)
            {
                Step("containers and hotkeys", StopNativeContainers);
                Step("activity monitor", AppActivity.Stop);
                Step("mandatory hotkeys", () => _hotkeys.Dispose());
                Step("hot corners", () => _hotCorners.Dispose());
                Step("experience timer", () => _experienceTimer.Dispose());
                Step("desktop icons restore", () => DesktopIconVisibilityEngine.Instance.Stop());
                Step("tray icon", ReleaseTrayResources);
                Step("application exit", Application.Exit);
                if (shutdownFailed) WindowsUpdateGuard.HoldForRecovery();
            else if (earlyCleanCandidate) SafeModeService.MarkCleanEarlyExit();
            ShutdownSucceeded = !shutdownFailed;
                ExitThread();
                return;
            }
            Step("plugin approval timer", () => { _pluginApprovalTimer?.Stop(); _pluginApprovalTimer?.Dispose(); _pluginApprovalTimer = null; });
            Step("plugin navigation", () => PluginHost.Instance.NavigationRequested -= NavigatePlugin);
            Step("dock restorer", () => OnApplicationExit(null, EventArgs.Empty));
            Step("experience timer", () => { _experienceTimer.Stop(); _experienceTimer.Dispose(); });
            Step("profile automation", AutomationService.StopForHost);
            Step("usage alert timer", () => { _alertTimer?.Stop(); _alertTimer?.Dispose(); _alertTimer = null; });
            Step("diagnostic session", DiagnosticSessionService.StopForHost);
            Step("save session", WorkspaceProfileService.SaveLastSessionOnce);
            // Close the UI consumer (including its page timers and event
            // subscriptions) before stopping the plugin/service owners it uses.
            Step("main window", () =>
            {
                if (_mainWindow is { IsDisposed: false } window) window.CloseForHost();
                _mainWindow = null;
            });
            Step("control pipe", () => { var pipe = _controlPipe; _controlPipe = null; pipe?.Dispose(); });
            Step("custom widgets", MotionDesk.UI.OpsisCustomWidgetWindow.CloseForHost);
            Step("built-in widgets", WidgetHostEngine.CloseForHostIfCreated);
            Step("appearance restore", () => MotionDesk.Appearance.AppearanceService.Instance.Stop());
            Step("optional hotkeys", StopOptionalHotkeys);
            Step("hotkeys", () => _hotkeys.Dispose());
            Step("zone hooks", () => { ZoneSnapEngine.Stop(); ZoneSnapEngine.AllowOwnWindow = null; });
            Step("wallpaper event", () => WallpaperHostEngine.Instance.StateChanged -= OnWallpaperStateChanged);
            Step("cursor effects", MotionDesk.UI.OpsisCursorFx.Stop);
            Step("window rules", () => WindowRulesEngine.Instance.Dispose());
            Step("hot corners", () => _hotCorners.Dispose());
            Step("taskbar watcher", StopTaskbarWatcher);
            Step("containers and hotkeys", StopNativeContainers);
            Step("plugins", () => PluginHost.Instance.StopAllForHost());
            // Existing owners only. Dependencies are the same relationships used
            // during startup: overlay yields to dock; consumers precede monitors.
            if (!CoreStartupScope.StopOrdered(Step,
                new("music", ["activity monitor", "performance governor", "shared audio capture"], StudioMusic.Stop),
                new("wallpaper host", ["activity monitor", "performance governor", "GPU sensors", "shared audio capture"], WallpaperHostEngine.StopForExit),
                new("GPU sensors", [], GpuMonitorService.Instance.StopForHost),
                new("shared audio capture", [], SharedLoopbackCapture.StopForHost),
                new("activity monitor", [], AppActivity.Stop),
                new("performance governor", [], PerformanceGovernor.StopForHost),
                new("Discord presence", ["activity monitor", "wallpaper host"], () => MotionDesk.Services.DiscordPresence.Instance.StopForHost()),
                new("desktop toolbar", ["activity monitor"], DesktopToolbar.Stop),
                new("replacement taskbar", ["desk strip", "activity monitor"], ReplacementTaskbar.Stop),
                new("shell engine", [], ShellEngine.Suspend),
                new("virtual workspaces", ["wallpaper host"], VirtualWorkspaces.Stop),
                new("auto tile", ["activity monitor"], AutoTileService.Stop),
                new("desk strip", ["activity monitor"], DeskStripHostEngine.CloseForExitIfCreated),
                new("desktop icons restore", ["wallpaper host"], () => DesktopIconVisibilityEngine.Instance.Stop())))
                shutdownFailed = true;
            Step("tray icon", ReleaseTrayResources);
            Step("application exit", Application.Exit);
            if (shutdownFailed) WindowsUpdateGuard.HoldForRecovery();
            else if (earlyCleanCandidate) SafeModeService.MarkCleanEarlyExit();
            ShutdownSucceeded = !shutdownFailed;
            ExitThread();
        }

        private void ReleaseTrayResources()
        {
            var menu = _trayIcon.ContextMenuStrip;
            var icon = _ownedTrayIcon;
            _ownedTrayIcon = null;
            CompleteCleanupSteps(() => _trayIcon.Visible = false,
                () => { if (menu != null && !menu.IsDisposed) menu.Close(); _trayIcon.ContextMenuStrip = null; },
                _trayIcon.Dispose, () => menu?.Dispose(), () => icon?.Dispose());
        }

        private void ApplyTrayIconStyle()
        {
            try
            {
                var state = OpsisModCore.Read();
                string? style = null;
                if (state.Options.TryGetValue("control.opsis-center", out var options))
                    options.TryGetValue("tray-icon", out style);
                style = ValidTrayStyle(style) ? style! : "Original";
                if (style==_appliedTrayStyle) return;
                Icon? owned=null;
                try
                {
                    if(style.StartsWith("Custom:",StringComparison.Ordinal)) owned=ShellAssetPack.ReadTrayIcon(style[7..]);
                    _trayIcon.Icon = owned ?? (style switch
                    {
                        "Information" => SystemIcons.Information,
                        "Shield" => SystemIcons.Shield,
                        "Warning" => SystemIcons.Warning,
                        "Question" => SystemIcons.Question,
                        _ => MotionDesk.UI.AppWindowIcon.Value
                    });
                    var previous=_ownedTrayIcon;
                    _ownedTrayIcon=owned; owned=null;
                    _appliedTrayStyle=style;
                    previous?.Dispose();
                }
                finally { owned?.Dispose(); }
            }
            catch (Exception ex) { RotatingLogger.Write("Tray icon style: " + ex.Message); }
        }

        private void ChooseWallpaperFolder()
        {
            using var dialog = new FolderBrowserDialog { Description = LocalizationManager.T("Wallpaper.ChooseFolder") };
            if (dialog.ShowDialog() == DialogResult.OK)
            {
                int added = WallpaperHostEngine.Instance.AddVideoFolder(dialog.SelectedPath);
                if (added > 0 && !_wallpaperEnabled) ToggleWallpaper();
            }
        }

        // Το DeskZones έγινε πραγματικό FancyZones-style στυλ (κανένα μόνιμα ορατό
        // παράθυρο-ζώνη πλέον) — το tray μενού ανοίγει απευθείας τον editor διάταξης.
        private void AddDeskZone()
        {
            using var editor = new ZoneLayoutEditorForm();
            editor.ShowDialog();
        }
    }
}
