using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using OpenFileDialog = System.Windows.Forms.OpenFileDialog;
using SaveFileDialog = System.Windows.Forms.SaveFileDialog;
using MotionDesk.Services;
using MotionDesk.Widgets;
using System.Diagnostics;

namespace MotionDesk.UI
{
    /// <summary>
    /// The real application shell. Feature windows/widgets remain independent,
    /// while this window provides a single navigation point for the desktop manager.
    /// </summary>
    public sealed partial class MainWindow : Form
    {
        private Panel _sidebar = null!;
        private TableLayoutPanel _sidebarLayout = null!;
        private Panel _brandPanel = null!;
        private FlowLayoutPanel _nav = null!;
        private int? _navBaseHeight;
        // One on-demand, read-only snapshot of the existing compatibility owner.
        // No service discovery or registry scanning during main-window startup.
        private void ShowWindhawkCompatibilityInventory()
        {
            using var dialog = new Form
            {
                Text = StudioText("OPSIS — Shell compatibility", "OPSIS — Συμβατότητα κελύφους"),
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(860, 560),
                MinimumSize = new Size(660, 430), BackColor = UiTheme.Background, ForeColor = UiTheme.TextPrimary,
                Font = UiTheme.FontBody, ShowInTaskbar = false
            };
            var summary = new Label { Dock = DockStyle.Top, Height = 68, Padding = new Padding(12),
                Text = StudioText("Read-only configuration inventory. Enabled does not mean injected or verified.",
                    "Απογραφή ρυθμίσεων μόνο για ανάγνωση. Ενεργό δεν σημαίνει φορτωμένο ή πιστοποιημένο.") };
            var filters = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(8, 4, 8, 4), AutoScroll = true };
            var search = new TextBox { Width = 220, PlaceholderText = StudioText("Search by mod or area", "Αναζήτηση mod ή περιοχής"),
                AccessibleName = StudioText("Filter compatibility inventory", "Φίλτρο συμβατότητας") };
            var state = new ComboBox { Width = 175, DropDownStyle = ComboBoxStyle.DropDownList,
                AccessibleName = StudioText("Configuration state", "Κατάσταση ρύθμισης") };
            state.Items.AddRange(new object[] { StudioText("All states", "Όλες οι καταστάσεις"),
                StudioText("Configured enabled", "Ρυθμισμένο ως ενεργό"), StudioText("Disabled", "Ανενεργό"),
                StudioText("Unknown", "Άγνωστο") });
            state.SelectedIndex = 0;
            var refresh = new Button { AutoSize = true, Text = StudioText("Refresh snapshot", "Νέα απογραφή") };
            var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
                HideSelection = false, MultiSelect = false, BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary,
                AccessibleName = StudioText("Discovered Windhawk configuration", "Ρυθμίσεις Windhawk που εντοπίστηκαν") };
            list.Columns.Add("Mod", 290);
            list.Columns.Add(StudioText("Area", "Περιοχή"), 150);
            list.Columns.Add(StudioText("State", "Κατάσταση"), 190);
            var details = new Label { Dock = DockStyle.Bottom, Height = 94, Padding = new Padding(12),
                Text = StudioText("Select an entry for its compatibility advice.", "Επιλέξτε εγγραφή για τις οδηγίες συμβατότητας.") };
            var close = new Button { AutoSize = true, Text = StudioText("Close", "Κλείσιμο"), DialogResult = DialogResult.Cancel };
            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, FlowDirection = FlowDirection.RightToLeft };
            footer.Controls.Add(close);
            filters.Controls.AddRange([search, state, refresh]);
            dialog.Controls.Add(list); dialog.Controls.Add(details); dialog.Controls.Add(footer);
            dialog.Controls.Add(filters); dialog.Controls.Add(summary);
            dialog.CancelButton = close;
            OpsisModCompatibility.CompatibilityInventory? snapshot = null;
            bool busy = false;
            string[] keys = { "", "Configured enabled", "Disabled", "Unknown" };
            string StateText(string value) => value switch
            {
                "Configured enabled" => StudioText("Configured enabled", "Ρυθμισμένο ως ενεργό"),
                "Disabled" => StudioText("Disabled", "Ανενεργό"),
                _ => StudioText("Unknown", "Άγνωστο")
            };
            void Display()
            {
                if (dialog.IsDisposed || dialog.Disposing) return;
                string term = search.Text.Trim();
                string selected = keys[Math.Max(0, state.SelectedIndex)];
                list.BeginUpdate();
                try
                {
                    list.Items.Clear();
                    list.Groups.Clear();
                    if (snapshot == null) return;
                    foreach (var group in snapshot.Windhawk
                        .Where(x => (selected.Length == 0 || x.State == selected) &&
                            (term.Length == 0 || x.Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                             x.Area.Contains(term, StringComparison.OrdinalIgnoreCase)))
                        .GroupBy(x => x.Area))
                    {
                        var section = new ListViewGroup(group.Key, HorizontalAlignment.Left);
                        list.Groups.Add(section);
                        foreach (var item in group)
                        {
                            var row = new ListViewItem(item.Id, section) { Tag = item };
                            row.SubItems.Add(item.Area); row.SubItems.Add(StateText(item.State)); list.Items.Add(row);
                        }
                    }
                }
                finally { list.EndUpdate(); }
            }
            list.SelectedIndexChanged += (_, _) =>
            {
                details.Text = list.SelectedItems.Count == 1 && list.SelectedItems[0].Tag is OpsisModCompatibility.WindhawkInventoryEntry item
                    ? item.Id + " — " + item.Advice
                    : StudioText("Select an entry for its compatibility advice.", "Επιλέξτε εγγραφή για τις οδηγίες συμβατότητας.");
            };
            search.TextChanged += (_, _) => Display();
            state.SelectedIndexChanged += (_, _) => Display();
            async Task Refresh()
            {
                if (busy) return;
                busy = true; refresh.Enabled = false; snapshot = null; Display();
                summary.Text = StudioText("Scanning discovered local configuration…", "Έλεγχος τοπικών ρυθμίσεων…");
                try
                {
                    var scanned = await Task.Run(OpsisModCompatibility.ScanInventory);
                    if (dialog.IsDisposed || dialog.Disposing) return;
                    snapshot = scanned;
                    int enabled = scanned.Windhawk.Count(x => x.State == "Configured enabled");
                    int disabled = scanned.Windhawk.Count(x => x.State == "Disabled");
                    int unknown = scanned.Windhawk.Count - enabled - disabled;
                    summary.Text = StudioText("Discovered configuration: ", "Ρυθμίσεις που εντοπίστηκαν: ") +
                        $"{enabled} / {disabled} / {unknown}  " +
                        StudioText("(enabled / disabled / unknown). Not proof of runtime compatibility.",
                            "(ενεργές / ανενεργές / άγνωστες). Δεν αποτελεί πιστοποίηση συμβατότητας.");
                    Display();
                }
                catch (Exception ex)
                {
                    if (!dialog.IsDisposed && !dialog.Disposing)
                        summary.Text = StudioText("Inventory unavailable: ", "Αδυναμία απογραφής: ") + ex.Message;
                }
                finally
                {
                    busy = false;
                    if (!dialog.IsDisposed && !dialog.Disposing) refresh.Enabled = true;
                }
            }
            refresh.Click += async (_, _) => await Refresh();
            dialog.Shown += async (_, _) => await Refresh();
            dialog.ShowDialog(this);
        }

        private void ReportTaskbarProfile()
        {
            _statusLabel.Text = "Opsis — Taskbar profile applied.";
            if (TaskbarViewProfiles.TakeProtectedNotice() is string notice)
                MessageBox.Show(this, notice, "Opsis — Taskbar", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private PulsingLogoPanel _brandDot = null!;

        private DateTime? _seasonalPreviewDate;
        private AppWindowIcon.Season _displayedSeason = AppWindowIcon.Season.Original;

        private void RefreshSeasonalBranding()
        {
            var next = AppWindowIcon.SelectSeason(_seasonalPreviewDate ?? DateTime.Today,
                _seasonalPreviewDate.HasValue || AppSettings.Peek().SeasonalBrandingEnabled);
            if (next == _displayedSeason) return;
            _displayedSeason = next;
            if (_brandDot != null && !_brandDot.IsDisposed) _brandDot.Invalidate();
            if (_studioBrand != null && !_studioBrand.IsDisposed) _studioBrand.Invalidate();
        }

        private void PreviewSeasonalDate(DateTime? date)
        {
            _seasonalPreviewDate = date?.Date;
            RefreshSeasonalBranding();
        }

        private Label _brandLabel = null!;
        private Label _brandSubLabel = null!;
        private Label _brandVersionLabel = null!;
        private SidebarToggleButton _collapseToggle = null!;
        private System.Windows.Forms.Timer? _sidebarAnimTimer;
        private bool _sidebarCollapsed;
        private const int SidebarExpandedWidth = 232;
        private const int SidebarCollapsedWidth = 80;
        private Panel _header = null!;
        private double _headerWaveT;
        private System.Windows.Forms.Timer? _headerWaveTimer;
        private Panel _headerRule = null!;
        private Panel _content = null!;
        private Label _pageTitle = null!;
        // 2.6.0: the shared status bar of Opsis.UI (permanent text + transient message with severity). The old ToolStripStatusLabel API is kept by a thin shim so
        // the ~20 call sites (`_statusLabel.Text = ...`) behave as before: a plain Text is the permanent text, overwritten by the next 5-second system-load update.
        private OpsisStatusBar _status = null!;
        private readonly StatusTextShim _statusLabel = new();
        private readonly ProfileAnnouncementLabel _profileLive = new();

        // Kept in the accessible tree even while visually unobtrusive.
        // WinForms' LiveSetting tells UI Automation readers about changes to Text.
        private sealed class ProfileAnnouncementLabel : Label
        {
            public ProfileAnnouncementLabel()
            {
                AccessibleRole = AccessibleRole.StaticText;
                AccessibleName = "Active workspace profile / Ενεργό προφίλ";
                LiveSetting = System.Windows.Forms.Automation.AutomationLiveSetting.Polite;
                AutoSize = false;
                Size = new Size(1, 1);
                TabStop = false;
            }
            public void Announce(string text)
            {
                Text = text;
                AccessibleDescription = text;
                AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
                AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1);
            }
        }

        private sealed class StatusTextShim
        {
            public OpsisStatusBar? Bar;
            public string Text { get => Bar?.CurrentText ?? ""; set { if (Bar != null) Bar.Status = value ?? ""; } }
            public Color ForeColor { get; set; }
        }

        internal enum StatusKind { Info, Success, Error }

        /// <summary>A message in the status bar for a change the user just made (saved / failed): green or red, back to the normal text after a few seconds. Safe from any thread.</summary>
        internal static void ReportStatus(string text, StatusKind kind = StatusKind.Success)
        {
            foreach (var w in Application.OpenForms.OfType<MainWindow>()) w.ShowStatus(text, kind);
        }

        internal static string SavedText(string label) => string.Format(OpsisStrings.T("ui.saved"), CleanLabel(label));
        internal static string FailedText(string label, string reason) => string.Format(OpsisStrings.T("ui.failed"), CleanLabel(label), reason);
        internal static string CleanLabel(string label) => (label ?? "").Replace("&", "").Trim().TrimEnd(':');

        /// <summary>Runs a settings change and reports it in the status bar: "Saved: ..." or "Failed: ..." (the exception does not escape into the UI thread).</summary>
        internal static void ApplySetting(string label, Action change)
        {
            try { change(); ReportStatus(SavedText(label), StatusKind.Success); }
            catch (Exception ex) { ReportStatus(FailedText(label, ex.Message), StatusKind.Error); RotatingLogger.Write($"Setting '{label}' failed: {ex}"); }
        }

        private void ShowStatus(string text, StatusKind kind)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { try { BeginInvoke(new Action(() => ShowStatus(text, kind))); } catch (Exception) { } return; }
            _status.ShowMessage(text, kind switch { StatusKind.Success => StatusSeverity.Success, StatusKind.Error => StatusSeverity.Error, _ => StatusSeverity.Info }, 6000);
        }
        private readonly System.Windows.Forms.Timer _statusTimer;
        private System.Windows.Forms.Timer? _brandPulseTimer;
        private NavButton? _activeButton;
        private readonly System.Collections.Generic.Dictionary<string, NavButton> _navButtons = new();
        private readonly System.Collections.Generic.Dictionary<string, Action> _pageBuilders = new();
        private string _currentPageKey = "Dashboard";
        private bool _dashboardParked;
        private int _parkedDashboardScroll;
        internal bool DashboardParked => _dashboardParked && _content.Controls.Count == 0;
        private readonly HotkeyManager? _hotkeys;
        private readonly bool _hostedByTray;
        private bool _windowOwnersReleased, _windowOwnerReleaseFailed, _standaloneZoneStarted;
        private System.Windows.Forms.Timer? _sidebarFitTimer;
        private bool _sidebarFitQueued;
        internal bool WindowOwnersReleased => _windowOwnersReleased && !_windowOwnerReleaseFailed;
        internal int RoutingHandleCount => (_nav?.IsHandleCreated == true ? 1 : 0) +
            _navButtons.Values.Count(b => b.IsHandleCreated);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(System.IntPtr hwnd, int attr, ref int value, int size);

        // ΔΙΟΡΘΩΣΗ "λευκό πλαίσιο παραθύρου εμφανίζεται στιγμιαία πάνω-αριστερά κατά την αλλαγή
        // καρτέλας": το MainWindow δεν είχε ΠΟΤΕ εφαρμόσει DWMWA_BORDER_COLOR="none" (μόνο
        // widgets/DeskContainers το είχαν) — το προεπιλεγμένο λεπτό accent-περίγραμμα των Windows
        // 11 γύρω από κάθε top-level παράθυρο είναι κανονικά αόρατο πίσω από το δικό μας σκούρο
        // θέμα, αλλά σε κάποιο ενδιάμεσο frame κατά το Controls.Clear()+Add() του SetPage (βλ.
        // DoubleBuffered πιο κάτω για ένα σχετικό αλλά διαφορετικό bug) γίνεται στιγμιαία ορατό.
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            GlassBlur.DisableNativeBorderAccent(Handle);
            _micaBackdrop = null;
            RefreshMainWindowBackdrop();
        }

        public MainWindow() : this(false) { }

        internal MainWindow(bool hostedByTray)
        {
            _hostedByTray = hostedByTray;
            // Διορθώνει "λευκά τετραγωνάκια" κατά την αλλαγή σκουρότητας θέματος: η πλήρης
            // ανακατασκευή σελίδας/sidebar σε κάθε ThemeManager.Changed (OnThemeOrLanguageChanged)
            // κάνει Controls.Clear()+Add() σε πολλά containers — χωρίς DoubleBuffered στο ίδιο το
            // Form, τα Windows ζωγραφίζουν προσωρινά το προεπιλεγμένο φόντο (λευκό) στις περιοχές
            // που μόλις αδειάσανε πριν προλάβουν να ζωγραφιστούν τα νέα controls από πάνω.
            //
            // ΔΙΟΡΘΩΣΗ πραγματικού regression bug (επιβεβαιώθηκε ζωντανά): το αρχικό fix πρόσθεσε
            // ΚΑΙ ControlStyles.UserPaint — αυτό λέει στα WinForms "θα ζωγραφίζω μόνος μου ΟΛΟ το
            // φόντο", απενεργοποιώντας το κανονικό WM_ERASEBKGND· αφού το MainWindow ΔΕΝ έχει δικό
            // του πλήρες OnPaint που γεμίζει όλη την περιοχή πελάτη, παλιά pixels από προηγούμενο
            // paint pass έμεναν ορατά κάτω από τα νέα — φαινόταν σαν "διπλό", θολό/φαντασματικό
            // κείμενο (π.χ. "Πίνακας Ελέγχου" σε γιγάντια γράμματα πάνω από το κανονικό). Το απλό
            // DoubleBuffered = true (η καθιερωμένη τεχνική για Form, χωρίς UserPaint) διπλασιάζει
            // την απόδοση χωρίς να πειράξει το background-erase pipeline.
            DoubleBuffered = true;
            Flicker.Attach(this);   // κάθε container/παιδί (τωρινό και μελλοντικό) με double buffering
            var appSettings = AppSettings.Load();
            // Release roadmap #94. Show exactly once after a version change, not
            // at every launch; a fresh profile has no previous version, so the
            // welcome guide remains its only introduction.
            string? previousVersion = appSettings.LastSeenAppVersion;
            string currentVersion = Services.AppVersion.Short;
            bool announceUpgrade = !string.IsNullOrWhiteSpace(previousVersion) &&
                !string.Equals(previousVersion, currentVersion, StringComparison.Ordinal);
            if (!announceUpgrade && !string.Equals(previousVersion, currentVersion, StringComparison.Ordinal))
            {
                appSettings.LastSeenAppVersion = currentVersion;
                appSettings.Save();
            }
            if (announceUpgrade)
            {
                Shown += (_, _) => BeginInvoke((Action)(() =>
                {
                    if (IsDisposed) return;
                    string notesKey = "VersionNotes." + currentVersion;
                    string notes = LocalizationManager.T(notesKey);
                    if (notes == notesKey) notes = StudioText("Release notes are available in Help → History.", "Οι αλλαγές βρίσκονται στη Βοήθεια → Ιστορικό.");
                    string intro = StudioText($"Opsis upgraded to {currentVersion}.", $"Το Opsis αναβαθμίστηκε στην {currentVersion}.");
                    MessageBox.Show(this, intro + Environment.NewLine + Environment.NewLine + notes,
                        "Opsis · " + currentVersion, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    // Do not mark the update read during a background-only start.
                    var seen = AppSettings.Load();
                    seen.LastSeenAppVersion = currentVersion;
                    seen.Save();
                }));
            }
            UiTheme.ApplyScale(appSettings.UiScalePercent);
            UiTheme.ApplyCardFontScale(appSettings.CardFontScalePercent);
            WidgetSnapEngine.EnableGridSnap = appSettings.GridSnap;
            WidgetSnapEngine.SnapThreshold = Math.Clamp(appSettings.SnapThreshold, 5, 50);
            WidgetSnapEngine.GridSize = Math.Clamp(appSettings.GridSize, 5, 100);
            Text = "Opsis " + Services.AppVersion.Label;
            Icon = AppWindowIcon.Value;
            StartPosition = FormStartPosition.CenterScreen;
            // Μεγαλύτερο προεπιλεγμένο μέγεθος — ζητήθηκε ρητά ώστε να χωράει άνετα η νέα σελίδα
            // "Audio Enhancement" (equalizer bands + πολλαπλές ρυθμίσεις + visualizer μαζί).
            // Prefer a spacious workspace while respecting the current monitor work area.
            var workArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
            MinimumSize = new Size(Math.Min(1120, workArea.Width), Math.Min(720, workArea.Height));
            Size = new Size(Math.Min(1540, workArea.Width), Math.Min(940, workArea.Height));
            try { Opsis.UI.WindowMemory.Restore(this, appSettings.WindowMemory, MinimumSize); } catch (Exception ex) { RotatingLogger.Write($"WindowMemory.Restore: {ex.Message}"); }
            _opacitySaveTimer.Tick += (_, _) => SaveWindowOpacity();
            ApplyWindowOpacity(appSettings.WindowOpacity);

            _pageBuilders["Dashboard"] = () => SafeBuildPage("Dashboard", ShowDashboard);
            _pageBuilders["Widgets"] = () => SafeBuildPage("Widgets", ShowWidgets);
            _pageBuilders["DeskZones"] = () => SafeBuildPage("DeskZones", ShowDeskZones);
            _pageBuilders["Theme"] = () => SafeBuildPage("Theme", ShowTheme);
            _pageBuilders["DeskContainers"] = () => SafeBuildPage("DeskContainers", ShowDeskContainers);
            _pageBuilders["DeskMusicVisualizer"] = () => SafeBuildPage("DeskMusicVisualizer", ShowDeskMusicVisualizer);
            _pageBuilders["DeskStrip"] = () => SafeBuildPage("DeskStrip", ShowDeskStrip);
            _pageBuilders["Wallpaper"] = () => SafeBuildPage("Wallpaper", ShowWallpaper);
            _pageBuilders["Settings"] = () => SafeBuildPage("Settings", ShowSettings);
            _pageBuilders["Profiles"] = () => SafeBuildPage("Profiles", ShowProfiles);
            _pageBuilders["Performance"] = () => SafeBuildPage("Performance", ShowPerformance);
            _pageBuilders["Automation"] = () => SafeBuildPage("Automation", ShowAutomation);
            _pageBuilders["Personalization"] = () => SafeBuildPage("Personalization", ShowPersonalization);
            _pageBuilders["About"] = () => SafeBuildPage("About", ShowAbout);
            _pageBuilders["AudioEnhancement"] = () => SafeBuildPage("AudioEnhancement", ShowAudioEnhancement);

            _sidebarCollapsed = appSettings.SidebarCollapsed;
            _windowSkin = SelectedSkin(appSettings);
            RefreshSeasonalBranding();
            BuildSelectedChrome();

            _statusTimer = new System.Windows.Forms.Timer { Interval = 5000 };
            _statusTimer.Tick += (_, _) => UpdateStatus();
            _statusTimer.Enabled = Visible && WindowState != FormWindowState.Minimized;
            if (!_hostedByTray)
            {
                _hotkeys = new HotkeyManager();
                RegisterDesktopHotkeys(_hotkeys, ToggleGamingMode, ShowAndActivate, !SafeModeService.IsSafeMode);
            }

            ThemeManager.UiContext = System.Threading.SynchronizationContext.Current;
            AnimationsSettingChanged += UpdateAnimationTimers;
            if (!_hostedByTray) WorkspaceProfileService.ExitSaveDone = false;
            WorkspaceProfileService.ProfileActivated += AnnounceActiveProfile;
            Controls.Add(_profileLive);
            _profileLive.BringToFront();
            ThemeManager.Changed += OnThemeOrLanguageChanged;
            ThemeManager.Repainted += OnThemeRepainted;
            LocalizationManager.Changed += OnThemeOrLanguageChanged;
            SystemEvents.UserPreferenceChanged += OnWindowsPreferenceChanged;

            // Χαμηλού-κόστους hook, τρέχει σε όλη τη διάρκεια ζωής της εφαρμογής — δεν κάνει
            // τίποτα εκτός αν ο χρήστης κρατάει Shift ενώ σέρνει ένα παράθυρο (βλ. ZoneSnapEngine).
            // After an update, show the Version History once (the first time the window is shown with a new version)
            if (!_hostedByTray && !SafeModeService.IsSafeMode)
            {
                ZoneSnapEngine.AllowOwnWindow = h => IsHandleCreated && h == Handle;
                ZoneSnapEngine.Start();
                _standaloneZoneStarted = true;
            }

            FormClosed += (_, _) =>
            {
                if (!_hostedByTray) { try { WorkspaceProfileService.SaveLastSessionOnce(); } catch { } }
                ReleaseWindowOwners();
            };
            // WinForms direct Dispose does not raise FormClosed.
            Disposed += (_, _) => ReleaseWindowOwners();

            ShowDashboard();
            if (!_hostedByTray) WorkspaceProfileService.RestoreStartupSession();
            // A failed startup profile can offer a known, SHA-256-verified
            // previous installer. It never starts automatically and only after
            // explicit user approval; otherwise the app stays in safe mode.
            Shown += (_, _) => BeginInvoke((Action)(() =>
            {
                if (IsDisposed || !VerifiedRollbackService.TryConsumeOffer(out var previousSetup, out var sha256)) return;
                var choice = MessageBox.Show(this,
                    StudioText("Your last-session profile could not be loaded after the update. Restore the verified previous Opsis version? The existing profile files are kept.",
                        "Το προηγούμενο προφίλ δεν άνοιξε μετά την ενημέρωση. Επαναφορά της επαληθευμένης προηγούμενης έκδοσης Opsis; Τα αρχεία προφίλ θα διατηρηθούν."),
                    StudioText("Version recovery", "Ανάκτηση έκδοσης"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (choice != DialogResult.Yes) return;
                try { UpdateInstallerService.LaunchAfterExit(previousSetup, sha256); TrayApplicationContext.RequestExit(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }));
            if (_navButtons.TryGetValue("Dashboard", out var dashboardButton))
                SetActiveButton(dashboardButton);
            UpdateAnimationTimers(); // παράθυρο ακόμη αόρατο (π.χ. --background) → οι animations ξεκινούν μόνο όταν εμφανιστεί
        }

        private void OnWindowsPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General) ThemeManager.RefreshFromWindows();
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.Accessibility)
            {
                if(IsDisposed||Disposing||!IsHandleCreated)return;
                try { BeginInvoke(new Action(()=>{if(!IsDisposed&&!Disposing){RefreshMainWindowBackdrop();EraChromeWindow.RefreshSavedChrome();Appearance.AppearanceService.Instance.ApplyEffects();}})); }
                catch(InvalidOperationException){}
            }
        }

        // ΠΑΝΤΑ μέσω BeginInvoke (όχι μόνο όταν InvokeRequired) — ζητήθηκε bug fix: όταν η
        // εφαρμογή άνοιγε σε Dark και ο χρήστης διάλεγε "Light" από το FlatComboBox της σελίδας
        // Ρυθμίσεων, η εφαρμογή "δεν αποκρινόταν". Αιτία: το SelectedIndexChanged του combo
        // (μέσα στο click handler του δικού του popup ContextMenuStrip) καλούσε συγχρονισμένα
        // ThemeManager.SetMode -> Changed -> εδώ -> πλήρη ανακατασκευή της τρέχουσας σελίδας
        // (dispose ΟΛΩΝ των controls, ΣΥΜΠΕΡΙΛΑΜΒΑΝΟΜΕΝΟΥ του ίδιου του combo) ΕΝΩ το popup ήταν
        // ακόμη στη μέση του δικού του closing/click-handling — κλασικό re-entrancy hazard, ίδιας
        // οικογένειας με το ήδη τεκμηριωμένο "ΟΧΙ using στο ContextMenuStrip" bug pattern αυτού
        // του project. Το BeginInvoke αναβάλλει την ανακατασκευή μέχρι να ξετυλιχτεί πλήρως το
        // τρέχον event πρώτα.
        internal void RefreshPluginNavigation()
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            OnThemeOrLanguageChanged(); // existing deferred sidebar/page rebuild
        }

        private void OnThemeOrLanguageChanged()
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed || Disposing) return;
                // SuspendLayout/ResumeLayout γύρω από ΟΛΗ την ανακατασκευή (χρώματα + sidebar +
                // τρέχουσα σελίδα) — χωρίς αυτό, κάθε ενδιάμεσο Controls.Clear()/Add() προκαλούσε
                // δικό του layout+repaint pass, ορατό ως στιγμιαία "λευκά τετραγωνάκια" στο σημείο
                // που μόλις άδειασε πριν γεμίσει ξανά.
                Flicker.BatchRedraw(this, () =>
                {
                    SuspendLayout();
                    try
                    {
                        ApplyChromeColors();
                        RebuildSidebarNav();
                        if (!_dashboardParked && _pageBuilders.TryGetValue(_currentPageKey, out var builder)) builder();
                    }
                    finally { ResumeLayout(true); }
                });
            }));
        }

        // Φτηνιά ζωντανή προεπισκόπηση ενώ σέρνεις το slider σκουρότητας — καμία ανακατασκευή
        // control tree (αυτό παραμένει αποκλειστικά στο MouseUp μέσω Changed/OnThemeOrLanguageChanged).
        //
        // Bug fix: πριν, εδώ γινόταν ΜΟΝΟ Invalidate(true) — αυτό ενημερώνει ζωντανά μόνο τα
        // owner-draw controls (NavButton/StatCard/PulsingLogoPanel κ.λπ., που διαβάζουν το
        // UiTheme.* ζωντανά μέσα στο δικό τους OnPaint), ενώ τα απλά Panel (_content/_header/
        // _status κ.λπ.) ζωγραφίζουν με το ΗΔΗ αποθηκευμένο BackColor property τους — που ΔΕΝ
        // αλλάζει μόνο του από ένα Invalidate. Αυτό ακριβώς εξηγούσε το αναφερόμενο σύμπτωμα "η
        // σκουρότητα εφαρμόζεται μόνο στο πλευρικό μενού και στην κορυφή (τα owner-draw κομμάτια),
        // όχι σε όλο το παράθυρο" όσο ο χρήστης έσερνε το slider. Το ApplyChromeColors() είναι
        // φτηνό (μόνο αναθέσεις χρωμάτων σε ήδη υπάρχοντα controls, καμία Controls.Clear()/Add()),
        // οπότε ασφαλές να τρέχει σε κάθε tick χωρίς να επαναφέρει το αρχικό flicker bug.
        private void OnThemeRepainted()
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(new Action(OnThemeRepainted)); return; }
            ApplyChromeColors();
            Invalidate(true);
        }

        // 1.7.8 - διπλό buffering για container controls (Panel/TableLayoutPanel/FlowLayoutPanel) που δεν το
        // εκθέτουν δημόσια: χωρίς αυτό το animation πλάτους του sidebar άφηνε "κυματισμούς" από παλιά καρέ.
        private static void EnableDoubleBuffer(Control c)
        {
            try
            {
                typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    ?.SetValue(c, true);
            }
            catch { }
        }

        private void BuildChrome()
        {
            _sidebar = new Panel { Dock = DockStyle.Left, Width = SidebarExpandedWidth, Padding = new Padding(16, 20, 16, 12) };
            EnableDoubleBuffer(_sidebar);

            // TableLayoutPanel αντί για Dock=Top (brand) + Dock=Fill (nav) απευθείας μέσα στο
            // padded _sidebar: σε αυτόν τον συνδυασμό το Fill rectangle του _nav υπολογιζόταν
            // λανθασμένα σαν να μην υπήρχε καθόλου δεσμευμένος χώρος από το _brandPanel (bug
            // που ΔΕΝ διορθωνόταν ούτε με ρητό PerformLayout/Invalidate μετά το Shown), με
            // αποτέλεσμα το _nav να ξεκινάει επικαλυπτόμενο με το brand και να κρύβει εντελώς
            // το πρώτο κουμπί πλοήγησης (Dashboard). Οι σταθερές δύο σειρές ενός
            // TableLayoutPanel δεν έχουν αυτή την ασάφεια.
            _sidebarLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            EnableDoubleBuffer(_sidebarLayout);
            _sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
            _sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            _sidebarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _sidebar.Controls.Add(_sidebarLayout);

            _brandPanel = new Panel { Dock = DockStyle.Fill };
            // Canonical Opsis 3 brand, fixed proportions at every sidebar width.
            const int logoSize = 56;
            _brandDot = new PulsingLogoPanel { Size = new Size(logoSize, logoSize), Location = new Point(0, 2) };
            _brandDot.Paint += (_, e) =>
            {
                int size = Math.Max(1, Math.Min(_brandDot.Width, _brandDot.Height) - 4);
                AppWindowIcon.DrawSeasonal(e.Graphics, new Rectangle((_brandDot.Width - size) / 2,
                    (_brandDot.Height - size) / 2, size, size), _displayedSeason);
            };
            _brandPanel.Controls.Add(_brandDot);
            const int brandTextX = logoSize + 10;
            int brandLabelWidth = SidebarExpandedWidth - brandTextX - _sidebar.Padding.Horizontal;
            _brandLabel = new Label { AutoSize = true, Location = new Point(brandTextX, 2), Text = "Opsis", Font = new Font("Segoe UI", 16f, FontStyle.Bold), AutoEllipsis = true };
            _brandPanel.Controls.Add(_brandLabel);
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            // Ζητήθηκε ρητά "εφόσον στον τίτλο η έκδοση δεν φαίνεται, βάλε την σε τρίτη γραμμή από
            // κάτω" — στο προηγούμενο πέρασμα η έκδοση ήταν στην ΙΔΙΑ γραμμή με το tagline
            // ("Desktop Customization  ·  vX.X.X"), και το AutoEllipsis έκοβε το κείμενο πριν καν
            // φτάσει στην έκδοση (το σύνολο δεν χωρούσε στα ~142px). Τώρα 3 ξεχωριστές γραμμές:
            // τίτλος / tagline / έκδοση — η καθεμία χωράει πλέον άνετα μόνη της.
            _brandSubLabel = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(brandTextX, 30),
                Size = new Size(brandLabelWidth, 16),
                Text = "Desktop Customization",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular)
            };
            _brandPanel.Controls.Add(_brandSubLabel);
            _brandVersionLabel = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(brandTextX, 46),
                Size = new Size(brandLabelWidth, 16),
                Text = "v" + Services.AppVersion.Label,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular)
            };
            _brandPanel.Controls.Add(_brandVersionLabel);
            _sidebarLayout.Controls.Add(_brandPanel, 0, 0);

            // ΟΧΙ AutoScroll: μια κάθετη scrollbar (όταν τα 9 nav items δεν χωρούν καθ' ύψος)
            // "έτρωγε" πλάτος από το ήδη στενό, συμπτυγμένο μενού (64px), προκαλώντας ΚΑΙ
            // οριζόντια scrollbar σε καταρράκτη — αφού τα τετράγωνα πλακίδια είχαν υπολογιστεί
            // να γεμίζουν ΑΚΡΙΒΩΣ το διαθέσιμο πλάτος, χωρίς περιθώριο. Ζητήθηκε ρητά καμία
            // scrollbar· καλύτερα να κόβεται καθαρά ένα τελευταίο στοιχείο παρά να εμφανίζεται.
            _nav = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = false, Padding = new Padding(0, 14, 0, 0) };
            EnableDoubleBuffer(_nav);
            _sidebarLayout.Controls.Add(_nav, 0, 1);
            RebuildSidebarNav();

            _collapseToggle = new SidebarToggleButton();
            _collapseToggle.Click += (_, _) => ToggleSidebarCollapsed();
            _sidebarLayout.Controls.Add(_collapseToggle, 0, 2);

            _content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(32, 24, 32, 24) };
            EnableDoubleBuffer(_content);

            // Απαλό, κινούμενο κύμα-φόντο πίσω από τον τίτλο κάθε σελίδας (ζητήθηκε ρητά) — ίδια
            // "γλώσσα" με το wallpaper/λογότυπο, αλλά πολύ χαμηλής έντασης ώστε να μην αποσπά.
            _header = new HeaderWavePanel(() => _headerWaveT) { Dock = DockStyle.Top, Height = 64 };
            _pageTitle = new Label { Dock = DockStyle.Fill, Text = "Dashboard", Font = UiTheme.FontHeading, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };
            _header.Controls.Add(_pageTitle);
            _headerRule = new Panel { Dock = DockStyle.Bottom, Height = 1 };
            _header.Controls.Add(_headerRule);
            AttachUniversalSearch();
            _headerWaveTimer = new System.Windows.Forms.Timer { Interval = HardwareProfileService.ScaleDecorativeInterval(45) };
            _headerWaveTimer.Tick += (_, _) => { _headerWaveT += 0.03; _header.Invalidate(); };
            _headerWaveTimer.Start();

            _status = new OpsisStatusBar { Dock = DockStyle.Bottom, Status = "Opsis ready" };
            _statusLabel.Bar = _status;

            Controls.Add(_content);
            Controls.Add(_header);
            Controls.Add(_sidebar);
            Controls.Add(_status);
        }

        // Οι διακοσμητικές animations (παλμός λογότυπου, κύμα header) τρέχαν συνεχώς σε 20Hz/16Hz
        // ακόμη κι όταν το παράθυρο ήταν κρυμμένο στο tray ή ελαχιστοποιημένο — άσκοπη κατανάλωση
        // CPU/GPU για μια εφαρμογή που ζει κυρίως στο παρασκήνιο. Τρέχουν μόνο όταν φαίνονται.
        // Καλείται και από τη ρύθμιση Animations ώστε η αλλαγή να ισχύει αμέσως.
        internal static event Action? AnimationsSettingChanged;

        private void RunWhilePageVisible(Control page, System.Windows.Forms.Timer timer, Action<bool>? activity = null)
        {
            void Update(object? sender, EventArgs args)
            {
                bool enabled = !Disposing && !IsDisposed && Visible && WindowState != FormWindowState.Minimized && page.Visible && page.Parent != null;
                timer.Enabled = enabled;
                activity?.Invoke(enabled);
            }
            VisibleChanged += Update;
            SizeChanged += Update;
            page.VisibleChanged += Update;
            page.ParentChanged += Update;
            page.Disposed += (_, _) =>
            {
                VisibleChanged -= Update;
                SizeChanged -= Update;
                page.VisibleChanged -= Update;
                page.ParentChanged -= Update;
            };
            Update(null, EventArgs.Empty);
        }

        private void UpdateAnimationTimers()
        {
            if (_windowOwnersReleased || Disposing || IsDisposed) return;
            bool shown = Visible && WindowState != FormWindowState.Minimized;
            if (shown) RefreshSeasonalBranding();
            if (_statusTimer != null) _statusTimer.Enabled = shown;
            bool visible = shown && AppSettings.Peek().EnableAnimations;
            if (_brandPulseTimer != null) _brandPulseTimer.Stop(); // static canonical logo
            if (_headerWaveTimer != null) _headerWaveTimer.Enabled = visible;
        }

        // ΔΙΟΡΘΩΣΗ πραγματικού bug: το κλείσιμο (X) του κύριου παραθύρου το ΚΑΤΕΣΤΡΕΦΕ — και το
        // FormClosed handler σταματούσε ZoneSnapEngine + όλα τα global hotkeys (Ctrl+Alt+G/M/Shift+βέλη)
        // ενώ η εφαρμογή συνέχιζε να ζει στο tray (DeskZones/συντομεύσεις "έσβηναν" σιωπηλά), και το
        // επόμενο άνοιγμα ξανάτρεχε όλον τον constructor (επαναφορά "Last Session" ξανά). Η ρύθμιση
        // MinimizeToTray (προεπιλογή true) υπήρχε αλλά ΔΕΝ χρησιμοποιούνταν πουθενά. Τώρα το X κρύβει
        // στο tray· η πραγματική έξοδος γίνεται μόνο από το "Έξοδος" του tray menu (CloseReason != UserClosing).
        private void ReleaseWindowOwners()
        {
            if (_windowOwnersReleased) return;
            _windowOwnersReleased = true;
            void Release(Action release)
            {
                try { release(); }
                catch (Exception ex)
                {
                    _windowOwnerReleaseFailed = true;
                    try { RotatingLogger.Write("Main window owner cleanup: " + ex.GetType().Name); } catch { }
                }
            }
            AnimationsSettingChanged -= UpdateAnimationTimers;
            WorkspaceProfileService.ProfileActivated -= AnnounceActiveProfile;
            ThemeManager.Changed -= OnThemeOrLanguageChanged;
            ThemeManager.Repainted -= OnThemeRepainted;
            LocalizationManager.Changed -= OnThemeOrLanguageChanged;
            SystemEvents.UserPreferenceChanged -= OnWindowsPreferenceChanged;
            if (_standaloneZoneStarted)
            {
                _standaloneZoneStarted = false;
                Release(ZoneSnapEngine.Stop);
                ZoneSnapEngine.AllowOwnWindow = null;
            }
            Release(() => _studioNavTips?.Dispose()); _studioNavTips = null;
            Release(() => _sidebarFitTimer?.Dispose()); _sidebarFitTimer = null;
            Release(() => _statusTimer?.Dispose());
            Release(_opacitySaveTimer.Dispose);
            Release(() => _brandPulseTimer?.Dispose()); _brandPulseTimer = null;
            Release(() => _sidebarAnimTimer?.Dispose()); _sidebarAnimTimer = null;
            Release(() => _headerWaveTimer?.Dispose()); _headerWaveTimer = null;
            Release(() => _hotkeys?.Dispose());
            // Studio's legacy routing controls are deliberately detached from the HWND tree.
            if (_usesStudio) Release(() => _nav?.Dispose());
            _navButtons.Clear();
            _activeButton = null;
            _studioLinks.Clear();
        }

        private bool _closingForHost;
        internal void CloseForHost()
        {
            if (IsDisposed) return;
            _closingForHost = true;
            Close();
            if (!IsDisposed || !WindowOwnersReleased) throw new InvalidOperationException("Main window owners did not release during host shutdown.");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveWindowOpacity();
            if (!_closingForHost && e.CloseReason == CloseReason.UserClosing && AppSettings.Load().MinimizeToTray)
            {
                e.Cancel = true;
                // Φεύγουμε από βαριές σελίδες (live equalizer: WASAPI capture + timer 25Hz) ώστε να μην
                // τρέχουν αόρατες στο παρασκήνιο.
                if (_currentPageKey is "AudioEnhancement" or "Performance") NavigateTo("Dashboard");
                SaveWindowPlacement();
                Hide();
                return;
            }
            // Πραγματικό κλείσιμο (έξοδος/shutdown): αποθήκευση ΤΩΡΑ, όσο τα widgets ζουν ακόμα.
            if (!_hostedByTray || e.CloseReason != CloseReason.UserClosing)
            {
                try { WorkspaceProfileService.SaveLastSessionOnce(); } catch { }
            }
            SaveWindowPlacement();
            base.OnFormClosing(e);
        }

        /// <summary>2.6.0: remembers where the window was, per screen (restored on the next start; a removed screen falls back to the primary one).</summary>
        private void SaveWindowPlacement()
        {
            try
            {
                if (WindowState == FormWindowState.Minimized) return;
                var s = AppSettings.Load();
                Opsis.UI.WindowMemory.Capture(this, s.WindowMemory);
                s.Save();
            }
            catch (Exception ex) { RotatingLogger.Write($"WindowMemory.Capture: {ex.Message}"); }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateAnimationTimers();
            if (_content == null || _content.IsDisposed || Disposing || IsDisposed || _windowOwnersReleased) return;
            // The dashboard has no editable draft. Release its actual view
            // when hidden, leaving navigation and desktop services intact.
            if (!Visible && _currentPageKey == "Dashboard" && _content.Controls.Count != 0)
            {
                _parkedDashboardScroll = _content.Controls[0] is ScrollableControl scroll ? -scroll.AutoScrollPosition.Y : 0;
                _dashboardParked = true;
                DisposeChildren(_content);
            }
            else if (Visible && _dashboardParked)
            {
                _dashboardParked = false;
                if (_currentPageKey != "Dashboard") return;
                SafeBuildPage("Dashboard", ShowDashboard);
                if (_content.Controls.Count != 0 && _content.Controls[0] is ScrollableControl restored)
                    restored.AutoScrollPosition = new Point(0, _parkedDashboardScroll);
            }
        }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); UpdateAnimationTimers(); }

        // Controls.Clear() ΜΟΝΟ αφαιρεί — δεν κάνει Dispose. Οι σελίδες Widgets/DeskZones/DeskStrip ξαναχτίζουν
        // τις λίστες τους κάθε 2s, άρα πριν διέρρεαν panels/labels/buttons/Regions συνεχώς όσο ήταν ανοιχτή η σελίδα.
        private static void DisposeChildren(Control parent)
        {
            foreach (Control child in parent.Controls.Cast<Control>().ToList()) child.Dispose();
            parent.Controls.Clear();
        }

        private void RebuildSidebarNav()
        {
            if (_windowOwnersReleased || Disposing || IsDisposed) return;
            if (!_usesStudio) { _studioNavTips?.Dispose(); _studioNavTips = null; }
            DisposeChildren(_nav);
            _navButtons.Clear();
            _activeButton = null;
            AddNavButton(_nav, LocalizationManager.T("Nav.Dashboard"), "Dashboard", ShowDashboard, 1);
            AddNavButton(_nav, OpsisStrings.T("ui.theme.title"), "Theme", ShowTheme, (string?)null);
            AddNavButton(_nav, LocalizationManager.T("Nav.Personalization"), "Personalization", ShowPersonalization, 0);
            AddNavButton(_nav, LocalizationManager.T("Nav.Wallpaper"), "Wallpaper", ShowWallpaper, 4);
            AddNavButton(_nav, LocalizationManager.T("Nav.Widgets"), "Widgets", ShowWidgets, 2);
            AddNavButton(_nav, LocalizationManager.T("Nav.DeskZones"), "DeskZones", ShowDeskZones, 3);
            AddNavButton(_nav, LocalizationManager.T("DeskZones.SectionContainers"), "DeskContainers", ShowDeskContainers, (string?)null);
            AddNavButton(_nav, LocalizationManager.T("Personalization.SectionDeskStrip"), "DeskStrip", ShowDeskStrip, (string?)null);
            AddNavButton(_nav, "Desk Music Visualizer", "DeskMusicVisualizer", ShowDeskMusicVisualizer, (string?)null);
            if (Services.MediaSuiteDetector.IsInstalled())
                AddNavButton(_nav, LocalizationManager.T("Nav.AudioEnhancement"), "AudioEnhancement", ShowAudioEnhancement, (string?)null);
            AddNavButton(_nav, LocalizationManager.T("Nav.Performance"), "Performance", ShowPerformance, 5);
            AddNavButton(_nav, LocalizationManager.T("Nav.Automation"), "Automation", ShowAutomation, 8);
            AddNavButton(_nav, LocalizationManager.T("Nav.Settings"), "Settings", ShowSettings, 6);
            // Σελίδες των plugin (π.χ. News Crawler) — μπαίνουν πριν το "Σχετικά" που μένει τελευταίο.
            foreach (var pluginItem in Services.PluginHost.Instance.GetNavigationItems())
            {
                var captured = pluginItem;
                AddNavButton(_nav, Services.PluginHost.TitleOf(captured), "plugin:" + captured.Key, () => ShowPluginPage(captured), (string?)null);
            }
            // "Σχετικά" ζητήθηκε ρητά να είναι το ΤΕΛΕΥΤΑΙΟ στοιχείο του nav, κάτω από τη
            // "Διαχείριση Ήχου" (πριν ήταν ανάποδα).
            AddNavButton(_nav, LocalizationManager.T("Nav.About"), "About", ShowAbout, 9);

            if (_usesStudio)
            {
                RebuildStudioNavigation();
                ColorStudioChrome();
            }
            else if (_sidebarCollapsed) foreach (var btn in _navButtons.Values) btn.Collapsed = true;
            if (_navButtons.TryGetValue(_currentPageKey, out var active)) SetActiveButton(active);
            EnsureSidebarFits();
        }

        // Plugins add pages to the side menu: the window grows (up to the screen) so the whole menu stays visible; if the screen is too small the menu scrolls.
        private void EnsureSidebarFits()
        {
            if (_usesStudio || !IsHandleCreated) return;
            void Fit()
            {
                if (_usesStudio || _windowOwnersReleased || IsDisposed || Disposing || WindowState != FormWindowState.Normal) return;
                PerformLayout();                       // the sizes below are only right once the layout of the sidebar has run
                var buttons = _nav.Controls.OfType<NavButton>().ToList();
                if (buttons.Count > 0)
                {
                    _navBaseHeight ??= buttons[0].Height;
                    foreach (var b in buttons) b.Height = _navBaseHeight.Value;   // start from the normal size every time
                }
                int need = _nav.Padding.Vertical + _nav.Controls.Cast<Control>().Sum(c => c.Height + c.Margin.Vertical);
                int missing = need - _nav.ClientSize.Height;
                if (missing > 0)
                {
                    var wa = Screen.FromControl(this).WorkingArea;
                    int newHeight = Math.Min(Height + missing + 8, wa.Height);
                    if (newHeight > Height)
                    {
                        Height = newHeight;
                        if (Bottom > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
                    }
                }
                // Still not enough room (a small screen, many plugins): make the entries a little lower so that EVERY entry is visible.
                if (need > _nav.ClientSize.Height + 1 && buttons.Count > 0)
                {
                    int per = (_nav.ClientSize.Height - _nav.Padding.Vertical - (_nav.Controls.Count - buttons.Count) * 24) / buttons.Count;
                    foreach (var b in buttons) b.Height = Math.Clamp(per - b.Margin.Vertical, 28, _navBaseHeight ?? 40);
                    need = _nav.Padding.Vertical + _nav.Controls.Cast<Control>().Sum(c => c.Height + c.Margin.Vertical);
                }
                _nav.AutoScroll = need > _nav.ClientSize.Height + 1;
            }
            // Twice: once now, and once after the window has settled (with BOTH plugins - News Crawler and Appearance - the first pass ran before the
            // final layout, so the last tabs stayed hidden below the visible area).
            if (!_sidebarFitQueued)
            {
                _sidebarFitQueued = true;
                BeginInvoke(new Action(() => { _sidebarFitQueued = false; Fit(); }));
            }
            if (_sidebarFitTimer == null)
            {
                _sidebarFitTimer = new System.Windows.Forms.Timer { Interval = 600 };
                _sidebarFitTimer.Tick += (_, _) => { _sidebarFitTimer?.Stop(); Fit(); };
            }
            _sidebarFitTimer.Stop();
            _sidebarFitTimer.Start();
        }

        private void ApplyChromeColors()
        {
            RefreshSkinPalette();
            BackColor = CurrentSkinColors.Background;
            ForeColor = CurrentSkinColors.Text;
            if (!_usesStudio)
            {
                _sidebar.BackColor = UiTheme.NavBackground;
                _sidebarLayout.BackColor = UiTheme.NavBackground;
                _brandPanel.BackColor = UiTheme.NavBackground;
                _brandDot.BackColor = UiTheme.NavBackground;
                _brandLabel.ForeColor = UiTheme.TextPrimary;
                _brandSubLabel.ForeColor = UiTheme.TextMuted;
                _brandVersionLabel.ForeColor = UiTheme.TextMuted;
            }
            _content.BackColor = UiTheme.PageBackground;
            _header.BackColor = UiTheme.PageBackground;
            _headerRule.BackColor = UiTheme.Border;
            _pageTitle.ForeColor = UiTheme.TextPrimary;
            _status.BackColor = UiTheme.NavBackground;
            _statusLabel.ForeColor = UiTheme.TextSecondary;
            if (_usesStudio) ColorStudioChrome();
            ColorUniversalSearch();

            int useDark = UiTheme.Background.GetBrightness() < 0.5f ? 1 : 0;
            try { if (IsHandleCreated) DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)); }
            catch (DllNotFoundException) { }

            if (IsHandleCreated)
            {
                RefreshMainWindowBackdrop();
                GlassBlur.ApplyRoundedCorners(Handle);
            }

            Invalidate(true);
        }

        private NavButton AddNavButton(Control parent, string text, string key, Action action, int shortcutIndex) =>
            AddNavButton(parent, text, key, action, $"Ctrl+{shortcutIndex}");

        private NavButton AddNavButton(Control parent, string text, string key, Action action, string? shortcutLabel)
        {
            var button = new NavButton(key, text) { Width = _usesStudio ? 164 : 184 };
            // One tooltip owner for the active navigation, not one native
            // tooltip per button (and none for detached Studio route controls).
            if (!_usesStudio && shortcutLabel != null)
            {
                _studioNavTips ??= new ToolTip { InitialDelay = 300, AutoPopDelay = 4000 };
                _studioNavTips.SetToolTip(button, $"{text} ({shortcutLabel})");
            }
            button.Click += (_, _) =>
            {
                _currentPageKey = key;
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                Control? newPage = null;
                void FirstPaint(object? sender, PaintEventArgs e)
                {
                    if (newPage != null) newPage.Paint -= FirstPaint;
                    elapsed.Stop();
                    UiResourceAudit.Mark("page-first-paint", key + ":" + elapsed.ElapsedMilliseconds);
                    if (elapsed.ElapsedMilliseconds > 3000)
                        RotatingLogger.Write($"Slow page first paint: {key}, {elapsed.ElapsedMilliseconds} ms");
                }
                void NewControl(object? sender, ControlEventArgs e)
                {
                    _content.ControlAdded -= NewControl;
                    newPage = e.Control;
                    if (newPage != null) newPage.Paint += FirstPaint;
                }
                _content.ControlAdded += NewControl;
                try { SafeBuildPage(key, action); }
                finally
                {
                    // If the builder reused content and did not add a control, avoid a lingering handler.
                    _content.ControlAdded -= NewControl;
                }
            };
            button.Click += (_, _) => SetActiveButton(button);
            button.Click += (_, _) => Services.UiSounds.PlayClick();
            parent.Controls.Add(button);
            _navButtons[key] = button;
            return button;
        }

        /// <summary>Επιτρέπει σε εξωτερικό caller (π.χ. το tray context menu) να ανοίξει το
        /// κύριο παράθυρο κατευθείαν σε συγκεκριμένη σελίδα αντί για το Dashboard.</summary>
        /// <summary>The keys of the pages in the side menu (plugin pages included), for the click audit.</summary>
        public IReadOnlyList<string> PageKeys => _navButtons.Keys.ToList();

        /// <summary>The page being shown, without the navigation and title bar (used by the click audit).</summary>
        internal Control ContentArea => _content;

        internal double? MeasurePagePaint(string key, Action<int> pump)
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            double? firstPaint = null;
            Control? page = null;
            void Painted(object? sender, PaintEventArgs args) => firstPaint ??= elapsed.Elapsed.TotalMilliseconds;
            void Added(object? sender, ControlEventArgs args)
            {
                if (page != null) page.Paint -= Painted;
                page = args.Control;
                if (page != null) page.Paint += Painted;
            }
            _content.ControlAdded += Added;
            try
            {
                NavigateTo(key);
                while (firstPaint == null && elapsed.ElapsedMilliseconds < 1000 && !IsDisposed) pump(10);
                return firstPaint;
            }
            finally
            {
                _content.ControlAdded -= Added;
                if (page != null) page.Paint -= Painted;
            }
        }

        public void NavigateTo(string pageKey)
        {
            if (pageKey == "WeatherSettings")
            {
                // A widget shortcut opens the sole shared location editor.
                NavigateTo("Wallpaper");
                _lastPageKey = null;
                SafeBuildPage("Wallpaper", ShowWallpaperDetails);
                var city = _content.Controls.Find("wallpaper-weather-location-search", true).OfType<TextBox>().FirstOrDefault();
                if (city != null && IsHandleCreated)
                    BeginInvoke(new Action(() =>
                    {
                        if (city.IsDisposed) return;
                        if (_content.Controls.OfType<ScrollableControl>().FirstOrDefault() is { } page)
                            page.ScrollControlIntoView(city);
                        city.Focus();
                    }));
                return;
            }
            if (pageKey == "RecoverySafety")
            {
                _personalizationSection = "recovery";
                _lastPageKey = null;
                pageKey = "Personalization";
            }
            if (pageKey == "Profiles") pageKey = "Automation";
            if (pageKey == "AudioEnhancement" && !_navButtons.ContainsKey(pageKey) && Services.MediaSuiteDetector.IsInstalled())
                RebuildSidebarNav();
            if (pageKey.StartsWith("plugin:", StringComparison.Ordinal) && !_navButtons.ContainsKey(pageKey) &&
                Services.PluginHost.Instance.GetNavigationItems().Any(item => "plugin:" + item.Key == pageKey))
                RebuildSidebarNav();
            if (_navButtons.TryGetValue(pageKey, out var button))
                button.PerformClick();
        }

        /// <summary>Notify screen readers about a successfully restored workspace.</summary>
        private void AnnounceActiveProfile(string profile)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired) { BeginInvoke((Action)(() => AnnounceActiveProfile(profile))); return; }
            string announcement = StudioText("Active profile: ", "Ενεργό προφίλ: ") + profile;
            AccessibleDescription = announcement;
            _profileLive.Announce(announcement);
            AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1);
            ShowStatus(announcement, StatusKind.Info);
        }

        private void SetActiveButton(NavButton button)
        {
            if (_activeButton != null)
            {
                _activeButton.IsActive = false;
                _activeButton.Invalidate();
            }

            _activeButton = button;
            if (_usesStudio) UpdateStudioNavigation();
            _activeButton.IsActive = true;
            _activeButton.Invalidate();
        }

        // Απλό double-buffered Panel για το owner-draw λογότυπο — χωρίς αυτό, οι συχνές
        // Invalidate() κλήσεις του animation timer προκαλούσαν εμφανές flicker.
        private sealed class PulsingLogoPanel : Panel
        {
            public PulsingLogoPanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }
        }

        // Header background: 3 πολύ χαμηλής έντασης κυματιστές γραμμές που ταξιδεύουν αργά,
        // πίσω από τον τίτλο κάθε σελίδας — ζητήθηκε ρητά "κινούμενο φόντο με κύματα".
        private sealed class HeaderWavePanel : Panel
        {
            private readonly Func<double> _getT;
            public HeaderWavePanel(Func<double> getT)
            {
                _getT = getT;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(UiTheme.PageBackground); // Clear, not an antialiased FillRectangle: that leaves a faint line on the edge pixels

                double t = _getT();
                var colors = new[] { UiTheme.AccentCyan, UiTheme.AccentBlue, UiTheme.AccentCyan };
                for (int i = 0; i < 3; i++)
                {
                    double phase = t * (0.5 + i * 0.15) + i * 1.7;
                    double amp = 6 + i * 3;
                    double baseline = Height * (0.35 + i * 0.28);
                    var pts = new System.Collections.Generic.List<PointF>();
                    for (int x = 0; x <= Width; x += 16)
                        pts.Add(new PointF(x, (float)(baseline + Math.Sin(phase + x * 0.012) * amp)));
                    if (pts.Count < 2) continue;
                    using var pen = new Pen(Color.FromArgb(HeaderWaveStyle.Alpha(UiTheme.PageBackground, colors[i], i), colors[i]), 2f) { LineJoin = LineJoin.Round };
                    g.DrawLines(pen, pts.ToArray());
                }
            }
        }

        // Owner-draw nav item: εικονίδιο (Segoe Fluent Icons) + ετικέτα, με accent bar και
        // hover/active state. Βασισμένο σε Panel (όχι Button) — ένα ButtonBase-specific quirk
        // (η αυτόματη "default button" ειδοποίηση του Form προς το πρώτο Button ενός container)
        // εμπόδιζε ολοκληρωτικά το πρώτο owner-draw Button του sidebar να ζωγραφιστεί ποτέ.
        private sealed class NavButton : Panel
        {
            private readonly string _iconKey;
            private bool _hover;
            private bool _collapsed;
            public bool IsActive { get; set; }
            public new event EventHandler? Click;

            // Σε "συμπτυγμένη" λειτουργία δείχνει ΜΟΝΟ το (μεγαλύτερο, κεντραρισμένο) εικονίδιο —
            // ζητήθηκε ρητά: το πλευρικό μενού να μπορεί να συμπτύσσεται με μεγαλύτερα εικονίδια.
            public bool Collapsed
            {
                get => _collapsed;
                set
                {
                    if (_collapsed == value) return;
                    _collapsed = value;
                    // 56 (όχι ίσο με το πλήρες πλάτος του container, 64) — σκόπιμο περιθώριο
                    // ασφαλείας ώστε τίποτα να μην ακουμπάει/κόβεται στο δεξί άκρο, ό,τι κι αν
                    // προκαλούσε το προηγούμενο ζήτημα ("κόβονται τα εικονίδια").
                    if (!SuppressWidth) ApplyWidth();
                    Invalidate();
                }
            }

            // 1.7.8 - κατά το animation του sidebar το πλάτος του κάθε κουμπιού ΑΚΟΛΟΥΘΕΙ το πλάτος του sidebar
            // (ορίζεται από το MainWindow ανά καρέ) αντί να πηδά αμέσως 56 <-> 184 - αυτό προκαλούσε τα "κύματα".
            public bool SuppressWidth { get; set; }
            public void ApplyWidth() => Width = _collapsed ? 56 : 184;



            // Tooltip με τη συντόμευση πληκτρολογίου (π.χ. "Widgets (Ctrl+2)") — πάντα ορατό,
            // όχι μόνο στη συμπτυγμένη λειτουργία, ώστε οι συντομεύσεις να είναι ανακαλύψιμες
            // μέσα στο ίδιο το UI (ζητήθηκε ρητά στο roadmap).
            public NavButton(string iconKey, string text)
            {
                _iconKey = iconKey;
                Text = text;
                Height = 42;
                Margin = new Padding(0, 0, 0, 4);
                TabStop = false;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
                MouseEnter += (_, _) => { _hover = true; Invalidate(); };
                MouseLeave += (_, _) => { _hover = false; Invalidate(); };
                MouseUp += (_, e) => { if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)) Click?.Invoke(this, EventArgs.Empty); };
            }

            public void PerformClick() => Click?.Invoke(this, EventArgs.Empty);

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var iconColor = IsActive ? UiTheme.AccentCyan : UiTheme.TextSecondary;

                // Συμπτυγμένη λειτουργία: ξεχωριστό, τετράγωνο πλακίδιο-κουμπί (όχι το ίδιο
                // επίμηκες pill του πλήρους sidebar) με μεγαλύτερο εικονίδιο — ζητήθηκε ρητά
                // "τετράγωνα κουμπιά" + μεγαλύτερα εικονίδια στη σύμπτυξη.
                if (_collapsed)
                {
                    // Το πλακίδιο ήταν 42 px μέσα σε κουμπί ύψους 42 px: το κάτω περίγραμμα κοβόταν και το πάνω έβγαινε παχύτερο.
                    // Τώρα 40 px με 1 px περιθώριο, και το περίγραμμα πέφτει ακριβώς πάνω σε pixel (offset 0,5), ίδιο πάχος σε όλες τις πλευρές.
                    const int tile = 40;
                    var tileRect = new Rectangle((Width - tile) / 2, (Height - tile) / 2, tile - 1, tile - 1);
                    var bg = IsActive ? UiTheme.SurfaceHover : (_hover ? UiTheme.Surface : UiTheme.NavBackground);
                    g.TranslateTransform(0.5f, 0.5f);
                    using (var bgBrush = new SolidBrush(bg))
                    using (var path = UiTheme.RoundedPath(tileRect, 6))
                        g.FillPath(bgBrush, path);
                    using (var borderPen = new Pen(IsActive ? UiTheme.AccentCyan : UiTheme.Border, IsActive ? 1.6f : 1f))
                    using (var path = UiTheme.RoundedPath(tileRect, 6))
                        g.DrawPath(borderPen, path);
                    g.ResetTransform();

                    const int iconSize = 26;
                    IconRenderer.Draw(g, _iconKey, new RectangleF(tileRect.X + (tile - iconSize) / 2f, tileRect.Y + (tile - iconSize) / 2f, iconSize, iconSize), iconColor);
                    return;
                }

                var expandedBg = IsActive ? UiTheme.SurfaceHover : (_hover ? UiTheme.Surface : UiTheme.NavBackground);
                using (var bgBrush = new SolidBrush(expandedBg))
                using (var path = UiTheme.RoundedPath(new Rectangle(4, 2, Width - 8, Height - 4), 8))
                    g.FillPath(bgBrush, path);

                if (IsActive)
                {
                    using var accentBrush = new SolidBrush(UiTheme.AccentCyan);
                    g.FillRectangle(accentBrush, 0, 8, 3, Height - 16);
                }

                IconRenderer.Draw(g, _iconKey, new RectangleF(14, (Height - 20) / 2f, 20, 20), iconColor);

                var textColor = IsActive ? UiTheme.TextPrimary : UiTheme.TextSecondary;
                using var textFont = new Font("Segoe UI", 9.5f, IsActive ? FontStyle.Bold : FontStyle.Regular);
                TextRenderer.DrawText(g, Text, textFont, new Rectangle(42, 0, Math.Max(1, Width - 50), Height), textColor,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }

        // Μικρό κουμπί σύμπτυξης/επέκτασης στο κάτω μέρος του sidebar — το βέλος αλλάζει
        // κατεύθυνση ανάλογα με την τρέχουσα κατάσταση.
        private sealed class SidebarToggleButton : Panel
        {
            private bool _hover;
            private bool _collapsed;
            public new event EventHandler? Click;

            public bool Collapsed { get => _collapsed; set { _collapsed = value; Invalidate(); } }

            public SidebarToggleButton()
            {
                Dock = DockStyle.Fill;
                Cursor = Cursors.Hand;
                // ResizeRedraw: το κουμπί ξαναζωγραφίζεται σε ΚΑΘΕ αλλαγή πλάτους (animation) ώστε το βέλος να μένει
                // κεντραρισμένο και να μη μένουν υπολείμματα ("κυματισμοί") από παλιά καρέ.
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                MouseEnter += (_, _) => { _hover = true; Invalidate(); };
                MouseLeave += (_, _) => { _hover = false; Invalidate(); };
                MouseUp += (_, e) => { if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)) Click?.Invoke(this, EventArgs.Empty); };
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (_hover)
                {
                    using var bg = new SolidBrush(UiTheme.Surface);
                    using var path = UiTheme.RoundedPath(new Rectangle(4, 2, Width - 8, Height - 4), 8);
                    g.FillPath(bg, path);
                }
                using var pen = new Pen(UiTheme.TextSecondary, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                float cx = Width / 2f, cy = Height / 2f;
                float dir = _collapsed ? 1 : -1;
                g.DrawLines(pen, new[] { new PointF(cx + 3 * dir, cy - 5), new PointF(cx - 3 * dir, cy), new PointF(cx + 3 * dir, cy + 5) });
            }
        }

        // Ζωντανή animation (ease-out) για το πλάτος του sidebar κατά τη σύμπτυξη/επέκταση —
        // ζητήθηκε ρητά "εφέ κύλισης" αντί για στιγμιαία αλλαγή μεγέθους.
        private void ToggleSidebarCollapsed()
        {
            _sidebarCollapsed = !_sidebarCollapsed;
            var appSettings = AppSettings.Load();
            appSettings.SidebarCollapsed = _sidebarCollapsed;
            appSettings.Save();

            // Η σειρά έχει σημασία (πριν όχι — αυτό έδινε ένα "άκυρο" απότομο snap): όταν
            // ΣΥΜΠΤΥΣΣΟΥΜΕ, πρώτα ζωγραφίζουμε πλήρες μενού που απλά στενεύει/κόβεται καθώς
            // τρέχει το animation, και ΜΟΝΟ όταν φτάσει στο τελικό στενό πλάτος αλλάζουμε σε
            // τετράγωνα πλακίδια/μεγάλα εικονίδια. Όταν ΕΠΕΚΤΕΙΝΟΥΜΕ, κάνουμε το αντίστροφο:
            // πρώτα ετοιμάζουμε την πλήρη διάταξη, μετά φαρδαίνει το sidebar να την αποκαλύψει.
            if (_sidebarCollapsed)
                AnimateSidebarWidth(SidebarCollapsedWidth, () => ApplySidebarCollapsedVisuals(true));
            else
            {
                ApplySidebarCollapsedVisuals(false);
                _collapseToggle.Collapsed = true; // το βέλος αλλάζει κατεύθυνση ΜΟΝΟ όταν τελειώσει η επέκταση
                AnimateSidebarWidth(SidebarExpandedWidth, () => _collapseToggle.Collapsed = false);
            }
        }

        // Με πλάτος sidebar 64px στη συμπτυγμένη λειτουργία και το ΙΔΙΟ Padding(16,...,16,...)
        // του πλήρους sidebar, το χρησιμοποιήσιμο πλάτος έπεφτε στα 32px — μικρότερο από το
        // λογότυπο (48px) και τα τετράγωνα πλακίδια των κουμπιών (48px), δηλαδή "δεν χωρούσαν".
        // Εδώ μειώνουμε το πλευρικό padding ΚΑΙ ξαναμεγεθύνουμε/κεντράρουμε το λογότυπο ώστε να
        // χωράει σωστά στο πραγματικά διαθέσιμο πλάτος.
        private void ApplySidebarCollapsedVisuals(bool collapsed)
        {
            _sidebar.Padding = collapsed ? new Padding(8, 20, 8, 12) : new Padding(16, 20, 16, 12);

            // Ζητήθηκε ρητά "όταν το πλευρικό μενού γίνεται μόνο εικονίδια να μην μικραίνει το
            // εικονίδιο της εφαρμογής & να είναι aligned με εκείνα του πλευρικού μενού" — πριν
            // μίκραινε (48->40) και κεντραριζόταν ανεξάρτητα μέσα στο usableWidth, όχι στο ίδιο
            // σημείο με τα τετράγωνα πλακίδια (42px) των NavButton, που κεντράρονται μέσα στο δικό
            // τους πλάτος 56px (δηλ. κέντρο στο x=28 μέσα στο padded περιεχόμενο). Το λογότυπο
            // μένει πλέον στο ΙΔΙΟ μέγεθος (48) και στο ίδιο κέντρο (x=28) με τα nav εικονίδια.
            const int logoSizeFixed = 48;
            const int navTileCenterX = 28;
            if (collapsed)
            {
                _brandDot.Size = new Size(logoSizeFixed, logoSizeFixed);
                _brandDot.Location = new Point(navTileCenterX - logoSizeFixed / 2, 6);
            }
            else
            {
                _brandDot.Size = new Size(logoSizeFixed, logoSizeFixed);
                _brandDot.Location = new Point(0, 2);
            }

            _collapseToggle.Collapsed = collapsed;
            _brandLabel.Visible = !collapsed;
            _brandSubLabel.Visible = !collapsed;
            _brandVersionLabel.Visible = !collapsed;
            foreach (var btn in _navButtons.Values) { btn.Collapsed = collapsed; btn.Refresh(); }
            _nav.Refresh();
        }

        private void AnimateSidebarWidth(int targetWidth, Action? onComplete = null)
        {
            // Η ρύθμιση "Animations" (Ρυθμίσεις → Εκκίνηση) δεν είχε καμία επίδραση — τώρα την τηρούμε.
            // Cancel an earlier transition even when animations were just disabled.
            _sidebarAnimTimer?.Stop();
            _sidebarAnimTimer?.Dispose();
            _sidebarAnimTimer = null;
            if (!AppSettings.Load().EnableAnimations)
            {
                _sidebar.Width = targetWidth;
                foreach (var btn in _navButtons.Values) { btn.SuppressWidth = false; btn.ApplyWidth(); }
                onComplete?.Invoke();
                _nav.Invalidate(true);
                _sidebar.Invalidate(true);
                return;
            }
            int startWidth = _sidebar.Width;
            // 1.7.8 - animation βασισμένη στον ΠΡΑΓΜΑΤΙΚΟ χρόνο (220 ms, ease-out cubic) αντί για 10 σταθερά βήματα:
            // ο timer των WinForms έχει ανάλυση ~15 ms, οπότε τα 10 βήματα ήταν λίγα/ανομοιόμορφα (σκαλοπάτια).
            // Το πλάτος κάθε κουμπιού μενού ακολουθεί το πλάτος του sidebar ανά καρέ, ώστε περιεχόμενο και κουμπί
            // να μένουν κεντραρισμένα χωρίς να "πηδούν".
            const double durationMs = 220;
            foreach (var btn in _navButtons.Values) btn.SuppressWidth = true;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var animation = new System.Windows.Forms.Timer { Interval = 8 };
            _sidebarAnimTimer = animation;
            animation.Tick += (_, _) =>
            {
                if (!ReferenceEquals(_sidebarAnimTimer, animation) || IsDisposed || Disposing) return;
                double t = Math.Min(1.0, clock.Elapsed.TotalMilliseconds / durationMs);
                double eased = 1 - Math.Pow(1 - t, 3);
                int w = (int)Math.Round(startWidth + (targetWidth - startWidth) * eased);
                if (w != _sidebar.Width)
                {
                    _sidebar.Width = w;
                    int usable = Math.Max(56, w - _sidebar.Padding.Horizontal);
                    foreach (var btn in _navButtons.Values) btn.Width = Math.Clamp(usable, 56, 184);
                }
                if (t >= 1.0)
                {
                    animation.Stop();
                    animation.Dispose();
                    _sidebarAnimTimer = null;
                    _sidebar.Width = targetWidth;
                    foreach (var btn in _navButtons.Values) { btn.SuppressWidth = false; btn.ApplyWidth(); }
                    onComplete?.Invoke();
                    _nav.Invalidate(true);
                    _sidebar.Invalidate(true);
                }
            };
            animation.Start();
        }

        // Σελίδα που παρέχεται από plugin. Αν το plugin αποτύχει να φτιάξει τη σελίδα, δείχνουμε μήνυμα αντί να ρίξουμε το Opsis.
        private void ShowPluginPage(OpsisNewsCrawler.Plugin.Abstractions.PluginNavigationItem item)
        {
            Control page;
            try { page = item.CreatePage(); }
            catch (Exception ex)
            {
                page = new Label { Text = "Plugin error: " + ex.Message, ForeColor = UiTheme.TextSecondary, AutoSize = true, Padding = new Padding(24) };
            }
            SetPage(Services.PluginHost.TitleOf(item), page); // ένα κλειδί που λείπει από τα locale files εμφανίζεται ως το ίδιο το κείμενο
        }

        // Ίδια λογική με το ShowPluginPage παρακάτω, εφαρμοσμένη ΚΑΙ στις ενσωματωμένες σελίδες:
        // αν ένας page builder ρίξει exception στα μισά του χτισίματος, δείχνουμε μήνυμα σφάλματος
        // αντί για μισοχτισμένη/κενή σελίδα, και το καταγράφουμε ώστε να μην εξαφανίζεται σιωπηλά
        // (ζητήθηκε ρητά μετά από αναφορά χρήστη για κενή σελίδα Wallpaper χωρίς καταγεγραμμένο σφάλμα).
        private void SafeBuildPage(string key, Action builder)
        {
            try { builder(); }
            catch (Exception ex)
            {
                LogPageError(key, ex);
                _currentPageKey = key;
                var errorPage = new Label { Name = "opsis-page-build-error", Text = "Page error: " + ex.Message, ForeColor = UiTheme.TextSecondary, AutoSize = true, Padding = new Padding(24) };
                SetPage(key, errorPage);
            }
        }

        private static void LogPageError(string key, Exception ex)
        {
            try
            {
                var path = Path.Combine(AppPaths.AppDataFolder, "ui-errors.log");
                File.AppendAllText(path, $"[{DateTime.Now:O}] Page '{key}' failed to build: {ex}\n");
            }
            catch (Exception) { /* logging must never itself throw */ }
        }

        private void SetPage(string titleKey, Control control)
        {
            _pageTitle.Text = LocalizationManager.T(titleKey);
            Flicker.BatchRedraw(_content, () => SetPageCore(control));
        }

        // #90: Each disabled command is explained IN its page instead of
        // silently appearing grey. Specific descriptions take precedence; the
        // generic fallback does not pretend to know a missing prerequisite.
        private void WireDisabledActionReasons(Control page)
        {
            if (page is not FlowLayoutPanel flow) return;
            var actions = new List<Button>();
            static void Collect(Control parent, List<Button> buttons)
            {
                foreach (Control item in parent.Controls)
                {
                    if (item is Button button) buttons.Add(button);
                    if (item.HasChildren) Collect(item, buttons);
                }
            }
            Collect(page, actions);
            if (actions.Count == 0) return;
            var explanation = new Label
            {
                AutoSize = true, MaximumSize = new Size(700, 0),
                ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody,
                AccessibleRole = AccessibleRole.StaticText, Visible = false,
                Margin = new Padding(6, 2, 6, 8)
            };
            void Refresh()
            {
                if (explanation.IsDisposed) return;
                var disabled = actions.Where(x => !x.IsDisposed && x.Visible && !x.Enabled).ToArray();
                explanation.Visible = disabled.Length != 0;
                explanation.Text = string.Join(Environment.NewLine, disabled.Select(button =>
                {
                    string caption = new[] { button.Text, button.AccessibleName, button.Name }
                        .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? StudioText("Action", "Ενέργεια");
                    caption = caption.Replace('\r', ' ').Replace('\n', ' ').Trim();
                    string reason = !string.IsNullOrWhiteSpace(button.AccessibleDescription)
                        ? button.AccessibleDescription
                        : StudioText("Unavailable while prerequisites are missing or an operation is in progress.",
                            "Μη διαθέσιμο όσο λείπουν προϋποθέσεις ή εκτελείται κάποια ενέργεια.");
                    return caption + ": " + reason;
                }));
            }
            foreach (var button in actions)
            {
                button.EnabledChanged += (_, _) => Refresh();
                button.VisibleChanged += (_, _) => Refresh();
            }
            flow.Controls.Add(explanation);
            Refresh();
        }

        private void SetPageCore(Control control)
        {
            if (_dashboardParked && !Visible && _currentPageKey == "Dashboard")
            {
                control.Dispose();
                return;
            }
            _dashboardParked = false;
            StyleStudioInputs(control);
            ApplySkinColors(control);
            WireDisabledActionReasons(control);
            _visitedSearchText[_currentPageKey] = PageSearch.TextOf(control);
            _content.SuspendLayout();
            // ΔΙΟΡΘΩΣΗ πραγματικού bug: Controls.Clear() αφαιρεί τα child controls από τη συλλογή
            // αλλά ΔΕΝ τα κάνει Dispose — έτσι το παλιό page panel (π.χ. του Audio Enhancement, με
            // το δικό του System.Windows.Forms.Timer) έμενε "ορφανό" αλλά ζωντανό, ο Timer του
            // συνέχιζε να τρέχει επ' άπειρον, και το panel.Disposed cleanup ΠΟΤΕ δεν εκτελούνταν
            // ντετερμινιστικά στο UI thread — μόνο (ενδεχομένως) αργότερα από τον GC finalizer σε
            // ΔΙΑΦΟΡΕΤΙΚΟ thread, προκαλώντας διαλείπον NullReferenceException σε πεδία που
            // μοιράζονταν μεταξύ διαδοχικών επισκέψεων στην ίδια σελίδα. Ρητό Dispose εδώ κάνει το
            // cleanup άμεσο και στο σωστό thread.
            // a page that is rebuilt while it is shown (mode change, add/remove of items, language...) keeps the scroll position instead of jumping to the top
            int keepY = -1;
            foreach (Control old in _content.Controls) if (old is ScrollableControl sc) keepY = -sc.AutoScrollPosition.Y;
            bool samePage = _lastPageKey == _currentPageKey && keepY > 0;
            _lastPageKey = _currentPageKey;
            DisposeChildren(_content);
            control.Dock = DockStyle.Fill;
            _content.Controls.Add(control);
            _content.ResumeLayout();
            if (samePage && control is ScrollableControl target)
                BeginInvoke(new Action(() => { if (!target.IsDisposed) target.AutoScrollPosition = new Point(0, keepY); }));
        }

        internal static void RegisterDesktopHotkeys(HotkeyManager keys, Action toggleGaming, Action showWindow, bool optionalAllowed)
        {
            if (!HotkeyManager.GlobalKeyboardEnabled) return; // restore via tray or normal app activation
            keys.RegisterCtrlAlt('M', showWindow);
            if (!optionalAllowed || !RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.DesktopHotkeys) || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) return;
            RegisterOptionalDesktopHotkeys(keys, toggleGaming);
        }

        internal static void RegisterOptionalDesktopHotkeys(HotkeyManager keys, Action toggleGaming)
        {
            if (!HotkeyManager.GlobalKeyboardEnabled) return;
            keys.RegisterCtrlAlt('G', toggleGaming);
            keys.RegisterCtrlAltShift(Keys.Left, () => ZoneSnapEngine.MoveForegroundWindowToZone(ZoneSnapEngine.ZoneDirection.Left));
            keys.RegisterCtrlAltShift(Keys.Right, () => ZoneSnapEngine.MoveForegroundWindowToZone(ZoneSnapEngine.ZoneDirection.Right));
            keys.RegisterCtrlAltShift(Keys.Up, () => ZoneSnapEngine.MoveForegroundWindowToZone(ZoneSnapEngine.ZoneDirection.Up));
            keys.RegisterCtrlAltShift(Keys.Down, () => ZoneSnapEngine.MoveForegroundWindowToZone(ZoneSnapEngine.ZoneDirection.Down));
            keys.RegisterCtrlShift(Keys.Left, () => ZoneSnapEngine.FocusAdjacentZone(ZoneSnapEngine.ZoneDirection.Left));
            keys.RegisterCtrlShift(Keys.Right, () => ZoneSnapEngine.FocusAdjacentZone(ZoneSnapEngine.ZoneDirection.Right));
            keys.RegisterCtrlShift(Keys.Up, () => ZoneSnapEngine.FocusAdjacentZone(ZoneSnapEngine.ZoneDirection.Up));
            keys.RegisterCtrlShift(Keys.Down, () => ZoneSnapEngine.FocusAdjacentZone(ZoneSnapEngine.ZoneDirection.Down));
        }

        private void ShowAndActivate()
        {
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Show();
            BringToFront();
            Activate();
        }

        // Συντομεύσεις πληκτρολογίου για κάθε βασική λειτουργία της εφαρμογής (ζητήθηκε ρητά).
        // ProcessCmdKey αντί για απλό KeyDown ώστε να δουλεύουν ΟΠΟΥΔΗΠΟΤΕ μέσα στο παράθυρο,
        // ακόμη κι όταν ένα child control (π.χ. TextBox) έχει focus.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData is >= (Keys.Control | Keys.D1) and <= (Keys.Control | Keys.D9))
            {
                int index = (int)(keyData & Keys.KeyCode) - (int)Keys.D1;
                var order = new[] { "Dashboard", "Widgets", "DeskZones", "Wallpaper", "Performance", "Settings", "Profiles", "Automation", "About" };
                if (index >= 0 && index < order.Length) { NavigateTo(order[index]); return true; }
            }

            switch (keyData)
            {
                case Keys.Control | Keys.D0:
                    NavigateTo("Personalization");
                    return true;
                case Keys.Control | Keys.K:
                    OpenCommandPalette();
                    return true;
                case Keys.Control | Keys.B:
                    if (!_usesStudio) ToggleSidebarCollapsed();
                    return true;
                case Keys.Control | Keys.E:
                    if (WallpaperHostEngine.Instance.IsEnabled) WallpaperHostEngine.Instance.Disable();
                    else WallpaperHostEngine.Instance.Enable();
                    if (_currentPageKey == "Wallpaper" || _currentPageKey == "Dashboard") { if (_pageBuilders.TryGetValue(_currentPageKey, out var b)) b(); }
                    return true;
                case Keys.Control | Keys.Shift | Keys.N:
                    using (var editor = new ZoneLayoutEditorForm())
                        if (editor.ShowDialog(this) == DialogResult.OK) _statusLabel.Text = LocalizationManager.T("Status.ZonesUpdated");
                    if (_currentPageKey == "DeskZones" && _pageBuilders.TryGetValue("DeskZones", out var dzBuilder)) dzBuilder();
                    return true;
                case Keys.Control | Keys.Oemcomma:
                    NavigateTo("Settings");
                    return true;
                case Keys.F1:
                    // Drill down to the actual focused button/edit/checkbox. The page
                    // remains the fallback; controls can attach their own description.
                    var focused = FindFocusedHelpControl(this);
                    var pageTopic = _currentPageKey == "Personalization"
                        ? "Personalization / " + _personalizationSection : _currentPageKey;
                    HelpForm.ShowSingle(this, VersionHistory, HelpSection.Instructions,
                        pageTopic, HelpForm.ControlTopic(focused), HelpForm.ControlDescription(focused));
                    return true;
                case Keys.F5:
                    if (_pageBuilders.TryGetValue(_currentPageKey, out var builder)) builder();
                    return true;
                case Keys.Control | Keys.Alt | Keys.F:
                    DeskFlipEngine.Show();
                    return true;
                case Keys.Control | Keys.Alt | Keys.Shift | DeskFlipEngine.ReverseShortcutKey:
                    DeskFlipEngine.ShowReverse();
                    return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static Control? FindFocusedHelpControl(Control root)
        {
            if (!root.ContainsFocus) return null;
            foreach (Control child in root.Controls)
            {
                if (!child.ContainsFocus) continue;
                return FindFocusedHelpControl(child) ?? child;
            }
            return root.Focused ? root : null;
        }

        private void ShowDashboard()
        {
            if (_usesStudio) { ShowStudioHome(); return; }
            _currentPageKey = "Dashboard";
            var panel = CreatePagePanel();
            AddHeading(panel, "OPSIS Spectrum");
            AddText(panel, LocalizationManager.T("Dashboard.Intro"));
            BuildDashboardWorkspaceContext(panel);

            var metrics = SystemMonitorService.Instance.GetSnapshot();
            // "System" card = ζωντανή σύνοψη + συντόμευση στο πλήρες System Monitor (εκεί μένει η λεπτομέρεια:
            // CPU/RAM/δίκτυο/processes). Η γραμμή κατάστασης κάτω-κάτω δείχνει μόνο ένα ambient CPU/RAM glance.
            var systemCard = AddCard(panel, LocalizationManager.T("Dashboard.SystemCardTitle"),
                string.Format(LocalizationManager.T("Dashboard.SystemCardFormat"), metrics.CpuPercent.ToString("0.0"), metrics.AvailableMemoryMb.ToString("0"), metrics.TotalMemoryMb.ToString("0"), RamUsedPercent(metrics.AvailableMemoryMb, metrics.TotalMemoryMb)),
                onClick: () => NavigateTo("Performance"));
            // WorkspaceContextPanel above already reports observed displays, visible
            // widgets and explicit saved zones. Do not query GetLayout here:
            // a dashboard read must not adopt/persist orphaned layouts.
            AddCard(panel, LocalizationManager.T("Dashboard.WallpaperCardTitle"), $"{LocalizationManager.T(WallpaperHostEngine.Instance.IsEnabled ? "Common.On" : "Common.Off")}   •   {WallpaperSettings.Load().Mode}   •   {WallpaperSettings.Load().PerformanceMode}");

            var dashboardRefreshTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            dashboardRefreshTimer.Tick += (_, _) =>
            {
                var m = SystemMonitorService.Instance.GetSnapshot();
                systemCard.Text = string.Format(LocalizationManager.T("Dashboard.SystemCardFormat"), m.CpuPercent.ToString("0.0"), m.AvailableMemoryMb.ToString("0"), m.TotalMemoryMb.ToString("0"), RamUsedPercent(m.AvailableMemoryMb, m.TotalMemoryMb));
            };
            RunWhilePageVisible(panel, dashboardRefreshTimer);
            panel.Disposed += (_, _) => dashboardRefreshTimer.Dispose();

            AddSection(panel, LocalizationManager.T("Dashboard.SectionQuickLaunch"));
            AddIconButtonGrid(panel,
                ("Widgets", LocalizationManager.T("Dashboard.QuickOpenWidgets"), (_, _) => NavigateTo("Widgets")),
                ("DeskZones", LocalizationManager.T("Dashboard.QuickEditZones"), (_, _) => { using var editor = new ZoneLayoutEditorForm(); editor.ShowDialog(this); }),
                ("Wallpaper", LocalizationManager.T("Dashboard.QuickEnableWallpaper"), (_, _) => { WallpaperHostEngine.Instance.Enable(); _statusLabel.Text = LocalizationManager.T("Dashboard.WallpaperEnabledStatus"); }),
                ("Command", LocalizationManager.T("Dashboard.QuickCommandPalette"), (_, _) => OpenCommandPalette()));

            AddSection(panel, LocalizationManager.T("Dashboard.SectionWorkspace"));
            // Τα "Work"/"Gaming"/"Focus" παραμένουν ως έχουν (ονόματα προφίλ/IconKey, βλ. σχόλιο
            // στο TrayApplicationContext) — μόνο η λέξη "Profile/Προφίλ" γύρω τους μεταφράζεται.
            string profileFmt = LocalizationManager.T("Dashboard.ProfileButtonFormat");
            AddIconButtonGrid(panel,
                ("Work", string.Format(profileFmt, "Work"), (_, _) => LoadProfileFromQuickButton("Work")),
                ("Gaming", string.Format(profileFmt, "Gaming"), (_, _) => LoadProfileFromQuickButton("Gaming")),
                ("Focus", string.Format(profileFmt, "Focus"), (_, _) => LoadProfileFromQuickButton("Focus")));
            AddDashboardNewTools(panel);
            SetPage("Page.Dashboard.Title", panel);
        }

        private void AddDashboardNewTools(Control parent)
        {
            var card = AddCardSection(parent, StudioText("New desktop tools", "Νέα εργαλεία επιφάνειας"));
            void OpenSection(string section)
            {
                _personalizationSection = section;
                _lastPageKey = null;
                NavigateTo("Personalization");
            }
            AddIconButtonGrid(card, 225,
                ("DeskContainers", StudioText("Smart containers and file rules", "Έξυπνα containers και κανόνες αρχείων"), (_, _) => NavigateTo("DeskContainers")),
                ("Theme", StudioText("Appearance presets", "Προφίλ εμφάνισης"), (_, _) => OpenSection("appearance")),
                ("DeskStrip", StudioText("Start and taskbar tools", "Εργαλεία Έναρξης και Taskbar"), (_, _) => OpenSection("start-taskbar")),
                ("Automation", StudioText("Automation and rules", "Αυτοματισμοί και κανόνες"), (_, _) => OpenSection("automation")),
                ("Restore", StudioText("Recovery and safety", "Ανάκτηση και ασφάλεια"), (_, _) => OpenSection("recovery")));
        }

        private void ShowWidgets()
        {
            _currentPageKey = "Widgets";
            var panel = CreatePagePanel();
            AddText(panel, LocalizationManager.T("Widgets.Intro"));
            // Ζητήθηκε ρητά "όλα τα widgets να έχουν το ίδιο μέγεθος" — ενιαίο προεπιλεγμένο
            // μέγεθος από τις Ρυθμίσεις αντί για διαφορετικό ανά τύπο widget (ο χρήστης μπορεί να
            // το αλλάξει μετά ανά widget, μέσω της νέας λαβής αλλαγής μεγέθους στη γωνία).
            var wds = AppSettings.Load();
            int ww = wds.WidgetDefaultWidth, wh = wds.WidgetDefaultHeight;
            AddSection(panel, LocalizationManager.T("Widgets.SectionDesktopWidgets"));
            AddIconButtonGrid(panel,
                ("SystemMonitor", LocalizationManager.T("Widgets.SystemMonitor"), (_, _) => WidgetHostEngine.Instance.RequestWidget("sysmon", 100, 100, ww, wh)),
                ("Clock", LocalizationManager.T("Widgets.Clock"), (_, _) => WidgetHostEngine.Instance.RequestWidget("clock", 450, 100, ww, wh)),
                ("Network", LocalizationManager.T("Widgets.Network"), (_, _) => WidgetHostEngine.Instance.RequestWidget("network", 100, 350, ww, wh)),
                ("AudioVisualizer", LocalizationManager.T("Widgets.AudioVisualizer"), (_, _) => WidgetHostEngine.Instance.RequestWidget("audio", 450, 350, ww, wh)),
                ("Weather", LocalizationManager.T("Widgets.Weather"), (_, _) => WidgetHostEngine.Instance.RequestWidget("weather", 800, 100, ww, wh)),
                ("Disk", LocalizationManager.T("Widgets.Disk"), (_, _) => WidgetHostEngine.Instance.RequestWidget("disk", 800, 350, ww, wh)),
                ("Settings", LocalizationManager.T("Widgets.QuickSettings"), (_, _) => WidgetHostEngine.Instance.RequestWidget("quicksettings", 1100, 100, ww, wh)),
                // Πλήρες σύνολο widgets - τα υπόλοιπα 4: quick-settings
                // (ήδη πάνω, "Settings"), notifications, media/now-playing, calendar, Bluetooth.
                ("Media", LocalizationManager.T("Widgets.Media"), (_, _) => WidgetHostEngine.Instance.RequestWidget("media", 1100, 350, ww, wh)),
                ("Notifications", LocalizationManager.T("Widgets.Notifications"), (_, _) => WidgetHostEngine.Instance.RequestWidget("notifications", 100, 600, ww, wh)),
                ("Calendar", LocalizationManager.T("Widgets.Calendar"), (_, _) => WidgetHostEngine.Instance.RequestWidget("calendar", 450, 600, ww, wh)),
                ("Bluetooth", LocalizationManager.T("Widgets.Bluetooth"), (_, _) => WidgetHostEngine.Instance.RequestWidget("bluetooth", 800, 600, ww, wh)));

            // The page can open before the plugin starts. Keep the section discoverable
            // and reconcile its existing catalog on the page's own refresh timer.
            AddSection(panel, StudioText("Additional app widgets", "Πρόσθετα widgets εφαρμογών"));
            var pluginWidgetList = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            panel.Controls.Add(pluginWidgetList);
            (string Id, string Title)[]? lastPluginWidgets = null;
            bool RefreshPluginWidgets()
            {
                var entries = PluginHost.Instance.GetAdditionalWidgets()
                    .Select(w => (w.Id, Title: LocalizationManager.CurrentLanguage == "el" ? w.TitleEl : w.TitleEn)).ToArray();
                if (lastPluginWidgets != null && lastPluginWidgets.SequenceEqual(entries)) return false;
                lastPluginWidgets = entries;
                var savedScroll = panel.AutoScrollPosition;
                pluginWidgetList.SuspendLayout();
                try
                {
                    DisposeChildren(pluginWidgetList);
                    if (entries.Length == 0)
                    {
                        AddText(pluginWidgetList, StudioText(
                            "No available app widgets. Enable a compatible app plugin and resume widgets if suspended.",
                            "Δεν υπάρχουν διαθέσιμα widgets εφαρμογών. Ενεργοποιήστε ένα συμβατό πρόσθετο και επαναφέρετε τα widgets αν είναι σε αναστολή."));
                    }
                    else
                    {
                        AddIconButtonGrid(pluginWidgetList, entries.Select(entry =>
                        {
                            var id = entry.Id;
                            return ("Widgets", entry.Title, (EventHandler)((_, _) =>
                            {
                                if (PluginHost.Instance.FindAdditionalWidget(id) != null)
                                {
                                    var area = Screen.FromControl(panel).WorkingArea;
                                    WidgetHostEngine.Instance.RequestWidget(id, area.Left + 40, area.Top + 60, ww, wh);
                                }
                            }));
                        }).ToArray());
                    }
                    ApplySkinColors(pluginWidgetList);
                }
                finally
                {
                    pluginWidgetList.ResumeLayout();
                    panel.AutoScrollPosition = new Point(-savedScroll.X, -savedScroll.Y);
                }
                return true;
            }
            RefreshPluginWidgets();

            // Μετακινήθηκε εδώ από τις γενικές Ρυθμίσεις (ζητήθηκε ρητά "διάσπαρτες ρυθμίσεις που
            // μπορούν να μπουν στις αντίστοιχες καρτέλες") - το θέμα widgets/containers και το
            // προεπιλεγμένο μέγεθος νέων widgets αφορούν ΑΠΟΚΛΕΙΣΤΙΚΑ αυτή τη σελίδα.
            AddSection(panel, LocalizationManager.T("Settings.SectionWidgetsContainers"));
            panel.Controls.Add(SettingsView.BuildWidgetsThemeRow());
            panel.Controls.Add(BuildWidgetsTransparencyRows());
            BuildDesktopMaterialCard(panel, DesktopSurface.Widgets);
            var sizeRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 10) };
            sizeRow.Controls.Add(SettingsView.NumericRow(LocalizationManager.T("Settings.WidgetDefaultWidthLabel"), AppSettings.Load().WidgetDefaultWidth, 160, 800,
                v => { var a = AppSettings.Load(); a.WidgetDefaultWidth = v; a.Save(); }));
            sizeRow.Controls.Add(SettingsView.NumericRow(LocalizationManager.T("Settings.HeightLabel"), AppSettings.Load().WidgetDefaultHeight, 100, 800,
                v => { var a = AppSettings.Load(); a.WidgetDefaultHeight = v; a.Save(); }, marginLeft: 24));
            panel.Controls.Add(sizeRow);
            panel.Controls.Add(SettingsView.Checkbox(StudioText("Align all widgets to one grid", "Στοίχιση όλων των widgets στο ίδιο πλέγμα"),
                AppSettings.Load().GridSnap, value =>
                {
                    WidgetSnapEngine.EnableGridSnap = value;
                    var saved = AppSettings.Load(); saved.GridSnap = value; saved.Save();
                }));
            panel.Controls.Add(SettingsView.NumericRow(StudioText("Common snap grid size (px)", "Μέγεθος κοινού πλέγματος (px)"),
                AppSettings.Load().GridSize, 5, 100, value =>
                {
                    WidgetSnapEngine.GridSize = value;
                    var saved = AppSettings.Load(); saved.GridSize = value; saved.Save();
                }));

            AddSection(panel, LocalizationManager.T("Widgets.SectionWorkspaceActions"));
            // #72: the temporary unlock never writes IsLocked=false to disk.
            var unlockRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(700, 0) };
            var countdown = new Label { AutoSize = false, Width = 230, Height = 37,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextSecondary };
            var unlockButton = new Button { Name = "widgets-temporary-unlock", Text = StudioText("Unlock widgets for 2 min", "Ξεκλείδωμα widgets για 2 λεπτά"), Width = 260, Font = UiTheme.FontBody };
            unlockButton.Click += (_, _) => WidgetHostEngine.Instance.UnlockTemporarily(TimeSpan.FromMinutes(2));
            var endUnlock = new Button { Name = "widgets-lock-now", Text = StudioText("Lock now", "Κλείδωμα τώρα"), Width = 150, Font = UiTheme.FontBody };
            endUnlock.Click += (_, _) => WidgetHostEngine.Instance.UnlockTemporarily(TimeSpan.Zero);
            var unlockTick = new System.Windows.Forms.Timer { Interval = 1000 };
            unlockTick.Tick += (_, _) =>
            {
                var remaining = WidgetHostEngine.Instance.RemainingTemporaryUnlock;
                countdown.Text = remaining > TimeSpan.Zero
                    ? StudioText($"Temporary access: {remaining.Minutes}:{remaining.Seconds:00}", $"Προσωρινή πρόσβαση: {remaining.Minutes}:{remaining.Seconds:00}")
                    : StudioText("Locks are active", "Τα κλειδώματα είναι ενεργά");
            };
            RunWhilePageVisible(panel, unlockTick);
            panel.Disposed += (_, _) => { unlockTick.Stop(); unlockTick.Dispose(); };
            unlockRow.Controls.Add(unlockButton); unlockRow.Controls.Add(endUnlock); unlockRow.Controls.Add(countdown);
            panel.Controls.Add(unlockRow);
            FitStandaloneActionCaption(unlockButton);
            FitStandaloneActionCaption(endUnlock);
            AddIconButtonGrid(panel,
                ("Save", LocalizationManager.T("Widgets.SaveLayout"), (_, _) => { WorkspaceProfileService.Save("Last Session"); _statusLabel.Text = LocalizationManager.T("Widgets.LayoutSavedStatus"); }),
                ("Restore", LocalizationManager.T("Widgets.RestoreLayout"), (_, _) => { if (ConfirmProfileChanges("Last Session",out var reviewed)) { if (WorkspaceProfileService.LoadReviewed("Last Session",reviewed)) _statusLabel.Text = LocalizationManager.T("Widgets.WorkspaceRestoredStatus"); else ReportStatus(StudioText("Workspace restore failed.", "Αποτυχία επαναφοράς χώρου εργασίας."), StatusKind.Error); } }),
                ("Close", LocalizationManager.T("Widgets.CloseAllWidgets"), (_, _) => { WidgetHostEngine.Instance.CloseAll(); }));

            AddSection(panel, LocalizationManager.T("Widgets.SectionActiveWidgets"));
            var activeSummary = new Label { Name="active-widget-summary", AutoSize=true, Font=UiTheme.FontBody, ForeColor=UiTheme.TextSecondary };
            panel.Controls.Add(activeSummary);
            var activeList = new FlowLayoutPanel { Name="active-widget-list", AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            panel.Controls.Add(activeList);
            var activeMetadata = new Dictionary<WidgetWindow, Label>();
            bool fittingActive = false;
            void FitActiveRows()
            {
                if(fittingActive || panel.IsDisposed || activeList.IsDisposed)return;
                fittingActive=true;
                try
                {
                    int width=Math.Max(1,panel.ClientSize.Width-panel.Padding.Horizontal-activeList.Margin.Horizontal-SystemInformation.VerticalScrollBarWidth);
                    activeList.Width=width;
                    foreach(var row in activeList.Controls.OfType<FlowLayoutPanel>())
                    {
                        row.Width=Math.Max(1,width-row.Margin.Horizontal);
                        foreach(var label in row.Controls.OfType<Label>())
                            label.MaximumSize=new Size(Math.Max(1,row.Width-row.Padding.Horizontal-label.Margin.Horizontal),0);
                        foreach(var actions in row.Controls.OfType<FlowLayoutPanel>())
                            actions.Width=Math.Max(1,row.Width-row.Padding.Horizontal-actions.Margin.Horizontal);
                    }
                }
                finally{fittingActive=false;}
            }
            panel.ClientSizeChanged+=(_,_)=>FitActiveRows();
            string WidgetCaption(WidgetWindow window)
            {
                var key=window.WidgetId switch
                {
                    "sysmon"=>"Widgets.SystemMonitor","clock"=>"Widgets.Clock","network"=>"Widgets.Network",
                    "audio"=>"Widgets.AudioVisualizer","weather"=>"Widgets.Weather","disk"=>"Widgets.Disk",
                    "quicksettings"=>"Widgets.QuickSettings","media"=>"Widgets.Media","notifications"=>"Widgets.Notifications",
                    "calendar"=>"Widgets.Calendar","bluetooth"=>"Widgets.Bluetooth",_=>null
                };
                return key==null?window.WidgetId:LocalizationManager.T(key);
            }
            void RefreshActiveMetadata()
            {
                foreach(var pair in activeMetadata)
                {
                    if(pair.Key.IsDisposed || pair.Value.IsDisposed)continue;
                    var window=pair.Key;
                    string value=(window.Visible?StudioText("Visible","Ορατό"):StudioText("Hidden","Κρυφό"))+
                        $" · {window.Width} × {window.Height} px · "+Screen.FromControl(window).DeviceName+
                        " · "+(window.IsLocked?StudioText("Locked","Κλειδωμένο"):StudioText("Unlocked","Ξεκλείδωτο"));
                    if(pair.Value.Text!=value)pair.Value.Text=value;
                }
            }

            // ΔΙΟΡΘΩΣΗ "εξάλειψη flicker στα ενεργά widgets": το παλιό κώδικας έκανε πλήρες
            // DisposeChildren+rebuild ΚΑΘΕ 2s ΑΣΧΕΤΑ αν κάτι είχε πραγματικά αλλάξει — καταστροφή/
            // αναδημιουργία πραγματικών child HWNDs κάθε tick είναι ο πιο συνηθισμένος λόγος
            // ορατού flicker στο WinForms. Τώρα συγκρίνεται μια φθηνή "υπογραφή" (id+lock state)
            // και η ανοικοδόμηση γίνεται ΜΟΝΟ όταν κάτι πραγματικά άλλαξε.
            (WidgetWindow Window, bool Locked)[]? lastWidgets = null;
            string? lastSuspended = null;
            void RefreshActiveList()
            {
                var active = WidgetHostEngine.Instance.GetActiveWidgets()
                    .Where(window => !window.IsDisposed).Select(window => (Window: window, Locked: window.IsLocked)).ToArray();
                var host = WidgetHostEngine.Instance;
                string suspended = host.SessionSuspended
                    ? string.Join("|", host.GetSnapshots().Select(s => s.WidgetId))
                    : "";
                string signature = host.SessionSuspended ? "paused:" + suspended : "active";
                string summary = StudioText("Open widgets: ","Ανοιχτά widgets: ")+active.Length+
                    StudioText(" · Visible: "," · Ορατά: ")+active.Count(item=>item.Window.Visible);
                if(host.SessionSuspended)summary+=StudioText(" · Session suspended"," · Συνεδρία σε αναστολή");
                if(activeSummary.Text!=summary)activeSummary.Text=summary;
                if (lastWidgets != null && lastWidgets.SequenceEqual(active) && signature == lastSuspended)
                {
                    RefreshActiveMetadata();
                    return;
                }
                lastWidgets = active;
                lastSuspended = signature;

                // Ίδια διόρθωση scroll-reset με το RefreshPinnedApps (DeskStrip)/topLabel (Performance):
                // το Controls.Clear()+rebuild μέσα σε AutoScroll container επαναφέρει σιωπηλά στην κορυφή.
                var savedScroll = panel.AutoScrollPosition;
                activeList.SuspendLayout();
                activeMetadata.Clear();
                DisposeChildren(activeList);
                if (host.SessionSuspended)
                {
                    activeList.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(480, 0),
                        Text = StudioText("Widgets suspended for this session. Resume from the tray.", "Τα widgets είναι σε αναστολή για αυτή τη συνεδρία. Επαναφορά από το tray."),
                        ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody });
                    foreach (var snapshot in host.GetSnapshots())
                    {
                        string id = snapshot.WidgetId;
                        var pending = new Button { AutoSize = true, Text = id + " · " + StudioText("Remove from layout", "Αφαίρεση από τη διάταξη") };
                        pending.Click += (_, _) => { host.CloseWidget(id); RefreshActiveList(); };
                        activeList.Controls.Add(pending);
                    }
                }
                else if (active.Length == 0)
                {
                    activeList.Controls.Add(new Label { AutoSize = true, Text = LocalizationManager.T("Common.NoActiveWidgets"), ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody });
                }
                foreach (var (w, locked) in active)
                {
                    var row = new FlowLayoutPanel { Name="active-widget-row", Width=500, AutoSize=true,
                        FlowDirection=FlowDirection.TopDown, WrapContents=false, BackColor=UiTheme.Surface,
                        Padding=new Padding(8), Margin=new Padding(0,0,0,6) };
                    var displayName = lastPluginWidgets?.FirstOrDefault(entry => string.Equals(entry.Id,w.WidgetId,StringComparison.OrdinalIgnoreCase)).Title;
                    string caption=string.IsNullOrEmpty(displayName)?WidgetCaption(w):displayName;
                    row.Controls.Add(new Label { Text=caption, ForeColor=UiTheme.TextPrimary, Font=UiTheme.FontBody,
                        AutoSize=true, UseMnemonic=false });
                    var meta=new Label { Name="active-widget-metadata", AutoSize=true, Font=UiTheme.FontBody,
                        ForeColor=UiTheme.TextSecondary, UseMnemonic=false };
                    activeMetadata[w]=meta;
                    row.Controls.Add(meta);
                    var actions=new FlowLayoutPanel { AutoSize=true, Width=470, WrapContents=true, Margin=Padding.Empty };
                    var lockBtn=StudioButton(LocalizationManager.T(locked?"Common.Unlock":"Common.Lock"),
                        ()=>{if(!w.IsDisposed)w.IsLocked=!w.IsLocked;RefreshActiveList();},100);
                    var closeBtn=StudioButton(LocalizationManager.T("Common.Close"),
                        ()=>{if(!w.IsDisposed)w.Close();RefreshActiveList();},100);
                    lockBtn.AccessibleName=caption+" · "+lockBtn.Text;
                    closeBtn.AccessibleName=caption+" · "+closeBtn.Text;
                    actions.Controls.AddRange(new Control[]{lockBtn,closeBtn});
                    row.Controls.Add(actions);
                    activeList.Controls.Add(row);
                }
                RefreshActiveMetadata();
                FitActiveRows();
                ApplySkinColors(activeList);
                activeList.ResumeLayout();
                FitActiveRows();
                panel.AutoScrollPosition = new Point(-savedScroll.X, -savedScroll.Y);
            }
            RefreshActiveList();
            var widgetsRefreshTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            widgetsRefreshTimer.Tick += (_, _) =>
            {
                if (RefreshPluginWidgets()) lastWidgets = null;
                RefreshActiveList();
            };
            RunWhilePageVisible(panel, widgetsRefreshTimer);
            panel.Disposed += (_, _) => widgetsRefreshTimer.Dispose();

            BuildWidgetCatalog(panel);
            SetPage("Page.Widgets.Title", panel);
        }

        private void ShowDeskZones()
        {
            _currentPageKey = "DeskZones";
            var panel = CreatePagePanel();
            AddText(panel, LocalizationManager.T("DeskZones.Intro"));
            BuildDesktopSnappingCard(panel);
            AddSection(panel, LocalizationManager.T("DeskZones.SectionLayouts"));
            AddText(panel, LocalizationManager.T("DeskZones.ShiftDragHint"));
            AddText(panel, LocalizationManager.T("DeskZones.KeyboardAndNeighborHint"));

            foreach (var screen in Screen.AllScreens)
            {
                var row = new Panel { Width = 720, Height = 130, Margin = new Padding(0, 0, 0, 10) };
                var preview = new ZonePreviewPanel { Location = new Point(0, 0), Size = new Size(220, 124) };
                var layout = ZoneLayoutStore.GetLayout(screen.DeviceName);
                preview.SetLayout(layout);
                row.Controls.Add(preview);

                string screenLabel = Screen.AllScreens.Length > 1
                    ? string.Format(LocalizationManager.T(screen.Primary ? "Wallpaper.ScreenLabelPrimary" : "Wallpaper.ScreenLabel"), Array.IndexOf(Screen.AllScreens, screen) + 1)
                    : LocalizationManager.T("DeskZones.EditorSingleScreen");
                row.Controls.Add(new Label { Text = $"{screenLabel}  ({screen.Bounds.Width}×{screen.Bounds.Height})", ForeColor = UiTheme.TextPrimary, Font = new Font("Segoe UI", 10f, FontStyle.Bold), Location = new Point(236, 8), AutoSize = true });
                row.Controls.Add(new Label { Text = LocalizationManager.T("DeskZones.Template." + layout.Template.Replace(" ", "")), ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Location = new Point(236, 34), AutoSize = true, Name = "templateLabel" });

                string editText = LocalizationManager.T("DeskZones.EditorApply2");
                var editBtn = new PillButton { Text = editText, Width = 220,
                    Height = CaptionHeight(editText, 220, 28, UiTheme.FontBody, 32), Font = UiTheme.FontBody, Location = new Point(236, 64), BackColor = UiTheme.Surface, ForeColor = UiTheme.AccentCyan };
                var capturedScreen = screen;
                editBtn.Click += (_, _) =>
                {
                    using var editor = new ZoneLayoutEditorForm(capturedScreen);
                    if (editor.ShowDialog(this) == DialogResult.OK)
                    {
                        var updated = ZoneLayoutStore.GetLayout(capturedScreen.DeviceName);
                        preview.SetLayout(updated);
                        foreach (Control c in row.Controls) if (c.Name == "templateLabel") c.Text = LocalizationManager.T("DeskZones.Template." + updated.Template.Replace(" ", ""));
                    }
                };
                row.Controls.Add(editBtn);
                panel.Controls.Add(row);
            }

            // Applications that are never snapped (one process name per line, e.g. vlc, obs64)
            AddSection(panel, LocalizationManager.T("DeskZones.SectionExcludedApps"));
            AddText(panel, LocalizationManager.T("DeskZones.ExcludedAppsHint"));
            var excludedBox = new TextBox
            {
                Multiline = true, Width = 360, Height = 90, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, Font = UiTheme.FontBody,
                BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 0, 0, 10),
                Text = string.Join(Environment.NewLine, AppSettings.Load().ZoneExcludedApps)
            };
            AddText(panel, StudioText("Rule format: program|.extension|zone (zero based). Leave extension blank for all documents, e.g. notepad||0.",
                "Κανόνες: πρόγραμμα|.επέκταση|ζώνη (από 0), π.χ. notepad||0. Η επέκταση μπορεί να μείνει κενή."));
            var ruleBox = new TextBox { Multiline=true, Width=465,Height=115,ScrollBars=ScrollBars.Vertical,
                Font=UiTheme.FontBody,BackColor=UiTheme.Surface,ForeColor=UiTheme.TextPrimary,
                Text=string.Join(Environment.NewLine,(AppSettings.Load().ZoneRules ?? new())
                    .Select(r=>$"{r.Process}|{r.Extension}|{r.ZoneIndex}")) };
            panel.Controls.Add(ruleBox);
            panel.Controls.Add(StudioButton(StudioText("Save app/document zone rules", "Αποθήκευση κανόνων ζωνών"), () =>
            {
                var rules=new List<WindowZoneRule>();
                foreach(var line in ruleBox.Lines.Where(x=>!string.IsNullOrWhiteSpace(x)))
                {
                    var parts=line.Trim().Split('|');
                    if(parts.Length!=3 || !int.TryParse(parts[2].Trim(),out var zone) || zone is < 0 or > 47 || parts[0].Length is < 1 or > 80)
                    { MessageBox.Show(this,StudioText("Invalid rule line", "Μη έγκυρη γραμμή κανόνα")+": "+line);return; }
                    var process=Path.GetFileNameWithoutExtension(parts[0].Trim());
                    var ext=parts[1].Trim();
                    if(ext.Length>20 || (ext.Length>0 && !System.Text.RegularExpressions.Regex.IsMatch(ext,@"^\.?[a-zA-Z0-9]{1,16}$")))
                    { MessageBox.Show(this,StudioText("Invalid extension", "Μη έγκυρη επέκταση")+": "+ext);return; }
                    rules.Add(new WindowZoneRule{Process=process,Extension=ext,ZoneIndex=zone});
                }
                if(rules.Count>48){MessageBox.Show(this,"Maximum 48 rules.");return;}
                var a=AppSettings.Load();a.ZoneRules=rules;a.Save();AutoTileService.RefreshSettings();
            },width:293));
            excludedBox.Leave += (_, _) =>
            {
                var a = AppSettings.Load();
                a.ZoneExcludedApps = excludedBox.Text.Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => Path.GetFileNameWithoutExtension(x.Trim())).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                a.Save();
            };
            panel.Controls.Add(excludedBox);
            var tiling = AddCardSection(panel, StudioText("Automatic window tiling", "Αυτόματη διάταξη παραθύρων"));
            var tilingSettings = AppSettings.Load();
            var tilingModes = new[] { "Grid", "Columns", "Stack", "Split" };
            var tilingLabels = new[] { StudioText("Grid", "Πλέγμα"), StudioText("Columns", "Στήλες"), StudioText("Main and stack", "Κύριο και στοίβα"), StudioText("Binary split", "Δυαδικός διαχωρισμός") };
            FxCombo(tiling, StudioText("Layout", "Διάταξη"), tilingLabels,
                tilingLabels[Math.Max(0, Array.IndexOf(tilingModes, tilingSettings.AutoTileMode))], label =>
                {
                    var settings = AppSettings.Load();
                    settings.AutoTileMode = tilingModes[Array.IndexOf(tilingLabels, label)];
                    settings.Save();
                    AutoTileService.RefreshSettings();
                });
            tiling.Controls.Add(SettingsView.NumericRow(StudioText("Window padding", "Περιθώριο παραθύρων"), Math.Clamp(tilingSettings.AutoTileGap, 0, 28), 0, 28,
                value => { var settings = AppSettings.Load(); settings.AutoTileGap = (int)value; settings.Save(); }, 0, "px"));
            tiling.Controls.Add(SettingsView.Checkbox(StudioText("Arrange windows as they open or close", "Τακτοποίηση όταν ανοίγουν ή κλείνουν παράθυρα"),
                tilingSettings.AutoTileEnabled, enabled =>
                {
                    var settings = AppSettings.Load(); settings.AutoTileEnabled = enabled; settings.Save();
                    AutoTileService.RefreshSettings();
                }));
            tiling.Controls.Add(StudioButton(StudioText("Preview and tile windows", "Προεπισκόπηση και τακτοποίηση"), () =>
            {
                var plan = AutoTileService.Preview();
                if (plan.Count == 0)
                {
                    MessageBox.Show(this, StudioText("No eligible windows to arrange.", "Δεν υπάρχουν κατάλληλα παράθυρα για διάταξη."));
                    return;
                }
                var description = string.Join(Environment.NewLine, plan.Take(14).Select(item =>
                    item.Title + " → " + item.Monitor + " / " + item.After.Width + "×" + item.After.Height));
                if (plan.Count > 14) description += $"{Environment.NewLine}… +{plan.Count - 14}";
                if (MessageBox.Show(this,
                        StudioText("Apply exactly this preview? Windows that change before confirmation will be skipped.", "Εφαρμογή ακριβώς αυτής της προεπισκόπησης; Παράθυρα που άλλαξαν ενδιάμεσα θα παραλειφθούν.")
                        + Environment.NewLine + Environment.NewLine + description,
                        StudioText("Preview tiling", "Προεπισκόπηση διάταξης"),
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                {
                    var moved = AutoTileService.ApplyApprovedPreview(plan);
                    ShowStatus(StudioText($"{moved} windows arranged from the approved preview.", $"{moved} παράθυρα τακτοποιήθηκαν βάσει της εγκεκριμένης προεπισκόπησης."), StatusKind.Info);
                }
            }, 240));
            tiling.Controls.Add(StudioButton(StudioText("Undo last manual tiling", "Αναίρεση τελευταίας διάταξης"), () =>
            {
                if (!AutoTileService.UndoLastManual())
                    MessageBox.Show(this, StudioText("No previous manual window arrangement is available.", "Δεν υπάρχει προηγούμενη χειροκίνητη διάταξη."));
            }, 240));

            SetPage("Page.DeskZones.Title", panel);
        }

        private void ShowWallpaperDetails()
        {
            _currentPageKey = "Wallpaper";
            var panel = CreatePagePanel();

            AddButton(panel, StudioText("Back to wallpaper gallery", "Επιστροφή στη συλλογή φόντων"), (_, _) => ShowWallpaper());

            var settings = WallpaperSettings.Load();
            var statusCard = AddCard(panel, LocalizationManager.T("Wallpaper.StatusLabel"), DescribeWallpaperState(settings));
            var playlistCard = settings.Mode == "Video"
                ? AddCard(panel, LocalizationManager.T("Wallpaper.PlaylistLabel"), DescribePlaylist(settings)) : null;

            void RefreshStatus()
            {
                var s = WallpaperSettings.Load();
                statusCard.Text = DescribeWallpaperState(s);
                if (playlistCard != null) playlistCard.Text = DescribePlaylist(s);
            }

            var wallpaper = WallpaperHostEngine.Instance;
            void RefreshIfMounted()
            {
                if (!panel.IsDisposed && !IsDisposed) RefreshStatus();
            }
            void OnWallpaperStateChanged()
            {
                if (panel.IsDisposed || IsDisposed || !IsHandleCreated) return;
                if (!InvokeRequired) { RefreshIfMounted(); return; }
                try { BeginInvoke(RefreshIfMounted); } catch (InvalidOperationException) { }
            }
            wallpaper.StateChanged += OnWallpaperStateChanged;
            panel.Disposed += (_, _) => wallpaper.StateChanged -= OnWallpaperStateChanged;

            if (settings.Mode == WallpaperSettings.AthensMode)
            {
                var athens = AddCardSection(panel, WallpaperModeLabel(WallpaperSettings.AthensMode));
                string[] phases = ["Auto", "Golden", "Day", "Blue", "Night"];
                string[] labels = [StudioText("Automatic · Athens solar time", "Αυτόματα · ήλιος Αθήνας"),
                    StudioText("Golden hour", "Χρυσή ώρα"), StudioText("Day", "Ημέρα"),
                    StudioText("Blue hour", "Μπλε ώρα"), StudioText("Night", "Νύχτα")];
                FxCombo(athens, StudioText("Lighting", "Φωτισμός"), labels,
                    labels[Math.Max(0, Array.IndexOf(phases, settings.AthensPhase))],
                    label => WallpaperHostEngine.Instance.SetAthensPhase(phases[Array.IndexOf(labels, label)]));
            }

            var rendering = AddCardSection(panel, StudioText("Unified wallpaper engine", "Ενιαίος διαχειριστής φόντων"));
            AddText(rendering, StudioText("Scene depth and rendering quality adapt automatically to the hardware, power profile and reduced-motion preferences.", "Το βάθος της σκηνής και η ποιότητα προσαρμόζονται αυτόματα στον εξοπλισμό, στην κατανάλωση και στις προτιμήσεις μειωμένης κίνησης."));
            if (StudioWallpaperCatalog.Find(settings.Mode) != null)
            {
                var pointerRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 5, 0, 8) };
                string pointerCaption = StudioText("Studio mouse response", "Αντίδραση Studio στο ποντίκι");
                pointerRow.Controls.Add(new Label { Text = pointerCaption, Width = 190, Height = 30,
                    TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody });
                int[] strengths = [0, 25, 50, 100];
                string[] strengthLabels = [StudioText("Off", "Κλειστό"), StudioText("Gentle", "Ήπια"),
                    StudioText("Standard", "Κανονική"), StudioText("Strong", "Έντονη")];
                var pointerPicker = new FlatComboBox { Width = 250, AccessibleName = pointerCaption };
                int storedStrength = Math.Clamp(WallpaperSettings.Load().StudioPointerStrength, 0, 100);
                int selectedStrength = Enumerable.Range(0, strengths.Length).MinBy(i => Math.Abs(strengths[i] - storedStrength));
                pointerPicker.SetItems(strengthLabels, strengthLabels[selectedStrength]);
                pointerPicker.SelectedIndexChanged += (_, _) =>
                {
                    int index = pointerPicker.SelectedIndex;
                    if (index < 0 || index >= strengths.Length) return;
                    var current = WallpaperSettings.Load();
                    current.StudioPointerStrength = strengths[index];
                    current.Save();
                    WallpaperHostEngine.Instance.RefreshAll();
                };
                pointerRow.Controls.Add(pointerPicker);
                pointerRow.Name = "wallpaper-studio-pointer-settings";
                rendering.Controls.Add(pointerRow);
            }
            if (WallpaperSettings.IsWeatherMode(settings.Mode)) BuildWeatherWallpaperSection(panel, settings);
            if (settings.Mode is "Desktop" or "Waves" or "Particles")
            {
                var preview = AddCardSection(panel, StudioText("Wallpaper preview", "Προεπισκόπηση φόντου"));
                preview.Controls.Add(new WallpaperTile(settings.Mode, WallpaperModeLabel(settings.Mode),
                    settings.Mode == "Desktop" ? StudioText("Current Windows background", "Τρέχον φόντο των Windows")
                        : StudioText("Hover to play the preview", "Πέρασε τον δείκτη για κίνηση"), null, false)
                { Size = new Size(360, 254), TabStop = false, Cursor = Cursors.Default });
                if (settings.Mode == "Desktop")
                {
                    AddButtonGrid(preview,
                        (StudioText("Native background position", "Εγγενής τοποθέτηση φόντου"), (_, _) => ShowNativeWallpaperPosition()),
                        (StudioText("Native background color", "Εγγενές χρώμα φόντου"), (_, _) => ShowNativeWallpaperColor()));
                }
            }

            if (settings.Mode == "Video")
            {
            AddSection(panel, LocalizationManager.T("Wallpaper.SectionVideoLibrary"));
            // Ξαναχτίζει ΟΛΟΚΛΗΡΗ τη σελίδα μετά από προσθήκη — ζητήθηκε ρητά "τόσο με την
            // προσθήκη video όσο και με την προσθήκη φακέλου η εφαρμογή να ενημερώνει τη λίστα
            // με τα βίντεο". Πριν, η λίστα (dropdown/κάρτα) δεν ανανεωνόταν καθόλου μετά την
            // προσθήκη — μόνο το στατιστικό κείμενο του playlistCard.
            AddIconButtonGrid(panel, 220,
                ("Add", LocalizationManager.T("Wallpaper.AddVideoButton"), (_, _) => ChooseWallpaperVideoFiles(ShowWallpaperDetails)),
                ("Add", LocalizationManager.T("Wallpaper.AddFolderButton"), (_, _) => { ChooseWallpaperFolder(); ShowWallpaperDetails(); }),
                ("Delete", LocalizationManager.T("Wallpaper.ClearPlaylist"), (_, _) => { WallpaperHostEngine.Instance.ClearVideo(); ShowWallpaperDetails(); }));

            var subfoldersCheck = new FlatToggle { RowWidth = 700, Text = LocalizationManager.T("Wallpaper.IncludeSubfolders"), Checked = settings.IncludeSubfolders, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 4, 0, 6) };
            subfoldersCheck.CheckedChanged += (_, _) => WallpaperHostEngine.Instance.SetIncludeSubfolders(subfoldersCheck.Checked);
            panel.Controls.Add(subfoldersCheck);

            // Επιλογή ποια από τα φορτωμένα βίντεο (αρχεία ή περιεχόμενο φακέλου) θα αναπαράγονται: όλα / κανένα με ένα κλικ,
            // και μετά τικάρισμα μεμονωμένων γραμμών παρακάτω (κλικ και πάνω στο όνομα).
            var selectionButtons = new List<(string IconKey, string Text, EventHandler Action)>
            {
                ("Restore", LocalizationManager.T("Wallpaper.SelectAll"), (_, _) => { WallpaperHostEngine.Instance.SetAllVideosEnabled(true); ShowWallpaperDetails(); }),
                ("Close", LocalizationManager.T("Wallpaper.SelectNone"), (_, _) => { WallpaperHostEngine.Instance.SetAllVideosEnabled(false); ShowWallpaperDetails(); }),
            };
            int missingCount = settings.VideoPaths.Count(vp => !File.Exists(vp));
            if (missingCount > 0)
                selectionButtons.Add(("Delete", string.Format(LocalizationManager.T("Wallpaper.RemoveMissing"), missingCount), (_, _) => { WallpaperHostEngine.Instance.RemoveMissingVideos(); ShowWallpaperDetails(); }));
            AddIconButtonGrid(panel, 220, selectionButtons.ToArray());
            AddPlaybackControls(panel);

            // Πραγματική λίστα με ΟΛΑ τα φορτωμένα βίντεο (όχι μόνο ένα στατιστικό "N αρχεία") —
            // κάθε γραμμή έχει το όνομα αρχείου και ένα ✕ για αφαίρεση, ζητήθηκε ρητά "να μπορεί
            // να προσθαφαιρεί αρχεία βίντεο" απευθείας από τη βιβλιοθήκη.
            var videoListPanel = new Panel { Width = 720, Height = Math.Min(300, Math.Max(50, settings.VideoPaths.Count * 46 + 10)), Margin = new Padding(0, 0, 0, 10), AutoScroll = true, BackColor = UiTheme.Surface };
            GlassBlur.ApplyScrollbarTheme(videoListPanel, UiTheme.Surface.GetBrightness() < 0.5f);
            int rowY = 4;
            // drag and drop of the playback order: press on a row (name / thumbnail), drag up or down, a cyan line shows where it will land
            const int VideoRowStep = 46;
            int dropLineY = -1;
            int InsertIndexAt(Point clientPt) => Math.Clamp((clientPt.Y - 4 + VideoRowStep / 2) / VideoRowStep, 0, settings.VideoPaths.Count);
            DragEventHandler vEnter = (_, de) => de.Effect = de.Data?.GetDataPresent("Opsis.VideoRow") == true ? DragDropEffects.Move : DragDropEffects.None;
            DragEventHandler vOver = (_, de) =>
            {
                de.Effect = de.Data?.GetDataPresent("Opsis.VideoRow") == true ? DragDropEffects.Move : DragDropEffects.None;
                var pt = videoListPanel.PointToClient(new Point(de.X, de.Y));
                var y = 4 + InsertIndexAt(pt) * VideoRowStep - 2 + videoListPanel.AutoScrollPosition.Y;
                if (y != dropLineY) { dropLineY = y; videoListPanel.Invalidate(true); }
                if (pt.Y < 24) videoListPanel.AutoScrollPosition = new Point(0, -videoListPanel.AutoScrollPosition.Y - 20);
                else if (pt.Y > videoListPanel.Height - 24) videoListPanel.AutoScrollPosition = new Point(0, -videoListPanel.AutoScrollPosition.Y + 20);
            };
            EventHandler vLeave = (_, _) => { dropLineY = -1; videoListPanel.Invalidate(true); };
            DragEventHandler vDrop = (_, de) =>
            {
                dropLineY = -1;
                if (de.Data?.GetData("Opsis.VideoRow") is int from)
                {
                    var pt = videoListPanel.PointToClient(new Point(de.X, de.Y));
                    pt.Y -= videoListPanel.AutoScrollPosition.Y;
                    WallpaperHostEngine.Instance.MoveVideo(from, InsertIndexAt(pt));
                    ShowWallpaperDetails();
                }
            };
            void AttachDrop(Control c) { c.AllowDrop = true; c.DragEnter += vEnter; c.DragOver += vOver; c.DragLeave += vLeave; c.DragDrop += vDrop; }
            AttachDrop(videoListPanel);
            videoListPanel.Paint += (_, pe) => { if (dropLineY >= 0) using (var br = new SolidBrush(UiTheme.AccentCyan)) pe.Graphics.FillRectangle(br, 4, dropLineY, 700, 3); };
            int videoIndex = 0;
            foreach (var videoPath in settings.VideoPaths.ToArray())
            {
                int myIndex = videoIndex++;
                bool exists = File.Exists(videoPath);
                var row = new Panel { Location = new Point(4, rowY), Size = new Size(700, 42), BackColor = UiTheme.Surface };
                // Ζητήθηκε ρητά "να επιλέγει ο χρήστης 1 ή περισσότερα βίντεο για να
                // αναπαράγονται" — ένα φορτωμένο βίντεο μπορεί να μείνει στη βιβλιοθήκη χωρίς να
                // συμμετέχει στην ενεργή αναπαραγωγή/shuffle (checkbox, όχι αφαίρεση).
                var enabledCheck = new FlatCheckBox { Checked = !settings.DisabledVideoPaths.Contains(videoPath), Location = new Point(2, 7), Size = new Size(28, 28), BackColor = UiTheme.Surface };
                // Ζητήθηκε ρητά "ενσωμάτωσε την παρουσίαση ενός media player" (MediaPlayerPro) —
                // λεπτή έγχρωμη λωρίδα αριστερά (ίδια τεχνική με το accent border selection strip
                // στη λίστα playlist του MediaPlayerPro), εδώ δηλώνει "ενεργό στο playlist" αντί
                // για "επιλεγμένο" αφού δεν υπάρχει έννοια επιλογής γραμμής εδώ.
                row.Paint += (_, pe) =>
                {
                    if (enabledCheck.Checked)
                        using (var stripBrush = new SolidBrush(UiTheme.AccentCyan)) pe.Graphics.FillRectangle(stripBrush, 0, 0, 3, row.Height);
                };
                enabledCheck.CheckedChanged += (_, _) => { WallpaperHostEngine.Instance.SetVideoEnabled(videoPath, enabledCheck.Checked); row.Invalidate(); RefreshStatus(); };
                var nameLabel = new Label
                {
                    Text = Path.GetFileName(videoPath) + (exists ? "" : LocalizationManager.T("Wallpaper.MissingSuffix")),
                    AutoSize = false,
                    Size = new Size(500, 28),
                    Location = new Point(102, 7),
                    TextAlign = ContentAlignment.MiddleLeft,
                    ForeColor = exists ? UiTheme.TextPrimary : UiTheme.TextMuted,
                    Font = UiTheme.FontBody,
                    AutoEllipsis = true
                };
                // Στρογγυλό, borderless κουμπί αφαίρεσης με κυκλικό hover-highlight αντί για απλή
                // αλλαγή χρώματος κειμένου — ίδιο πνεύμα με τα icon-only κουμπιά του MediaPlayerPro.
                var removeBtn = new Label { Text = "", AutoSize = false, Size = new Size(24, 24), Location = new Point(670, 9), Cursor = Cursors.Hand, Font = new Font("Segoe UI", 9), BackColor = Color.Transparent };
                bool removeHot = false;
                removeBtn.Paint += (_, pe) =>
                {
                    pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    if (removeHot) using (var hb = new SolidBrush(Color.FromArgb(40, 231, 76, 60))) pe.Graphics.FillEllipse(hb, 0, 0, removeBtn.Width - 1, removeBtn.Height - 1);
                    using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    using var textBrush = new SolidBrush(removeHot ? Color.FromArgb(231, 76, 60) : UiTheme.TextSecondary);
                    pe.Graphics.DrawString("✕", removeBtn.Font, textBrush, new RectangleF(0, 0, removeBtn.Width, removeBtn.Height), sf);
                };
                removeBtn.MouseEnter += (_, _) => { removeHot = true; removeBtn.Invalidate(); };
                removeBtn.MouseLeave += (_, _) => { removeHot = false; removeBtn.Invalidate(); };
                removeBtn.Click += (_, _) => { WallpaperHostEngine.Instance.RemoveVideo(videoPath); ShowWallpaperDetails(); };
                nameLabel.Click += (_, _) => enabledCheck.Checked = !enabledCheck.Checked;
                Point pressAt = Point.Empty; bool pressed = false;
                void StartDrag(object? s, MouseEventArgs me) { pressed = me.Button == MouseButtons.Left; pressAt = me.Location; }
                void MaybeDrag(object? s, MouseEventArgs me)
                {
                    if (!pressed || (me.Button & MouseButtons.Left) == 0) return;
                    if (Math.Abs(me.X - pressAt.X) < SystemInformation.DragSize.Width && Math.Abs(me.Y - pressAt.Y) < SystemInformation.DragSize.Height) return;
                    pressed = false;
                    var data = new DataObject(); data.SetData("Opsis.VideoRow", myIndex);
                    ((Control)s!).DoDragDrop(data, DragDropEffects.Move);
                }
                nameLabel.MouseDown += StartDrag; nameLabel.MouseMove += MaybeDrag; nameLabel.MouseUp += (_, _) => pressed = false;
                // thumbnail (Windows Shell) + duration (FFmpeg, if present) — loaded in the background, the row never waits for them
                var thumb = new PictureBox { Location = new Point(28, 3), Size = new Size(68, 36), SizeMode = PictureBoxSizeMode.Zoom, BackColor = UiTheme.PageBackground, Cursor = Cursors.Hand };
                thumb.Click += (_, _) => enabledCheck.Checked = !enabledCheck.Checked;
                thumb.MouseDown += StartDrag; thumb.MouseMove += MaybeDrag; thumb.MouseUp += (_, _) => pressed = false;
                foreach (var dc in new Control[] { row, enabledCheck, thumb, nameLabel, removeBtn }) AttachDrop(dc);
                var durationLabel = new Label { Text = "", AutoSize = false, Size = new Size(60, 28), Location = new Point(604, 7), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody };
                if (exists) _ = LoadVideoRowMetaAsync(videoPath, thumb, durationLabel);
                row.Controls.Add(enabledCheck);
                row.Controls.Add(thumb);
                row.Controls.Add(durationLabel);
                row.Controls.Add(nameLabel);
                row.Controls.Add(removeBtn);
                videoListPanel.Controls.Add(row);
                rowY += 46;
            }
            if (settings.VideoPaths.Count == 0)
                videoListPanel.Controls.Add(new Label { Text = LocalizationManager.T("Wallpaper.NoVideosYet"), AutoSize = true, Location = new Point(6, 6), ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody });
            panel.Controls.Add(videoListPanel);

            var shuffle = new FlatToggle { RowWidth = 700, Text = LocalizationManager.T("Wallpaper.Shuffle"), Checked = settings.Shuffle, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 4, 0, 10) };
            shuffle.CheckedChanged += (_, _) => WallpaperHostEngine.Instance.SetShuffle(shuffle.Checked);
            panel.Controls.Add(shuffle);

            // Επαναλήψεις ανά βίντεο + εναλλαγή ανά N λεπτά (αποθηκεύονται με καθυστέρηση 500ms μετά το τελευταίο σύρσιμο)
            FlatSlider? repeatTrack = null, rotateTrack = null;
            void CommitPlayback() { if (repeatTrack != null && rotateTrack != null) WallpaperHostEngine.Instance.SetPlaybackOptions(repeatTrack.Value, rotateTrack.Value); }
            panel.Controls.Add(BuildOptionSlider(LocalizationManager.T("Wallpaper.RepeatPerVideo"), settings.RepeatPerVideo, 1, 10, v => v == 1 ? LocalizationManager.T("Wallpaper.RepeatOnce") : $"{v}×", CommitPlayback, t => repeatTrack = t));
            panel.Controls.Add(BuildOptionSlider(LocalizationManager.T("Wallpaper.RotateEvery"), settings.RotateEveryMinutes, 0, 60, v => v == 0 ? LocalizationManager.T("Wallpaper.RotateWhenEnds") : string.Format(LocalizationManager.T("Wallpaper.RotateMinutesFormat"), v), CommitPlayback, t => rotateTrack = t));

            AddText(panel, LocalizationManager.T("Wallpaper.SupportedFormats"));

            // Πραγματικό DSP (bass/mid/treble/volume) πάνω στον ΔΙΚΟ ΜΑΣ ήχο του wallpaper video,
            // μέσω Web Audio API στο wallpaper/index.html (ensureAudioGraph/applyAudioConfig) — όχι
            // system-wide, μόνο η αναπαραγωγή του Opsis. Προεπιλογή ΚΛΕΙΣΤΟ (AudioEnabled
            // false): το wallpaper ήταν πάντα σιωπηλό πριν, δεν αλλάζει συμπεριφορά χωρίς ρητή
            // ενεργοποίηση από τον χρήστη.
            AddSection(panel, LocalizationManager.T("Wallpaper.SectionAudio"));
            var audioEnabledCheck = new FlatToggle { RowWidth = 700, Text = LocalizationManager.T("Wallpaper.AudioEnabled"), Checked = settings.AudioEnabled, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 4, 0, 8) };
            panel.Controls.Add(audioEnabledCheck);
            panel.Controls.Add(SettingsView.Checkbox(LocalizationManager.T("Wallpaper.AutoMuteOtherAudio"), AppSettings.Load().AutoMuteWhenOtherAudio,
                v => { var a = AppSettings.Load(); a.AutoMuteWhenOtherAudio = v; a.Save(); }));

            var volumeTrack = new FlatSlider { Minimum = 0, Maximum = 100, Value = (int)Math.Clamp(settings.AudioVolume * 100, 0, 100), Width = 220 };
            var bassTrack = new FlatSlider { Minimum = -12, Maximum = 12, Value = (int)Math.Clamp(settings.AudioBassGain, -12, 12), Width = 220 };
            var midTrack = new FlatSlider { Minimum = -12, Maximum = 12, Value = (int)Math.Clamp(settings.AudioMidGain, -12, 12), Width = 220 };
            var trebleTrack = new FlatSlider { Minimum = -12, Maximum = 12, Value = (int)Math.Clamp(settings.AudioTrebleGain, -12, 12), Width = 220 };

            void ApplyAudioSettings() => WallpaperHostEngine.Instance.SetAudioSettings(
                audioEnabledCheck.Checked, volumeTrack.Value / 100.0, bassTrack.Value, midTrack.Value, trebleTrack.Value);

            Panel AudioRow(string label, FlatSlider track, string unit)
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 6) };
                row.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = UiTheme.TextSecondary, Width = 110, Padding = new Padding(0, 6, 8, 0) });
                var valueLabel = new Label { AutoSize = true, ForeColor = UiTheme.TextMuted, Padding = new Padding(8, 6, 0, 0) };
                void UpdateLabel() => valueLabel.Text = unit == "%" ? $"{track.Value}%" : $"{(track.Value > 0 ? "+" : "")}{track.Value} dB";
                UpdateLabel();
                track.ValueChanged += (_, _) => { UpdateLabel(); ApplyAudioSettings(); };
                row.Controls.Add(track);
                row.Controls.Add(valueLabel);
                return row;
            }

            audioEnabledCheck.CheckedChanged += (_, _) => ApplyAudioSettings();
            panel.Controls.Add(AudioRow(LocalizationManager.T("Wallpaper.AudioVolume"), volumeTrack, "%"));
            panel.Controls.Add(AudioRow(LocalizationManager.T("Wallpaper.AudioBass"), bassTrack, "dB"));
            panel.Controls.Add(AudioRow(LocalizationManager.T("Wallpaper.AudioMid"), midTrack, "dB"));
            panel.Controls.Add(AudioRow(LocalizationManager.T("Wallpaper.AudioTreble"), trebleTrack, "dB"));
            AddText(panel, LocalizationManager.T("Wallpaper.AudioNote"));
            }

            // Ζητήθηκε ρητά "διαφορετικό βίντεο ανά οθόνη" — εμφανίζεται μόνο όταν υπάρχουν
            // πράγματι πολλαπλές οθόνες ΚΑΙ το mode είναι Video (άσχετο για Waves/Particles).
            // Κάθε οθόνη μπορεί να "καρφιτσωθεί" σε ένα συγκεκριμένο βίντεο της βιβλιοθήκης, ή να
            // μείνει στο κοινό μοιρασμένο playlist (προεπιλογή).
            if (Screen.AllScreens.Length > 1 && settings.Mode == "Video")
            {
                AddSection(panel, LocalizationManager.T("Wallpaper.SectionPerScreenVideo"));
                string sharedOption = LocalizationManager.T("Wallpaper.SharedPlaylistOption");
                for (int screenIndex = 0; screenIndex < Screen.AllScreens.Length; screenIndex++)
                {
                    var targetScreen = Screen.AllScreens[screenIndex];
                    var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 6) };
                    string screenLabel = string.Format(LocalizationManager.T(targetScreen.Primary ? "Wallpaper.ScreenLabelPrimary" : "Wallpaper.ScreenLabel"), screenIndex + 1);
                    row.Controls.Add(new Label { Text = screenLabel + ":", AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 8, 0), Width = 140 });

                    var screenCombo = new FlatComboBox { Width = 260 };
                    var videoNames = settings.VideoPaths.Where(File.Exists).ToList();
                    var options = new List<string> { sharedOption };
                    options.AddRange(videoNames.Select(Path.GetFileName)!);
                    string? currentOverride = WallpaperHostEngine.Instance.GetScreenVideoOverride(targetScreen.DeviceName);
                    string selected = currentOverride != null && File.Exists(currentOverride) ? Path.GetFileName(currentOverride)! : sharedOption;
                    screenCombo.SetItems(options, selected);
                    screenCombo.SelectedIndexChanged += (_, _) =>
                    {
                        var pick = screenCombo.SelectedItem;
                        if (pick == null || pick == sharedOption)
                            WallpaperHostEngine.Instance.SetScreenVideoOverride(targetScreen.DeviceName, null);
                        else
                        {
                            var match = videoNames.FirstOrDefault(v => Path.GetFileName(v) == pick);
                            if (match != null) WallpaperHostEngine.Instance.SetScreenVideoOverride(targetScreen.DeviceName, match);
                        }
                    };
                    row.Controls.Add(screenCombo);
                    panel.Controls.Add(row);
                }
                AddText(panel, LocalizationManager.T("Wallpaper.PerScreenNote"));
            }

            // Theme/Palette και Wave Tuning ισχύουν για Waves ΚΑΙ Particles (μοιράζονται το ίδιο
            // cfg.speed/glowIntensity/palette στο JS engine) — άσχετα μόνο σε Video mode.
            if (settings.Mode is "Page" or "Image") BuildMediaWallpaperSection(panel, settings);
            BuildElementsSection(panel, settings);
            if (settings.Mode == "Desktop") AddText(panel, LocalizationManager.T("Wallpaper.DesktopIntro"));

            if (settings.Mode is "Waves" or "Particles")
            {
            var colors = AddCardSection(panel, LocalizationManager.T("Wallpaper.SectionThemeColors"));
            var themeCombo = new FlatComboBox { Width = 200, Margin = new Padding(0, 0, 0, 8) };
            themeCombo.SetItems(new[] { "Follow", "Light", "Dark" }, settings.ThemeMode);
            colors.Controls.Add(themeCombo);

            var styleCombo = new FlatComboBox { Width = 200, Margin = new Padding(0, 0, 0, 8) };
            styleCombo.SetItems(new[] { "Ribbons", "Aurora", "TechGrid" }, settings.WaveStyle);
            styleCombo.SelectedIndexChanged += (_, _) => WallpaperHostEngine.Instance.SetWaveStyle(styleCombo.SelectedItem!);
            colors.Controls.Add(styleCombo);

            var paletteCombo = new FlatComboBox { Width = 200, Margin = new Padding(0, 0, 0, 10) };
            void RepopulatePalettes()
            {
                bool light = themeCombo.SelectedItem switch
                {
                    "Light" => true,
                    "Dark" => false,
                    _ => ThemeService.IsLightTheme(),
                };
                var names = (light ? WavePalettes.Light : WavePalettes.Dark).Select(p => p.Name).ToArray();
                var current = WallpaperSettings.Load().PaletteName;
                paletteCombo.SetItems(names, names.Contains(current) ? current : names.FirstOrDefault());
            }
            RepopulatePalettes();
            themeCombo.SelectedIndexChanged += (_, _) => { WallpaperHostEngine.Instance.SetThemeMode(themeCombo.SelectedItem!); RepopulatePalettes(); };
            paletteCombo.SelectedIndexChanged += (_, _) => { if (paletteCombo.SelectedItem is { } p) WallpaperHostEngine.Instance.SetPalette(p); };
            colors.Controls.Add(paletteCombo);

            var tuning = AddCardSection(panel, LocalizationManager.T("Wallpaper.SectionWaveTuning"));
            tuning.Controls.Add(BuildWaveSlider(LocalizationManager.T("Wallpaper.Speed"), (int)(settings.WaveSpeed * 10), 3, 20,
                v => WallpaperHostEngine.Instance.SetWaveTuning(v / 10.0, WallpaperSettings.Load().GlowIntensity, WallpaperSettings.Load().LineThickness)));
            tuning.Controls.Add(BuildWaveSlider(LocalizationManager.T("Wallpaper.GlowIntensity"), (int)(settings.GlowIntensity * 10), 0, 20,
                v => WallpaperHostEngine.Instance.SetWaveTuning(WallpaperSettings.Load().WaveSpeed, v / 10.0, WallpaperSettings.Load().LineThickness)));
            tuning.Controls.Add(BuildWaveSlider(LocalizationManager.T("Wallpaper.LineThickness"), (int)(settings.LineThickness * 10), 5, 20,
                v => WallpaperHostEngine.Instance.SetWaveTuning(WallpaperSettings.Load().WaveSpeed, WallpaperSettings.Load().GlowIntensity, v / 10.0)));
            }

            BuildInfoOverlaySection(panel, settings);
            BuildWallpaperScheduleSection(panel, settings);

            BuildWorkspaceCard(panel);
            var performance = AddCardSection(panel, LocalizationManager.T("Wallpaper.SectionPerformance"));
            Dictionary<string, HoverButton>? perfButtons = null;
            perfButtons = AddToggleButtonGrid(performance,
                ("High", (_, _) => { WallpaperHostEngine.Instance.SetPerformanceMode("High"); RefreshStatus(); MarkActive(perfButtons!, "High"); }),
                ("Balanced", (_, _) => { WallpaperHostEngine.Instance.SetPerformanceMode("Balanced"); RefreshStatus(); MarkActive(perfButtons!, "Balanced"); }),
                ("Low Power", (_, _) => { WallpaperHostEngine.Instance.SetPerformanceMode("Low Power"); RefreshStatus(); MarkActive(perfButtons!, "Low Power"); }),
                ("Battery", (_, _) => { WallpaperHostEngine.Instance.SetPerformanceMode("Battery"); RefreshStatus(); MarkActive(perfButtons!, "Battery"); }));
            MarkActive(perfButtons, settings.PerformanceMode);

            // Μετακινήθηκε εδώ από τις γενικές Ρυθμίσεις (ζητήθηκε ρητά "διάσπαρτες ρυθμίσεις που
            // μπορούν να μπουν στις αντίστοιχες καρτέλες") - αφορούν ΑΠΟΚΛΕΙΣΤΙΚΑ το wallpaper.
            performance.Controls.Add(SettingsView.Checkbox(LocalizationManager.T("Settings.AutoPerformanceMode"), AppSettings.Load().AutoPerformanceMode,
                v => { var a = AppSettings.Load(); a.AutoPerformanceMode = v; a.Save(); }));
            performance.Controls.Add(SettingsView.Checkbox(LocalizationManager.T("Settings.PauseOnLock"), AppSettings.Load().PauseOnLock,
                v => { var a = AppSettings.Load(); a.PauseOnLock = v; a.Save(); }));
            performance.Controls.Add(SettingsView.Checkbox(LocalizationManager.T("Settings.PauseOnRemote"), AppSettings.Load().PauseOnRemoteSession,
                v => { var a = AppSettings.Load(); a.PauseOnRemoteSession = v; a.Save(); }));
            performance.Controls.Add(SettingsView.Checkbox(LocalizationManager.T("Settings.PauseOnBatterySaver"), AppSettings.Load().PauseOnBatterySaver,
                v => { var a = AppSettings.Load(); a.PauseOnBatterySaver = v; a.Save(); }));
            BuildLoadPauseRows(performance);
            var globalPerformanceLink = StudioButton(StudioText("Global performance settings", "Γενικές ρυθμίσεις απόδοσης"),
                () => NavigateTo("Performance"), 280);
            globalPerformanceLink.Name = "wallpaper-global-performance-link";
            performance.Controls.Add(globalPerformanceLink);
            performance.Controls.Add(SettingsView.Checkbox(LocalizationManager.T("Settings.StartWallpaperWithApp"), AppSettings.Load().StartWallpaperWithWindows,
                v => { var a = AppSettings.Load(); a.StartWallpaperWithWindows = v; a.Save(); }));
            performance.Controls.Add(SettingsView.BuildWmvOutputRow());

            SetPage("Page.Wallpaper.Title", panel);
        }

        private void ShowDeskMusicVisualizer()
        {
            _currentPageKey = "DeskMusicVisualizer";
            var panel = CreatePagePanel();
            AddText(panel, StudioText("Configure the audio visualization on the desktop.", "Ρύθμισε την οπτικοποίηση ήχου στην επιφάνεια εργασίας."));
            var visualizer = StudioMusic.CreateSettings(StudioGreek, UiTheme.PageBackground, UiTheme.Surface, UiTheme.TextPrimary);
            StyleStudioInputs(visualizer);
            panel.Controls.Add(visualizer);
            _pageTitle.Text = StudioText("Audio visualization", "Οπτικοποίηση ήχου");
            Flicker.BatchRedraw(_content, () => SetPageCore(panel));
        }

        // ---- "Weather" wallpaper mode: location, live status, simulated weather/time, window-glass effect
        private static readonly string[] WeatherSimIds = { "Auto", "Clear", "PartlyCloudy", "Cloudy", "Drizzle", "Rain", "HeavyRain", "Thunderstorm", "Snow", "Fog" };
        private static readonly string[] TimeSimIds = { "Auto", "Dawn", "Day", "Dusk", "Night" };
        private static readonly string[] WindSimIds = { "Auto", "Calm", "LightBreeze", "FreshBreeze", "Strong", "Gale" };

        // Weather-mode only: simulated weather / wind / time of day + window-glass effect
        private void BuildWeatherWallpaperSection(Panel panel, WallpaperSettings settings)
        {
            var host = AddCardSection(panel, LocalizationManager.T("Wallpaper.SectionWeather"));
            AddText(host, LocalizationManager.T("Wallpaper.WeatherIntro"));
            // simulated weather / time of day (Automatic = live)
            FlowLayoutPanel ComboRow(string labelKey, string[] ids, string idPrefix, string currentId, Action<string> onChange)
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 6) };
                row.Controls.Add(new Label { Text = LocalizationManager.T(labelKey), AutoSize = false, Width = 150, Height = 28, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody });
                var labels = ids.Select(id => LocalizationManager.T(idPrefix + id)).ToArray();
                var combo = new FlatComboBox { Width = 240 };
                combo.SetItems(labels, labels[Math.Max(0, Array.IndexOf(ids, currentId))]);
                combo.SelectedIndexChanged += (_, _) => { int i = combo.SelectedIndex; if (i >= 0 && i < ids.Length) onChange(ids[i]); };
                row.Controls.Add(combo);
                return row;
            }
            host.Controls.Add(ComboRow("Wallpaper.WeatherSimLabel", WeatherSimIds, "Wallpaper.Sim.", settings.WeatherSimulation, id => WallpaperHostEngine.Instance.SetWeatherSimulation(id)));
            host.Controls.Add(ComboRow("Wallpaper.WindSimLabel", WindSimIds, "Wallpaper.Wind.", settings.WindSimulation, id => WallpaperHostEngine.Instance.SetWindSimulation(id)));
            host.Controls.Add(ComboRow("Wallpaper.TimeSimLabel", TimeSimIds, "Wallpaper.Time.", settings.TimeSimulation, id => WallpaperHostEngine.Instance.SetTimeSimulation(id)));



            var glass = new FlatToggle { RowWidth = 700, Text = LocalizationManager.T("Wallpaper.WeatherGlass"), Checked = settings.WeatherGlass, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 6, 0, 10) };
            glass.CheckedChanged += (_, _) => WallpaperHostEngine.Instance.SetWeatherGlass(glass.Checked);
            host.Controls.Add(glass);

            void AddRainSlider(string english, string greek, bool onGlass, int initial)
            {
                var line = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(2, 4, 0, 4) };
                line.Controls.Add(new Label { Text = StudioText(english, greek), Width = 190, Height = 34,
                    TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextSecondary });
                var slider = new TrackBar { Width = 250, Minimum = 0, Maximum = 200,
                    TickFrequency = 25, SmallChange = 5, LargeChange = 25,
                    Value = Math.Clamp(initial, 0, 200), AutoSize = false, Height = 40 };
                var amount = new Label { Text = slider.Value + "%", AutoSize = false, Width = 55, Height = 34,
                    TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextSecondary };
                // Show intermediate value without saving to SSD on every pixel of movement.
                slider.ValueChanged += (_, _) => amount.Text = slider.Value + "%";
                slider.MouseUp += (_, _) => WallpaperHostEngine.Instance.SetRainIntensity(onGlass, slider.Value);
                slider.KeyUp += (_, _) => WallpaperHostEngine.Instance.SetRainIntensity(onGlass, slider.Value);
                line.Controls.Add(slider); line.Controls.Add(amount);
                host.Controls.Add(line);
            }
            AddRainSlider("Rain in landscape", "Βροχή στο τοπίο", false, settings.RainLandscapeIntensity);
            AddRainSlider("Rain on window glass", "Βροχή στο τζάμι", true, settings.RainGlassIntensity);
            var focusLabel = new Label { Text = StudioText("Portrait crop focus (horizontal)", "Σημείο ενδιαφέροντος σε κατακόρυφη οθόνη"),
                AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody,
                Margin = new Padding(0, 8, 0, 4) };
            host.Controls.Add(focusLabel);
            var focusSlider = new FlatSlider { Minimum = 0, Maximum = 100,
                Value = Math.Clamp(settings.WeatherPhotoFocusX, 0, 100), Width = 300, Height = 28 };
            focusSlider.MouseUp += (_, _) => WallpaperHostEngine.Instance.SetWeatherPhotoFocus(focusSlider.Value);
            focusSlider.KeyUp += (_, _) => WallpaperHostEngine.Instance.SetWeatherPhotoFocus(focusSlider.Value);
            host.Controls.Add(focusSlider);
            var skyline = new FlatToggle { RowWidth = 700,
                Text = StudioText("Show detected skyline over the photo (preview)",
                    "Εμφάνιση ανιχνευμένης γραμμής ουρανού πάνω στη φωτογραφία (προεπισκόπηση)"),
                Checked = settings.WeatherSkylinePreview, BackColor = UiTheme.PageBackground,
                Margin = new Padding(0, 6, 0, 8) };
            skyline.CheckedChanged += (_, _) => WallpaperHostEngine.Instance.SetWeatherSkylinePreview(skyline.Checked);
            host.Controls.Add(skyline);

            var selectedLandscape = settings.WeatherLandmarks && LandmarkCatalog.IsValid(settings.WeatherLandmarkId)
                ? settings.WeatherLandmarkId : settings.WeatherLandmarks ? LandmarkCatalog.Auto : LandmarkCatalog.Off;
            var currentLandscape = new Label
            {
                Text = CityScenePicker.Describe(selectedLandscape), AutoSize = true, Font = UiTheme.FontBody,
                ForeColor = UiTheme.TextSecondary, Margin = new Padding(9, 11, 0, 0)
            };
            var landscapes = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 10) };
            landscapes.Controls.Add(StudioButton(StudioText("Choose Greek landscape", "Επιλογή ελληνικού τοπίου"), () =>
            {
                using var dialog = new CityScenePicker(selectedLandscape);
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedId is not { } id) return;
                WallpaperHostEngine.Instance.SetWeatherLandmark(id);
                selectedLandscape = id;
                currentLandscape.Text = CityScenePicker.Describe(id);
            }, width: 210));
            landscapes.Controls.Add(currentLandscape);
            host.Controls.Add(landscapes);
            var wxTools = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
            wxTools.Controls.Add(StudioButton(StudioText("Edit photo skyline", "Πινέλο γραμμής ουρανού"), () =>
            {
                if (!SkylineMaskEditorForm.OpenFor(selectedLandscape, this))
                    MessageBox.Show(this, StudioText("Choose a photographic landscape first.", "Επίλεξε πρώτα φωτογραφικό τοπίο."));
            }, width: 210));
            wxTools.Controls.Add(StudioButton(StudioText("Dawn / noon / night", "Χαραυγή / μεσημέρι / νύχτα"), () =>
            {
                using var previewForm = new WeatherTriptychForm();
                previewForm.ShowDialog(this);
            }, width: 230));
            host.Controls.Add(wxTools);
        }

        // ALL wallpaper modes (videos, Waves, Particles, Weather): live weather, location and the clock / date / temperature overlay
        private void BuildInfoOverlaySection(Panel panel, WallpaperSettings settings)
        {
            var host = AddCardSection(panel, LocalizationManager.T("Wallpaper.SectionInfo"));
            AddText(host, LocalizationManager.T("Wallpaper.InfoIntro"));

            var liveLabel = new Label { Text = LocalizationManager.T("Wallpaper.WeatherLoading"), AutoSize = true, MaximumSize = new Size(700, 0), Font = UiTheme.FontBody, ForeColor = UiTheme.AccentCyan, Margin = new Padding(0, 0, 0, 12) };
            host.Controls.Add(liveLabel);
            _ = RefreshLiveWeatherLabelAsync(liveLabel, settings.WeatherLat, settings.WeatherLon);
            var weatherStatusTimer = new System.Windows.Forms.Timer { Interval = WeatherService.RefreshIntervalMs };
            weatherStatusTimer.Tick += (_, _) =>
            {
                if (liveLabel.IsDisposed || !host.Visible || !Visible) return;
                var place = WallpaperSettings.Load();
                _ = RefreshLiveWeatherLabelAsync(liveLabel, place.WeatherLat, place.WeatherLon);
            };
            host.Disposed += (_, _) => { weatherStatusTimer.Stop(); weatherStatusTimer.Dispose(); };
            weatherStatusTimer.Start();

            // location
            string cityShown = string.IsNullOrWhiteSpace(settings.WeatherCity) ? LocalizationManager.T("Wallpaper.WeatherLocationDefault") : settings.WeatherCity;
            var locLabel = new Label { Text = string.Format(LocalizationManager.T("Wallpaper.WeatherLocationCurrent"), cityShown) + PlaceSourceLine(settings.WeatherPlaceDetail, settings.WeatherPlaceSource), AutoSize = true, Font = UiTheme.FontBody, ForeColor = UiTheme.TextSecondary, Margin = new Padding(0, 0, 0, 4) };
            host.Controls.Add(locLabel);
            var locRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
            var cityBox = new TextBox { Name = "wallpaper-weather-location-search", Width = 240, Text = settings.WeatherCity, BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary, BorderStyle = BorderStyle.FixedSingle, Font = UiTheme.FontBody, Margin = new Padding(0, 5, 10, 0) };
            var setBtn = new HoverButton { AccessibleDescription = StudioText("Searching for the entered city; enabled when the search finishes.", "Αναζήτηση πόλης· το κουμπί ενεργοποιείται μόλις ολοκληρωθεί."), Text = LocalizationManager.T("Wallpaper.WeatherLocationSet"), AutoSize = true, Padding = new Padding(16, 6, 16, 6), FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = UiTheme.AccentBlue, BaseColor = UiTheme.AccentBlue, HoverBackColor = ControlPaint.Light(UiTheme.AccentBlue, 0.15f), TabStop = false, Cursor = Cursors.Hand, Margin = new Padding(0, 2, 0, 0) };
            setBtn.FlatAppearance.BorderSize = 0;

            // Ζητήθηκε ρητά μετά από αναφορά χρήστη ότι η αναζήτηση "δεν βγάζει επιλογές πόλεων" όταν
            // υπάρχουν πολλές πόλεις με το ίδιο όνομα (π.χ. "Αθήνα, Ελλάδα" vs "Αθήνα, Ουκρανία") — πριν
            // επιλεγόταν σιωπηλά η πρώτη. Τώρα, όταν το GeocodeMultipleAsync βρει περισσότερα από ένα
            // αποτελέσματα, εμφανίζονται ως κλικαρίσμενες κάρτες εδώ αντί να μαντεύουμε.
            var choicesPanel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = new Padding(0, 0, 0, 10), BackColor = Color.Transparent, Visible = false };

            // Controls.Clear() αφαιρεί τα child controls από τη συλλογή αλλά ΔΕΝ τα κάνει Dispose —
            // ίδιο bug class με το SetPage() παραπάνω (βλ. σχόλιο εκεί). Χωρίς αυτό, κάθε νέα αναζήτηση
            // τοποθεσίας θα άφηνε πίσω της ορφανά HoverButton handles.
            int locationRequest = 0;
            void ClearChoices()
            {
                DisposeChildren(choicesPanel);
                choicesPanel.Visible = false;
            }

            void ApplyMatch(WeatherService.GeocodeMatch m)
            {
                if (locLabel.IsDisposed) return;
                ++locationRequest;
                WallpaperHostEngine.Instance.SetWeatherLocation(m.Name, m.Lat, m.Lon, m.Source, string.IsNullOrEmpty(m.Country) ? m.Name : $"{m.Name}, {m.Country}", followLocation: true);
                locLabel.Text = string.Format(LocalizationManager.T("Wallpaper.WeatherLocationCurrent"), m.Name);
                cityBox.Text = m.Name;
                ClearChoices();
                _ = RefreshLiveWeatherLabelAsync(liveLabel, m.Lat, m.Lon);
            }

            async void ApplyCity()
            {
                var name = cityBox.Text.Trim();
                if (name.Length == 0 || !setBtn.Enabled) return;
                int request = ++locationRequest;
                setBtn.Enabled = false;
                ClearChoices();
                try
                {
                    var found = await WeatherService.GeocodeMultipleAsync(name, 5);
                    if (locLabel.IsDisposed || request != locationRequest || !string.Equals(cityBox.Text.Trim(), name, StringComparison.Ordinal)) return;
                    if (found.Count == 1)
                    {
                        ApplyMatch(found[0]);
                    }
                    else if (found.Count > 1)
                    {
                        locLabel.Text = LocalizationManager.T("Wallpaper.WeatherLocationChoose");
                        foreach (var m in found)
                        {
                            var choiceBtn = new HoverButton
                            {
                                Text = string.IsNullOrEmpty(m.Country) ? m.Name : $"{m.Name}, {m.Country}",
                                AutoSize = true, Padding = new Padding(10, 5, 10, 5), FlatStyle = FlatStyle.Flat,
                                ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.Surface, BaseColor = UiTheme.Surface,
                                HoverBackColor = ControlPaint.Light(UiTheme.Surface, 0.15f), TabStop = false, Cursor = Cursors.Hand,
                                Margin = new Padding(0, 0, 0, 4), TextAlign = ContentAlignment.MiddleLeft,
                            };
                            choiceBtn.FlatAppearance.BorderSize = 1;
                            choiceBtn.FlatAppearance.BorderColor = UiTheme.Border;
                            choiceBtn.Click += (_, _) => ApplyMatch(m);
                            choicesPanel.Controls.Add(choiceBtn);
                        }
                        choicesPanel.Visible = true;
                    }
                    else locLabel.Text = LocalizationManager.T("Wallpaper.WeatherLocationNotFound");
                }
                catch (Exception)
                {
                    if (!locLabel.IsDisposed && request == locationRequest && string.Equals(cityBox.Text.Trim(), name, StringComparison.Ordinal))
                        locLabel.Text = LocalizationManager.T("Wallpaper.WeatherLocationNotFound");
                }
                finally { if (!setBtn.IsDisposed) setBtn.Enabled = true; }
            }
            setBtn.Click += (_, _) => ApplyCity();
            cityBox.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ApplyCity(); } };
            locRow.Controls.Add(cityBox);
            locRow.Controls.Add(setBtn);
            host.Controls.Add(locRow);

            // Opt-in device location (explicit click + confirmation; rounded to ~1 km; only the rounded point is stored) and a way to delete it again.
            var reverseToggle = new FlatToggle { RowWidth = 700, Text = LocalizationManager.T("Wallpaper.WeatherReverseOn"), Checked = settings.WeatherReverseGeocode, BackColor = UiTheme.Surface, Margin = new Padding(0, 2, 0, 2) };
            reverseToggle.CheckedChanged += (_, _) =>
            {
                if (reverseToggle.Checked && MessageBox.Show(this, LocalizationManager.T("Wallpaper.WeatherReverseConsent"), LocalizationManager.T("Wallpaper.WeatherReverseOn"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                { reverseToggle.Checked = false; return; }
                WallpaperHostEngine.Instance.SetWeatherReverseGeocode(reverseToggle.Checked);
            };
            host.Controls.Add(reverseToggle);
            var privacyRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(700, 0), Margin = new Padding(0, 0, 0, 10) };
            var myLocBtn = NewHoverButton(LocalizationManager.T("Wallpaper.WeatherUseMyLocation"), () => { });
            myLocBtn.AccessibleDescription = StudioText("The Windows location request is running; the action is temporarily unavailable.", "Εκκρεμεί αίτημα τοποθεσίας Windows· η ενέργεια είναι προσωρινά μη διαθέσιμη.");
            myLocBtn.Width = 220;
            myLocBtn.Click += async (_, _) =>
            {
                if (MessageBox.Show(this, LocalizationManager.T("Wallpaper.WeatherLocationConsent"), LocalizationManager.T("Wallpaper.WeatherUseMyLocation"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                int request = ++locationRequest;
                ClearChoices();
                myLocBtn.Enabled = false;
                try
                {
                    var here = await DeviceLocation.GetApproximateAsync();
                    if (locLabel.IsDisposed || request != locationRequest) return;
                    if (here == null)
                    {
                        if (!locLabel.IsDisposed) locLabel.Text = StudioText(
                            "Windows did not return an accurate location. Select your city or enter coordinates below.",
                            "Τα Windows δεν έδωσαν αρκετά ακριβή τοποθεσία. Διάλεξε πόλη ή βάλε συντεταγμένες παρακάτω.");
                        return;
                    }
                    if (locLabel.IsDisposed) return;
                    // the name: the offline table of Greece first; the online lookup only if the person allowed it (one request, only now)
                    bool greek = LocalizationManager.CurrentLanguage == "el";
                    var placed = await PlaceNaming.ResolveAsync(here.Value.Lat, here.Value.Lon, greek, WallpaperSettings.Load().WeatherReverseGeocode, LocalizationManager.T("Wallpaper.WeatherMyLocation"));
                    string name = placed.Name;
                    if (locLabel.IsDisposed || request != locationRequest) return;
                    WallpaperHostEngine.Instance.SetWeatherLocation(name, here.Value.Lat, here.Value.Lon, placed.Source, placed.Detail, followLocation: true);
                    locLabel.Text = string.Format(LocalizationManager.T("Wallpaper.WeatherLocationCurrent"), name) + PlaceSourceLine(placed.Detail, placed.Source);
                    cityBox.Text = "";
                    _ = RefreshLiveWeatherLabelAsync(liveLabel, here.Value.Lat, here.Value.Lon);
                }
                finally { if (!myLocBtn.IsDisposed) myLocBtn.Enabled = true; }
            };
            var clearLocBtn = NewHoverButton(LocalizationManager.T("Wallpaper.WeatherLocationClear"), () =>
            {
                ++locationRequest;
                ClearChoices();
                WallpaperHostEngine.Instance.SetWeatherLocation("", 37.9838, 23.7275);
                cityBox.Text = "";
                locLabel.Text = LocalizationManager.T("Wallpaper.WeatherLocationCleared");
                _ = RefreshLiveWeatherLabelAsync(liveLabel, 37.9838, 23.7275);
            });
            clearLocBtn.Width = 240; clearLocBtn.Margin = new Padding(10, 0, 0, 0);
            privacyRow.Controls.Add(myLocBtn);
            privacyRow.Controls.Add(clearLocBtn);
            host.Controls.Add(privacyRow);
            var coordinateRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
            var latitude = new TextBox { Width = 125, PlaceholderText = StudioText("Latitude", "Γεωγρ. πλάτος") };
            var longitude = new TextBox { Width = 125, PlaceholderText = StudioText("Longitude", "Γεωγρ. μήκος") };
            coordinateRow.Controls.Add(latitude);
            coordinateRow.Controls.Add(longitude);
            var usePoint = StudioButton(StudioText("Use coordinates", "Χρήση συντεταγμένων"), async () =>
            {
                bool ParseCoordinate(string value, out double point) => double.TryParse(value.Trim().Replace(',', '.'),
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out point);
                if (!ParseCoordinate(latitude.Text, out double lat) || !ParseCoordinate(longitude.Text, out double lon) || !WeatherCoord.Plausible(lat, lon))
                {
                    locLabel.Text = StudioText("Enter decimal latitude and longitude.", "Βάλε έγκυρο γεωγραφικό πλάτος και μήκος σε δεκαδική μορφή.");
                    return;
                }
                int request = ++locationRequest;
                ClearChoices();
                lat = WeatherCoord.Round(lat);
                lon = WeatherCoord.Round(lon);
                var place = await PlaceNaming.ResolveAsync(lat, lon, StudioGreek, WallpaperSettings.Load().WeatherReverseGeocode,
                    LocalizationManager.T("Wallpaper.WeatherMyLocation"));
                if (locLabel.IsDisposed || request != locationRequest) return;
                WallpaperHostEngine.Instance.SetWeatherLocation(place.Name, lat, lon, place.Source, place.Detail, followLocation: true);
                locLabel.Text = string.Format(LocalizationManager.T("Wallpaper.WeatherLocationCurrent"), place.Name) + PlaceSourceLine(place.Detail, place.Source);
                _ = RefreshLiveWeatherLabelAsync(liveLabel, lat, lon);
            }, 190);
            coordinateRow.Controls.Add(usePoint);
            host.Controls.Add(coordinateRow);
            host.Controls.Add(choicesPanel);

            // Ζητήθηκε ρητά: ρώτα μία φορά αν δεν έχει οριστεί ποτέ πόλη, αντί να δείχνουμε σιωπηλά
            // τον καιρό της Αθήνας χωρίς ο χρήστης να το καταλάβει (έτσι βρέθηκε μια αναφορά "δείχνει
            // συννεφιά ενώ βρέχει" που ήταν απλά λάθος τοποθεσία, όχι bug). BeginInvoke ώστε η σελίδα
            // να έχει προλάβει να ζωγραφιστεί πριν εμφανιστεί το MessageBox.
            if (string.IsNullOrWhiteSpace(settings.WeatherCity) && !settings.WeatherLocationPrompted)
            {
                BeginInvoke(new Action(() =>
                {
                    WallpaperHostEngine.Instance.MarkWeatherLocationPrompted();
                    var result = MessageBox.Show(this,
                        LocalizationManager.T("Wallpaper.WeatherLocationPromptBody"),
                        LocalizationManager.T("Wallpaper.WeatherLocationPromptTitle"),
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (result == DialogResult.Yes && !cityBox.IsDisposed) cityBox.Focus();
                }));
            }

            // ---- clock / date / temperature overlay + its position (centre of the block, % of the screen)
            FlatSlider? infoX = null, infoY = null, infoScale = null;
            CheckBox? infoShow = null, infoF = null, infoAll = null;
            void CommitInfo()
            {
                if (infoX == null || infoY == null || infoScale == null || infoShow == null || infoF == null || infoAll == null) return;
                WallpaperHostEngine.Instance.SetWeatherInfo(infoShow.Checked, infoAll.Checked, infoX.Value, infoY.Value, infoScale.Value, infoF.Checked);
            }
            infoShow = new FlatToggle { Name = "wallpaper-weather-info-visible", RowWidth = 700, Text = LocalizationManager.T("Wallpaper.WeatherInfo"), Checked = settings.WeatherShowInfo, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 8, 0, 4) };
            infoF = new FlatToggle { RowWidth = 700, Text = LocalizationManager.T("Wallpaper.Fahrenheit"), Checked = settings.WeatherFahrenheit, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 0, 0, 6) };
            infoAll = new FlatToggle { RowWidth = 700, Text = LocalizationManager.T("Wallpaper.InfoAllModes"), Checked = settings.InfoOnAllModes, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 0, 0, 4) };
            infoShow.CheckedChanged += (_, _) => CommitInfo();
            infoAll.CheckedChanged += (_, _) => CommitInfo();
            infoF.CheckedChanged += (_, _) => CommitInfo();
            host.Controls.Add(infoShow);
            host.Controls.Add(infoAll);
            host.Controls.Add(infoF);
            var infoCard = new FlatToggle { Name = "wallpaper-weather-info-card", RowWidth = 700, Text = StudioText("Show as a glass card instead of letters", "Εμφάνιση ως πλαίσιο glass αντί για γράμματα"), Checked = settings.WeatherInfoCard, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 0, 0, 6) };
            infoCard.CheckedChanged += (_, _) => WallpaperHostEngine.Instance.SetInfoCard(infoCard.Checked);
            host.Controls.Add(infoCard);
            // ---- font of the overlay: common Windows fonts that are installed, plus "More…" for any other installed font
            var fontRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 6) };
            fontRow.Controls.Add(new Label { Text = LocalizationManager.T("Wallpaper.InfoFont"), AutoSize = false, Width = 150, Height = 28, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody });
            var installed = new HashSet<string>(new System.Drawing.Text.InstalledFontCollection().Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            var fontNames = new List<string> { "Segoe UI Light", "Segoe UI", "Segoe UI Semibold", "Segoe UI Black", "Bahnschrift Light", "Bahnschrift", "Calibri Light", "Calibri", "Arial", "Arial Narrow", "Verdana", "Tahoma", "Trebuchet MS", "Georgia", "Cambria", "Consolas", "Courier New", "Impact", "Comic Sans MS", "Times New Roman" }
                .Where(installed.Contains).ToList();
            string currentFont = string.IsNullOrWhiteSpace(settings.InfoFont) ? "Segoe UI Light" : settings.InfoFont;
            if (!fontNames.Contains(currentFont, StringComparer.OrdinalIgnoreCase)) fontNames.Insert(0, currentFont);
            var fontCombo = new FlatComboBox { Width = 240 };
            fontCombo.SetItems(fontNames, currentFont);
            fontCombo.SelectedIndexChanged += (_, _) => { if (fontCombo.SelectedItem is { } f) WallpaperHostEngine.Instance.SetInfoFont(f); };
            var moreFonts = NewHoverButton(LocalizationManager.T("Wallpaper.InfoFontMore"), () =>
            {
                using var dlg = new FontDialog { FontMustExist = true, ShowEffects = false, AllowScriptChange = false, Font = new Font(fontCombo.SelectedItem ?? "Segoe UI", 12f) };
                if (dlg.ShowDialog() != DialogResult.OK) return;
                var family = dlg.Font.FontFamily.Name;
                if (!fontNames.Contains(family, StringComparer.OrdinalIgnoreCase)) fontNames.Insert(0, family);
                fontCombo.SetItems(fontNames, family);
                WallpaperHostEngine.Instance.SetInfoFont(family);
            });
            moreFonts.Margin = new Padding(10, 0, 0, 0);
            fontRow.Controls.Add(fontCombo);
            fontRow.Controls.Add(moreFonts);
            host.Controls.Add(fontRow);
            host.Controls.Add(BuildOptionSlider(LocalizationManager.T("Wallpaper.InfoX"), settings.WeatherInfoX, 0, 100, v => $"{v}%", CommitInfo, t => infoX = t));
            host.Controls.Add(BuildOptionSlider(LocalizationManager.T("Wallpaper.InfoY"), settings.WeatherInfoY, 0, 100, v => $"{v}%", CommitInfo, t => infoY = t));
            host.Controls.Add(BuildOptionSlider(LocalizationManager.T("Wallpaper.InfoScale"), settings.WeatherInfoScale, 40, 250, v => $"{v}%", CommitInfo, t => infoScale = t));
            host.Controls.Add(NewHoverButton(LocalizationManager.T("Wallpaper.InfoReset"), () =>
            {
                // back to the default position: centred horizontally, upper third of the screen (the size slider is left alone)
                if (infoX != null) infoX.Value = 50;
                if (infoY != null) infoY.Value = 34;
            }));
        }

        private async System.Threading.Tasks.Task RefreshLiveWeatherLabelAsync(Label target, double lat, double lon)
        {
            // A slower request for the previous city must not replace the latest result.
            var request = new object();
            target.Tag = request;
            string text;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(await WeatherService.GetWallpaperWeatherJsonAsync(lat, lon));
                var root = doc.RootElement;
                if (root.TryGetProperty("ok", out var ok) && ok.GetBoolean())
                {
                    int code = root.GetProperty("code").GetInt32();
                    string cond = LocalizationManager.T("Wallpaper.Sim." + CodeToSimId(code));
                    // Ζητήθηκε ρητά "η θερμοκρασία να είναι με 1 δεκαδικό" — "0.#" έδειχνε "18°C" όταν
                    // η τιμή έτυχε να είναι ακέραια (παραλείπει το .0), ασυνεπές με την επικάλυψη του
                    // wallpaper (που δείχνει πάντα 1 δεκαδικό). "0.0" δείχνει πάντα ακριβώς 1 δεκαδικό.
                    text = string.Format(LocalizationManager.T("Wallpaper.WeatherLive"), root.GetProperty("temp").GetDouble().ToString("0.0"), root.GetProperty("wind").GetDouble().ToString("0"), cond, WeatherService.ToBeaufort(root.GetProperty("wind").GetDouble()));
                    text += SourceLine(root);
                }
                else text = LocalizationManager.T("Wallpaper.WeatherLiveUnavailable");
            }
            catch (Exception) { text = LocalizationManager.T("Wallpaper.WeatherLiveUnavailable"); }
            if (!target.IsDisposed && ReferenceEquals(target.Tag, request)) target.Text = text;
        }

        // "Source: MET Norway (model for this hour) · observed 12:15" (+ the offline note when the reading is an old one)
        private static string SourceLine(System.Text.Json.JsonElement root)
        {
            try
            {
                bool greek = LocalizationManager.CurrentLanguage.StartsWith("el", StringComparison.OrdinalIgnoreCase);
                string freshness = WeatherPayload.FreshnessLabel(root, DateTimeOffset.UtcNow, greek);
                string line = freshness.Length == 0 ? "" : Environment.NewLine + freshness;
                if (root.TryGetProperty("observedAt", out var at) && at.ValueKind == System.Text.Json.JsonValueKind.String &&
                    DateTimeOffset.TryParse(at.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var observation))
                {
                    bool model = root.TryGetProperty("isModel", out var modelFlag) && modelFlag.GetBoolean();
                    string kind = LocalizationManager.T(model ? "Wallpaper.WeatherKindModel" : "Wallpaper.WeatherKindStation");
                    line += Environment.NewLine + kind + " · " + observation.ToLocalTime().ToString("t");
                }
                if (root.TryGetProperty("fetchedAt", out var fetched) && fetched.ValueKind == System.Text.Json.JsonValueKind.String &&
                    DateTimeOffset.TryParse(fetched.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var retrieved))
                    line += Environment.NewLine + StudioText("Last successful retrieval: ", "Τελευταία επιτυχής λήψη: ") + retrieved.ToLocalTime().ToString("g");
                return line;
            }
            catch (Exception) { return ""; }
        }

        // "(Ampelokipoi . Athens . Attica) source: GeoNames": exactly which name was used and where it came from
        private static string PlaceSourceLine(string? detail, string? source) =>
            string.IsNullOrWhiteSpace(source) ? "" : Environment.NewLine + string.Format(LocalizationManager.T("Wallpaper.WeatherPlaceLine"), string.IsNullOrWhiteSpace(detail) ? "-" : detail, source);

        private static string CodeToSimId(int code) => code switch
        {
            0 => "Clear", 1 or 2 => "PartlyCloudy", 3 => "Cloudy", 45 or 48 => "Fog", 51 or 53 or 55 or 56 or 57 => "Drizzle",
            61 or 66 or 67 or 80 => "Rain", 63 or 81 => "Rain", 65 or 82 => "HeavyRain", 71 or 73 or 75 or 77 or 85 or 86 => "Snow", 95 or 96 or 99 => "Thunderstorm", _ => "Clear"
        };

        private static async System.Threading.Tasks.Task LoadVideoRowMetaAsync(string path, PictureBox thumb, Label duration)
        {
            try
            {
                var bmp = await VideoMetaService.GetThumbnailAsync(path);
                if (bmp != null && !thumb.IsDisposed) thumb.Image = bmp;      // the bitmap is shared/cached: never dispose it here
                var len = await VideoMetaService.GetDurationAsync(path);
                if (len != null && !duration.IsDisposed) duration.Text = len;
            }
            catch (Exception) { /* thumbnails/durations are decoration only */ }
        }

        // Slider with a live value readout that commits 500 ms after the last movement
        private static Panel BuildOptionSlider(string label, int value, int min, int max, Func<int, string> format, Action commit, Action<FlatSlider> register)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 4) };
            row.Controls.Add(new Label { Text = label, AutoSize = false, Width = 230, Height = 30, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody });
            var track = new FlatSlider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Width = 220 };
            var readout = new Label { Text = format(track.Value), AutoSize = false, Width = 130, Height = 30, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.AccentCyan, Font = UiTheme.FontBody };
            var timer = new System.Windows.Forms.Timer { Interval = 500 };
            timer.Tick += (_, _) => { timer.Stop(); commit(); };
            track.ValueChanged += (_, _) => { readout.Text = format(track.Value); timer.Stop(); timer.Start(); };
            track.Disposed += (_, _) => timer.Dispose();
            register(track);
            row.Controls.Add(track);
            row.Controls.Add(readout);
            return row;
        }

        // Time-of-day schedule: up to 3 windows, each switching the wallpaper MODE
        private void ShowNativeWallpaperPosition()
        {
            using var dialog = new Form { Text = StudioText("Windows background position", "Τοποθέτηση φόντου Windows"),
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(500, 300),
                MinimumSize = new Size(460, 270), BackColor = UiTheme.PageBackground, ForeColor = UiTheme.TextPrimary };
            var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12), AutoScroll = true };
            dialog.Controls.Add(panel);
            panel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(440,0),
                Text = StudioText("Changes only the actual Windows background position. Applies to all displays; does not change the image or select Spotlight. Undo is available in this dialog.",
                    "Αλλάζει μόνο την πραγματική τοποθέτηση φόντου των Windows σε όλες τις οθόνες. Δεν αλλάζει την εικόνα ούτε επιλέγει Spotlight. Η επαναφορά είναι διαθέσιμη εδώ.") });
            var positions = new ComboBox { Width = 300, DropDownStyle = ComboBoxStyle.DropDownList };
            positions.Items.AddRange(new object[] { StudioText("Center","Κέντρο"), StudioText("Tile","Παράθεση"), StudioText("Stretch","Τέντωμα"),
                StudioText("Fit","Προσαρμογή"), StudioText("Fill","Γέμισμα"), StudioText("Span","Επέκταση") });
            var refresh = new Button { AutoSize = true, Text = StudioText("Read current","Ανάγνωση") };
            var apply = new Button { AutoSize = true, Text = StudioText("Apply","Εφαρμογή") };
            var undo = new Button { AutoSize = true, Text = StudioText("Undo","Επαναφορά") };
            var actions = new FlowLayoutPanel { AutoSize = true, Width = 440 };
            actions.Controls.AddRange([refresh,apply,undo]);
            var status = new Label { AutoSize = true, MaximumSize = new Size(440,0) };
            panel.Controls.Add(positions); panel.Controls.Add(actions); panel.Controls.Add(status);
            int? observed = null, original = null;
            void Enable()
            {
                apply.Enabled = observed.HasValue && positions.SelectedIndex >= 0 && positions.SelectedIndex != observed.Value;
                undo.Enabled = original.HasValue && observed.HasValue && original.Value != observed.Value;
            }
            void Run(Action operation)
            {
                try { operation(); }
                catch (Exception ex) { observed = null; status.Text = ex.Message; }
                finally { Enable(); }
            }
            void Read()
            {
                int value = DesktopWallpaperReader.ReadNativePosition();
                original ??= value; observed = value; positions.SelectedIndex = value;
                status.Text = StudioText("Native value read back: ","Πραγματική τιμή: ") + positions.Items[value];
            }
            void Change(int requested)
            {
                int actual = DesktopWallpaperReader.ApplyNativePosition(observed!.Value,requested);
                observed = actual; positions.SelectedIndex = actual;
                status.Text = StudioText("Native position verified: ","Επιβεβαιωμένη τοποθέτηση: ") + positions.Items[actual];
            }
            positions.SelectedIndexChanged += (_,_) => Enable();
            refresh.Click += (_,_) => Run(Read);
            apply.Click += (_,_) => Run(() => Change(positions.SelectedIndex));
            undo.Click += (_,_) => Run(() => Change(original!.Value));
            dialog.Shown += (_,_) => Run(Read);
            Enable(); dialog.ShowDialog(this);
        }

        private void ShowNativeWallpaperColor()
        {
            using var dialog = new Form { Text = StudioText("Windows background color", "Χρώμα φόντου Windows"),
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(520, 285),
                MinimumSize = new Size(460, 270), BackColor = UiTheme.PageBackground, ForeColor = UiTheme.TextPrimary };
            var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12), AutoScroll = true };
            dialog.Controls.Add(panel);
            panel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(460,0),
                Text = StudioText("Changes the Windows desktop color visible without an image or around an image that does not fill the screen. Does not switch wallpaper mode or change the image.",
                    "Αλλάζει το χρώμα της επιφάνειας εργασίας Windows όταν δεν υπάρχει εικόνα ή στα περιθώρια της εικόνας. Δεν αλλάζει λειτουργία φόντου ούτε εικόνα.") });
            var swatch = new Panel { Width = 100, Height = 38, BorderStyle = BorderStyle.FixedSingle };
            var refresh = new Button { AutoSize = true, Text = StudioText("Read current","Ανάγνωση") };
            var choose = new Button { AutoSize = true, Text = StudioText("Choose color","Επιλογή χρώματος") };
            var apply = new Button { AutoSize = true, Text = StudioText("Apply","Εφαρμογή") };
            var undo = new Button { AutoSize = true, Text = StudioText("Undo","Επαναφορά") };
            var actions = new FlowLayoutPanel { AutoSize = true, Width = 460 };
            actions.Controls.AddRange([refresh,choose,apply,undo]);
            var status = new Label { AutoSize = true, MaximumSize = new Size(460,0) };
            panel.Controls.Add(swatch); panel.Controls.Add(actions); panel.Controls.Add(status);
            uint? observed = null, original = null, candidate = null;
            bool busy = false;
            string Hex(uint value)
            {
                var c = DesktopWallpaperReader.UnpackNativeColor(value);
                return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            }
            void Enable()
            {
                refresh.Enabled = !busy;
                choose.Enabled = !busy && observed.HasValue;
                apply.Enabled = !busy && observed.HasValue && candidate.HasValue && candidate != observed;
                undo.Enabled = !busy && original.HasValue && observed.HasValue && original != observed;
            }
            async Task Run(Func<Task> operation)
            {
                busy = true; Enable();
                try { await operation(); }
                catch (Exception ex) { observed = null; candidate = null; status.Text = ex.Message; }
                finally { busy = false; if (!dialog.IsDisposed) Enable(); }
            }
            void Display(uint value)
            {
                original ??= value; observed = candidate = value;
                swatch.BackColor = DesktopWallpaperReader.UnpackNativeColor(value);
                status.Text = StudioText("Verified Windows color: ","Επιβεβαιωμένο χρώμα Windows: ") + Hex(value);
            }
            async Task Read() => Display(await Task.Run(DesktopWallpaperReader.ReadNativeColor));
            async Task Change(uint requested)
            {
                uint expected = observed!.Value;
                Display(await Task.Run(() => DesktopWallpaperReader.ApplyNativeColor(expected,requested)));
            }
            choose.Click += (_,_) =>
            {
                using var picker = new ColorDialog { FullOpen = true, Color = DesktopWallpaperReader.UnpackNativeColor(candidate ?? observed!.Value) };
                if (picker.ShowDialog(dialog) != DialogResult.OK) return;
                candidate = DesktopWallpaperReader.PackNativeColor(picker.Color.R,picker.Color.G,picker.Color.B);
                swatch.BackColor = picker.Color;
                status.Text = StudioText("Preview only: ","Προεπισκόπηση: ") + Hex(candidate.Value);
                Enable();
            };
            refresh.Click += async (_,_) => await Run(Read);
            apply.Click += async (_,_) => await Run(() => Change(candidate!.Value));
            undo.Click += async (_,_) => await Run(() => Change(original!.Value));
            dialog.FormClosing += (_,e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
            dialog.Shown += async (_,_) => await Run(Read);
            Enable(); dialog.ShowDialog(this);
        }

        private static string WallpaperModeLabel(string mode) => StudioWallpaperCatalog.Find(mode)?.Title(StudioGreek)
            ?? (mode == WallpaperSettings.AthensMode ? StudioText("Ancient Athens", "Αρχαία Αθήνα") : mode);

        private static readonly string[] ScheduleModes = ["Waves", "Particles", "Weather", WallpaperSettings.AthensMode, "Video", "Image", "Page",
            "Desktop", .. StudioWallpaperCatalog.Scenes.Select(scene => scene.Mode)];

        private void BuildWallpaperScheduleSection(Panel panel, WallpaperSettings settings)
        {
            var card = AddCardSection(panel, LocalizationManager.T("Wallpaper.SectionSchedule"));
            AddText(card, LocalizationManager.T("Wallpaper.ScheduleNote"));

            var rules = settings.Schedule.Count > 0
                ? settings.Schedule.Select(r => new WallpaperScheduleRule { Enabled = r.Enabled, StartMinutes = r.StartMinutes, EndMinutes = r.EndMinutes, Mode = r.Mode }).ToList()
                : new List<WallpaperScheduleRule>
                {
                    new() { Enabled = false, StartMinutes = 7 * 60, EndMinutes = 19 * 60, Mode = "Waves" },
                    new() { Enabled = false, StartMinutes = 19 * 60, EndMinutes = 23 * 60, Mode = "Weather" },
                    new() { Enabled = false, StartMinutes = 23 * 60, EndMinutes = 7 * 60, Mode = "Particles" },
                };
            while (rules.Count < 3) rules.Add(new WallpaperScheduleRule { Enabled = false, StartMinutes = 0, EndMinutes = 0, Mode = "Waves" });

            var master = new FlatToggle { RowWidth = 700, Text = LocalizationManager.T("Wallpaper.ScheduleEnable"), Checked = settings.ScheduleEnabled, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 2, 0, 8) };
            card.Controls.Add(master);

            var times = Enumerable.Range(0, 48).Select(i => $"{i / 2:00}:{i % 2 * 30:00}").ToArray();
            string Fmt(int m) => $"{m / 60 % 24:00}:{m % 60 / 30 * 30:00}";
            void Commit() => WallpaperHostEngine.Instance.SetSchedule(master.Checked, rules.Select(r => new WallpaperScheduleRule { Enabled = r.Enabled, StartMinutes = r.StartMinutes, EndMinutes = r.EndMinutes, Mode = r.Mode }).ToList());

            foreach (var rule in rules)
            {
                var rowPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 4) };
                var on = new FlatCheckBox { Checked = rule.Enabled, AutoSize = false, Width = 30, Height = 30, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 2, 6, 0) };
                var start = new FlatComboBox { Width = 90 }; start.SetItems(times, Fmt(rule.StartMinutes));
                var end = new FlatComboBox { Width = 90, Margin = new Padding(8, 3, 3, 3) }; end.SetItems(times, Fmt(rule.EndMinutes));
                var modeLabels = ScheduleModes.Select(WallpaperModeLabel).ToArray();
                var mode = new FlatComboBox { Width = 160, Margin = new Padding(16, 3, 3, 3) }; mode.SetItems(modeLabels, WallpaperModeLabel(ScheduleModes.Contains(rule.Mode) ? rule.Mode : "Waves"));
                var arrow = new Label { Text = "→", AutoSize = false, Width = 24, Height = 28, TextAlign = ContentAlignment.MiddleCenter, ForeColor = UiTheme.TextSecondary, Margin = new Padding(6, 3, 0, 0) };
                int ParseMinutes(string? t) => t != null && t.Length == 5 && int.TryParse(t[..2], out var h) && int.TryParse(t[3..], out var mi) ? h * 60 + mi : 0;
                on.CheckedChanged += (_, _) => { rule.Enabled = on.Checked; Commit(); };
                start.SelectedIndexChanged += (_, _) => { rule.StartMinutes = ParseMinutes(start.SelectedItem); Commit(); };
                end.SelectedIndexChanged += (_, _) => { rule.EndMinutes = ParseMinutes(end.SelectedItem); Commit(); };
                mode.SelectedIndexChanged += (_, _) => { rule.Mode = ScheduleModes[Math.Max(0, mode.SelectedIndex)]; Commit(); };
                rowPanel.Controls.Add(on); rowPanel.Controls.Add(start); rowPanel.Controls.Add(arrow); rowPanel.Controls.Add(end); rowPanel.Controls.Add(mode);
                card.Controls.Add(rowPanel);
            }
            master.CheckedChanged += (_, _) => Commit();
        }

        private static string DescribeWallpaperState(WallpaperSettings s) =>
            string.Format(LocalizationManager.T("Wallpaper.StateFormat"), WallpaperHostEngine.Instance.IsEnabled ? LocalizationManager.T("Wallpaper.EnabledShort") : LocalizationManager.T("Wallpaper.DisabledShort"), s.Mode, s.PerformanceMode);

        private static string DescribePlaylist(WallpaperSettings s)
        {
            var all = s.VideoPaths.Where(File.Exists).ToList();
            if (all.Count == 0) return LocalizationManager.T("Wallpaper.PlaylistEmpty");
            // only the videos whose tick is on take part in the playlist: the count is that of the ACTIVE ones, with "active/total" when some are off
            var playable = all.Where(p => !s.DisabledVideoPaths.Contains(p)).ToList();
            return ActivePlaylistSuffix(playable.Count, all.Count, string.Format(LocalizationManager.T("Wallpaper.PlaylistFormat"), playable.Count, s.Shuffle ? LocalizationManager.T("Wallpaper.ShuffleSuffix") : "", Path.GetFileName(s.CurrentPlaylistFile() ?? "")));
        }

        internal static string ActivePlaylistSuffix(int active, int total, string text) => active == total ? text : text + $"  [{active}/{total}]";

        private static Panel BuildWaveSlider(string label, int value, int min, int max, Action<int> onChange)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 6) };
            row.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = UiTheme.TextSecondary, Width = 110, Padding = new Padding(0, 6, 8, 0) });
            var track = new FlatSlider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Width = 220 };
            track.ValueChanged += (_, _) => onChange(track.Value);
            row.Controls.Add(track);
            return row;
        }

        private static void ChooseWallpaperVideoFiles(Action? onCompleted = null)
        {
            // Ζητήθηκε ρητά "δυνατότητα φόρτωσης video μεμονωμένων ή playlists με αρχεία
            // zip/7zip" — το ίδιο dialog δέχεται πλέον και αρχεία συμπίεσης· η εξαγωγή τους
            // γίνεται στο AddWallpaperVideosAsync.
            using var dialog = new OpenFileDialog
            {
                Filter = LocalizationManager.T("Filter.VideoPlaylist") + "|" + LocalizationManager.T("Filter.AllFiles"),
                Title = LocalizationManager.T("Wallpaper.AddVideoTitle"),
                Multiselect = true
            };

            if (dialog.ShowDialog() == DialogResult.OK)
                _ = AddWallpaperVideosAsync(dialog.FileNames, onCompleted);
        }

        // Το Wallpaper Studio αποδίδει τα βίντεο μέσα σε WebView2 (Chromium <video>), το οποίο ΔΕΝ
        // περιλαμβάνει decoder για τον κλασικό WMV3/VC-1 codec (μόνο H.264/VP8/VP9/AV1/Theora).
        // Αντί για απλή προειδοποίηση, τα .wmv μετατρέπονται πλέον ΑΥΤΟΜΑΤΑ σε .webm μέσω FFmpeg
        // (WmvConversionService) πριν προστεθούν στη λίστα — βλ. αναλυτικό σχόλιο εκεί για το
        // γιατί επιλέχθηκε FFmpeg αντί για COM/ActiveX εναλλακτικές.
        private static async Task AddWallpaperVideosAsync(string[] fileNames, Action? onCompleted)
        {
            // Αρχεία .zip/.7z εξάγονται πρώτα — τα βίντεο που βρίσκονται μέσα τους μπαίνουν στην
            // ίδια ροή (ίδιος έλεγχος .wmv->webm παρακάτω) σαν να τα είχε επιλέξει ένα-ένα ο
            // χρήστης. Ένα .7z χωρίς εγκατεστημένο 7-Zip στο σύστημα παραλείπεται σιωπηλά εδώ,
            // με προειδοποίηση+σύνδεσμο λήψης μετά την επεξεργασία των υπολοίπων.
            var archiveFiles = fileNames.Where(ArchivePlaylistService.IsArchive).ToArray();
            var plainFiles = fileNames.Except(archiveFiles).ToList();
            bool anySevenZipMissing = false;

            foreach (var archive in archiveFiles)
            {
                if (string.Equals(Path.GetExtension(archive), ".7z", StringComparison.OrdinalIgnoreCase) &&
                    !await Task.Run(() => ArchivePlaylistService.IsSevenZipAvailable))
                {
                    anySevenZipMissing = true;
                    continue;
                }
                plainFiles.AddRange(await Task.Run(() => ArchivePlaylistService.ExtractVideos(archive))); // εκτός UI thread — η εξαγωγή μεγάλου αρχείου πάγωνε το παράθυρο
            }

            if (anySevenZipMissing)
            {
var choice = MessageBox.Show(
                    LocalizationManager.T("Dialog.SevenZipMissing"),
                    LocalizationManager.T("Dialog.SevenZipTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (choice == DialogResult.Yes) ArchivePlaylistService.OpenSevenZipDownloadPage();
            }

            fileNames = plainFiles.ToArray();

            var wmvFiles = fileNames.Where(f => string.Equals(Path.GetExtension(f), ".wmv", StringComparison.OrdinalIgnoreCase)).ToArray();
            var finalPaths = fileNames.Except(wmvFiles).ToList();

            if (wmvFiles.Length > 0)
            {
                if (!await Task.Run(() => WmvConversionService.IsFfmpegAvailable))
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
                    if (finalPaths.Count == 0)
                        MessageBox.Show(LocalizationManager.T("Dialog.ConvertFailed"), LocalizationManager.T("Dialog.ConvertFailedTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }

            if (finalPaths.Count > 0)
            {
                var settings = WallpaperSettings.Load();
                settings.AddVideoFiles(finalPaths.ToArray());
                settings.Mode = "Video";
                settings.Save();
                WallpaperHostEngine.Instance.Enable();
                // ΚΡΙΣΙΜΟ: το Enable() από μόνο του ΔΕΝ ζητάει motionDeskRefresh() από ένα ήδη
                // ανοιχτό/ορατό wallpaper window (μόνο BringToFront/Show) — χωρίς αυτό, ένα ήδη
                // τρέχον WebView2 σε λειτουργία Waves δεν μαθαίνει ποτέ ότι το Mode έγινε Video,
                // το .webm μετατρέπεται επιτυχώς αλλά δεν παίζει ποτέ.
                _ = WallpaperHostEngine.Instance.RefreshAllAsync();
            }
            onCompleted?.Invoke();
        }

        private static void ChooseWallpaperFolder()
        {
            using var dialog = new FolderBrowserDialog { Description = LocalizationManager.T("Wallpaper.ChooseFolder") };
            if (dialog.ShowDialog() == DialogResult.OK)
                WallpaperHostEngine.Instance.AddVideoFolder(dialog.SelectedPath);
        }


        // "Εξατομίκευση" — τα ασφαλή (registry/native API μόνο, καμία τροποποίηση αρχείων
        // συστήματος) κομμάτια του Customization Vision: IconAtlas, DeskCursors, DeskStrip,
        // DeskSounds. Όλα τα ονόματα ελέγχθηκαν ρητά για συγκρούσεις επωνυμίας πριν επιλεγούν.
        private string _personalizationSection = "appearance";
        private static readonly string[] PersonalizationSections =
            ["appearance", "start-taskbar", "explorer", "desktop", "shell", "wallpaper-widgets", "automation", "ecosystem", "recovery"];

        private void ShowPersonalization()
        {
            _currentPageKey = "Personalization";
            var panel = CreatePagePanel();
            panel.Name = "personalization-page";
            AddText(panel, LocalizationManager.T("Personalization.Intro"));
            string section = _personalizationSection;
            var tabs = new (string Id, string Caption)[]
            {
                ("appearance", StudioText("Appearance", "Εμφάνιση")),
                ("start-taskbar", StudioText("Start & Taskbar", "Έναρξη & Taskbar")),
                ("explorer", StudioText("Explorer", "Explorer")),
                ("desktop", StudioText("Desktop effects", "Εφέ επιφάνειας")),
                ("shell", StudioText("Shell & menus", "Shell & μενού")),
                ("wallpaper-widgets", StudioText("Weather & Widgets", "Καιρός & Widgets")),
                ("automation", StudioText("Automation & rules", "Αυτοματισμοί & κανόνες")),
                ("ecosystem", StudioText("Core & Gallery", "Πυρήνας & Gallery")),
                ("recovery", StudioText("Recovery & safety", "Ανάκτηση & ασφάλεια"))
            };
            AddEraCard(panel);
            var tabCard = AddCardSection(panel, StudioText("Personalization categories", "Κατηγορίες εξατομίκευσης"));
            var categoryIcons = new[] { "Theme", "DeskStrip", "Container", "Wallpaper", "Settings", "Weather", "Automation", "Widgets", "Restore" };
            var tiles = ActionGrid();
            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = tabs[i];
                var tile = new IconButton(categoryIcons[i], tab.Caption, squareTile: true)
                {
                    Name = "personalization-tab-" + tab.Id,
                    AccessibleName = tab.Caption,
                    AccessibleDescription = tab.Id == section ? StudioText("Selected category", "Επιλεγμένη κατηγορία") : StudioText("Open category", "Άνοιγμα κατηγορίας"),
                    SelectedCategory = tab.Id == section
                };
                tile.Click += (_, _) =>
                {
                    if (_personalizationSection == tab.Id) return;
                    _personalizationSection = tab.Id;
                    _lastPageKey = null;
                    if (IsHandleCreated && !Disposing && !IsDisposed)
                        BeginInvoke(new Action(() => { if (!IsDisposed && _currentPageKey == "Personalization") SafeBuildPage("Personalization", ShowPersonalization); }));
                };
                tiles.Controls.Add(tile);
            }
            tabCard.Controls.Add(tiles);
            FitActionGrid(tabCard, tiles, 144, 16, 144, square: true);
            panel.AccessibleName = "Personalization: " + section;
            BuildWindowsAppearance(panel, section);
            BuildEcosystemStudios(panel, section);

            if (section == "appearance")
            {
                AddWindowsAeroCard(panel);
                // ---------- P2: Appearance Preset Manager ----------
                var presetCard = AddCardSection(panel, LocalizationManager.CurrentLanguage == "el"
                    ? "Προφίλ εμφάνισης" : "Appearance presets");
                AddText(presetCard, LocalizationManager.CurrentLanguage == "el"
                    ? "Αποθήκευση και φόρτωση συνδυασμένων επιλογών Explorer, Taskbar και Hot Corners. Πριν από κάθε εφαρμογή υπάρχει προεπισκόπηση και επιβεβαίωση, με προσπάθεια αυτόματης επαναφοράς αν αποτύχει."
                    : "Save and load combined Explorer, Taskbar and Hot Corner preferences. Review changes before applying; rollback is attempted on failure.");
                var presetName = new TextBox { Width = 240, PlaceholderText = LocalizationManager.CurrentLanguage == "el"
                    ? "Όνομα νέου προφίλ" : "New preset name" };
                var presetPicker = new ComboBox { Width = 240, DropDownStyle = ComboBoxStyle.DropDownList };
                var presetLine = new FlowLayoutPanel { Width = 700, Height = 44, WrapContents = false };
                presetLine.Controls.Add(presetName);
                presetLine.Controls.Add(presetPicker);
                presetCard.Controls.Add(presetLine);
                void ReloadPresets()
                {
                    var selected = presetPicker.SelectedItem?.ToString();
                    presetPicker.Items.Clear();
                    foreach (var saved in AppearancePresets.List()) presetPicker.Items.Add(saved);
                    if (selected != null && presetPicker.Items.Contains(selected)) presetPicker.SelectedItem = selected;
                    else if (presetPicker.Items.Count > 0) presetPicker.SelectedIndex = 0;
                }
                ReloadPresets();
                AddButtonGrid(presetCard,
                    (LocalizationManager.CurrentLanguage == "el" ? "Αποθήκευση τρέχοντος" : "Save current", (_, _) =>
                    {
                        try
                        {
                            AppearancePresets.SaveCurrent(presetName.Text);
                            ReloadPresets();
                            presetPicker.SelectedItem = presetName.Text.Trim();
                            _statusLabel.Text = "Opsis — appearance preset saved.";
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — P2", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Προεπισκόπηση αλλαγών" : "Preview changes", (_, _) =>
                    {
                        if (presetPicker.SelectedItem is not string selected) return;
                        try { MessageBox.Show(this, AppearancePresets.Preview(selected), "Opsis — P2 Preview", MessageBoxButtons.OK, MessageBoxIcon.Information); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — P2", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Γραφική προεπισκόπηση" : "Visual preview", (_, _) =>
                    {
                        if (presetPicker.SelectedItem is not string selected) return;
                        try
                        {
                            using var previewWindow = new AppearancePreviewForm(AppearancePresets.Read(selected));
                            previewWindow.ShowDialog(this);
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — P2", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Εφαρμογή προφίλ" : "Apply preset", (_, _) =>
                    {
                        if (presetPicker.SelectedItem is not string selected) return;
                        try
                        {
                            var reviewed = AppearancePresets.Read(selected);
                            var preview = AppearancePresets.Preview(reviewed);
                            if (MessageBox.Show(this, preview + Environment.NewLine + Environment.NewLine +
                                (LocalizationManager.CurrentLanguage == "el" ? "Να εφαρμοστεί το προφίλ;" : "Apply this preset?"),
                                "Opsis — P2", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                            if (AppearancePresets.Preview(reviewed) != preview)
                                throw new InvalidOperationException("Live preferences changed during review. Preview again.");
                            AppearancePresets.ApplyReviewed(reviewed);
                            _statusLabel.Text = "Opsis — appearance preset applied.";
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — P2", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Εξαγωγή JSON" : "Export JSON", (_, _) =>
                    {
                        if (presetPicker.SelectedItem is not string selected) return;
                        using var dialog = new SaveFileDialog
                        {
                            Filter = "Opsis appearance preset (*.json)|*.json",
                            FileName = selected + ".json",
                            Title = "Export Opsis appearance preset",
                            OverwritePrompt = false
                        };
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        try
                        {
                            AppearancePresets.ExportPortable(selected, dialog.FileName);
                            _statusLabel.Text = "Opsis — appearance preset exported.";
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — P2", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Εισαγωγή JSON" : "Import JSON", (_, _) =>
                    {
                        using var dialog = new OpenFileDialog
                        {
                            Filter = "Opsis appearance preset (*.json)|*.json",
                            CheckFileExists = true, Multiselect = false,
                            Title = "Import data-only Opsis appearance preset"
                        };
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        try
                        {
                            var reviewed = AppearancePresets.ReadPortable(dialog.FileName);
                            if (MessageBox.Show(this, AppearancePresets.Preview(reviewed) + Environment.NewLine +
                                StudioText("Save this reviewed preset without applying it?", "Αποθήκευση του ελεγμένου προφίλ χωρίς εφαρμογή;"),
                                "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                            AppearancePresets.SavePortable(reviewed);
                            var importedName = reviewed.Name;
                            ReloadPresets();
                            presetPicker.SelectedItem = importedName;
                            MessageBox.Show(this,
                                LocalizationManager.CurrentLanguage == "el"
                                  ? "Το προφίλ εισήχθη χωρίς να εφαρμοστεί. Χρησιμοποίησε την προεπισκόπηση πριν από την εφαρμογή."
                                  : "Preset imported without applying changes. Review the preview before applying.",
                                "Opsis — P2", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — P2", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (StudioText("Duplicate preset", "Αντιγραφή προφίλ"), (_, _) =>
                    {
                        if (presetPicker.SelectedItem is not string source) return;
                        try
                        {
                            var copy = PromptForText(StudioText("New preset name", "Νέο όνομα προφίλ"), source + " copy");
                            if (string.IsNullOrWhiteSpace(copy)) return;
                            var saved = AppearancePresets.Duplicate(source, copy);
                            ReloadPresets(); presetPicker.SelectedItem = saved;
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis"); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Διαγραφή προφίλ" : "Delete preset", (_, _) =>
                    {
                        if (presetPicker.SelectedItem is not string selected) return;
                        if (MessageBox.Show(this, selected + "?", "Opsis — Delete preset",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                        try { AppearancePresets.Delete(selected); ReloadPresets(); _statusLabel.Text = "Opsis — preset deleted."; }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — P2", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }));

                // ---------- P0 Appearance preview (read-only) ----------
                var previewCard = AddCardSection(panel, LocalizationManager.CurrentLanguage == "el"
                    ? "Προεπισκόπηση προφίλ εμφάνισης" : "Appearance profile preview");
                AddText(previewCard, LocalizationManager.CurrentLanguage == "el"
                    ? "Προεπισκόπηση των αλλαγών πριν εφαρμοστούν, χωρίς τροποποίηση συστήματος."
                    : "Read-only summary of proposed changes before applying anything.");
                AddButtonGrid(previewCard,
                    (LocalizationManager.CurrentLanguage == "el" ? "Προεπισκόπηση Explorer" : "Preview Explorer", (_, _) =>
                    {
                        MessageBox.Show(this, LocalizationManager.CurrentLanguage == "el"
                            ? "Προφίλ Explorer:\n• Επεκτάσεις αρχείων: ορατές\n• Κρυφά αρχεία: ορατά\n• Συμπαγής προβολή: ενεργή\n• Αρχική προβολή: Αυτός ο υπολογιστής\n\nΔεν έγινε καμία αλλαγή."
                            : "Explorer preview:\n• File extensions: visible\n• Hidden files: visible\n• Compact view: enabled\n• Start view: This PC\n\nNo settings were modified.",
                            "Opsis — Preview", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Προεπισκόπηση Taskbar" : "Preview Taskbar", (_, _) =>
                    {
                        MessageBox.Show(this, LocalizationManager.CurrentLanguage == "el"
                            ? "Λιτό: αριστερή στοίχιση, απόκρυψη Search / Widgets / Task View.\nΤυπικό: κεντρική στοίχιση, εμφάνιση Search / Widgets / Task View.\n\nΔεν έγινε καμία αλλαγή."
                            : "Minimal: left alignment; Search / Widgets / Task View hidden.\nStandard: center alignment; Search / Widgets / Task View shown.\n\nNo settings were modified.",
                            "Opsis — Preview", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }));

                // ---------- DeskCursors ----------
                var cursorCard = AddCardSection(panel, LocalizationManager.T("Personalization.SectionDeskCursors"));
                AddText(cursorCard, LocalizationManager.T("Personalization.DeskCursorsIntro"));

                foreach (var (registryName, labelKey) in DeskCursorsEngine.Roles)
                {
                    var row = new Panel { Width = 720, Height = 36, Margin = new Padding(0, 0, 0, 6) };
                    row.Controls.Add(new Label { Text = DeskCursorsEngine.ExtendedRoleLabel(registryName, LocalizationManager.CurrentLanguage == "el") is { Length: > 0 } extendedRole ? extendedRole : LocalizationManager.T(labelKey), ForeColor = UiTheme.TextPrimary, Font = UiTheme.FontBody, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Location = new Point(0, 6), Size = new Size(185, 24) });
                    var pathLabel = new Label { Text = Path.GetFileName(DeskCursorsEngine.GetCursor(registryName) ?? "") is { Length: > 0 } fn ? fn : LocalizationManager.T("Personalization.NotSet"), ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Location = new Point(190, 6), Size = new Size(230, 24) };
                    row.Controls.Add(pathLabel);

                    var browseBtn = new HoverButton { Text = LocalizationManager.T("Personalization.Browse"), Width = 110, Height = 28, Location = new Point(430, 4), FlatStyle = FlatStyle.Flat, ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.Surface, Cursor = Cursors.Hand };
                    browseBtn.FlatAppearance.BorderSize = 0;
                    string capturedRole = registryName;
                    browseBtn.Click += (_, _) =>
                    {
                        using var dlg = new OpenFileDialog { Filter = LocalizationManager.T("Filter.Cursors"), Title = LocalizationManager.T("Personalization.Browse") };
                        if (dlg.ShowDialog(this) == DialogResult.OK)
                        {
                            try { DeskCursorsEngine.SetCursor(capturedRole, dlg.FileName); pathLabel.Text = Path.GetFileName(dlg.FileName); }
                            catch (Exception ex) { MessageBox.Show(this, ex.Message, "DeskCursors"); }
                        }
                    };
                    row.Controls.Add(browseBtn);
                    cursorCard.Controls.Add(row);
                }

                AddButtonGrid(cursorCard,
                    (LocalizationManager.T("Personalization.ApplyCursors"), (_, _) => { try { DeskCursorsEngine.ApplyNow(); _statusLabel.Text = LocalizationManager.T("Personalization.CursorsAppliedStatus"); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "DeskCursors"); } }),
                    (LocalizationManager.T("Personalization.ResetCursors"), (_, _) => { try { DeskCursorsEngine.ResetAllToWindowsDefault(); if (_pageBuilders.TryGetValue("Personalization", out var rebuild)) rebuild(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "DeskCursors"); } }));

                AddShellPackControls(cursorCard, cursor: true);

                // ---------- DeskSounds ----------
                var soundsCard = AddCardSection(panel, LocalizationManager.T("Personalization.SectionDeskSounds"));
                AddText(soundsCard, LocalizationManager.T("Personalization.DeskSoundsIntro"));

                foreach (var (eventLabel, labelKey) in DeskSoundsEngine.Events)
                {
                    var row = new FlowLayoutPanel
                    {
                        AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                        Margin = new Padding(0, 1, 0, 10)
                    };
                    var details = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
                    details.Controls.Add(new Label
                    {
                        Text = LocalizationManager.T(labelKey), ForeColor = UiTheme.TextPrimary, Font = UiTheme.FontBody,
                        AutoSize = true, Margin = new Padding(0, 3, 8, 3)
                    });
                    var pathLabel = new Label
                    {
                        Text = Path.GetFileName(DeskSoundsEngine.GetSound(eventLabel) ?? "") is { Length: > 0 } file
                            ? file : LocalizationManager.T("Personalization.NotSet"),
                        ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody, AutoSize = false,
                        AutoEllipsis = true, Width = 340, Height = 23, TextAlign = ContentAlignment.MiddleLeft
                    };
                    details.Controls.Add(pathLabel);
                    row.Controls.Add(details);
                    var actions = ActionGrid();
                    actions.Controls.Add(StudioButton(LocalizationManager.T("Personalization.Browse"), () =>
                    {
                        using var dialog = new OpenFileDialog { Filter = LocalizationManager.T("Filter.Wav"), Title = LocalizationManager.T("Personalization.Browse") };
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        DeskSoundsEngine.SetSound(eventLabel, dialog.FileName);
                        pathLabel.Text = Path.GetFileName(dialog.FileName);
                    }, 126));
                    actions.Controls.Add(StudioButton(LocalizationManager.T("Personalization.Preview"), () =>
                    {
                        var path = DeskSoundsEngine.GetSound(eventLabel);
                        if (!string.IsNullOrEmpty(path) && File.Exists(path)) DeskSoundsEngine.Preview(path);
                    }, 140));
                    actions.Controls.Add(StudioButton(LocalizationManager.T("Personalization.Clear"), () =>
                    {
                        DeskSoundsEngine.SetSound(eventLabel, null);
                        pathLabel.Text = LocalizationManager.T("Personalization.NotSet");
                    }, 112));
                    row.Controls.Add(actions);
                    soundsCard.Controls.Add(row);
                    FitActionGrid(soundsCard, actions, 214, 32, 40);
                }

                // (the .theme packages are part of the single "Themes" card built by BuildWindowsAppearance)

                // ---------- Lock Screen Background ----------
                var lockScreenCard = AddCardSection(panel, LocalizationManager.T("Personalization.SectionLockScreen"));
                AddText(lockScreenCard, LocalizationManager.T("Personalization.LockScreenIntro"));
                AddText(lockScreenCard, string.Format(LocalizationManager.T("Personalization.LockScreenEditionNote"), LockScreenEngine.GetWindowsEdition()));
                AddButtonGrid(lockScreenCard,
                (StudioText("Windows lock-screen settings", "Ρυθμίσεις κλειδώματος Windows"), (_, _) =>
                {
                    try { Process.Start(new ProcessStartInfo("ms-settings:lockscreen") { UseShellExecute = true }); }
                    catch (Exception ex) { ShowStatus(ex.Message, StatusKind.Error); }
                }),
                (LocalizationManager.T("Personalization.LockGifFrame"), async (_, _) =>
                {
                    string gif;
                    using (var dlg = new OpenFileDialog { Filter = "GIF (*.gif)|*.gif", Title = LocalizationManager.T("Personalization.LockGifFrame") }) { if (dlg.ShowDialog(this) != DialogResult.OK) return; gif = dlg.FileName; }
                    var info = LockScreenGif.Validate(gif);
                    if (!info.Ok) { MessageBox.Show(this, info.Reason, LocalizationManager.T("Personalization.LockGifFrame"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    using var frameDialog = new LockScreenFrameDialog(gif, info.Frames);
                    if (frameDialog.ShowDialog(this) != DialogResult.OK) return;
                    if (MessageBox.Show(this, LocalizationManager.T("Personalization.LockGifWarn"), LocalizationManager.T("Personalization.LockGifFrame"), MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                    var png = LockScreenGif.ExtractFrame(gif, frameDialog.SelectedFrame, System.IO.Path.Combine(AppPaths.AppDataFolder, "lockscreen"));
                    if (png == null) return;
                    string error = string.Empty;
                    bool ok = await Task.Run(() => LockScreenEngine.TrySetLockScreenImageElevated(png, out error));
                    if (IsDisposed) return;
                    if (ok) { var st = AppSettings.Load(); st.LockScreenFollowsWallpaper = false; st.Save(); }
                    _statusLabel.Text = ok ? LocalizationManager.T("Personalization.LockScreenSuccess") : error == "cancelled" ? LocalizationManager.T("Personalization.LockScreenCancelled") : LocalizationManager.T("Personalization.LockScreenFailed");
                }),
                (LocalizationManager.T("Personalization.SetLockScreenImage"), async (_, _) =>
                {
                    string fileName;
                    using (var dlg = new OpenFileDialog { Filter = LocalizationManager.T("Filter.Images"), Title = LocalizationManager.T("Personalization.SetLockScreenImage") })
                    {
                        if (dlg.ShowDialog(this) != DialogResult.OK) return;
                        fileName = dlg.FileName;
                    }
                    // Εκτός UI thread: το helper περιμένει έως 15s (UAC prompt) — στο UI thread πάγωνε όλο το
                    // παράθυρο ΚΑΙ (λόγω του global mouse hook του quick-hide) το ποντίκι όλου του συστήματος.
                    string error = string.Empty;
                    bool ok = await Task.Run(() => LockScreenEngine.TrySetLockScreenImageElevated(fileName, out error));
                    if (IsDisposed) return;
                    if (ok)
                    {
                        var settings = AppSettings.Load();
                        settings.LockScreenFollowsWallpaper = false;
                        settings.Save();
                        _statusLabel.Text = LocalizationManager.T("Personalization.LockScreenSuccess");
                    }
                    else if (error == "cancelled") _statusLabel.Text = LocalizationManager.T("Personalization.LockScreenCancelled");
                    else _statusLabel.Text = LocalizationManager.T("Personalization.LockScreenFailed");
                }),
                // MD roadmap item: αντί για τυχαία επιλεγμένη εικόνα, ακριβές στιγμιότυπο του τρέχοντος
                // ζωντανού wallpaper (waves/βίντεο + overlay) ως οθόνη κλειδώματος — με "self-heal" μέσω
                // ενός Scheduled Task (βλ. LockScreenEngine.EnsureSelfHealTask) που το ξαναφαρμόζει αυτόματα
                // σε κάθε logon αν τα Windows/ένα update επαναφέρουν το registry key.
                (LocalizationManager.T("Personalization.MatchLockScreenToWallpaper"), async (_, _) =>
                {
                    if (!WallpaperHostEngine.Instance.IsRunning)
                    {
                        _statusLabel.Text = LocalizationManager.T("Personalization.LockScreenNeedsWallpaper");
                        return;
                    }
                    string snapshotPath = Path.Combine(AppPaths.AppDataFolder, "lockscreen_wallpaper.png");
                    bool captured = await WallpaperHostEngine.Instance.CaptureSnapshotAsync(snapshotPath);
                    if (IsDisposed) return;
                    if (!captured)
                    {
                        _statusLabel.Text = LocalizationManager.T("Personalization.LockScreenCaptureFailed");
                        return;
                    }
                    string error = string.Empty;
                    bool ok = await Task.Run(() => LockScreenEngine.TrySetLockScreenImageElevated(snapshotPath, out error));
                    if (IsDisposed) return;
                    if (ok)
                    {
                        var settings = AppSettings.Load();
                        settings.LockScreenFollowsWallpaper = true;
                        settings.LockScreenSnapshotPath = snapshotPath;
                        settings.Save();
                        _statusLabel.Text = LocalizationManager.T("Personalization.LockScreenSuccess");
                    }
                    else if (error == "cancelled") _statusLabel.Text = LocalizationManager.T("Personalization.LockScreenCancelled");
                    else _statusLabel.Text = LocalizationManager.T("Personalization.LockScreenFailed");
                }),
                // ΔΙΟΡΘΩΣΗ "έβαλα άλλη οθόνη κλειδώματος και δεν μπορώ να επαναφέρω την προεπιλεγμένη":
                // δεν υπήρχε καμία λειτουργία επαναφοράς - βλ. LockScreenEngine.ClearLockScreenRegistry.
                (LocalizationManager.T("Personalization.ResetLockScreenImage"), async (_, _) =>
                {
                    string error = string.Empty;
                    bool ok = await Task.Run(() => LockScreenEngine.TryResetLockScreenElevated(out error));
                    if (IsDisposed) return;
                    if (ok)
                    {
                        var settings = AppSettings.Load();
                        settings.LockScreenFollowsWallpaper = false;
                        settings.Save();
                        _statusLabel.Text = LocalizationManager.T("Personalization.LockScreenResetSuccess");
                    }
                    else if (error == "cancelled") _statusLabel.Text = LocalizationManager.T("Personalization.LockScreenCancelled");
                    else _statusLabel.Text = LocalizationManager.T("Personalization.LockScreenFailed");
                }));
            }

            if (section == "start-taskbar")
            {
                var studio = AddCardSection(panel, StudioText("Start & Taskbar Studio", "Σχεδιαστές Έναρξης & Taskbar"));
                AddText(studio, StudioText("Use the existing built-in designers. Native Windows and Opsis replacement surfaces remain distinct.", "Χρησιμοποίησε τους ενσωματωμένους σχεδιαστές. Οι εγγενείς επιφάνειες Windows διακρίνονται από τις επιφάνειες OPSIS."));
                AddButtonGrid(studio,
                    (StudioText("Start Studio", "Σχεδιαστής Έναρξης"), (_, _) => { using var dialog = new StartStudioForm(); dialog.ShowDialog(this); }),
                    (StudioText("Taskbar Designer", "Σχεδιαστής γραμμής εργασιών"), (_, _) => { using var dialog = new OpsisTaskbarDesignerForm(); dialog.ShowDialog(this); }));
                // ---------- P0: Windows 11 Start & Taskbar ----------
                var taskbarCard = AddCardSection(panel,
                    LocalizationManager.CurrentLanguage == "el" ? "Windows 11 — Start και Taskbar" : "Windows 11 — Start and Taskbar");
                AddText(taskbarCard, LocalizationManager.CurrentLanguage == "el"
                    ? "Προαιρετικά προφίλ Taskbar χωρίς αντικατάσταση του Explorer. Το πρώτο πάτημα αποθηκεύει τις πραγματικές προηγούμενες ρυθμίσεις. Ορισμένες αλλαγές εμφανίζονται μετά από νέα σύνδεση στα Windows. Οι επιλογές προφίλ υποστηρίζονται στα Windows 11 24H2 και νεότερα (x64)."
                    : "Optional Taskbar presets without replacing Explorer. The first application backs up your actual existing settings. Some changes may need a new Windows sign-in. Presets support Windows 11 24H2 or later (x64).");
                AddButtonGrid(taskbarCard,
                    (LocalizationManager.CurrentLanguage == "el" ? "Λιτό Taskbar" : "Minimal Taskbar", (_, _) =>
                    {
                        if (!TaskbarViewProfiles.IsWindows11)
                        {
                            MessageBox.Show(this, "Windows 11 24H2 or later (x64) required.", "Opsis — Taskbar", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        if (MessageBox.Show(this, LocalizationManager.CurrentLanguage == "el"
                            ? "Εφαρμογή: αριστερή στοίχιση, χωρίς Widgets / Task View / Search; να συνεχίσω;"
                            : "Apply left alignment and hide Widgets, Task View and Search?",
                            "Opsis — Taskbar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        try { TaskbarViewProfiles.ApplyMinimal(); ReportTaskbarProfile(); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Taskbar", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Τυπικό Taskbar" : "Standard Taskbar", (_, _) =>
                    {
                        if (!TaskbarViewProfiles.IsWindows11)
                        {
                            MessageBox.Show(this, "Windows 11 24H2 or later (x64) required.", "Opsis — Taskbar", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        if (MessageBox.Show(this, LocalizationManager.CurrentLanguage == "el"
                            ? "Εφαρμογή: κεντρική στοίχιση, Widgets / Task View / Search ενεργά; να συνεχίσω;"
                            : "Apply centered alignment with Widgets, Task View and Search enabled?",
                            "Opsis — Taskbar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        try { TaskbarViewProfiles.ApplyStandard(); ReportTaskbarProfile(); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Taskbar", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Επαναφορά Taskbar" : "Restore Taskbar", (_, _) =>
                    {
                        if (!TaskbarViewProfiles.HasBackup)
                        {
                            MessageBox.Show(this, LocalizationManager.CurrentLanguage == "el" ? "Δεν υπάρχει αντίγραφο Taskbar." : "No Taskbar backup exists.",
                                "Opsis — Taskbar", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        if (MessageBox.Show(this, LocalizationManager.CurrentLanguage == "el"
                            ? "Επαναφορά των ρυθμίσεων Taskbar πριν από το Opsis;"
                            : "Restore original Taskbar settings from before Opsis?",
                            "Opsis — Taskbar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        try { if (TaskbarViewProfiles.HasBackup) TaskbarViewProfiles.Restore(); TaskbarViewProfiles.RestoreAutoHide(); _statusLabel.Text = "Opsis — Taskbar settings restored."; }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Taskbar", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Ρυθμίσεις Start" : "Start settings", (_, _) =>
                    {
                        try { TaskbarViewProfiles.OpenWindowsStartSettings(); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Start", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Ρυθμίσεις Taskbar" : "Taskbar settings", (_, _) =>
                    {
                        try { TaskbarViewProfiles.OpenWindowsTaskbarSettings(); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Taskbar", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }));
            }

            if (section == "explorer")
            {
                var studio = AddCardSection(panel, StudioText("Explorer Studio", "Σχεδιαστής Explorer"));
                AddText(studio, StudioText("Existing Explorer designer and view profiles; no additional background engine.", "Υφιστάμενος σχεδιαστής και προφίλ Explorer, χωρίς δεύτερο μηχανισμό."));
                AddButtonGrid(studio,
                    (StudioText("Open Explorer Studio", "Άνοιγμα Explorer Studio"), (_, _) => { using var dialog = new OpsisExplorerStudioForm(); dialog.ShowDialog(this); }),
                    (StudioText("OPSIS Explorer", "Εξερεύνηση OPSIS"), (_, _) => { using var browser = new OpsisFileBrowser(); browser.ShowDialog(this); }));
                // ---------- P0: Explorer View Profiles ----------
                var explorerCard = AddCardSection(panel,
                    LocalizationManager.CurrentLanguage == "el" ? "Explorer — Προφίλ προβολής" : "Explorer — View profiles");
                AddText(explorerCard, LocalizationManager.CurrentLanguage == "el"
                    ? "Προφίλ παραγωγικότητας: εμφανίζει επεκτάσεις και κρυφά αρχεία, ενεργοποιεί συμπαγή προβολή και ανοίγει στην επιλογή Αυτός ο υπολογιστής. Αποθηκεύεται αντίγραφο των προηγούμενων ρυθμίσεων πριν την πρώτη αλλαγή. Ορισμένες αλλαγές εφαρμόζονται στο επόμενο παράθυρο Explorer."
                    : "Productivity profile: shows extensions and hidden files, uses compact view and opens This PC. Original settings are backed up before the first change. Some options apply to newly opened Explorer windows.");
                AddButtonGrid(explorerCard,
                    (LocalizationManager.CurrentLanguage == "el" ? "Εφαρμογή προφίλ" : "Apply profile", (_, _) =>
                    {
                        if (MessageBox.Show(this,
                            LocalizationManager.CurrentLanguage == "el"
                                ? "Να εφαρμοστεί το προφίλ προβολής Explorer; Οι προηγούμενες ρυθμίσεις θα αποθηκευτούν."
                                : "Apply the Explorer view profile? Previous settings will be backed up.",
                            "Opsis — Explorer", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        try
                        {
                            ExplorerViewProfiles.ApplyProductivity();
                            _statusLabel.Text = LocalizationManager.CurrentLanguage == "el"
                                ? "Το προφίλ Explorer εφαρμόστηκε." : "Explorer profile applied.";
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Explorer", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Επαναφορά προηγούμενων" : "Restore previous settings", (_, _) =>
                    {
                        if (!ExplorerViewProfiles.HasBackup)
                        {
                            MessageBox.Show(this, LocalizationManager.CurrentLanguage == "el"
                                ? "Δεν υπάρχει προηγούμενο αντίγραφο ρυθμίσεων." : "No previous settings backup exists.",
                                "Opsis — Explorer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        if (MessageBox.Show(this, LocalizationManager.CurrentLanguage == "el"
                            ? "Να επαναφερθούν οι αποθηκευμένες ρυθμίσεις Explorer;"
                            : "Restore the saved Explorer settings?", "Opsis — Explorer",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        try
                        {
                            ExplorerViewProfiles.Restore();
                            _statusLabel.Text = LocalizationManager.CurrentLanguage == "el"
                                ? "Οι προηγούμενες ρυθμίσεις Explorer επανήλθαν." : "Previous Explorer settings restored.";
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Explorer", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }));
            }

            if (section is "explorer" or "start-taskbar")
            {
                // ---------- P1: granular native shell controls ----------
                var shellAdvancedCard = AddCardSection(panel, section == "explorer" ? StudioText("Advanced Explorer settings", "Προηγμένες ρυθμίσεις Explorer") : StudioText("Advanced taskbar settings", "Προηγμένες ρυθμίσεις Taskbar"));
                AddText(shellAdvancedCard, LocalizationManager.CurrentLanguage == "el"
                    ? "Αλλάζεις κάθε επιλογή ξεχωριστά. Οι αρχικές τιμές αποθηκεύονται στο ίδιο αντίγραφο ασφαλείας με τα προφίλ P0. Καμία τροποποίηση αρχείων συστήματος."
                    : "Configure each setting independently. Original settings use the same backup as P0 presets. System files remain untouched.");

                void AddShellOption(string label, string[] choices, int[] values, Func<int> read, Action<int, int> apply, bool enabled = true)
                {
                    var line = new FlowLayoutPanel { Width = 720, Height = 42, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
                    line.Controls.Add(new Label { Text = label, Width = 275, Height = 30,
                        TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextPrimary });
                    var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280, Enabled = enabled };
                    picker.Items.AddRange(choices);
                    int? observed = null;
                    try
                    {
                        if (enabled)
                        {
                            var value = read();
                            var found = Array.IndexOf(values, value);
                            if (found >= 0) { picker.SelectedIndex = found; observed = value; }
                            else { picker.SelectedIndex = -1; picker.Enabled = false; }
                        }
                    }
                    catch { picker.SelectedIndex = -1; picker.Enabled = false; }
                    // No registry writes on selection: only the explicit Apply button commits a change.
                    line.Controls.Add(picker);
                    var button = new Button { Text = LocalizationManager.CurrentLanguage == "el" ? "Εφαρμογή" : "Apply",
                        Width = 105, Height = 29, Enabled = picker.Enabled };
                    button.Click += (_, _) =>
                    {
                        if (picker.SelectedIndex < 0) return;
                        var chosen = values[picker.SelectedIndex];
                        if (MessageBox.Show(this, label + ": " + choices[picker.SelectedIndex] + "?",
                            "Opsis — P1", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        try
                        {
                            int actual = read();
                            if (actual != observed)
                            {
                                observed = actual;
                                picker.SelectedIndex = Array.IndexOf(values,actual);
                                if (picker.SelectedIndex < 0) picker.Enabled = button.Enabled = false;
                                throw new InvalidOperationException(StudioText("Windows setting changed; review refreshed value before applying.", "Η ρύθμιση Windows άλλαξε. Ελέγξτε τη νέα τιμή πριν την εφαρμογή."));
                            }
                            if (actual != chosen) apply(chosen, actual);
                            actual = read();
                            observed = actual;
                            picker.SelectedIndex = Array.IndexOf(values,actual);
                            if (picker.SelectedIndex < 0) picker.Enabled = button.Enabled = false;
                            if (actual != chosen) throw new InvalidOperationException(StudioText("Windows did not retain the requested preference.", "Τα Windows δεν διατήρησαν τη ζητούμενη ρύθμιση."));
                            _statusLabel.Text = "Opsis — " + label + StudioText(" preference verified; verify visible Windows behavior.", " επιβεβαιώθηκε η τιμή. Ελέγξτε την εμφάνιση στα Windows.");
                        }
                        catch (OperationCanceledException) { }   // the user closed a dialog: nothing to report
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — P1", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    };
                    line.Controls.Add(button);
                    shellAdvancedCard.Controls.Add(line);
                }

                bool isEl = LocalizationManager.CurrentLanguage == "el";
                if (section == "explorer")
                {
                    AddShellOption(isEl ? "Explorer: επεκτάσεις αρχείων" : "Explorer: file extensions",
                        isEl ? new[] { "Εμφάνιση", "Απόκρυψη" } : new[] { "Show", "Hide" },
                        new[] { 0, 1 }, () => ExplorerViewProfiles.ReadOption("HideFileExt"),
                        (value, expected) => ExplorerViewProfiles.ApplyObservedOption("HideFileExt", value, expected));
                    AddShellOption(isEl ? "Explorer: κρυφά αρχεία" : "Explorer: hidden files",
                        isEl ? new[] { "Εμφάνιση", "Απόκρυψη" } : new[] { "Show", "Hide" },
                        new[] { 1, 2 }, () => ExplorerViewProfiles.ReadOption("Hidden"),
                        (value, expected) => ExplorerViewProfiles.ApplyObservedOption("Hidden", value, expected));
                    AddShellOption(isEl ? "Explorer: συμπαγής προβολή" : "Explorer: compact view",
                        isEl ? new[] { "Ενεργή", "Ανενεργή" } : new[] { "On", "Off" },
                        new[] { 1, 0 }, () => ExplorerViewProfiles.ReadOption("UseCompactMode"),
                        (value, expected) => ExplorerViewProfiles.ApplyObservedOption("UseCompactMode", value, expected));
                    AddShellOption(isEl ? "Explorer: αρχικός φάκελος" : "Explorer: launch location",
                        isEl ? new[] { "Αυτός ο υπολογιστής", "Αρχική" } : new[] { "This PC", "Home" },
                        new[] { 1, 2 }, () => ExplorerViewProfiles.ReadOption("LaunchTo"),
                        (value, expected) => ExplorerViewProfiles.ApplyObservedOption("LaunchTo", value, expected));
                }
                else
                {
                    AddShellOption(isEl ? "Taskbar: εμφάνιση (μηχανή Opsis)" : "Taskbar: look (Opsis engine)",
                        isEl ? new[] { "Windows", "Διάφανη", "Σκούρο θόλωμα", "Ανοιχτό θόλωμα", "Χρώμα έμφασης", "Δικό μου χρώμα…" }
                             : new[] { "Windows", "Transparent", "Dark blur", "Light blur", "Accent colour", "My colour…" },
                        new[] { 0, 1, 2, 3, 4, 5 }, () => (int)ShellEngine.Current,
                        (value, _) =>
                        {
                            if (value == (int)ShellEngine.Look.Custom)
                            {
                                int rgb = AppSettings.Peek().TaskbarEngineColor;
                                using var picker = new ColorDialog { FullOpen = true, Color = Color.FromArgb(255, Color.FromArgb(rgb)) };
                                if (picker.ShowDialog(this) != DialogResult.OK) throw new OperationCanceledException();
                                ShellEngine.SetCustomColour(picker.Color.ToArgb() & 0xFFFFFF);
                            }
                            ShellEngine.Apply((ShellEngine.Look)value);
                        }, ShellEngine.IsAvailable);
                    AddShellOption(isEl ? "Μενού Έναρξη: στυλ (ανοίγει με το πλήκτρο Windows)" : "Start menu style (opens with the Windows key)",
                        isEl ? new[] { "Windows", "Τύπου XP", "Τύπου Vista", "Τύπου 7", "Τύπου 8", "Τύπου 10" }
                             : new[] { "Windows", "XP style", "Vista style", "7 style", "8 style", "10 style" },
                        new[] { 0, 1, 2, 3, 4, 5 }, () => Math.Max(0, Array.IndexOf(StartMenuKey.Styles, StartMenuKey.Style)),
                        (value, _) => StartMenuKey.Apply(StartMenuKey.Styles[value]), true);
                    AddShellOption(isEl ? "Μενού Έναρξη: φόντο (μηχανή Opsis)" : "Start menu: background (Opsis engine)",
                        isEl ? new[] { "Windows", "Διάφανο", "Σκούρο θόλωμα", "Ανοιχτό θόλωμα", "Χρώμα έμφασης", "Δικό μου χρώμα" }
                             : new[] { "Windows", "Transparent", "Dark blur", "Light blur", "Accent colour", "My colour" },
                        new[] { 0, 1, 2, 3, 4, 5 }, () => (int)ShellStartEngine.Current,
                        (value, _) => ShellStartEngine.Apply((ShellEngine.Look)value), ShellEngine.IsAvailable);
                    AddShellOption(StudioText("Taskbar: shape (Opsis engine)", "Taskbar: σχήμα (μηχανή Opsis)"),
                        new[] { "Windows", StudioText("Rounded", "Στρογγυλεμένη"), StudioText("Floating", "Αιωρούμενη") },
                        new[] { 0, 1, 2 }, () => ShellEngine.Value(ShellEngine.Part.Shape),
                        (value, _) => ShellEngine.Set(ShellEngine.Part.Shape, value), ShellEngine.IsAvailable);
                    AddShellOption(StudioText("Taskbar: hide", "Taskbar: απόκρυψη"),
                        new[] { StudioText("Nothing", "Τίποτα"), StudioText("Clock and notifications", "Ρολόι και ειδοποιήσεις"),
                                StudioText("Sound, network, battery", "Ήχος, δίκτυο, μπαταρία"), StudioText("Notification icons", "Εικονίδια ειδοποιήσεων"),
                                StudioText("All three", "Και τα τρία") },
                        new[] { 0, 1, 2, 4, 7 }, () => ShellEngine.Value(ShellEngine.Part.Hide),
                        (value, _) => ShellEngine.Set(ShellEngine.Part.Hide, value), ShellEngine.IsAvailable);
                    AddShellOption(StudioText("Taskbar: app icon size", "Taskbar: μέγεθος εικονιδίων"),
                        new[] { "Windows", StudioText("Small", "Μικρά"), StudioText("Smaller", "Λίγο μικρότερα"), StudioText("Large", "Μεγάλα") },
                        new[] { 0, 16, 20, 32 }, () => ShellEngine.Value(ShellEngine.Part.IconSize),
                        (value, _) => ShellEngine.Set(ShellEngine.Part.IconSize, value), ShellEngine.IsAvailable);
                    AddShellOption(StudioText("Taskbar: clock and date", "Taskbar: ρολόι και ημερομηνία"),
                        new[] { "Windows", StudioText("With seconds, short day", "Με δευτερόλεπτα, σύντομη ημέρα"),
                                StudioText("24-hour, dd/MM/yyyy", "24ωρο, ηη/ΜΜ/εεεε"), StudioText("12-hour, full day", "12ωρο, πλήρης ημέρα") },
                        new[] { 0, 1, 2, 3 }, () => ShellEngine.Value(ShellEngine.Part.Clock),
                        (value, _) => ShellEngine.Set(ShellEngine.Part.Clock, value), ShellEngine.IsAvailable);
                    AddShellOption(StudioText("Taskbar: wheel changes the volume", "Taskbar: η ροδέλα αλλάζει την ένταση"),
                        new[] { StudioText("Off", "Ανενεργό"), StudioText("On", "Ενεργό") },
                        new[] { 0, 1 }, () => TaskbarMouse.WheelVolume ? 1 : 0,
                        (value, _) => TaskbarMouse.Apply(value == 1, TaskbarMouse.MiddleClickClose));
                    AddShellOption(StudioText("Taskbar: middle click closes the app", "Taskbar: μεσαίο κλικ κλείνει την εφαρμογή"),
                        new[] { StudioText("Off", "Ανενεργό"), StudioText("On", "Ενεργό") },
                        new[] { 0, 1 }, () => TaskbarMouse.MiddleClickClose ? 1 : 0,
                        (value, _) => TaskbarMouse.Apply(TaskbarMouse.WheelVolume, value == 1));
                    AddShellOption(StudioText("Start menu: corners (Opsis engine)", "Μενού Έναρξη: γωνίες (μηχανή Opsis)"),
                        new[] { "Windows", StudioText("Square", "Τετράγωνες"), StudioText("More rounded", "Πιο στρογγυλές") },
                        new[] { 0, 1, 2 }, () => ShellStartEngine.Corner,
                        (value, _) => ShellStartEngine.SetCorner(value), ShellEngine.IsAvailable);
                    AddShellOption(StudioText("Start menu: hide sections", "Μενού Έναρξη: απόκρυψη ενοτήτων"),
                        new[] { StudioText("Nothing", "Τίποτα"), StudioText("Recommended", "Προτεινόμενα"), StudioText("All apps", "Όλες οι εφαρμογές"),
                                StudioText("Recommended and All apps", "Προτεινόμενα και Όλες"), StudioText("Pinned", "Καρφιτσωμένα") },
                        new[] { 0, 1, 2, 3, 4 }, () => ShellStartEngine.Hidden,
                        (value, _) => ShellStartEngine.SetHidden(value), ShellEngine.IsAvailable);
                    AddShellOption(isEl ? "Taskbar: με μεγιστοποιημένο παράθυρο" : "Taskbar: while a window is maximized",
                        isEl ? new[] { "Ίδια", "Windows", "Διάφανη", "Σκούρο θόλωμα", "Ανοιχτό θόλωμα", "Χρώμα έμφασης", "Δικό μου χρώμα" }
                             : new[] { "Same", "Windows", "Transparent", "Dark blur", "Light blur", "Accent colour", "My colour" },
                        new[] { -1, 0, 1, 2, 3, 4, 5 }, () => (int?)ShellEngine.MaximizedLook ?? -1,
                        (value, _) => ShellEngine.MaximizedLook = value < 0 ? null : (ShellEngine.Look)value, ShellEngine.IsAvailable);
                    AddShellOption(isEl ? "Taskbar: στοίχιση" : "Taskbar: alignment",
                        isEl ? new[] { "Αριστερά", "Κέντρο" } : new[] { "Left", "Center" },
                        new[] { 0, 1 }, () => TaskbarViewProfiles.ReadOption("TaskbarAl"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("TaskbarAl", value, expected), TaskbarViewProfiles.IsWindows11);
                    AddShellOption(isEl ? "Taskbar: Widgets" : "Taskbar: Widgets",
                        isEl ? new[] { "Απόκρυψη", "Εμφάνιση" } : new[] { "Hide", "Show" },
                        new[] { 0, 1 }, () => TaskbarViewProfiles.ReadOption("TaskbarDa"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("TaskbarDa", value, expected), TaskbarViewProfiles.IsWindows11);
                    AddShellOption(isEl ? "Taskbar: Προβολή εργασιών" : "Taskbar: Task View",
                        isEl ? new[] { "Απόκρυψη", "Εμφάνιση" } : new[] { "Hide", "Show" },
                        new[] { 0, 1 }, () => TaskbarViewProfiles.ReadOption("ShowTaskViewButton"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("ShowTaskViewButton", value, expected), TaskbarViewProfiles.IsWindows11);
                    AddShellOption(isEl ? "Taskbar: Αναζήτηση" : "Taskbar: Search",
                        isEl ? new[] { "Κρυφή", "Εικονίδιο", "Εικονίδιο και ετικέτα", "Πλαίσιο" }
                             : new[] { "Hidden", "Icon", "Icon and label", "Box" },
                        new[] { 0, 1, 3, 2 }, () => TaskbarViewProfiles.ReadOption("SearchboxTaskbarMode"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("SearchboxTaskbarMode", value, expected), TaskbarViewProfiles.IsWindows11);

                    AddShellOption(StudioText("Taskbar: Combine buttons", "Taskbar: Ομαδοποίηση κουμπιών"),
                        new[] { StudioText("Always", "Πάντα"), StudioText("When full", "Όταν γεμίσει"), StudioText("Never", "Ποτέ") },
                        new[] { 0, 1, 2 }, () => TaskbarViewProfiles.ReadOption("TaskbarGlomLevel"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("TaskbarGlomLevel", value, expected), TaskbarViewProfiles.IsWindows11);
                    AddShellOption(StudioText("Secondary taskbars: Combine buttons", "Δευτερεύουσες Taskbar: Ομαδοποίηση"),
                        new[] { StudioText("Always", "Πάντα"), StudioText("When full", "Όταν γεμίσει"), StudioText("Never", "Ποτέ") },
                        new[] { 0, 1, 2 }, () => TaskbarViewProfiles.ReadOption("MMTaskbarGlomLevel"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("MMTaskbarGlomLevel", value, expected), TaskbarViewProfiles.IsWindows11);

                    AddShellOption(StudioText("Taskbar: App badges", "Taskbar: Σήματα εφαρμογών"),
                        new[] { StudioText("Hide", "Απόκρυψη"), StudioText("Show", "Εμφάνιση") },
                        new[] { 0, 1 }, () => TaskbarViewProfiles.ReadOption("TaskbarBadges"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("TaskbarBadges", value, expected), TaskbarViewProfiles.IsWindows11);
                    AddShellOption(StudioText("Taskbar: All displays", "Taskbar: Όλες οι οθόνες"),
                        new[] { StudioText("Primary only", "Μόνο κύρια"), StudioText("All displays", "Όλες οι οθόνες") },
                        new[] { 0, 1 }, () => TaskbarViewProfiles.ReadOption("MMTaskbarEnabled"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("MMTaskbarEnabled", value, expected), TaskbarViewProfiles.IsWindows11);
                    AddShellOption(StudioText("Taskbar: Multi-monitor apps", "Taskbar: Εφαρμογές πολλαπλών οθονών"),
                        new[] { StudioText("All taskbars", "Όλες οι γραμμές"), StudioText("Primary and active window monitor", "Κύρια και οθόνη παραθύρου"), StudioText("Window monitor only", "Μόνο οθόνη παραθύρου") },
                        new[] { 0, 1, 2 }, () => TaskbarViewProfiles.ReadOption("MMTaskbarMode"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("MMTaskbarMode", value, expected), TaskbarViewProfiles.IsWindows11);
                    AddShellOption(StudioText("Taskbar: App flashing", "Taskbar: Αναλαμπή εφαρμογών"),
                        new[] { StudioText("Off", "Ανενεργή"), StudioText("On", "Ενεργή") },
                        new[] { 0, 1 }, () => TaskbarViewProfiles.ReadOption("TaskbarFlashing"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("TaskbarFlashing", value, expected), TaskbarViewProfiles.IsWindows11);
                    AddShellOption(StudioText("Taskbar: Clock seconds", "Taskbar: Δευτερόλεπτα ρολογιού"),
                        new[] { StudioText("Hide", "Απόκρυψη"), StudioText("Show", "Εμφάνιση") },
                        new[] { 0, 1 }, () => TaskbarViewProfiles.ReadOption("ShowSecondsInSystemClock"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("ShowSecondsInSystemClock", value, expected), WindowsPlatformCapabilities.IsSupportedHost);
                    AddShellOption(StudioText("Taskbar: Show desktop corner", "Taskbar: Γωνία εμφάνισης επιφάνειας εργασίας"),
                        new[] { StudioText("Off", "Ανενεργή"), StudioText("On", "Ενεργή") },
                        new[] { 0, 1 }, () => TaskbarViewProfiles.ReadOption("TaskbarSd"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("TaskbarSd", value, expected), TaskbarViewProfiles.IsWindows11);
                    AddShellOption(StudioText("Taskbar: Allow window sharing", "Taskbar: Δυνατότητα κοινής χρήσης παραθύρου"),
                        new[] { StudioText("Off", "Ανενεργή"), StudioText("On", "Ενεργή") },
                        new[] { 0, 1 }, () => TaskbarViewProfiles.ReadOption("TaskbarSn"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("TaskbarSn", value, expected), TaskbarViewProfiles.IsWindows11);
                    AddShellOption(StudioText("Taskbar: Search on hover (if supported)", "Taskbar: Αναζήτηση με αιώρηση (αν υποστηρίζεται)"),
                        new[] { StudioText("Off", "Ανενεργή"), StudioText("On", "Ενεργή") },
                        new[] { 0, 1 }, () => TaskbarViewProfiles.ReadOption("OpenOnHover"),
                        (value, expected) => TaskbarViewProfiles.ApplyObservedOption("OpenOnHover", value, expected), WindowsPlatformCapabilities.IsSupportedHost);
                    AddShellOption(StudioText("Native taskbar: Auto-hide", "Εγγενής Taskbar: Αυτόματη απόκρυψη"),
                        new[] { StudioText("Always visible", "Πάντα ορατή"), StudioText("Auto-hide", "Αυτόματη απόκρυψη") },
                        new[] { 0, 1 }, TaskbarViewProfiles.ReadAutoHide, (value, expected) => TaskbarViewProfiles.ApplyAutoHide(value, expected),
                        TaskbarViewProfiles.IsWindows11 && TaskbarViewProfiles.ShellPresent);
                }
            }

            if (section == "desktop")
            {
                bool deskFlipGreek = LocalizationManager.CurrentLanguage == "el";
                var flipCard = AddCardSection(panel, deskFlipGreek ? "DeskFlip — Εναλλαγή παραθύρων" : "DeskFlip — Window switcher");
                var flipPicker = new FlatComboBox { Width = 280, AccessibleName = StudioText("DeskFlip appearance", "Εμφάνιση DeskFlip") };
                flipPicker.SetItems(new[] { "Flip 3D", "Thumbnail grid", "Compact list" }, DeskFlipEngine.Style);
                flipCard.Controls.Add(flipPicker);
                AddText(flipCard, deskFlipGreek
                    ? "Επιλέξτε εμφάνιση και ανοίξτε το DeskFlip από το κουμπί. Οι συντομεύσεις Windows και Microsoft 365 παραμένουν διαθέσιμες."
                    : "Choose the appearance and open DeskFlip using the button. Windows and Microsoft 365 shortcuts remain available.");
                AddButtonGrid(flipCard,
                    (deskFlipGreek ? "Αποθήκευση εμφάνισης" : "Save style", (_, _) =>
                    {
                        try
                        {
                            if (flipPicker.SelectedItem is string style) DeskFlipEngine.SetStyle(style);
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "DeskFlip", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    }),
                    (deskFlipGreek ? "Άνοιγμα DeskFlip" : "Open DeskFlip", (_, _) =>
                    {
                        if (DeskFlipEngine.CanOpen()) DeskFlipEngine.Show();
                        else MessageBox.Show(this, deskFlipGreek
                            ? "Το DeskFlip δεν είναι διαθέσιμο σε ασφαλή λειτουργία, αναστολή συμβατότητας, απενεργοποιημένες συντομεύσεις ή παρουσίαση οθόνης."
                            : "DeskFlip is unavailable in safe mode, compatibility hold, disabled desktop hotkeys or presentation mode.",
                            "DeskFlip", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }));

                if (HotkeyManager.GlobalKeyboardEnabled)
                {
                AddButtonGrid(flipCard,
                    (deskFlipGreek ? "Δοκιμή Alt+Tab" : "Try Alt+Tab", (_, _) =>
                    {
                        if (MessageBox.Show(this, deskFlipGreek
                            ? "Προαιρετική δέσμευση Alt+Tab και Alt+Shift+Tab μέχρι την απενεργοποίηση ή την έξοδο. Αν δεν είναι διαθέσιμες, διατηρούνται οι συντομεύσεις Windows. Συνέχεια;"
                            : "Optional Alt+Tab and Alt+Shift+Tab registration until disabled or exit. If unavailable, Windows shortcuts remain. Continue?",
                            "DeskFlip", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                        bool enabled = DeskFlipEngine.TryEnableAltTab(this);
                        MessageBox.Show(this, enabled ? StudioText("Alt+Tab registered for this session. Release Alt to select.", "Το Alt+Tab ενεργοποιήθηκε για τη συνεδρία. Αφήστε το Alt για επιλογή.")
                            : (DeskFlipEngine.IsAltTabConflict(DeskFlipEngine.LastAltTabAttempt)
                                ? StudioText("Alt+Tab is already registered. Windows keeps its shortcut.", "Το Alt+Tab είναι ήδη δεσμευμένο. Διατηρείται η συντόμευση των Windows.")
                                : StudioText("Registration unavailable.", "Η δέσμευση δεν είναι διαθέσιμη.")) +
                                Environment.NewLine + StudioText("DeskFlip: Ctrl+Alt+F forward, Ctrl+Alt+Shift+J reverse; Enter selects, Esc cancels.", "DeskFlip: Ctrl+Alt+F εμπρός, Ctrl+Alt+Shift+J πίσω· Enter για επιλογή, Esc για ακύρωση.") +
                                Environment.NewLine + StudioText("Diagnostic: ", "Διαγνωστικό: ") +
                                DeskFlipEngine.LastAltTabAttempt + Environment.NewLine + DeskFlipEngine.LastAltPairDetail, "DeskFlip");
                    }),
                    (deskFlipGreek ? "Επαναφορά Alt+Tab Windows" : "Restore Windows Alt+Tab", (_, _) => DeskFlipEngine.DisableAltTab()));

                foreach (bool winFamily in new[] { false, true })
                {
                    AddText(flipCard, winFamily ? "Win+Tab / Win+Shift+Tab" : "Alt+Tab / Alt+Shift+Tab");
                    var familyPicker = new FlatComboBox { Width = 280, AccessibleName = winFamily ? "Win+Tab style" : "Alt+Tab style" };
                    familyPicker.SetItems(new[] { "Flip 3D", "Thumbnail grid", "Compact list" }, DeskFlipEngine.ShortcutStyle(winFamily));
                    flipCard.Controls.Add(familyPicker);
                    AddButtonGrid(flipCard, (StudioText("Save shortcut style", "Αποθήκευση εμφάνισης συντόμευσης"), (_, _) =>
                    {
                        try { if (familyPicker.SelectedItem is string style) DeskFlipEngine.SetShortcutStyle(winFamily, style); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "DeskFlip"); }
                    }));
                }
                AddButtonGrid(flipCard,
                    (StudioText("Try Win+Tab", "Δοκιμή Win+Tab"), (_, _) =>
                    {
                        if (MessageBox.Show(this, StudioText("Try Win+Tab and Win+Shift+Tab for this session? Task View remains accessible by restoring Win+Tab. Enter selects; Esc cancels.", "Δοκιμή Win+Tab και Win+Shift+Tab για τη συνεδρία; Η προβολή εργασιών παραμένει διαθέσιμη με επαναφορά Win+Tab. Enter για επιλογή, Esc για ακύρωση."), "DeskFlip", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                        bool enabled = DeskFlipEngine.TryEnableWinTab(this);
                        MessageBox.Show(this, (enabled ? StudioText("Win+Tab registered for this session.", "Το Win+Tab καταχωρίστηκε για τη συνεδρία.") : StudioText("Win pair not enabled. Restore an existing mode before changing it, or try reverse-only.", "Το ζεύγος Win δεν ενεργοποιήθηκε. Επαναφέρετε τυχόν υπάρχουσα λειτουργία πριν την αλλαγή ή δοκιμάστε μόνο την αντίστροφη συντόμευση.")) + Environment.NewLine + DeskFlipEngine.LastWinTabAttempt + Environment.NewLine + DeskFlipEngine.LastWinPairDetail, "DeskFlip");
                    }),
                    (StudioText("Restore Win+Tab", "Επαναφορά Win+Tab"), (_, _) => DeskFlipEngine.DisableWinTab()));
                AddButtonGrid(flipCard,
                    (StudioText("Try Win+Shift+Tab only", "Δοκιμή μόνο Win+Shift+Tab"), (_, _) =>
                    {
                        if (MessageBox.Show(this, StudioText("Use only Win+Shift+Tab for DeskFlip this session? Win+Tab remains Windows Task View. Restore the current Win mode before changing it.", "Μόνο Win+Shift+Tab για DeskFlip στη συνεδρία; Το Win+Tab παραμένει προβολή εργασιών Windows. Επαναφέρετε πρώτα την τρέχουσα λειτουργία Win."), "DeskFlip", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                        bool enabled = DeskFlipEngine.TryEnableWinTab(this, reverseOnly: true);
                        MessageBox.Show(this, (enabled ? StudioText("Win+Shift+Tab registered; Win+Tab unchanged. Enter selects, Esc cancels.", "Το Win+Shift+Tab καταχωρίστηκε· το Win+Tab παραμένει αμετάβλητο. Enter για επιλογή, Esc για ακύρωση.") : StudioText("Reverse-only registration not enabled.", "Η αντίστροφη συντόμευση δεν ενεργοποιήθηκε.")) + Environment.NewLine + DeskFlipEngine.LastWinTabAttempt + Environment.NewLine + DeskFlipEngine.LastWinPairDetail, "DeskFlip");
                    }));
                foreach (bool winReserved in new[] { false, true })
                {
                    AddButtonGrid(flipCard, (winReserved ? StudioText("Experimental reserved Win+Tab", "Πειραματικό δεσμευμένο Win+Tab") : StudioText("Experimental reserved Alt+Tab", "Πειραματικό δεσμευμένο Alt+Tab"), (_, _) =>
                    {
                        if (MessageBox.Show(this, StudioText("Session-only remapping of the selected Tab chords using a Windows keyboard callback. No typing is recorded. Restore the current mode first. Other keys remain unchanged. Experimental: actual keyboard behaviour is not yet certified. Enable?", "Προσωρινή αντιστοίχιση των επιλεγμένων συντομεύσεων Tab μέσω μηχανισμού πληκτρολογίου Windows. Δεν καταγράφεται πληκτρολόγηση. Επαναφέρετε πρώτα την τρέχουσα λειτουργία. Τα υπόλοιπα πλήκτρα παραμένουν αμετάβλητα. Πειραματική λειτουργία: δεν έχει πιστοποιηθεί με πραγματικό πληκτρολόγιο. Ενεργοποίηση;"), "DeskFlip", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                        bool installed = DeskFlipEngine.TryEnableReservedTab(this, winReserved);
                        MessageBox.Show(this, installed ? StudioText("Optional remap installed for this session; test the chord and restore if necessary.", "Ο προαιρετικός μηχανισμός ενεργοποιήθηκε για τη συνεδρία· δοκιμάστε τη συντόμευση και επαναφέρετε αν χρειάζεται.") : StudioText("Remap unavailable or another mode is active.", "Ο μηχανισμός δεν είναι διαθέσιμος ή υπάρχει άλλη ενεργή λειτουργία."), "DeskFlip");
                    }));
                }
                }
                else AddText(flipCard, StudioText("System-wide shortcut remapping is disabled; use DeskFlip manually.", "Η καθολική αντικατάσταση συντομεύσεων είναι απενεργοποιημένη· ανοίξτε το DeskFlip χειροκίνητα."));
                AddButtonGrid(flipCard,
                    (StudioText("Restore all Windows shortcuts", "Επαναφορά όλων των συντομεύσεων Windows"), (_, _) => DeskFlipEngine.RestoreWindowsShortcuts()),
                    (StudioText("Open Windows Task View", "Άνοιγμα προβολής εργασιών Windows"), (_, _) => VirtualWorkspaces.OpenTaskView()));

                // ---------- P0 Hot Corners ----------
                var cornersCard = AddCardSection(panel, LocalizationManager.CurrentLanguage == "el" ? "Hot Corners — Γωνίες οθόνης" : "Hot Corners");
                AddText(cornersCard, LocalizationManager.CurrentLanguage == "el"
                    ? "Προαιρετικές ενέργειες μετά από παραμονή του δείκτη για 0,7 δευτερόλεπτα σε μία γωνία. Ισχύουν σε όλες τις οθόνες, χωρίς global hooks. Αρχικά ανενεργές."
                    : "Opt-in corner actions after holding the pointer at an edge for 0.7 seconds; works across monitors without global hooks. Off by default.");
                var cornersSettings = AppSettings.Load();
                var cornerToggle = new CheckBox
                {
                    Text = LocalizationManager.CurrentLanguage == "el" ? "Ενεργοποίηση Hot Corners" : "Enable Hot Corners",
                    Checked = cornersSettings.HotCornersEnabled, AutoSize = true, ForeColor = UiTheme.TextPrimary,
                    Margin = new Padding(8)
                };
                cornerToggle.CheckedChanged += (_, _) =>
                {
                    var settings = AppSettings.Load(); settings.HotCornersEnabled = cornerToggle.Checked; settings.Save();
                };
                cornersCard.Controls.Add(cornerToggle);
                void CornerOption(string name, Func<AppSettings, string> current, Action<AppSettings, string> assign)
                {
                    var line = new FlowLayoutPanel { Width = 690, Height = 42, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
                    line.Controls.Add(new Label { Text = name, Width = 190, Height = 28, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextPrimary });
                    var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
                    var values = new[] { "None", "OpenOpsis", "ShowDesktop", "TaskView" };
                    picker.Items.AddRange(values);
                    picker.SelectedItem = values.Contains(current(cornersSettings)) ? current(cornersSettings) : "None";
                    picker.SelectedIndexChanged += (_, _) =>
                    {
                        if (picker.SelectedItem is not string selected) return;
                        var settings = AppSettings.Load(); assign(settings, selected); settings.Save();
                    };
                    line.Controls.Add(picker);
                    cornersCard.Controls.Add(line);
                }
                CornerOption(LocalizationManager.CurrentLanguage == "el" ? "Επάνω αριστερά" : "Top left",
                    x => x.HotCornerTopLeft, (x,v) => x.HotCornerTopLeft = v);
                CornerOption(LocalizationManager.CurrentLanguage == "el" ? "Επάνω δεξιά" : "Top right",
                    x => x.HotCornerTopRight, (x,v) => x.HotCornerTopRight = v);
                CornerOption(LocalizationManager.CurrentLanguage == "el" ? "Κάτω αριστερά" : "Bottom left",
                    x => x.HotCornerBottomLeft, (x,v) => x.HotCornerBottomLeft = v);
                CornerOption(LocalizationManager.CurrentLanguage == "el" ? "Κάτω δεξιά" : "Bottom right",
                    x => x.HotCornerBottomRight, (x,v) => x.HotCornerBottomRight = v);

                // ---------- P1 Hot Corner activation options ----------
                var sensitivityCard = AddCardSection(panel, LocalizationManager.CurrentLanguage == "el"
                    ? "Ευαισθησία Hot Corners" : "Hot Corner sensitivity");
                AddText(sensitivityCard, LocalizationManager.CurrentLanguage == "el"
                    ? "Χρόνος παραμονής και μέγεθος ενεργής περιοχής. Η προεπιλογή αποφεύγει τυχαίες ενεργοποιήσεις."
                    : "Adjust dwell time and activation area; defaults help avoid accidental triggers.");
                void AddCornerParameter(string title, int[] values, Func<AppSettings, int> read, Action<AppSettings, int> write, string suffix)
                {
                    var row = new FlowLayoutPanel { Width = 700, Height = 40, WrapContents = false };
                    row.Controls.Add(new Label { Text = title, Width = 245, Height = 27,
                        TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextPrimary });
                    var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
                    foreach (var value in values) picker.Items.Add(value + suffix);
                    var ix = Array.IndexOf(values, read(AppSettings.Load()));
                    picker.SelectedIndex = ix < 0 ? 0 : ix;
                    picker.SelectedIndexChanged += (_, _) =>
                    {
                        if (picker.SelectedIndex < 0) return;
                        var settings = AppSettings.Load();
                        write(settings, values[picker.SelectedIndex]);
                        settings.Save();
                    };
                    row.Controls.Add(picker);
                    sensitivityCard.Controls.Add(row);
                }
                AddCornerParameter(LocalizationManager.CurrentLanguage == "el" ? "Χρόνος παραμονής" : "Activation dwell",
                    new[] { 300, 500, 700, 1000, 1500, 2000, 2500 },
                    s => s.HotCornerDwellMilliseconds, (s,v) => s.HotCornerDwellMilliseconds = v, " ms");
                AddCornerParameter(LocalizationManager.CurrentLanguage == "el" ? "Ενεργή περιοχή" : "Activation edge size",
                    new[] { 2, 3, 5, 8, 12, 16, 20 },
                    s => s.HotCornerEdgePixels, (s,v) => s.HotCornerEdgePixels = v, " px");
                var fullscreenToggle = new CheckBox
                {
                    Text = LocalizationManager.CurrentLanguage == "el" ? "Παύση σε εφαρμογές πλήρους οθόνης" : "Pause when fullscreen apps are active",
                    Checked = AppSettings.Load().HotCornersPauseOnFullscreen,
                    AutoSize = true, ForeColor = UiTheme.TextPrimary, Margin = new Padding(8)
                };
                fullscreenToggle.CheckedChanged += (_, _) =>
                {
                    var settings = AppSettings.Load();
                    settings.HotCornersPauseOnFullscreen = fullscreenToggle.Checked;
                    settings.Save();
                };
                sensitivityCard.Controls.Add(fullscreenToggle);

                // ---------- P0 Native Mouse Effects and Screen Saver ----------
                var effectsCard = AddCardSection(panel, LocalizationManager.CurrentLanguage == "el"
                    ? "Εφέ ποντικιού και προφύλαξη οθόνης" : "Mouse effects and screen saver");
                AddText(effectsCard, LocalizationManager.CurrentLanguage == "el"
                    ? "Εφέ ίχνους δείκτη με τον εγγενή μηχανισμό Windows. Το Opsis αποθηκεύει την προηγούμενη ρύθμιση για επαναφορά. Η προφύλαξη οθόνης ρυθμίζεται από το επίσημο παράθυρο των Windows."
                    : "Native Windows cursor trails with a backup of the previous value. Screen saver uses the official Windows configuration panel.");
                AddButtonGrid(effectsCard,
                    (LocalizationManager.CurrentLanguage == "el" ? "Ενεργοποίηση ίχνους" : "Enable pointer trails", (_, _) =>
                    {
                        try
                        {
                            var settings = AppSettings.Load();
                            if (!settings.MouseTrailsOriginalCount.HasValue)
                            {
                                settings.MouseTrailsOriginalCount = DesktopEffects.GetMouseTrails();
                                settings.Save();
                            }
                            DesktopEffects.SetMouseTrails(4);
                            _statusLabel.Text = "Opsis — pointer trails enabled.";
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Mouse", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Επαναφορά δείκτη" : "Restore pointer trails", (_, _) =>
                    {
                        try
                        {
                            var settings = AppSettings.Load();
                            if (!settings.MouseTrailsOriginalCount.HasValue) return;
                            DesktopEffects.SetMouseTrails(settings.MouseTrailsOriginalCount.Value);
                            settings.MouseTrailsOriginalCount = null;
                            settings.Save();
                            _statusLabel.Text = "Opsis — pointer trails restored.";
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Mouse", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Ρυθμίσεις ποντικιού" : "Mouse settings", (_, _) =>
                    {
                        try { DesktopEffects.OpenMouseSettings(); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Mouse", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Προεπισκόπηση screensaver" : "Preview screen saver", (_, _) =>
                    {
                        try { DesktopEffects.PreviewSystemScreenSaver(); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Screen saver", MessageBoxButtons.OK, MessageBoxIcon.Information); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Προφύλαξη οθόνης" : "Screen saver settings", (_, _) =>
                    {
                        try { DesktopEffects.OpenScreenSaverSettings(); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Screen saver", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }));
            }

            if (section == "ecosystem")
            {
                // ---------- Unified Opsis ecosystem: core modules, gallery, recovery ----------
                var coreCard = AddCardSection(panel, LocalizationManager.CurrentLanguage == "el"
                    ? "Opsis Core — Ενιαίο οικοσύστημα" : "Opsis Core — Unified ecosystem");
                AddText(coreCard, LocalizationManager.CurrentLanguage == "el"
                    ? "Όλες οι λειτουργίες και τα πρόσθετα εμφανίζονται στον ίδιο κατάλογο. Οι διακόπτες με εγγενή υποστήριξη ελέγχουν τη συμβατότητα και εφαρμόζουν τις αντίστοιχες ρυθμίσεις μετά από επιβεβαίωση. Δεν εκτελούν αυθαίρετο κώδικα τρίτων. Οι εκκρεμείς δυνατότητες εμφανίζονται ως μερικές ή σχεδιαζόμενες."
                    : "All capabilities and plugin contributions share a catalog. Supported module switches validate compatibility and apply their settings after confirmation. They do not execute arbitrary third-party code. Incomplete features are marked as partial or planned.");
                BuildModulePreviewGallery(coreCard);

                var ecosystemCard = AddCardSection(panel, LocalizationManager.CurrentLanguage == "el"
                    ? "Προσθήκες οικοσυστήματος — Gallery" : "Ecosystem contributions — Gallery");
                AddText(ecosystemCard, LocalizationManager.CurrentLanguage == "el"
                    ? "Διαβάζει δηλωμένα περιεχόμενα plugins από τους φακέλους εγκατάστασης και από τη Gallery, χωρίς να εκτελεί το πρόσθετο."
                    : "Discovers declared wallpaper, widget, theme and related plugin assets without executing a plugin.");
                var ecosystemList = new ListView
                {
                    Width = 720, Height = 260, View = View.Tile, TileSize = new Size(310, 78),
                    FullRowSelect = true, ShowItemToolTips = true, MultiSelect = false, HideSelection = false
                };
                ecosystemList.Columns.Add(StudioText("Contribution", "Περιεχόμενο"), 315);
                ecosystemList.Columns.Add(StudioText("Type / category", "Τύπος / κατηγορία"), 155);
                ecosystemList.Columns.Add(StudioText("Version / origin", "Έκδοση / προέλευση"), 185);
                var galleryFilters = new FlowLayoutPanel
                {
                    Width = 720, AutoSize = true, WrapContents = true
                };
                var galleryType = new ComboBox { Width = 150, DropDownStyle = ComboBoxStyle.DropDownList };
                galleryType.Items.AddRange(new object[]
                {
                    "All", "wallpaper", "widget", "theme", "icon-pack", "cursor-pack",
                    "automation-template", "layout"
                });
                galleryType.SelectedIndex = 0;
                var galleryCategory = new ComboBox { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList };
                galleryCategory.Items.Add("All"); galleryCategory.SelectedIndex = 0;
                var gallerySearch = new TextBox
                {
                    Width = 285, PlaceholderText = StudioText("Search Gallery", "Αναζήτηση στη Gallery")
                };
                galleryFilters.Controls.Add(galleryType);
                galleryFilters.Controls.Add(galleryCategory);
                galleryFilters.Controls.Add(gallerySearch);
                ecosystemCard.Controls.Add(galleryFilters);
                ecosystemCard.Controls.Add(ecosystemList);
                var contributionPreview = new PictureBox { Name = "gallery-asset-preview", Width = 720, Height = 220,
                    SizeMode = PictureBoxSizeMode.Zoom, BackColor = UiTheme.Surface,
                    AccessibleName = StudioText("Selected contribution preview", "Προεπισκόπηση επιλεγμένης προσθήκης") };
                var contributionInfo = new TextBox { Width = 720, Height = 96, ReadOnly = true, Multiline = true,
                    ScrollBars = ScrollBars.Vertical, BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary };
                var reviewAsset = new Button { AutoSize = true, Enabled = false,
                    Text = StudioText("Review selected asset", "Έλεγχος επιλεγμένου περιεχομένου") };
                ecosystemCard.Controls.Add(contributionPreview); ecosystemCard.Controls.Add(contributionInfo);
                ecosystemCard.Controls.Add(reviewAsset);
                System.Threading.CancellationTokenSource? activeReview = null;
                OpsisEcosystemGallery.Item? SelectedContribution() =>
                    ecosystemList.SelectedItems.Count == 1 ? ecosystemList.SelectedItems[0].Tag as OpsisEcosystemGallery.Item : null;
                void ClearContributionPreview()
                {
                    var image = contributionPreview.Image; contributionPreview.Image = null; image?.Dispose();
                }
                ecosystemList.SelectedIndexChanged += (_, _) =>
                {
                    activeReview?.Cancel();
                    ClearContributionPreview();
                    var selected = SelectedContribution();
                    contributionInfo.Text = selected == null
                        ? StudioText("Choose a contribution to review.", "Επίλεξε προσθήκη για έλεγχο.")
                        : selected.Title + " · " + selected.Version + " · " + selected.Origin + Environment.NewLine +
                          selected.Author + " · " + selected.Category + Environment.NewLine + selected.Description;
                    reviewAsset.Enabled = selected?.Type is "widget" or "theme";
                };
                contributionPreview.Disposed += (_, _) => { activeReview?.Cancel(); contributionPreview.Image?.Dispose(); };
                reviewAsset.Click += async (_, _) =>
                {
                    var selected = SelectedContribution();
                    if (selected == null || selected.Type is not ("widget" or "theme")) return;
                    if (selected.Origin == "Official online" && MessageBox.Show(this,
                        StudioText("Download this theme for read-only preview? It will not be installed.", "Λήψη θέματος μόνο για προεπισκόπηση; Δεν θα εγκατασταθεί."),
                        "Opsis Gallery", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    activeReview?.Cancel();
                    using var request = new System.Threading.CancellationTokenSource();
                    activeReview = request; reviewAsset.Enabled = false;
                    try
                    {
                        Bitmap? image = null;
                        string description = "";
                        if (selected.Type == "widget")
                        {
                            var layout = await Task.Run(() => OpsisEcosystemGallery.ReadWidgetContribution(selected), request.Token);
                            if (request.IsCancellationRequested || ecosystemList.IsDisposed || SelectedContribution() != selected) return;
                            image = OpsisCustomWidgetWindow.RenderPreview(layout);
                            description = StudioText("Native widget sample — no active widget.", "Εγγενές δείγμα widget — χωρίς ενεργοποίηση.");
                        }
                        else
                        {
                            var reviewed = selected.Origin == "Official online"
                                ? (await OpsisEcosystemGallery.ReviewOfficialThemeAsync(selected,request.Token)).Theme
                                : await Task.Run(() => OpsisEcosystemGallery.ReviewThemeContribution(selected),request.Token);
                            if (request.IsCancellationRequested || ecosystemList.IsDisposed || SelectedContribution() != selected) return;
                            var settings = OpsisThemeBundle.ReadReviewedSettings(reviewed);
                            image = AppearancePreviewForm.RenderPreview(settings.Appearance);
                            description = StudioText("Appearance simulation; no settings changed.", "Ενδεικτική εμφάνιση· καμία αλλαγή ρυθμίσεων.") +
                                Environment.NewLine + "SHA-256: " + reviewed.Sha256;
                        }
                        ClearContributionPreview(); contributionPreview.Image = image;
                        contributionInfo.Text = selected.Title + Environment.NewLine + description + Environment.NewLine + selected.Description;
                    }
                    catch (OperationCanceledException) when (request.IsCancellationRequested) { }
                    catch (Exception ex) { if (!ecosystemList.IsDisposed && !request.IsCancellationRequested) contributionInfo.Text = ex.Message; }
                    finally
                    {
                        if (ReferenceEquals(activeReview,request))
                        {
                            activeReview = null;
                            if (!ecosystemList.IsDisposed && !reviewAsset.IsDisposed) reviewAsset.Enabled = SelectedContribution()?.Type is "widget" or "theme";
                        }
                    }
                };
                System.Collections.Generic.IReadOnlyList<OpsisEcosystemGallery.Item> contributions =
                    Array.Empty<OpsisEcosystemGallery.Item>();
                OpsisThemeBundle.ManagedVersion[]? galleryReceipts = null;

                void RefreshGalleryReceipts()
                {
                    try { galleryReceipts = OpsisThemeBundle.ListManaged(); }
                    catch (Exception ex) { galleryReceipts = null; RotatingLogger.Write("Gallery receipts: " + ex.GetType().Name); }
                }

                void DrawContributions()
                {
                    var type = galleryType.SelectedItem?.ToString() ?? "All";
                    var category = galleryCategory.SelectedItem?.ToString() ?? "All";
                    var search = gallerySearch.Text.Trim();
                    ecosystemList.BeginUpdate();
                    try
                    {
                        ecosystemList.Items.Clear();
                        ecosystemList.Groups.Clear();
                        var groups = new System.Collections.Generic.Dictionary<string, ListViewGroup>(
                            StringComparer.OrdinalIgnoreCase);
                        foreach (var item in contributions.Where(x =>
                            (type == "All" || string.Equals(x.Type, type, StringComparison.OrdinalIgnoreCase)) &&
                            (category == "All" || string.Equals(x.Category, category, StringComparison.OrdinalIgnoreCase)) &&
                            (search.Length == 0 ||
                                x.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
                                x.PluginId.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
                                x.Category.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
                                x.Description.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
                                x.Author.Contains(search, StringComparison.CurrentCultureIgnoreCase))))
                        {
                            var groupKey = item.Type + " / " + item.Category;
                            if (!groups.TryGetValue(groupKey, out var group))
                            {
                                group = new ListViewGroup(groupKey);
                                groups[groupKey] = group;
                                ecosystemList.Groups.Add(group);
                            }
                            var line = new ListViewItem(item.Title, group);
                            line.SubItems.Add(item.Type + " / " + item.Category);
                            var receiptStatus = OpsisEcosystemGallery.OfficialVersionStatus(item, galleryReceipts) switch
                            {
                                "Recorded" => StudioText("Version recorded locally", "Η έκδοση έχει καταχωριστεί"),
                                "Update" => StudioText("Update available", "Διαθέσιμη ενημέρωση"),
                                "New" => StudioText("New theme", "Νέο θέμα"),
                                "OtherVersion" => StudioText("Other version recorded", "Καταχωρισμένη άλλη έκδοση"),
                                "Unknown" => StudioText("Local status unknown", "Άγνωστη τοπική κατάσταση"),
                                _ => ""
                            };
                            line.SubItems.Add(item.Version + " · " + item.Origin +
                                (receiptStatus.Length == 0 ? "" : " · " + receiptStatus));
                            line.ToolTipText = item.Description + (receiptStatus.Length == 0 ? "" : "\n" + receiptStatus);
                            line.Tag = item;
                            ecosystemList.Items.Add(line);
                        }
                    }
                    finally { ecosystemList.EndUpdate(); }
                }

                void RefreshContributions()
                {
                    contributions = OpsisEcosystemGallery.Discover().Concat(OpsisEcosystemGallery.OfficialThemeItems()).ToArray();
                    RefreshGalleryReceipts();
                    var category = galleryCategory.SelectedItem?.ToString() ?? "All";
                    galleryCategory.BeginUpdate();
                    try
                    {
                        galleryCategory.Items.Clear();
                        galleryCategory.Items.Add("All");
                        foreach (var name in contributions.Select(x => x.Category)
                                     .Distinct(StringComparer.OrdinalIgnoreCase)
                                     .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
                            galleryCategory.Items.Add(name);
                        galleryCategory.SelectedItem = galleryCategory.Items.Contains(category) ? category : "All";
                    }
                    finally { galleryCategory.EndUpdate(); }
                    DrawContributions();
                }
                galleryType.SelectedIndexChanged += (_, _) => DrawContributions();
                galleryCategory.SelectedIndexChanged += (_, _) => DrawContributions();
                gallerySearch.TextChanged += (_, _) => DrawContributions();
                try { RefreshContributions(); }
                catch (Exception ex) { RotatingLogger.Write("Ecosystem Gallery discovery: " + ex.Message); }
                AddButtonGrid(ecosystemCard,
                    (LocalizationManager.CurrentLanguage == "el" ? "Ανανέωση προσθηκών" : "Refresh contributions", (_, _) =>
                    {
                        try { RefreshContributions(); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Gallery", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (StudioText("Refresh official themes online", "Ανανέωση επίσημων θεμάτων online"), async (sender, _) =>
                    {
                        if (MessageBox.Show(this, StudioText("Download the official GS App Labs theme catalog from GitHub?", "Λήψη επίσημου καταλόγου GS App Labs από το GitHub?"),
                            "Opsis Gallery", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                        var button = sender as Control; if (button != null) button.Enabled = false;
                        try
                        {
                            using var refreshRequest = new System.Threading.CancellationTokenSource();
                            EventHandler cancelRefresh = (_,_)=>refreshRequest.Cancel();
                            ecosystemList.Disposed += cancelRefresh;
                            try
                            {
                                await OpsisEcosystemGallery.RefreshOfficialThemesAsync(refreshRequest.Token);
                                if (!ecosystemList.IsDisposed && !refreshRequest.IsCancellationRequested) RefreshContributions();
                            }
                            catch(OperationCanceledException) when(refreshRequest.IsCancellationRequested) { }
                            finally { ecosystemList.Disposed -= cancelRefresh; }
                        }
                        catch (Exception ex) { if (!IsDisposed) MessageBox.Show(this, ex.Message, "Opsis Gallery"); }
                        finally { if (button is { IsDisposed: false }) button.Enabled = true; }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Εγκατάσταση θέματος" : "Install selected theme", async (sender, _) =>
                    {
                        if (ecosystemList.SelectedItems.Count != 1 ||
                            ecosystemList.SelectedItems[0].Tag is not OpsisEcosystemGallery.Item item) return;
                        var button = sender as Control;
                        if (button is { Enabled: false }) return;
                        if (button != null) button.Enabled = false;
                        using var request = new System.Threading.CancellationTokenSource();
                        EventHandler onDisposed = (_, _) => request.Cancel();
                        ecosystemList.Disposed += onDisposed;
                        try
                        {
                            if (item.Origin == "Official online" &&
                                MessageBox.Show(this, item.Title + " · " + item.Version + Environment.NewLine + item.Description + Environment.NewLine +
                                    StudioText("Download for review?", "Λήψη για έλεγχο;"), "Opsis Gallery",
                                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                            var official = item.Origin == "Official online"
                                ? await OpsisEcosystemGallery.ReviewOfficialThemeAsync(item, request.Token)
                                : null;
                            var reviewed = official?.Theme ?? OpsisEcosystemGallery.ReviewThemeContribution(item);
                            if (IsDisposed || ecosystemList.IsDisposed || request.IsCancellationRequested) return;
                            var settings = OpsisThemeBundle.ReadReviewedSettings(reviewed);
                            if (!ShowReviewedTheme(settings.Appearance, settings.Scene, reviewed.Sha256, true) ||
                                IsDisposed || ecosystemList.IsDisposed || request.IsCancellationRequested) return;
                            var name = official == null ? OpsisThemeBundle.ImportReviewed(reviewed) :
                                OpsisThemeBundle.InstallManaged(reviewed, official.Item.Id, official.Item.Version);
                            RefreshGalleryReceipts(); DrawContributions();
                            MessageBox.Show(this, StudioText("Theme added to available profiles: ",
                                "Το θέμα προστέθηκε στα διαθέσιμα προφίλ: ") + name,
                                "Opsis Gallery", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
                        catch (Exception ex) { if (!IsDisposed && !ecosystemList.IsDisposed) MessageBox.Show(this, ex.Message, "Opsis Gallery", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                        finally
                        {
                            ecosystemList.Disposed -= onDisposed;
                            if (button is { IsDisposed: false }) button.Enabled = true;
                        }
                    }),
                    (StudioText("Manage installed theme versions", "Διαχείριση εκδόσεων θεμάτων"), (_, _) =>
                    {
                        try
                        {
                            using var dialog = new Form { Text = StudioText("Installed official themes", "Εγκατεστημένα επίσημα θέματα"),
                                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(620, 340) };
                            var rows = new ListBox { Dock = DockStyle.Fill };
                            var hint = new Label { Dock = DockStyle.Top, Height = 54, Text = StudioText(
                                "Updates install a separate version. To roll back, select the earlier saved appearance preset or weather scene. Removal never changes active Windows settings.",
                                "Η ενημέρωση εγκαθιστά ξεχωριστή έκδοση. Για επαναφορά επίλεξε προηγούμενο προφίλ εμφάνισης ή σκηνή. Η διαγραφή δεν αλλάζει τις ενεργές ρυθμίσεις.") };
                            OpsisThemeBundle.ManagedVersion[] versions = [];
                            void Reload()
                            {
                                versions = OpsisThemeBundle.ListManaged();
                                rows.Items.Clear();
                                rows.Items.AddRange(versions.Select(x => (object)(x.Name + " · " + x.Id + " · " + x.Version)).ToArray());
                                if (rows.Items.Count > 0) rows.SelectedIndex = 0;
                            }
                            var remove = new Button { Dock = DockStyle.Bottom, Height = 40, Text = StudioText("Remove selected unmodified version", "Κατάργηση επιλεγμένης αμετάβλητης έκδοσης") };
                            remove.Click += (_, _) =>
                            {
                                if (rows.SelectedIndex < 0) return;
                                var selected = versions[rows.SelectedIndex];
                                if (MessageBox.Show(dialog, selected.Name + "?", "Opsis", MessageBoxButtons.YesNo,
                                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                                try { OpsisThemeBundle.RemoveManaged(selected); Reload(); }
                                catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Opsis"); }
                            };
                            var previewVersion = new Button { Dock = DockStyle.Bottom, Height = 40, Text = StudioText("Preview selected installed version", "Προεπισκόπηση εγκατεστημένης έκδοσης") };
                            previewVersion.Click += (_, _) =>
                            {
                                if (rows.SelectedIndex < 0) return;
                                try
                                {
                                    var selected = versions[rows.SelectedIndex];
                                    var settings = OpsisThemeBundle.ReadManagedSettings(selected);
                                    ShowReviewedTheme(settings.Appearance, settings.Scene, selected.Sha256, false, dialog);
                                }
                                catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Opsis"); }
                            };
                            var applyVersion = new Button { Dock = DockStyle.Bottom, Height = 40, Text = StudioText("Apply selected version appearance", "Εφαρμογή εμφάνισης επιλεγμένης έκδοσης") };
                            applyVersion.Click += (_, _) =>
                            {
                                if (rows.SelectedIndex < 0) return;
                                try
                                {
                                    var selected = versions[rows.SelectedIndex];
                                    var settings = OpsisThemeBundle.ReadManagedSettings(selected);
                                    if (MessageBox.Show(dialog, AppearancePresets.Preview(settings.Appearance) + Environment.NewLine +
                                        StudioText("Apply this retained version? Weather is unchanged.", "Εφαρμογή αυτής της έκδοσης; Ο καιρός δεν αλλάζει."),
                                        "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                                    OpsisThemeBundle.ApplyManagedAppearance(selected);
                                    MessageBox.Show(dialog, StudioText("Appearance applied and verified.", "Η εμφάνιση εφαρμόστηκε και επαληθεύτηκε."), "Opsis");
                                }
                                catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Opsis"); }
                            };
                            var applyBoth=new Button { Dock=DockStyle.Bottom,Height=40,Text=StudioText("Apply appearance and weather together","Εφαρμογή εμφάνισης και καιρού μαζί") };
                            applyBoth.Click+=(_,_) =>
                            {
                                if(rows.SelectedIndex<0)return;
                                try
                                {
                                    var selected=versions[rows.SelectedIndex];
                                    var settings=OpsisThemeBundle.ReadManagedSettings(selected);
                                    ShowReviewedTheme(settings.Appearance,settings.Scene,selected.Sha256,false,dialog);
                                    if(MessageBox.Show(dialog,StudioText("Apply both settings from this exact version? Existing appearance and weather settings will be recovered if an operation fails.",
                                        "Εφαρμογή και των δύο ρυθμίσεων αυτής της έκδοσης; Σε αστοχία θα επιχειρηθεί επαναφορά εμφάνισης και καιρού."),
                                        "Opsis",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                                    OpsisThemeBundle.ApplyManagedTheme(selected);
                                    MessageBox.Show(dialog,StudioText("Settings readback verified. Visual rendering requires observation.","Επαληθεύτηκαν οι ρυθμίσεις. Η οπτική απεικόνιση απαιτεί παρατήρηση."),"Opsis");
                                }
                                catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Opsis");}
                            };
                            dialog.Controls.Add(rows); dialog.Controls.Add(hint); dialog.Controls.Add(remove);
                            dialog.Controls.Add(previewVersion); dialog.Controls.Add(applyVersion); dialog.Controls.Add(applyBoth); Reload(); dialog.ShowDialog(this);
                            RefreshGalleryReceipts(); DrawContributions();
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Gallery"); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Άνοιγμα widget plugin" : "Open contributed widget", (_, _) =>
                    {
                        if (ecosystemList.SelectedItems.Count != 1 ||
                            ecosystemList.SelectedItems[0].Tag is not OpsisEcosystemGallery.Item item) return;
                        try
                        {
                            var layout = OpsisEcosystemGallery.ReadWidgetContribution(item);
                            new OpsisCustomWidgetWindow(layout).Show(this);
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Gallery", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Ορισμός ως wallpaper" : "Set as wallpaper", (_, _) =>
                    {
                        if (ecosystemList.SelectedItems.Count != 1 ||
                            ecosystemList.SelectedItems[0].Tag is not OpsisEcosystemGallery.Item item) return;
                        if (MessageBox.Show(this, StudioText("Apply selected static image wallpaper?", "Να εφαρμοστεί το επιλεγμένο στατικό wallpaper;"),
                            "Opsis Gallery", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        try { OpsisEcosystemGallery.ApplyStaticWallpaper(item); _statusLabel.Text = "Opsis — gallery wallpaper applied."; }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Gallery", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Πληροφορίες περιεχομένου" : "Contribution information", (_, _) =>
                    {
                        if (ecosystemList.SelectedItems.Count != 1 ||
                            ecosystemList.SelectedItems[0].Tag is not OpsisEcosystemGallery.Item item) return;
                        MessageBox.Show(this, item.Title + Environment.NewLine + item.Description +
                            Environment.NewLine + "Type: " + item.Type + " / " + item.Category +
                            Environment.NewLine + "Plugin: " + item.PluginId +
                            Environment.NewLine + "Local asset: " + item.AssetPath,
                            "Opsis Gallery", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }));

                var dataPackButton = NewHoverButton(StudioText("Import Gallery pack", "Εισαγωγή πακέτου Gallery"), () => { });
                dataPackButton.Click += async (_, _) =>
                {
                    if (!dataPackButton.Enabled) return;
                    using var picker = new OpenFileDialog { Filter = "Opsis Gallery (*.zip)|*.zip", CheckFileExists = true };
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    if (MessageBox.Show(this, StudioText("Import declarative widgets, images, themes, workspace layouts, automation templates, icon and cursor packs? Nothing will be executed or applied automatically.",
                        "Εισαγωγή widgets, εικόνων, θεμάτων, διατάξεων εργασίας, προτύπων αυτοματισμού και πακέτων εικονιδίων/δεικτών; Δεν θα εφαρμοστεί τίποτα αυτόματα."), "Opsis",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    dataPackButton.Enabled = false;
                    string path = picker.FileName;
                    try
                    {
                        int count = await Task.Run(() => OpsisEcosystemGallery.ImportGalleryPack(path));
                        if (!dataPackButton.IsDisposed && !IsDisposed && !Disposing)
                        {
                            RefreshContributions();
                            MessageBox.Show(this, count + StudioText(" assets imported.", " στοιχεία εισήχθησαν."), "Opsis");
                        }
                    }
                    catch (Exception ex) { if (!IsDisposed && !Disposing) MessageBox.Show(this, ex.Message, "Opsis"); }
                    finally { if (!dataPackButton.IsDisposed) dataPackButton.Enabled = true; }
                };
                ecosystemCard.Controls.Add(dataPackButton);
                ecosystemCard.Controls.Add(NewHoverButton(StudioText("Apply contributed icon / cursor pack", "Εφαρμογή πακέτου εικονιδίων / δεικτών"), () =>
                {
                    if (ecosystemList.SelectedItems.Count != 1 || ecosystemList.SelectedItems[0].Tag is not OpsisEcosystemGallery.Item item) return;
                    try { ApplyShellPackWithConfirmation(OpsisEcosystemGallery.ResolveShellPack(item), item.Type == "cursor-pack"); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Gallery"); }
                }));
                ecosystemCard.Controls.Add(NewHoverButton(StudioText("Import workspace layout", "Εισαγωγή διάταξης εργασίας"), () =>
                {
                    if (ecosystemList.SelectedItems.Count != 1 || ecosystemList.SelectedItems[0].Tag is not OpsisEcosystemGallery.Item item) return;
                    try
                    {
                        var path = OpsisEcosystemGallery.ResolveWorkspaceContribution(item);
                        var review = WorkspaceProfileService.ReviewPortable(path);
                        using var mapping = new ProfileMonitorMappingDialog(review);
                        if (mapping.ShowDialog(this) != DialogResult.OK) return;
                        var name = WorkspaceProfileService.ImportPortableReviewed(path, mapping.Mapping, review.Digest);
                        MessageBox.Show(this, StudioText("Workspace profile saved without activation: ", "Το προφίλ αποθηκεύτηκε χωρίς ενεργοποίηση: ") + name, "Opsis");
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Gallery"); }
                }));
                ecosystemCard.Controls.Add(NewHoverButton(StudioText("Import automation template", "Εισαγωγή προτύπου αυτοματισμού"), () =>
                {
                    if (ecosystemList.SelectedItems.Count != 1 || ecosystemList.SelectedItems[0].Tag is not OpsisEcosystemGallery.Item item) return;
                    try
                    {
                        var rule = OpsisEcosystemGallery.ReadAutomationContribution(item);
                        if (!PromptAutomationRule(rule)) return;
                        if (MessageBox.Show(this, StudioText("Save this rule disabled? Enable it explicitly in Automation after reviewing the target profile.",
                            "Αποθήκευση του κανόνα ανενεργού; Ενεργοποιήστε τον ρητά στους Αυτοματισμούς αφού ελέγξετε το προφίλ."),
                            "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                        AutomationService.Instance.ImportDisabled(rule);
                        _statusLabel.Text = StudioText("Automation template saved (disabled).", "Το πρότυπο αποθηκεύτηκε (ανενεργό).");
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Gallery"); }
                }));
                AddText(ecosystemCard, StudioText("Saved custom widgets — startup selection", "Αποθηκευμένα custom widgets — επιλογή εκκίνησης"));
                ecosystemCard.Controls.Add(NewHoverButton(StudioText("Manage saved widgets", "Διαχείριση αποθηκευμένων widgets"), () =>
                {
                    using var form = new Form
                    {
                        Text = StudioText("Saved widget designs", "Αποθηκευμένα σχέδια widgets"),
                        StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(620, 420),
                        MinimumSize = new Size(480, 320), ShowInTaskbar = false,
                        BackColor = UiTheme.Background, ForeColor = UiTheme.TextPrimary
                    };
                    var list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true,
                        BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary, IntegralHeight = false,
                        AccessibleName = StudioText("Open on startup", "Άνοιγμα κατά την εκκίνηση") };
                    foreach (var name in OpsisWidgetDesigner.List()) list.Items.Add(name, OpsisWidgetDesigner.IsStartupSelected(name));
                    var hint = new Label { Dock = DockStyle.Top, Height = 68, Padding = new Padding(12),
                        Text = StudioText("Checked designs reopen on full startup (up to 24). Reduced startup skips them. Select Open to open a saved widget now.",
                            "Τα επιλεγμένα σχέδια ανοίγουν στην πλήρη εκκίνηση (έως 24). Η μειωμένη εκκίνηση τα παραλείπει. Επίλεξε Άνοιγμα για προβολή τώρα.") };
                    var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(8), FlowDirection = FlowDirection.RightToLeft };
                    void OpenSelected()
                    {
                        if (list.SelectedItem is not string name) return;
                        try { OpsisCustomWidgetWindow.OpenSaved(name); }
                        catch (Exception ex) { MessageBox.Show(form, ex.Message, "OPSIS", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    }
                    var close = new Button { Text = StudioText("Close", "Κλείσιμο"), AutoSize = true, DialogResult = DialogResult.OK };
                    var open = new Button { Text = StudioText("Open", "Άνοιγμα"), AutoSize = true };
                    open.Click += (_, _) => OpenSelected();
                    list.ItemCheck += (_, args) =>
                    {
                        try { OpsisWidgetDesigner.SetStartupSelected((string)list.Items[args.Index], args.NewValue == CheckState.Checked); }
                        catch (Exception ex) { args.NewValue = args.CurrentValue; MessageBox.Show(form, ex.Message, "OPSIS"); }
                    };
                    bottom.Controls.Add(close); bottom.Controls.Add(open);
                    form.Controls.Add(list); form.Controls.Add(hint); form.Controls.Add(bottom);
                    form.CancelButton = close;
                    form.ShowDialog(this);
                }));
                ecosystemCard.Controls.Add(NewHoverButton(StudioText("Save contributed widget to Studio", "Αποθήκευση widget στο Studio"), () =>
                {
                    if (ecosystemList.SelectedItems.Count != 1 || ecosystemList.SelectedItems[0].Tag is not OpsisEcosystemGallery.Item item) return;
                    try
                    {
                        var layout = OpsisEcosystemGallery.ReadWidgetContribution(item);
                        OpsisWidgetDesigner.Save(layout);
                        MessageBox.Show(this, StudioText("Saved to Widget Layout Studio. Existing layouts are not overwritten.", "Αποθηκεύτηκε στο Widget Layout Studio. Δεν αντικαταστάθηκε υπάρχον σχέδιο."), "Opsis");
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis"); }
                }));
            }

            if (section == "recovery")
            {
                var recoveryCard = AddCardSection(panel, LocalizationManager.CurrentLanguage == "el"
                    ? "Recovery Hub — Ασφάλεια και Windows Updates" : "Recovery Hub — Safety and Windows Updates");
                AddText(recoveryCard, LocalizationManager.CurrentLanguage == "el"
                    ? "Τοπικά αντίγραφα αποθηκευμένων ρυθμίσεων Opsis. Το χειροκίνητο backup περιλαμβάνει το DeskStrip και τα ονομασμένα Workspace Profiles (όχι το Last Session). Δεν είναι κρυπτογραφημένο αντίγραφο ολόκληρου του συστήματος· τα αρχεία Windows δεν αντικαθίστανται."
                    : "Local snapshots of saved Opsis settings. Manual backup includes DeskStrip and named Workspace Profiles (not Last Session). This is not an encrypted full-system backup; Windows files are never replaced.");
                recoveryCard.Controls.Add(NewHoverButton(StudioText("Shell compatibility inventory", "Απογραφή συμβατότητας κελύφους"),
                    ShowWindhawkCompatibilityInventory));
                void ReviewSnapshots(IReadOnlyList<OpsisRecoveryHub.SnapshotManifest> snapshots)
                {
                    using var review=new RecoverySnapshotReviewDialog(snapshots);
                    if(review.ShowDialog(this)!=DialogResult.OK||review.SelectedReview is not {} selected)return;
                    OpsisRecoveryHub.RestoreReviewedSettings(selected.Id,selected.Token);
                    MessageBox.Show(this, StudioText("Reviewed Opsis settings restored. Restart the app to reload them.",
                        "Οι ελεγμένες ρυθμίσεις Opsis επανήλθαν. Επανεκκίνησε την εφαρμογή."),
                        "Opsis Recovery Hub",MessageBoxButtons.OK,MessageBoxIcon.Information);
                }
                AddButtonGrid(recoveryCard,
                    (LocalizationManager.CurrentLanguage == "el" ? "Backup ρυθμίσεων" : "Back up settings", (_, _) =>
                    {
                        try
                        {
                            var snapshot = OpsisRecoveryHub.SnapshotManualSettings();
                            MessageBox.Show(this, StudioText("Snapshot: ","Αντίγραφο: ") + snapshot.Id +
                                Environment.NewLine + StudioText("Files: ","Αρχεία: ") + snapshot.Files.Count +
                                Environment.NewLine + StudioText("Workspace files: ","Αρχεία Workspace: ") + snapshot.Files.Count(x=>x.RelativePath.StartsWith("profiles/",StringComparison.Ordinal)) +
                                Environment.NewLine + StudioText("DeskStrip files: ","Αρχεία DeskStrip: ") + snapshot.Files.Count(x=>x.RelativePath.StartsWith("deskstrip/",StringComparison.Ordinal)) +
                                Environment.NewLine + StudioText("Local folder: ","Τοπικός φάκελος: ") + OpsisRecoveryHub.Root,
                                "Opsis Recovery Hub", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Recovery Hub", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Έλεγχος Windows Update" : "Check Windows Update impact", (_, _) =>
                    {
                        try
                        {
                            var message = OpsisRecoveryHub.InspectUpdateImpact();
                            MessageBox.Show(this, message, "Opsis Windows Compatibility", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Windows Compatibility", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }),
                    (LocalizationManager.CurrentLanguage == "el" ? "Επαναφορά backup Opsis" : "Restore Opsis backup", (_, _) =>
                    {
                        try
                        {
                            var snapshots = OpsisRecoveryHub.List();
                            if (snapshots.Count == 0)
                            {
                                MessageBox.Show(this, "No saved Opsis snapshots.", "Opsis Recovery Hub",
                                    MessageBoxButtons.OK, MessageBoxIcon.Information); return;
                            }
                            ReviewSnapshots(snapshots);
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Recovery Hub", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    }));
                AddButtonGrid(recoveryCard,
                    (StudioText("Export encrypted backup","Εξαγωγή κρυπτογραφημένου backup"),(_,_) =>
                    {
                        try
                        {
                            using var portable=new PortableSettingsBackupDialog(false,OpsisRecoveryHub.List());
                            portable.ShowDialog(this);
                        }
                        catch(Exception ex){MessageBox.Show(this,ex.Message,"Opsis Recovery Hub",MessageBoxButtons.OK,MessageBoxIcon.Error);}
                    }),
                    (StudioText("Import encrypted backup","Εισαγωγή κρυπτογραφημένου backup"),(_,_) =>
                    {
                        try
                        {
                            using var portable=new PortableSettingsBackupDialog(true);
                            if(portable.ShowDialog(this)==DialogResult.OK&&portable.ImportedSnapshot is {} staged)
                                ReviewSnapshots(new[]{staged});
                        }
                        catch(Exception ex){MessageBox.Show(this,ex.Message,"Opsis Recovery Hub",MessageBoxButtons.OK,MessageBoxIcon.Error);}
                    }));
                AddButtonGrid(recoveryCard,
                    (StudioText("Export differential","Εξαγωγή διαφορικού"),(_,_) =>
                    {
                        try
                        {
                            using var portable=new PortableSettingsBackupDialog(false,OpsisRecoveryHub.List(),differential:true);
                            portable.ShowDialog(this);
                        }
                        catch(Exception ex){MessageBox.Show(this,ex.Message,"Opsis Recovery Hub",MessageBoxButtons.OK,MessageBoxIcon.Error);}
                    }),
                    (StudioText("Import differential","Εισαγωγή διαφορικού"),(_,_) =>
                    {
                        try
                        {
                            using var portable=new PortableSettingsBackupDialog(true,differential:true);
                            if(portable.ShowDialog(this)==DialogResult.OK&&portable.ImportedSnapshot is {} staged)
                                ReviewSnapshots(new[]{staged});
                        }
                        catch(Exception ex){MessageBox.Show(this,ex.Message,"Opsis Recovery Hub",MessageBoxButtons.OK,MessageBoxIcon.Error);}
                    }));
            }

            if (section == "explorer")
            {
                // ---------- IconAtlas ----------
                var iconCard = AddCardSection(panel, LocalizationManager.T("Personalization.SectionIconAtlas"));
                AddText(iconCard, LocalizationManager.T("Personalization.IconAtlasIntro"));

                Control BuildIconSlotRow(string labelKey, Func<string?> get, Action<string?> set)
                {
                    string caption = LocalizationManager.T(labelKey);
                    var row = new FlowLayoutPanel { Name = "iconatlas-slot-" + labelKey, Width = 720, AutoSize = true,
                        FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0,0,0,12) };
                    var summary = new FlowLayoutPanel { Width = 700, AutoSize = true, WrapContents = true,
                        Margin = Padding.Empty };
                    var preview = new PictureBox { Size = new Size(48,48), SizeMode = PictureBoxSizeMode.Zoom,
                        BackColor = UiTheme.SurfaceHover, AccessibleName = caption,
                        Margin = new Padding(0,0,10,4) };
                    var description = new FlowLayoutPanel { Width = 600, AutoSize = true, FlowDirection = FlowDirection.TopDown,
                        WrapContents = false, Margin = Padding.Empty };
                    var title = new Label { Text = caption, ForeColor = UiTheme.TextPrimary, Font = UiTheme.FontBody,
                        AutoSize = true, UseMnemonic = false };
                    var state = new Label { Name = "iconatlas-slot-state", AutoSize = true,
                        ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, UseMnemonic = false };
                    description.Controls.AddRange(new Control[]{title,state});
                    summary.Controls.AddRange(new Control[]{preview,description});
                    row.Controls.Add(summary);
                    var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Width = 700, Margin = Padding.Empty };
                    // Both button callbacks capture RefreshPreview. Initialize the
                    // captured reset reference before constructing either callback.
                    Button? resetBtn = null;
                    var chooseBtn = StudioButton(LocalizationManager.T("Personalization.ChooseIcon"), () =>
                    {
                        using var dlg = new OpenFileDialog { Filter = LocalizationManager.T("Filter.Icons"), Title = LocalizationManager.T("Personalization.ChooseIcon") };
                        if (dlg.ShowDialog(this) != DialogResult.OK) return;
                        try { set(dlg.FileName); RefreshPreview(); _statusLabel.Text = LocalizationManager.T("Personalization.IconAppliedStatus"); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "IconAtlas", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    }, 180);
                    resetBtn = StudioButton(LocalizationManager.T("Personalization.Reset"), () =>
                    {
                        try { set(null); RefreshPreview(); _statusLabel.Text = LocalizationManager.T("Personalization.IconResetStatus"); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "IconAtlas"); }
                    }, 120);
                    chooseBtn.AccessibleName = caption + " · " + chooseBtn.Text;
                    resetBtn.AccessibleName = caption + " · " + resetBtn.Text;
                    actions.Controls.AddRange(new Control[]{chooseBtn,resetBtn});
                    row.Controls.Add(actions);
                    void RefreshPreview()
                    {
                        var old = preview.Image;
                        preview.Image = null;
                        old?.Dispose();
                        state.Text = StudioText("Windows default (no custom override)", "Προεπιλογή Windows (χωρίς προσαρμογή)");
                        state.AccessibleDescription = "";
                        if (resetBtn != null) resetBtn.Enabled = false;
                        try
                        {
                            var path = get();
                            if (string.IsNullOrEmpty(path)) return;
                            if (resetBtn != null) resetBtn.Enabled = true;
                            state.AccessibleDescription = path;
                            state.Text = StudioText("Custom override · ", "Προσαρμογή · ") + Path.GetFileName(path);
                            preview.Image = ShellAssetPack.ReadIconPreview(path);
                        }
                        catch (Exception)
                        {
                            state.Text = StudioText("Icon preview unavailable · existing setting retained",
                                "Μη διαθέσιμη προεπισκόπηση · διατηρείται η υπάρχουσα ρύθμιση");
                        }
                        finally { preview.AccessibleDescription = state.Text; }
                    }
                    bool fitting = false;
                    void FitSlot()
                    {
                        if(fitting || row.IsDisposed || iconCard.IsDisposed) return;
                        fitting = true;
                        try
                        {
                            int width = Math.Max(1, iconCard.ClientSize.Width - row.Margin.Horizontal);
                            row.Width = width;
                            summary.Width = width;
                            actions.Width = width;
                            description.Width = Math.Max(1,width-preview.Width-preview.Margin.Horizontal-8);
                            title.MaximumSize = new Size(description.Width,0);
                            state.MaximumSize = new Size(description.Width,0);
                        }
                        finally { fitting = false; }
                    }
                    iconCard.ClientSizeChanged += (_,_)=>FitSlot();
                    preview.Disposed += (_,_)=> { var image=preview.Image; preview.Image=null; image?.Dispose(); };
                    RefreshPreview();
                    FitSlot();
                    return row;
                }

                iconCard.Controls.Add(BuildIconSlotRow("Personalization.ThisPcIcon", IconAtlasEngine.GetThisPcIcon, IconAtlasEngine.SetThisPcIcon));
                iconCard.Controls.Add(BuildIconSlotRow("Personalization.RecycleBinEmpty", IconAtlasEngine.GetRecycleBinEmptyIcon, IconAtlasEngine.SetRecycleBinEmptyIcon));
                iconCard.Controls.Add(BuildIconSlotRow("Personalization.RecycleBinFull", IconAtlasEngine.GetRecycleBinFullIcon, IconAtlasEngine.SetRecycleBinFullIcon));
                // Επέκταση κάλυψης (ζητήθηκε ρητά v1.5.0) — τα υπόλοιπα τυπικά εικονίδια επιφάνειας
                // εργασίας που υποστηρίζουν επίσημα custom icon μέσω registry.
                iconCard.Controls.Add(BuildIconSlotRow("Personalization.NetworkIcon", IconAtlasEngine.GetNetworkIcon, IconAtlasEngine.SetNetworkIcon));
                iconCard.Controls.Add(BuildIconSlotRow("Personalization.ControlPanelIcon", IconAtlasEngine.GetControlPanelIcon, IconAtlasEngine.SetControlPanelIcon));
                iconCard.Controls.Add(BuildIconSlotRow("Personalization.UsersFilesIcon", IconAtlasEngine.GetUsersFilesIcon, IconAtlasEngine.SetUsersFilesIcon));
                AddShellPackControls(iconCard, cursor: false);

                // "Εισαγωγή icon pack (depot)…" — σαρώνει έναν φάκελο για έτοιμα ζευγάρια εικονιδίων
                // Κάδου Ανακύκλωσης (σύμβαση "-empty"/"-full", π.χ. sdushantha/recycle-bin-themes στο
                // GitHub) και τα εφαρμόζει αυτόματα, αντί να χρειάζεται να επιλέξει ο χρήστης τα δύο
                // αρχεία ένα-ένα από τις παραπάνω γραμμές.
                AddButtonGrid(iconCard, (LocalizationManager.T("Personalization.IconPackImport"), (_, _) =>
                {
                    using var folderDlg = new FolderBrowserDialog { Description = LocalizationManager.T("Personalization.IconPackFolderPrompt") };
                    if (folderDlg.ShowDialog() != DialogResult.OK) return;
                    var depot = IconAtlasEngine.ScanDepotFolder(folderDlg.SelectedPath);
                    if (depot.EmptyIconPath != null || depot.FullIconPath != null)
                    {
                        IconAtlasEngine.ApplyDepotToRecycleBin(depot);
                        _statusLabel.Text = string.Format(LocalizationManager.T("Personalization.IconPackAppliedFormat"),
                            LocalizationManager.T(depot.EmptyIconPath != null ? "Personalization.IconPackEmptyOk" : "Personalization.IconPackEmptyMissing"),
                            LocalizationManager.T(depot.FullIconPath != null ? "Personalization.IconPackFullOk" : "Personalization.IconPackFullMissing"));
                    }
                    else if (depot.SingleIconPath != null)
                    {
                        IconAtlasEngine.SetThisPcIcon(depot.SingleIconPath);
                        _statusLabel.Text = LocalizationManager.T("Personalization.IconPackSingleApplied");
                    }
                    else
                    {
                        MessageBox.Show(this, LocalizationManager.T("Personalization.IconPackNotFound"), LocalizationManager.T("Personalization.IconPackTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    ShowPersonalization();
                }),
                // 1.7.8 - "Εισαγωγή icon pack" και "Ορισμός εικονιδίου φακέλου" στην ΙΔΙΑ γραμμή (ένα AddButtonGrid).
                (LocalizationManager.T("Personalization.FolderIcon"), (_, _) =>
                {
                    using var folderDlg = new FolderBrowserDialog { Description = LocalizationManager.T("Personalization.FolderIcon") };
                    if (folderDlg.ShowDialog() != DialogResult.OK) return;
                    using var iconDlg = new OpenFileDialog { Filter = LocalizationManager.T("Filter.Icons"), Title = LocalizationManager.T("Personalization.ChooseIcon") };
                    if (iconDlg.ShowDialog(this) == DialogResult.OK)
                    {
                        try
                        {
                            IconAtlasEngine.SetFolderIcon(folderDlg.SelectedPath, iconDlg.FileName);
                            _statusLabel.Text = LocalizationManager.T("Personalization.FolderIconAppliedStatus");
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "IconAtlas", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    }
                }));

                AddText(iconCard, StudioText("Folder colours — choose a local folder and any colour; restore its previous icon when needed.",
                    "Χρώματα φακέλων — επίλεξε τοπικό φάκελο και οποιοδήποτε χρώμα· επανάφερε το προηγούμενο εικονίδιο όποτε χρειάζεται."));
                AddButtonGrid(iconCard,
                    (StudioText("Choose folder colour…", "Επιλογή χρώματος φακέλου…"), (_, _) =>
                    {
                        using var folder = new FolderBrowserDialog();
                        if (folder.ShowDialog(this) != DialogResult.OK) return;
                        using var picker = new ColorDialog { FullOpen = true, Color = Color.FromArgb(246, 190, 62) };
                        if (picker.ShowDialog(this) != DialogResult.OK) return;
                        try { IconAtlasEngine.SetFolderColor(folder.SelectedPath, picker.Color); _statusLabel.Text = StudioText("Folder colour applied", "Το χρώμα φακέλου εφαρμόστηκε"); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "IconAtlas", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    }),
                    (StudioText("Restore original folder icon…", "Επαναφορά αρχικού εικονιδίου φακέλου…"), (_, _) =>
                    {
                        using var folder = new FolderBrowserDialog();
                        if (folder.ShowDialog(this) != DialogResult.OK) return;
                        try { IconAtlasEngine.SetFolderIcon(folder.SelectedPath, null); _statusLabel.Text = StudioText("Original folder icon restored", "Το αρχικό εικονίδιο επαναφέρθηκε"); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "IconAtlas", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    }));
            }

            SetPage("Page.Personalization.Title", panel);
        }

        private void ShowSettings()
        {
            SaveWindowOpacity();
            _currentPageKey = "Settings";
            var settings = new SettingsView();
            SetPage("Page.Settings.Title", settings);
        }

        public void OpenCommandPalette()
        {
            if (_universalSearch is { IsDisposed: false, Visible: true } search) { search.Focus(); search.SelectAll(); }
            else ShowCommandPalette();
        }

        // 2.6.0: DeskStrip has its own page (it used to be the middle of the long Personalization page).
        // A schematic of the existing four-pixel reveal and keep-alive
        // geometry, not an actual dock capture or a second layout owner.
        internal sealed class DeskStripEdgePreview : Panel
        {
            private DockPosition _position;
            private bool _autoHide;
            internal DeskStripEdgePreview()
            {
                Name="deskstrip-edge-preview";
                Size=new Size(360,168);
                Margin=new Padding(0,0,0,10);
                DoubleBuffered=true;
                SetStyle(ControlStyles.ResizeRedraw,true);
                AccessibleName=StudioText("DeskStrip edge illustration","Διάγραμμα ακμής DeskStrip");
            }
            internal void ShowState(DockPosition position,bool autoHide)
            {
                _position=position;_autoHide=autoHide;
                AccessibleDescription=StudioText("Illustration: ","Διάγραμμα: ")+position+" · "+
                    (autoHide?StudioText("4 px reveal; keep-alive corridor; 650 ms hide delay","Εμφάνιση 4 px· διάδρομος· απόκρυψη σε 650 ms"):
                        StudioText("Auto-hide off","Αυτόματη απόκρυψη ανενεργή"));
                Invalidate();
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g=e.Graphics;
                bool hc=SystemInformation.HighContrast;
                g.Clear(hc?SystemColors.Window:UiTheme.Surface);
                if(Width<100||Height<100)return;
                using var ink=new SolidBrush(hc?SystemColors.WindowText:UiTheme.TextPrimary);
                using var border=new Pen(hc?SystemColors.WindowText:UiTheme.Border,1);
                using var strip=new SolidBrush(hc?SystemColors.Highlight:UiTheme.AccentCyan);
                using var corridor=new SolidBrush(hc?SystemColors.ControlDark:Color.FromArgb(65,UiTheme.AccentCyan));
                var area=new Rectangle(16,30,Width-32,Height-75);
                int span=Math.Min(110,Math.Max(24,(_position is DockPosition.Top or DockPosition.Bottom?area.Width:area.Height)-24));
                // Use the same bounded geometry as the real dock, even at small sizes.
                var dock=DeskStripEdge.FitDock(area,_position,span,13);
                g.DrawString(AccessibleName,UiTheme.FontBody,ink,16,6);
                g.DrawRectangle(border,area);
                if(_autoHide)
                {
                    var reveal=DeskStripEdge.RevealArea(area,dock,_position);
                    var keep=DeskStripEdge.KeepAliveArea(area,dock,_position);
                    g.FillRectangle(corridor,keep);
                    g.FillRectangle(strip,reveal);
                }
                g.FillRectangle(ink,dock);
                string caption=_autoHide?StudioText("4 px reveal · 650 ms outside corridor","Εμφάνιση 4 px · 650 ms εκτός διαδρόμου"):
                    StudioText("Always visible (except session/fullscreen policy)","Ορατό (εκτός πολιτικής συνεδρίας/πλήρους οθόνης)");
                using var format=new StringFormat{Trimming=StringTrimming.EllipsisCharacter};
                g.DrawString(caption,UiTheme.FontBody,ink,new RectangleF(16,area.Bottom+7,Width-32,38),format);
            }
        }

        private void ShowDeskStrip()
        {
            _currentPageKey = "DeskStrip";
            var panel = CreatePagePanel();
            // ---------- DeskStrip ----------
            AddShellPickerCard(panel);
            var deskStripCard = AddCardSection(panel, LocalizationManager.T("Personalization.SectionDeskStrip"));
            AddText(deskStripCard, LocalizationManager.T("Personalization.DeskStripIntro"));

            var deskStripToggle = new FlatToggle { RowWidth = 700, Text = LocalizationManager.T("Personalization.EnableDeskStrip"), Checked = DeskStripHostEngine.Instance.IsEnabled, BackColor = UiTheme.Surface, Margin = new Padding(0, 4, 0, 10) };
            deskStripCard.Controls.Add(deskStripToggle);

            // Ρυθμίσεις dock (θέση, auto-hide, μέγεθος, μεγέθυνση, τρέχουσες εφαρμογές, προεπισκοπήσεις) — εφαρμόζονται αμέσως.
            string Ld(string el, string en) => LocalizationManager.CurrentLanguage == "el" ? el : en;
            var dockCfg = DeskStripHostEngine.Instance.GetSettings();
            var displays = Screen.AllScreens;
            var ids = displays.Select(screen => screen.DeviceName).Prepend("").ToArray();
            var labels = displays.Select(screen => screen.DeviceName).Prepend(Ld("Κύρια οθόνη", "Primary monitor")).ToArray();
            FxCombo(deskStripCard, Ld("Οθόνη DeskStrip", "DeskStrip monitor"), labels,
                labels[Math.Max(0, Array.IndexOf(ids, dockCfg.Monitor ?? ""))],
                label => DeskStripHostEngine.Instance.UpdateSettings(cfg => cfg.Monitor = ids[Array.IndexOf(labels, label)]));

            var posValues = new[] { DockPosition.Bottom, DockPosition.Top, DockPosition.Left, DockPosition.Right };
            var posLabels = new[] { Ld("Κάτω", "Bottom"), Ld("Πάνω", "Top"), Ld("Αριστερά", "Left"), Ld("Δεξιά", "Right") };
            deskStripCard.Controls.Add(new Label { AutoSize = true, Text = Ld("Θέση στην οθόνη", "Position on screen"), ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody, Margin = new Padding(0, 2, 0, 2) });
            var posCombo = new FlatComboBox { Width = 220, Margin = new Padding(0, 0, 0, 8) };
            posCombo.SetItems(posLabels, posLabels[Math.Max(0, Array.IndexOf(posValues, dockCfg.Position))]);
            posCombo.SelectedIndexChanged += (_, _) => DeskStripHostEngine.Instance.UpdateSettings(c => c.Position = posValues[Math.Max(0, posCombo.SelectedIndex)]);
            deskStripCard.Controls.Add(posCombo);

            FlatCheckBox DockCheck(string text, bool value, Action<DeskStripSettings, bool> apply)
            {
                var cb = new FlatCheckBox { Text = text, AutoSize = true, Checked = value, BackColor = UiTheme.Surface, Margin = new Padding(0, 2, 0, 4) };
                cb.CheckedChanged += (_, _) => DeskStripHostEngine.Instance.UpdateSettings(c => apply(c, cb.Checked));
                deskStripCard.Controls.Add(cb);
                return cb;
            }
            var autoHideCheck=DockCheck(Ld("Αυτόματη απόκρυψη (εμφάνιση από την άκρη της περιοχής εργασίας)", "Auto-hide (reveal from the work-area edge)"), dockCfg.AutoHide, (c, v) => c.AutoHide = v);
            var edgePreview=new DeskStripEdgePreview();
            void RefreshEdgePreview()=>edgePreview.ShowState(posValues[Math.Max(0,posCombo.SelectedIndex)],autoHideCheck.Checked);
            posCombo.SelectedIndexChanged+=(_,_)=>RefreshEdgePreview();
            autoHideCheck.CheckedChanged+=(_,_)=>RefreshEdgePreview();
            RefreshEdgePreview();
            deskStripCard.Controls.Add(edgePreview);
            DockCheck(Ld("Μεγέθυνση εικονιδίων στο hover", "Magnify icons on hover"), dockCfg.Magnify, (c, v) => c.Magnify = v);
            DockCheck(Ld("Εμφάνιση τρεχουσών εφαρμογών", "Show running apps"), dockCfg.ShowRunning, (c, v) => c.ShowRunning = v);
            DockCheck(Ld("DeskStrip σε κάθε οθόνη", "DeskStrip on every monitor"), dockCfg.AllMonitors,
                (settings, value) => settings.AllMonitors = value);
            DockCheck(Ld("Παράθυρα μόνο από την οθόνη του DeskStrip", "Only windows on the DeskStrip monitor"),
                dockCfg.OnlyLocalWindows, (c, v) => c.OnlyLocalWindows = v);
            DockCheck(Ld("Απόκρυψη σε πλήρη οθόνη", "Hide over fullscreen windows"),
                dockCfg.HideOnFullscreen, (c, v) => c.HideOnFullscreen = v);
            DockCheck(Ld("Προεπισκόπηση παραθύρου στο hover", "Window preview on hover"), dockCfg.ShowPreviews, (c, v) => c.ShowPreviews = v);
            DockCheck(Ld("Ένδειξη τρέχοντος workspace στο DeskStrip", "Show active workspace in DeskStrip"),
                dockCfg.ShowWorkspaceLabel, (c, v) => c.ShowWorkspaceLabel = v);
            var sizeLabel = new Label { AutoSize = true, ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody, Margin = new Padding(0, 6, 0, 2) };
            void ShowSize(int v) => sizeLabel.Text = Ld($"Μέγεθος εικονιδίων: {v}px", $"Icon size: {v}px");
            ShowSize(dockCfg.IconSize);
            deskStripCard.Controls.Add(sizeLabel);
            var sizeSlider = new FlatSlider { Minimum = 28, Maximum = 72, Value = Math.Clamp(dockCfg.IconSize, 28, 72), Width = 300, Height = 28, Margin = new Padding(0, 0, 0, 10) };
            var iconSizeTimer = new System.Windows.Forms.Timer { Interval = 140 };
            int appliedSize = sizeSlider.Value, pendingSize = appliedSize;
            void ApplyIconSize()
            {
                iconSizeTimer.Stop();
                if (appliedSize == pendingSize) return;
                appliedSize = pendingSize;
                DeskStripHostEngine.Instance.UpdateSettings(c => c.IconSize = appliedSize);
            }
            iconSizeTimer.Tick += (_, _) => ApplyIconSize();
            sizeSlider.ValueChanged += (_, _) =>
            {
                pendingSize = sizeSlider.Value;
                ShowSize(pendingSize);
                iconSizeTimer.Stop();
                iconSizeTimer.Start();
            };
            panel.Disposed += (_, _) => { ApplyIconSize(); iconSizeTimer.Dispose(); };
            deskStripCard.Controls.Add(sizeSlider);
            var fontRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
            fontRow.Controls.Add(new Label
            {
                AutoSize = true, Text = Ld("Μέγεθος τίτλων dock:", "Dock label size:"),
                ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 12, 0)
            });
            var fontPresets = new[] { 85, 100, 110, 125, 150 };
            var fontLabels = fontPresets.Select(n => n + "%").ToArray();
            var dockFontScale = new FlatComboBox { Width = 142 };
            int fontIndex = Array.IndexOf(fontPresets, dockCfg.LabelFontScalePercent);
            dockFontScale.SetItems(fontLabels, fontLabels[fontIndex < 0 ? 1 : fontIndex]);
            dockFontScale.SelectedIndexChanged += (_, _) =>
                DeskStripHostEngine.Instance.UpdateSettings(c => c.LabelFontScalePercent = fontPresets[Math.Max(0, dockFontScale.SelectedIndex)]);
            fontRow.Controls.Add(dockFontScale);
            deskStripCard.Controls.Add(fontRow);

            var pinnedCount = new Label { Name = "deskstrip-pinned-count", AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody };
            deskStripCard.Controls.Add(pinnedCount);
            var pinnedList = new FlowLayoutPanel { Name = "deskstrip-pinned-list", AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            deskStripCard.Controls.Add(pinnedList);
            bool fittingPins = false;
            void FitPinnedRows()
            {
                if (fittingPins || deskStripCard.IsDisposed || pinnedList.IsDisposed) return;
                fittingPins = true;
                try
                {
                    int available = Math.Max(1, deskStripCard.ClientSize.Width - deskStripCard.Padding.Horizontal - pinnedList.Margin.Horizontal);
                    pinnedList.Width = available;
                    foreach (Panel row in pinnedList.Controls.OfType<Panel>())
                    {
                        row.Width = Math.Max(1, available - row.Margin.Horizontal);
                        if (row.Controls.Find("deskstrip-pin-remove",false).FirstOrDefault() is Button remove &&
                            row.Controls.Find("deskstrip-pin-name",false).FirstOrDefault() is Label label)
                        {
                            int pad = row.LogicalToDeviceUnits(8);
                            remove.Width = row.LogicalToDeviceUnits(34);
                            remove.Height = row.LogicalToDeviceUnits(28);
                            remove.Location = new Point(Math.Max(pad,row.ClientSize.Width-remove.Width-pad),(row.Height-remove.Height)/2);
                            label.Bounds = new Rectangle(pad,0,Math.Max(1,remove.Left-2*pad),row.Height);
                        }
                    }
                }
                finally { fittingPins = false; }
            }
            deskStripCard.ClientSizeChanged += (_,_) => FitPinnedRows();

            // Ίδια διόρθωση flicker με RefreshActiveList/RefreshActiveContainers: skip το rebuild
            // όταν η λίστα δεν άλλαξε — πέρα από το flicker, γλιτώνει και το άσκοπο save/restore
            // scroll σε κάθε tick.
            string? lastPinnedSignature = null;
            void RefreshPinnedApps()
            {
                var pinned = DeskStripHostEngine.Instance.GetPinnedApps();
                string signature = string.Join("|", pinned);
                if (signature == lastPinnedSignature) return;
                lastPinnedSignature = signature;
                pinnedCount.Text = Ld($"Καρφιτσωμένες εφαρμογές · {pinned.Count}", $"Pinned applications · {pinned.Count}");

                // Bug fix: αυτή η συνάρτηση καλείται κάθε 2 δευτερόλεπτα από timer (βλ.
                // deskStripRefreshTimer παρακάτω) ενώ ο χρήστης μπορεί να έχει ήδη κυλήσει
                // ΠΟΛΥ πιο κάτω στη σελίδα (π.χ. στο "Φόντο οθόνης κλειδώματος"). Το
                // Controls.Clear()+rebuild ενός FlowLayoutPanel μέσα σε ένα AutoScroll container
                // επαναφέρει σιωπηλά τη θέση κύλισης — αναφέρθηκε ως "autoscrolling πίσω στα
                // DeskSounds". Λύση: αποθήκευση/επαναφορά της θέσης κύλισης της ΣΕΛΙΔΑΣ γύρω από
                // την ανακατασκευή (το AutoScrollPosition GET επιστρέφει αρνητικές τιμές, το SET
                // περιμένει θετικές — WinForms ιδιαιτερότητα).
                var savedScroll = panel.AutoScrollPosition;
                pinnedList.SuspendLayout();
                DisposeChildren(pinnedList);
                if (pinned.Count == 0)
                {
                    pinnedList.Controls.Add(new Label { AutoSize = true, Text = LocalizationManager.T("Common.NoPinnedApps"), ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody });
                }
                int pinIndex = 0;
                foreach (var appPath in pinned)
                {
                    string appName = Path.GetFileNameWithoutExtension(appPath);
                    var row = new Panel { Width = 500, Height = pinnedList.LogicalToDeviceUnits(42), BackColor = UiTheme.Surface, Margin = new Padding(0, 0, 0, 6) };
                    row.Controls.Add(new Label { Name = "deskstrip-pin-name", Text = (++pinIndex).ToString() + ".  " + appName,
                        ForeColor = UiTheme.TextPrimary, Font = UiTheme.FontBody, AutoSize = false, AutoEllipsis = true,
                        TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AccessibleDescription = appPath });
                    var removeBtn = new HoverButton { Name = "deskstrip-pin-remove", Text = "✕", Width = 36, Height = 28,
                        FlatStyle = FlatStyle.Flat, ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.SurfaceHover, Cursor = Cursors.Hand,
                        AccessibleName = Ld("Ξεκαρφίτσωμα ", "Unpin ") + appName, AccessibleDescription = appPath, TabStop = true };
                    removeBtn.FlatAppearance.BorderSize = 1;
                    removeBtn.FlatAppearance.BorderColor = UiTheme.Border;
                    string capturedPath = appPath;
                    removeBtn.Click += (_, _) => { DeskStripHostEngine.Instance.UnpinApp(capturedPath); RefreshPinnedApps(); };
                    row.Controls.Add(removeBtn);
                    pinnedList.Controls.Add(row);
                }
                FitPinnedRows();
                ApplySkinColors(pinnedList);
                pinnedList.ResumeLayout();
                FitPinnedRows();
                panel.AutoScrollPosition = new Point(-savedScroll.X, -savedScroll.Y);
            }

            deskStripToggle.CheckedChanged += (_, _) =>
            {
                if (deskStripToggle.Checked) DeskStripHostEngine.Instance.Enable(); else DeskStripHostEngine.Instance.Disable();
                RefreshPinnedApps();
            };

            AddButtonGrid(deskStripCard, (LocalizationManager.T("Personalization.PinApp"), (_, _) =>
            {
                using var dlg = new OpenFileDialog { Filter = LocalizationManager.T("Filter.Apps"), Title = LocalizationManager.T("Personalization.PinApp") };
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    DeskStripHostEngine.Instance.PinApp(dlg.FileName);
                    deskStripToggle.Checked = true;
                    RefreshPinnedApps();
                }
            }));

            RefreshPinnedApps();
            var deskStripRefreshTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            deskStripRefreshTimer.Tick += (_, _) => RefreshPinnedApps();
            RunWhilePageVisible(panel, deskStripRefreshTimer);
            panel.Disposed += (_, _) => deskStripRefreshTimer.Dispose();


            BuildDesktopMaterialCard(panel, DesktopSurface.DeskStrip);
            var toolbar = AddCardSection(panel, StudioText("Desktop toolbar", "Γραμμή εργαλείων επιφάνειας"));
            var toolbarSettings = AppSettings.Load();
            toolbar.Controls.Add(SettingsView.Checkbox(StudioText("Show toolbar", "Εμφάνιση γραμμής εργαλείων"), toolbarSettings.DesktopToolbarEnabled,
                enabled => { var settings = AppSettings.Load(); settings.DesktopToolbarEnabled = enabled; settings.Save(); DesktopToolbar.RefreshSettings(); }));
            toolbar.Controls.Add(SettingsView.Checkbox(StudioText("Toolbar on every monitor", "Γραμμή εργαλείων σε κάθε οθόνη"), toolbarSettings.DesktopToolbarAllMonitors,
                enabled => { var settings = AppSettings.Load(); settings.DesktopToolbarAllMonitors = enabled; settings.Save(); DesktopToolbar.RefreshSettings(); }));
            toolbar.Controls.Add(SettingsView.Checkbox(StudioText("Use the Opsis taskbar and Start menu", "Χρήση γραμμής εργασιών και Έναρξης Opsis"),
                toolbarSettings.ReplaceWindowsTaskbar,
                enabled => ShellAuthorityManager.SetReplacementPreference(enabled)));
            toolbar.Controls.Add(StudioButton(StudioText("App launcher · Ctrl+Alt+Shift+K", "Εκκινητής · Ctrl+Alt+Shift+K"), DesktopLauncher.Open, 265));
            SetPage("Personalization.SectionDeskStrip", panel);
        }

        // 2.6.0: DeskContainers (and the double-click "hide desktop icons") have their own page; DeskZones keeps only the window zones.
        private void ShowDeskContainers()
        {
            _currentPageKey = "DeskContainers";
            if (_windowSkin.HasContainerWorkspace() && MotionDesk.Containers.ContainerHost.Current is { } host)
            {
                ShowContainerWorkspace(host);
                return;
            }
            var panel = CreatePagePanel();
            FillClassicContainersPage(panel);
            SetPage("DeskZones.SectionContainers", panel);
        }

        private void FillClassicContainersPage(Control panel, bool includeContainerPicker = true)
        {
            // Ξεχωριστή, δεύτερη λειτουργία στην ίδια σελίδα: DeskContainers — η "πραγματική"
            // έννοια των Fences (ομαδοποίηση αρχείων/φακέλων/συντομεύσεων, όχι παραθύρων).
            AddSection(panel, LocalizationManager.T("DeskZones.SectionContainers"));
            AddText(panel, LocalizationManager.T("DeskZones.ContainersIntro"));

            // Ζητήθηκε ρητά: ο μηχανισμός "διπλό-κλικ σε κενό σημείο της επιφάνειας εργασίας
            // κρύβει/επαναφέρει τα εικονίδια" (DesktopIconVisibilityEngine) υπήρχε ήδη πλήρως
            // λειτουργικός αλλά ήταν πάντα ενεργός χωρίς καμία ρύθμιση ορατή στο χρήστη. Τώρα
            // μπορεί να απενεργοποιηθεί από εδώ (ενεργοποιείται/απενεργοποιείται ζωντανά, χωρίς
            // restart της εφαρμογής).
            // Επιλογή εικονιδίων που ΜΕΝΟΥΝ όταν το διπλό κλικ κρύβει την επιφάνεια εργασίας.
            string LdKeep(string el, string en) => LocalizationManager.CurrentLanguage == "el" ? el : en;
            var keepIconsBtn = new HoverButton { Name = "containers-keep-icons", Text = LdKeep("Εικονίδια που μένουν ορατά…", "Icons that stay visible…"), Width = 260, Height = 32, Margin = new Padding(0, 0, 0, 10), FlatStyle = FlatStyle.Flat, ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.SurfaceHover, Cursor = Cursors.Hand };
            keepIconsBtn.FlatAppearance.BorderSize = 1;
            keepIconsBtn.FlatAppearance.BorderColor = UiTheme.Border;
            FitStandaloneActionCaption(keepIconsBtn);
            keepIconsBtn.Click += (_, _) => ShowKeepIconsDialog();
            var quickHideCheck = new FlatToggle { Name = "containers-quick-hide", RowWidth = 700, Text = LocalizationManager.T("DeskZones.QuickHideDoubleClick"), Checked = AppSettings.Load().QuickHideDoubleClickEnabled, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 0, 0, 10) };
            keepIconsBtn.AccessibleDescription = StudioText("Enable double-click desktop icon hiding to choose exceptions.", "Ενεργοποιήστε την απόκρυψη εικονιδίων με διπλό κλικ για να ορίσετε εξαιρέσεις.");
            keepIconsBtn.Enabled = quickHideCheck.Checked;
            quickHideCheck.CheckedChanged += (_, _) =>
            {
                keepIconsBtn.Enabled = quickHideCheck.Checked;
                var a = AppSettings.Load(); a.QuickHideDoubleClickEnabled = quickHideCheck.Checked; a.Save();
                try { MotionDesk.Widgets.DesktopIconVisibilityEngine.Instance.ReconcileSession(); }
                catch (Exception ex)
                {
                    RotatingLogger.Write("Quick Hide settings reconciliation: " + ex.Message);
                    MessageBox.Show(this, StudioText("The preference was saved, but the live Quick Hide hook could not be reconciled. Restart Opsis before trying again.", "Η προτίμηση αποθηκεύτηκε, αλλά δεν ήταν δυνατή η αλλαγή του ενεργού μηχανισμού Quick Hide. Επανεκκινήστε το Opsis πριν δοκιμάσετε ξανά."),
                        "OPSIS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            if (includeContainerPicker && MotionDesk.Containers.ContainerHost.Current is { } pickerHost)
                BuildContainerPicker(panel, pickerHost);
            panel.Controls.Add(quickHideCheck);
            panel.Controls.Add(keepIconsBtn);
            AddText(panel, LdKeep("Τα επιλεγμένα εικονίδια παραμένουν ορατά κατά την απόκρυψη της επιφάνειας εργασίας.", "Selected icons stay visible when desktop icons are hidden."));
            AddSection(panel, LdKeep("Προσωρινή εμφάνιση containers", "Container preview"));
            AddText(panel, LdKeep("Ctrl+Alt+Shift+Space για εμφάνιση πάνω από τα παράθυρα. Esc για κλείσιμο.", "Ctrl+Alt+Shift+Space to show containers above windows. Esc closes the preview."));
            panel.Controls.Add(SettingsView.Checkbox(LdKeep("Σκούρο φόντο στην προεπισκόπηση", "Dim background during preview"),
                AppSettings.Load().ContainerPeekDim, enabled => { var settings = AppSettings.Load(); settings.ContainerPeekDim = enabled; settings.Save(); }));

            // DeskContainers engine: only its on/off control lives here; every other DeskContainers setting is in the three-bars menu of a container.
            BuildDesktopMaterialCard(panel, DesktopSurface.Containers);
            BuildContainersSettings(panel, false);
        }

        // Theme page: the base theme (Follow Windows / Light / Dark / Midnight / Forest / Dawn / High contrast), applied live. The app has no "Glass" theme any more (decision 2026-11-18);
        // the GPU glass of widgets, DeskStrip and containers is separate (Settings -> Appearance -> Advanced).
        private void ShowTheme()
        {
            _currentPageKey = "Theme";
            var panel = CreatePagePanel();
            AddShellPickerCard(panel);
            var card = AddCardSection(panel, OpsisStrings.T("ui.theme.title"));
            var selected = AppSettings.Peek().ThemeMode;
            AddText(card, StudioText("Current theme: ", "Τρέχον θέμα: ") +
                (OpsisThemeCatalog.Find(selected)?.Name ?? LocalizationManager.T("Settings.ThemeFollow")));
            BuildUnifiedThemeChoices(card);
            BuildThemePaletteReadout(card);
            AddText(card, StudioText("Apply a coordinated glass appearance to desktop widgets, DeskStrip and containers. Individual material settings remain available in their respective pages.",
                "Εφάρμοσε ενιαία εμφάνιση glass σε widgets, DeskStrip και containers. Οι επιμέρους ρυθμίσεις υλικών παραμένουν στις αντίστοιχες καρτέλες."));
            var signature = AddButton(card, StudioText("Apply Signature Glass to desktop", "Signature Glass στην επιφάνεια"), (_, _) =>
            {
                if (MessageBox.Show(this, StudioText("Replace current widget, DeskStrip and container material settings with Signature Glass?",
                    "Να αντικατασταθούν οι τρέχουσες ρυθμίσεις υλικών των widgets, DeskStrip και containers με Signature Glass;"),
                    "Signature Glass", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                    DesktopMaterials.ApplySignature();
            });
            signature.AccessibleDescription = StudioText("Changes the shared desktop material settings after confirmation.",
                "Αλλάζει τις κοινές ρυθμίσεις υλικών της επιφάνειας εργασίας μετά από επιβεβαίωση.");
            BuildWindowLayoutSelector(card);
            BuildThemeDiagnostics(panel);
            _pageTitle.Text = OpsisStrings.T("ui.theme.title");
            Flicker.BatchRedraw(_content, () => SetPageCore(panel));
        }

        private sealed record PaletteCommand(string Id, string Label)
        {
            public override string ToString() => Label;
        }

        private void ShowCommandPalette(string initial = "")
        {
            var paletteArea = Screen.FromControl(this).WorkingArea;
            bool compactPalette = paletteArea.Width < 1100 || paletteArea.Height < 800;
            using var dialog = new MotionDesk.UI.AppDialog
            {
                Text = LocalizationManager.T("Command.PaletteTitle"),
                StartPosition = FormStartPosition.CenterParent,
                Size = compactPalette ? new Size(480, 350) : new Size(640, 470),
                Padding = compactPalette ? new Padding(10, 8, 10, 8) : new Padding(18, 16, 18, 16),
                BackColor = UiTheme.PageBackground,
                ForeColor = UiTheme.TextPrimary,
                FormBorderStyle = FormBorderStyle.Sizable,
                MinimumSize = new Size(360, 280),
                MaximizeBox = false,
                MinimizeBox = false
            };
            dialog.HandleCreated += (_, _) => { int d = UiTheme.Background.GetBrightness() < 0.5f ? 1 : 0; try { DwmSetWindowAttribute(dialog.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref d, sizeof(int)); } catch (DllNotFoundException) { } };
            dialog.HandleCreated += (_, _) => GlassBlur.ApplyWindowDropShadow(dialog.Handle);

            var box = new TextBox
            {
                Dock = DockStyle.Top,
                Font = new Font("Segoe UI", compactPalette ? 11 : 14),
                PlaceholderText = LocalizationManager.T("Command.PalettePlaceholder"),
                BackColor = UiTheme.Surface,
                ForeColor = UiTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            var list = new ListBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", compactPalette ? 9.5f : 11),
                BackColor = UiTheme.PageBackground,
                ForeColor = UiTheme.TextPrimary,
                BorderStyle = BorderStyle.None,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = compactPalette ? 24 : 30
            };
            list.DrawItem += (_, e) =>
            {
                if (e.Index < 0) return;
                bool selected = (e.State & DrawItemState.Selected) != 0;
                using var bg = new SolidBrush(selected ? UiTheme.SurfaceHover : UiTheme.PageBackground);
                e.Graphics.FillRectangle(bg, e.Bounds);
                using var textBrush = new SolidBrush(selected ? UiTheme.AccentCyan : UiTheme.TextPrimary);
                e.Graphics.DrawString(list.Items[e.Index].ToString(), e.Font!, textBrush, e.Bounds.X + 10, e.Bounds.Y + 5);
            };

            // ΔΙΟΡΘΩΣΗ REQ-008: οι εντολές ΗΤΑΝ ταυτόχρονα το εμφανιζόμενο κείμενο ΚΑΙ το κλειδί
            // αντιστοίχισης στο switch — πάντα αγγλικά, ανεξάρτητα από την επιλεγμένη γλώσσα.
            // Τώρα κάθε εντολή έχει ξεχωριστό σταθερό "id" (για το switch) από το μεταφρασμένο
            // label που βλέπει ο χρήστης (για εμφάνιση/αναζήτηση).
            string profileFmt = LocalizationManager.T("Dashboard.ProfileButtonFormat");
            var commandDefs = new (string Id, string Label)[]
            {
                ("Dashboard", LocalizationManager.T("Nav.Dashboard")),
                ("WidgetGallery", LocalizationManager.T("Command.WidgetGallery")),
                ("DeskZones", LocalizationManager.T("Nav.DeskZones")),
                ("DeskContainers", LocalizationManager.T("DeskZones.SectionContainers")),
                ("DeskStrip", LocalizationManager.T("Personalization.SectionDeskStrip")),
                ("WallpaperStudio", LocalizationManager.T("Nav.Wallpaper")),
                ("DeskMusicVisualizer", "Desk Music Visualizer"),
                ("Profiles", LocalizationManager.T("Nav.Profiles")),
                ("Performance", LocalizationManager.T("Nav.Performance")),
                ("Automation", LocalizationManager.T("Nav.Automation")),
                ("Personalization", LocalizationManager.T("Nav.Personalization")),
                ("Settings", LocalizationManager.T("Nav.Settings")),
                ("About", LocalizationManager.T("Nav.About")),
                ("AudioEnhancement", LocalizationManager.T("Nav.AudioEnhancement")),
                ("EnableWallpaper", LocalizationManager.T("Dashboard.QuickEnableWallpaper")),
                ("DisableWallpaper", LocalizationManager.T("Command.DisableWallpaper")),
                ("WorkProfile", string.Format(profileFmt, "Work")),
                ("GamingProfile", string.Format(profileFmt, "Gaming")),
                ("FocusProfile", string.Format(profileFmt, "Focus")),
                ("OpsisTaskbarDesigner", StudioText("Taskbar Visual Designer", "Οπτικός σχεδιαστής Taskbar")),
                ("OpsisExplorerStudio", StudioText("Explorer Studio", "Στούντιο Explorer")),
                ("OpsisStartStudio", StudioText("Start Studio", "Στούντιο Έναρξης")),
                ("OpsisScreensaverStudio", StudioText("Screensaver Studio", "Στούντιο προφύλαξης οθόνης")),
                ("OpsisEcosystem", StudioText("Unified Opsis Mod and Plugin Gallery", "Κοινή Gallery mods και plugins")),
            };
            // Οι σελίδες των plugin (π.χ. News Crawler) εμφανίζονται κι εδώ.
            var commandList = commandDefs.ToList();
            foreach (var pluginPage in Services.PluginHost.Instance.GetNavigationItems())
                commandList.Add(("plugin:" + pluginPage.Key, Services.PluginHost.TitleOf(pluginPage)));
            // Command Palette 2.0: all implemented core modules are searchable
            // alongside plugin page commands; planned modules are not advertised
            // as executable, and Gallery metadata never executes third-party code.
            foreach (var module in OpsisModCore.Catalog.Where(x => x.HasNativeImplementation))
                commandList.Add(("feature:" + module.Id, "Opsis · " + module.Label));
            var galleryCommands = new Dictionary<string, OpsisEcosystemGallery.Item>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var asset in OpsisEcosystemGallery.Discover().Take(150))
                {
                    var id = "gallery:" + asset.PluginId + ":" + asset.Id;
                    galleryCommands.TryAdd(id, asset);
                    commandList.Add((id, "Gallery · " + asset.Title + " (" + asset.Category + ")"));
                }
            }
            catch (Exception ex) { RotatingLogger.Write("Command Gallery indexing: " + ex.Message); }
            // v2.0.0 (t35, "Start Menu replacement" σε ασφαλή μορφή): το Ctrl+K γίνεται και app
            // launcher — ΧΩΡΙΣ να πειράζει το πραγματικό Start. Πρώτα οι καρφιτσωμένες της taskbar,
            // μετά οι συντομεύσεις του Start Menu· Enter τις εκκινεί (όπως ένα διπλό-κλικ σε .lnk).
            var appByLabel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using var paletteScan = new System.Threading.CancellationTokenSource();
            var paletteToken = paletteScan.Token;
            dialog.FormClosing += (_, _) => paletteScan.Cancel();
            var appScanStatus = new Label { Dock=DockStyle.Bottom, Height=26,
                AutoEllipsis=true, Text=StudioText("Loading application shortcuts…","Φόρτωση συντομεύσεων εφαρμογών…"),
                AccessibleName=StudioText("Application scan status","Κατάσταση σάρωσης εφαρμογών") };
            // Roadmap #62/#63: display the actual keyboard shortcut and keep an
            // editable, bounded LOCAL recent-command list (no filenames/arguments).
            var shortcutHints = new Dictionary<string, string>
            {
                ["Dashboard"] = "Ctrl+1", ["WidgetGallery"] = "Ctrl+2",
                ["DeskZones"] = "Ctrl+3", ["WallpaperStudio"] = "Ctrl+4",
                ["Performance"] = "Ctrl+5", ["Settings"] = "Ctrl+6",
                ["Profiles"] = "Ctrl+7", ["Automation"] = "Ctrl+8",
                ["About"] = "Ctrl+9", ["Personalization"] = "Ctrl+0"
            };
            var displayCommands = commandList.Select(c => new PaletteCommand(c.Id,
                c.Label + "    ·    " + (shortcutHints.TryGetValue(c.Id, out string? hint) ? hint :
                    StudioText("Enter (palette)", "Enter (παλέτα)")))).ToArray();
            var recentIds = CommandHistoryStore.RecentIds();
            PaletteCommand[] OrderCommands()
            {
                var ranks = recentIds.Select((id, rank) => (id, rank))
                    .ToDictionary(item => item.id, item => item.rank, StringComparer.OrdinalIgnoreCase);
                return displayCommands.OrderBy(command => ranks.GetValueOrDefault(command.Id, int.MaxValue)).ToArray();
            }
            var orderedCommands = OrderCommands();
            list.Items.AddRange(orderedCommands);
            if (list.Items.Count > 0) list.SelectedIndex = 0;

            var historyMenu = new ContextMenuStrip();
            var removeHistory = new ToolStripMenuItem(StudioText("Remove command from history", "Αφαίρεση εντολής από το ιστορικό"));
            var clearHistory = new ToolStripMenuItem(StudioText("Clear command history", "Εκκαθάριση ιστορικού εντολών"));
            historyMenu.Items.Add(removeHistory);
            historyMenu.Items.Add(clearHistory);
            OpsisTrayMenu.Attach(historyMenu);
            historyMenu.Opening += (_, args) =>
            {
                removeHistory.Enabled = list.SelectedItem is PaletteCommand command && recentIds.Contains(command.Id, StringComparer.OrdinalIgnoreCase);
                clearHistory.Enabled = recentIds.Count > 0;
                args.Cancel = !clearHistory.Enabled;
            };
            void RefreshHistory(Action change)
            {
                try { change(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    MessageBox.Show(dialog, StudioText("Command history could not be updated.", "Το ιστορικό εντολών δεν ενημερώθηκε."), "OPSIS");
                    return;
                }
                recentIds = CommandHistoryStore.RecentIds();
                orderedCommands = OrderCommands();
                list.Items.Clear(); list.Items.AddRange(orderedCommands.Where(c => PageSearch.Matches(c.Label, box.Text)).ToArray());
                if (list.Items.Count > 0) list.SelectedIndex = 0;
            }
            removeHistory.Click += (_, _) =>
            {
                if (list.SelectedItem is PaletteCommand command) RefreshHistory(() => CommandHistoryStore.Remove(command.Id));
            };
            clearHistory.Click += (_, _) => RefreshHistory(CommandHistoryStore.Clear);
            list.ContextMenuStrip = historyMenu;
            dialog.FormClosed += (_, _) => historyMenu.Dispose();

            void Execute()
            {
                if (list.SelectedItem is not PaletteCommand command) return;
                string id = command.Id;
                try { CommandHistoryStore.RecordUse(id); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { RotatingLogger.Write("Command history not saved: " + ex.GetType().Name); }
                switch (id) {
                    case "Dashboard": NavigateTo("Dashboard"); break; case "WidgetGallery": NavigateTo("Widgets"); break; case "DeskZones": NavigateTo("DeskZones"); break; case "DeskContainers": NavigateTo("DeskContainers"); break; case "DeskStrip": NavigateTo("DeskStrip"); break;
                    case "DeskMusicVisualizer": NavigateTo("DeskMusicVisualizer"); break;
                    case "WallpaperStudio": NavigateTo("Wallpaper"); break; case "Profiles": NavigateTo("Profiles"); break;
                    case "Performance": NavigateTo("Performance"); break; case "Automation": NavigateTo("Automation"); break;
                    case "Personalization": NavigateTo("Personalization"); break; case "Settings": NavigateTo("Settings"); break;
                    case "About": NavigateTo("About"); break;
                    case "AudioEnhancement": NavigateTo("AudioEnhancement"); break;
                    case "OpsisTaskbarDesigner":
                        using (var form = new OpsisTaskbarDesignerForm()) form.ShowDialog(this);
                        break;
                    case "OpsisExplorerStudio":
                        using (var form = new OpsisExplorerStudioForm()) form.ShowDialog(this);
                        break;
                    case "OpsisStartStudio":
                        using (var form = new StartStudioForm()) form.ShowDialog(this);
                        break;
                    case "OpsisScreensaverStudio":
                        using (var form = new OpsisScreensaverSettingsForm()) form.ShowDialog(this);
                        break;
                    case "OpsisEcosystem": NavigatePersonalizationSection("ecosystem"); break;
                    case string featureId when featureId.StartsWith("feature:", StringComparison.Ordinal):
                        OpenCatalogFeature(featureId["feature:".Length..]); break;
                    case string galleryId when galleryId.StartsWith("gallery:", StringComparison.Ordinal):
                        if (galleryCommands.TryGetValue(galleryId, out var asset))
                        {
                            try
                            {
                                if (asset.Type.Equals("widget", StringComparison.OrdinalIgnoreCase))
                                    new OpsisCustomWidgetWindow(OpsisEcosystemGallery.ReadWidgetContribution(asset)).Show(this);
                                else if (asset.Type.Equals("wallpaper", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (MessageBox.Show(this, StudioText("Apply this plugin wallpaper?", "Εφαρμογή αυτού του wallpaper;"),
                                        "Opsis Gallery", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                                        OpsisEcosystemGallery.ApplyStaticWallpaper(asset);
                                }
                                else if (asset.Type.Equals("theme", StringComparison.OrdinalIgnoreCase))
                                {
                                    var reviewed = OpsisEcosystemGallery.ReviewThemeContribution(asset);
                                    var settings = OpsisThemeBundle.ReadReviewedSettings(reviewed);
                                    if (ShowReviewedTheme(settings.Appearance, settings.Scene, reviewed.Sha256, true))
                                        OpsisThemeBundle.ImportReviewed(reviewed);
                                }
                                else if (asset.Type is "icon-pack" or "cursor-pack")
                                    ApplyShellPackWithConfirmation(OpsisEcosystemGallery.ResolveShellPack(asset), asset.Type == "cursor-pack");
                                else NavigateTo("Personalization");
                            }
                            catch (Exception ex)
                            {
                                RotatingLogger.Write("Gallery command failed: " + ex.Message);
                                MessageBox.Show(this, ex.Message, "Opsis Gallery", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            }
                        }
                        break;
                    case string pluginId when pluginId.StartsWith("plugin:", StringComparison.Ordinal): NavigateTo(pluginId); break;
                    case string appId when appId.StartsWith("app:", StringComparison.Ordinal):
                        if (appByLabel.TryGetValue(appId[4..], out var appPath) && MotionDesk.Services.SafeLaunch.IsAllowed(appPath))
                            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(appPath) { UseShellExecute = true }); } catch (Exception) { }
                        break;
                    case "EnableWallpaper": WallpaperHostEngine.Instance.Enable(); break;
                    case "DisableWallpaper": WallpaperHostEngine.Instance.Disable(); break; case "WorkProfile": LoadProfileFromQuickButton("Work"); break;
                    case "GamingProfile": LoadProfileFromQuickButton("Gaming"); break; case "FocusProfile": LoadProfileFromQuickButton("Focus"); break;
                }
                dialog.Close();
            }
            void RenderPaletteResults()
            {
                var selected=(list.SelectedItem as PaletteCommand)?.Id;
                list.BeginUpdate();
                try
                {
                    list.Items.Clear();
                    list.Items.AddRange(orderedCommands.Where(c => PageSearch.Matches(c.Label, box.Text)).ToArray());
                    int index=Array.FindIndex(list.Items.Cast<PaletteCommand>().ToArray(),
                        c=>string.Equals(c.Id,selected,StringComparison.OrdinalIgnoreCase));
                    if(list.Items.Count>0)list.SelectedIndex=Math.Max(0,index);
                }
                finally { list.EndUpdate(); }
            }
            box.TextChanged += (_, _) => RenderPaletteResults();
            dialog.Shown += async (_,_) =>
            {
                var reserved=commandList.Select(c=>c.Label).ToArray();
                try
                {
                    var scanned=await Task.Run(() =>
                    {
                        paletteToken.ThrowIfCancellationRequested();
                        var pinned=TaskbarPinsReader.GetPinnedAppPaths();
                        var installed=StartStudioPreferences.ScanShortcuts(paletteToken);
                        paletteToken.ThrowIfCancellationRequested();
                        return StartStudioPreferences.PaletteApps(pinned,installed.Select(s=>s.Path),reserved);
                    },paletteToken);
                    if(paletteToken.IsCancellationRequested||dialog.IsDisposed||dialog.Disposing)return;
                    appByLabel=scanned;
                    displayCommands=displayCommands.Concat(scanned.Keys.Select(name=>new PaletteCommand("app:"+name,
                        name+"    ·    "+StudioText("Enter (palette)","Enter (παλέτα)")))).ToArray();
                    orderedCommands=OrderCommands();
                    RenderPaletteResults();
                    appScanStatus.Text=StudioText("Application shortcuts: ","Συντομεύσεις εφαρμογών: ")+scanned.Count;
                }
                catch(OperationCanceledException) when(paletteToken.IsCancellationRequested) { }
                catch(Exception ex)
                {
                    RotatingLogger.Write("Palette shortcut scan: "+ex.GetType().Name);
                    if(!paletteToken.IsCancellationRequested&&!dialog.IsDisposed&&!dialog.Disposing)
                        appScanStatus.Text=StudioText("Application scan unavailable; commands remain usable.","Η σάρωση εφαρμογών δεν είναι διαθέσιμη. Οι εντολές λειτουργούν.");
                }
            };
            list.DoubleClick += (_, _) => Execute();
            list.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Execute(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; dialog.Close(); }
            };
            box.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter) { Execute(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Down && list.Items.Count > 0) { list.SelectedIndex = Math.Min(list.SelectedIndex + 1, list.Items.Count - 1); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Up && list.Items.Count > 0) { list.SelectedIndex = Math.Max(list.SelectedIndex - 1, 0); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) dialog.Close();
            };
            dialog.Controls.Add(list); dialog.Controls.Add(appScanStatus); dialog.Controls.Add(box);
            box.Text = initial;
            box.Focus();
            dialog.ShowDialog(this);
        }

        // 2.6.0: Profiles and Automation are ONE page now (a profile is what an automation rule switches to, e.g. "Gaming Mode: steam -> Gaming").
        // The old "Profiles" key stays as an alias so palette entries and links keep working.
        private void ShowProfiles() => NavigateTo("Automation");

        private void BuildProfilesSection(Control panel)
        {
            AddText(panel, LocalizationManager.T("Profiles.Intro"));
            AddText(panel, StudioText("Ready profiles: Work uses useful widgets and screen-aware zones; Gaming disables animated wallpaper and removes workspace widgets; Focus keeps a clock and a central zone. Existing profiles are never replaced. Review a profile before applying it.",
                "Έτοιμα προφίλ: Work με χρήσιμα widgets και ζώνες ανά οθόνη· Gaming χωρίς κινούμενο φόντο και widgets χώρου εργασίας· Focus με ρολόι και κεντρική ζώνη. Τα υπάρχοντα προφίλ δεν αντικαθίστανται. Έλεγξε το προφίλ πριν το εφαρμόσεις."));
            var list = new ListBox { Width = 440, Height = 180, Font = new Font("Segoe UI", 10) };
            void Refresh(string? select = null)
            {
                select ??= list.SelectedItem?.ToString();
                list.Items.Clear();
                foreach (var p in WorkspaceProfileService.ListProfiles().Where(p => !p.StartsWith("__opsis", StringComparison.OrdinalIgnoreCase))) list.Items.Add(p);
                if (select != null && list.Items.Contains(select)) list.SelectedItem = select;
                else if (list.Items.Count > 0) list.SelectedIndex = 0;
            }
            var name = new TextBox { Width = 240, Text = "Work", MaxLength = 100, AccessibleName = StudioText("Workspace profile name", "Όνομα προφίλ") };
            var profileInfo = new Label { AutoSize = true, MaximumSize = new Size(620, 0), ForeColor = UiTheme.TextSecondary };
            list.SelectedIndexChanged += (_, _) =>
            {
                if (list.SelectedItem is not string selected) { profileInfo.Text = ""; return; }
                name.Text = selected;
                profileInfo.Text = selected.Equals("Last Session", StringComparison.OrdinalIgnoreCase)
                    ? StudioText("Reserved automatic session. You may load or copy it.", "Δεσμευμένη αυτόματη συνεδρία. Επιτρέπεται φόρτωση ή αντιγραφή.")
                    : StudioText("Saved profile. Load, preview or duplicate without changing the saved original.", "Αποθηκευμένο προφίλ. Φόρτωση, προεπισκόπηση ή αντιγραφή χωρίς αλλαγή του πρωτοτύπου.");
            };
            Refresh(); panel.Controls.Add(list); panel.Controls.Add(name); panel.Controls.Add(profileInfo);
            void ProfileAction(Action action)
            {
                try { action(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "OPSIS", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
            AddIconButtonGrid(panel,
                ("Save", LocalizationManager.T("Profiles.SaveCurrentAsProfile"), (_, _) => ProfileAction(() =>
                {
                    string requested = name.Text.Trim();
                    if (requested.Length == 0) return;
                    bool exists = WorkspaceProfileService.ListProfiles().Contains(requested, StringComparer.OrdinalIgnoreCase);
                    if (exists && MessageBox.Show(this, StudioText("Replace saved profile ", "Αντικατάσταση προφίλ ") + requested + "?", "OPSIS",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    WorkspaceProfileService.SaveReviewed(requested, exists); Refresh(requested);
                })),
                ("Restore", LocalizationManager.T("Profiles.LoadSelected"), (_, _) => { if (list.SelectedItem is string p && ConfirmProfileChanges(p,out var reviewed)) { if (WorkspaceProfileService.LoadReviewed(p,reviewed)) NavigateTo("Dashboard"); else ReportStatus(StudioText("Workspace restore failed.", "Αποτυχία επαναφοράς χώρου εργασίας."), StatusKind.Error); } }),
                ("Preview", StudioText("Preview for 30 seconds", "Προεπισκόπηση 30 δευτερολέπτων"), (_, _) =>
                {
                    if (list.SelectedItem is string p) PreviewProfileWithRollback(p);
                }),
                ("Add", StudioText("Create ready profiles", "Δημιουργία έτοιμων προφίλ"), (_, _) => ProfileAction(() =>
                {
                    int created=WorkspaceProfileService.CreateReadyProfiles(); Refresh();
                    _statusLabel.Text=created==0 ? StudioText("Ready profile names already exist; nothing replaced.", "Τα ονόματα των έτοιμων προφίλ υπάρχουν ήδη· δεν έγινε αντικατάσταση.") :
                        StudioText("Ready profiles created: ", "Δημιουργήθηκαν έτοιμα προφίλ: ")+created;
                })),
                ("Delete", LocalizationManager.T("Profiles.DeleteSelected"), (_, _) => ProfileAction(() =>
                {
                    if (list.SelectedItem is not string p || p.Equals("Last Session", StringComparison.OrdinalIgnoreCase)) return;
                    if (MessageBox.Show(this, StudioText("Delete saved profile ", "Διαγραφή προφίλ ") + p + "?", "OPSIS",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    WorkspaceProfileService.DeleteReviewed(p); Refresh();
                })));
            panel.Controls.Add(StudioButton(StudioText("Duplicate selected profile", "Αντιγραφή επιλεγμένου προφίλ"), () => ProfileAction(() =>
            {
                if (list.SelectedItem is not string source) return;
                string? destination = PromptForText(StudioText("New profile name", "Νέο όνομα προφίλ"), source + " copy");
                if (string.IsNullOrWhiteSpace(destination)) return;
                WorkspaceProfileService.Duplicate(source, destination.Trim()); Refresh(destination.Trim());
            }), width: 235));
            var portability = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
            portability.Controls.Add(StudioButton(StudioText("Export selected profile", "Εξαγωγή προφίλ"), () =>
            {
                if (list.SelectedItem is not string item) return;
                using var dialog = new SaveFileDialog { Filter = "OPSIS profile (*.json)|*.json", FileName = item + ".json" };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { WorkspaceProfileService.ExportPortable(item, dialog.FileName); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "OPSIS", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }, width: 215));
            portability.Controls.Add(StudioButton(StudioText("Import with monitor mapping", "Εισαγωγή με αντιστοίχιση οθονών"), () =>
            {
                using var file = new OpenFileDialog { Filter = "OPSIS profile (*.json)|*.json", Multiselect = false };
                if (file.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var review = WorkspaceProfileService.ReviewPortable(file.FileName);
                    using var mapping = new ProfileMonitorMappingDialog(review);
                    if (mapping.ShowDialog(this) != DialogResult.OK) return;
                    var imported = WorkspaceProfileService.ImportPortableReviewed(file.FileName, mapping.Mapping, review.Digest);
                    Refresh(); list.SelectedItem = imported;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
                { MessageBox.Show(this, ex.Message, "OPSIS", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }, width: 273));
            panel.Controls.Add(portability);
            AddText(panel, StudioText("Presentation monitors and docking", "Οθόνες παρουσίασης και docking"));
            var dock = new CheckBox { AutoSize = true,
                Text = StudioText("Restore external windows when docking monitors reconnect (opt-in)",
                    "Επαναφορά εξωτερικών παραθύρων κατά την επανασύνδεση docking (προαιρετικό)"),
                Checked = AppSettings.Load().RestoreWindowsAfterDocking };
            dock.CheckedChanged += (_,_) => { var a=AppSettings.Load();a.RestoreWindowsAfterDocking=dock.Checked;a.Save(); };
            panel.Controls.Add(dock);
            foreach (var monitor in MonitorTopologyService.Current())
            {
                var saved = AppSettings.Load();
                var chosen = new CheckBox { AutoSize = true,
                    Text = StudioText("Presentation privacy on", "Απόκρυψη ιδιωτικών στοιχείων στην οθόνη") + " " + monitor.DeviceName,
                    Checked = saved.PresentationMonitorIds?.Contains(monitor.Id,StringComparer.OrdinalIgnoreCase) == true };
                chosen.CheckedChanged += (_,_) =>
                {
                    var a=AppSettings.Load();a.PresentationMonitorIds ??= new();
                    a.PresentationMonitorIds.RemoveAll(x=>x.Equals(monitor.Id,StringComparison.OrdinalIgnoreCase));
                    if(chosen.Checked)a.PresentationMonitorIds.Add(monitor.Id);
                    a.Save();WallpaperHostEngine.Instance.RefreshAll();
                };
                panel.Controls.Add(chosen);
            }
            // Which automation rules switch to a profile (so "Gaming Mode" for Steam is visible next to the profiles it uses, plan R.1).
            var ruleLines = AutomationService.Instance.Rules.Select(r => $"{r.Name}:  {r.TriggerProcess}  →  {r.Profile}" + (WorkspaceProfileService.ListProfiles().Contains(r.Profile) ? "" : "  (!)")).ToList();
            if (ruleLines.Count > 0) AddText(panel, string.Join("\n", ruleLines));
        }

        /// <summary>Keep the original workspace in a temporary profile and revert if not confirmed within 30 seconds.</summary>
        private bool ConfirmProfileChanges(string profile,out string? reviewed)
        {
            reviewed=null;
            try
            {
                var review=WorkspaceProfileService.Review(profile);
                using var dialog=WorkspaceProfileReviewDialog.Create(profile,review);
                if(dialog.ShowDialog(this)!=DialogResult.OK)return false;
                reviewed=review.Digest;return true;
            }
            catch (Exception ex)
            {
                ReportStatus(StudioText("Cannot preview profile: ", "Αδυναμία προεπισκόπησης προφίλ: ") + ex.Message, StatusKind.Error);
                return false;
            }
        }

        private void PreviewProfileWithRollback(string profile)
        {
            if (!ConfirmProfileChanges(profile,out var reviewed)) return;
            string backupName = "__opsis-preview-" + Guid.NewGuid().ToString("N");
            bool mayDeleteBackup = false;
            bool backupSaved = false;
            try
            {
                WorkspaceProfileService.Save(backupName);
                backupSaved = true;
                if (!WorkspaceProfileService.LoadReviewed(profile,reviewed))
                {
                    ReportStatus(StudioText("Profile could not be previewed. Recovery copy: ", "Αποτυχία προεπισκόπησης προφίλ. Αντίγραφο ανάκτησης: ")+backupName, StatusKind.Error);
                    return;
                }
                using var prompt = new MotionDesk.UI.AppDialog
                {
                    Text = StudioText("Confirm workspace", "Επιβεβαίωση χώρου εργασίας"),
                    StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(490, 160),
                    FormBorderStyle = FormBorderStyle.FixedDialog,
                    MinimizeBox = false, MaximizeBox = false
                };
                int seconds = 30;
                var note = new Label { Dock = DockStyle.Top, Height = 78, TextAlign = ContentAlignment.MiddleCenter,
                    Text = StudioText("Apply this workspace permanently? Automatically restores in 30 seconds.",
                        "Να διατηρηθεί το προφίλ; Αυτόματη επαναφορά σε 30 δευτερόλεπτα.") };
                var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 55, FlowDirection = FlowDirection.RightToLeft };
                var yes = new Button { Text = StudioText("Keep", "Διατήρηση"), DialogResult = DialogResult.Yes, Width = 120 };
                var no = new Button { Text = StudioText("Restore now", "Επαναφορά τώρα"), DialogResult = DialogResult.No, Width = 150 };
                actions.Controls.Add(no); actions.Controls.Add(yes);
                prompt.Controls.Add(note); prompt.Controls.Add(actions);
                prompt.AcceptButton = yes; prompt.CancelButton = no;
                using var countdown = new System.Windows.Forms.Timer { Interval = 1000 };
                countdown.Tick += (_, _) =>
                {
                    seconds--;
                    note.Text = StudioText($"Keep this workspace? Restoring in {seconds}s.",
                        $"Να διατηρηθεί το προφίλ; Επαναφορά σε {seconds} δευτ.");
                    if (seconds <= 0) { prompt.DialogResult = DialogResult.No; prompt.Close(); }
                };
                countdown.Start();
                bool keep = prompt.ShowDialog(this) == DialogResult.Yes;
                countdown.Stop();
                if (!keep)
                {
                    mayDeleteBackup = WorkspaceProfileService.Load(backupName);
                    if (!mayDeleteBackup)
                        ReportStatus(StudioText($"Automatic recovery failed. Backup profile preserved: {backupName}",
                            $"Η αυτόματη ανάκτηση απέτυχε. Το αντίγραφο διατηρήθηκε: {backupName}"), StatusKind.Error);
                }
                else mayDeleteBackup = true;
            }
            catch (Exception ex)
            {
                RotatingLogger.Write("Profile preview failed: " + ex.GetType().Name);
                mayDeleteBackup = backupSaved && WorkspaceProfileService.Load(backupName);
                if (backupSaved && !mayDeleteBackup)
                    ReportStatus(StudioText($"Recovery backup was retained: {backupName}",
                        $"Το αντίγραφο ανάκτησης διατηρήθηκε: {backupName}"), StatusKind.Error);
            }
            finally { if (mayDeleteBackup) WorkspaceProfileService.Delete(backupName); }
        }

        // Ενοποιημένη καρτέλα: πρώην ξεχωριστά "System Monitor" + "Performance Center" (το
        // δεύτερο ήταν σχεδόν πανομοιότυπο με το πρώτο) -> τώρα ΜΙΑ καρτέλα, με το ίδιο live
        // hardware περιεχόμενο, κάτω από τον τίτλο/εικονίδιο "Απόδοση".
        private void ShowPerformance()
        {
            _currentPageKey = "Performance";
            var panel = CreatePagePanel();
            AddText(panel, LocalizationManager.T("Performance.Intro"));
            string unavailable = StudioText("Unavailable", "Μη διαθέσιμο");
            var cpu = AddMeter(panel, LocalizationManager.T("Performance.CpuLabel"), 0);
            var ram = AddMeter(panel, LocalizationManager.T("Performance.MemoryLabel"), 0);
            cpu.Name = "performance-cpu"; ram.Name = "performance-ram";
            cpu.SetValue(null, unavailable); ram.SetValue(null, unavailable);
            // GPU (φόρτος) — ζητήθηκε ρητά "βελτιώσεις για ram cpu gpu usage": το Performance page
            // έδειχνε μόνο CPU/RAM, ενώ το System Monitor widget έχει ήδη GPU load/temp μέσω
            // GpuMonitorService. Ίδιο μοτίβο "ζέσταμα σε background thread" με το widget (βλ.
            // WidgetEngine.InitializeNativeSystemMonitor) ώστε να ΜΗΝ ξαναεισάγουμε το ίδιο
            // UI-thread hitch που διορθώθηκε εκεί.
            var gpu = AddMeter(panel, LocalizationManager.T("Performance.GpuLabel"), 0);
            gpu.Name = "performance-gpu";
            gpu.SetValue(null, LocalizationManager.T("Performance.GpuLoading"));
            var gpuMonitor = GpuMonitorService.Instance;
            _ = gpuMonitor.GetSnapshot();
            // ΔΙΟΡΘΩΣΗ "όλα τα πλαίσια εδώ να είναι ίδιου μήκους": το SparklineCard είχε Width=500
            // ενώ τα CPU/Μνήμη/GPU (AddMeter) και η κάρτα Ενέργειας (AddCard) είναι όλα 760 -
            // ίδιο πλάτος με τα υπόλοιπα, συνεπές με όλη τη σελίδα.
            var net = new SparklineCard(LocalizationManager.T("Performance.NetworkLabel"), 2, 1024) { Width = 760, Height = 110, Margin = new Padding(0, 0, 0, 10) };
            net.Name = "performance-network";
            net.SetStatus(unavailable);
            panel.Controls.Add(net);
            var procs = new SparklineCard(LocalizationManager.T("Performance.ProcessesLabel"), 1, 400) { Width = 760, Height = 110, Margin = new Padding(0, 0, 0, 10) };
            procs.Name = "performance-processes";
            procs.SetStatus(unavailable);
            panel.Controls.Add(procs);
            var powerCard = AddCard(panel, LocalizationManager.T("Performance.PowerLabel"), unavailable);
            var policyCard = new PerformancePolicyCard();
            policyCard.ShowPolicy(PerformanceGovernor.CapturePolicy());
            panel.Controls.Add(policyCard);
            var globalPerformance = AddCardSection(panel, StudioText("Global performance settings", "Γενικές ρυθμίσεις απόδοσης"));
            globalPerformance.Name = "performance-global-settings";
            AddText(globalPerformance, StudioText("Automatic hardware detection and adaptive quality apply throughout Spectrum. Wallpaper-specific power and pause settings remain in the wallpaper manager.",
                "Η αυτόματη αναγνώριση εξοπλισμού και η προσαρμοστική ποιότητα ισχύουν σε όλο το Spectrum. Οι ειδικές ρυθμίσεις ενέργειας και παύσης φόντου παραμένουν στον διαχειριστή φόντων."));
            globalPerformance.Controls.Add(SettingsView.BuildHardwareProfileRow());
            BuildPerformanceRows(globalPerformance);

            // Fit only these readout cards to the existing scrolling page.
            // Retain a uniform width and reserve the vertical scrollbar gutter.
            void FitReadouts()
            {
                int width = Math.Clamp(panel.ClientSize.Width - panel.Padding.Horizontal -
                    SystemInformation.VerticalScrollBarWidth - 8, 240, 760);
                foreach(var control in new Control[]{cpu,ram,gpu,net,procs,powerCard,policyCard})
                    if(control.Width!=width)control.Width=width;
            }
            panel.ClientSizeChanged += (_,_)=>FitReadouts();

            // 1.7.8: οι κάρτες ιστορικού "CPU & RAM"/"GPU" στο τέλος της σελίδας αφαιρέθηκαν (ζητήθηκε ρητά) - το ποσοστό RAM
            // φαίνεται πλέον μέσα στη γραμμή "Μνήμη" επάνω, τα CPU/GPU στις δικές τους γραμμές.

            // top 5 memory users (refreshed every ~6 s on a background thread)
            AddSection(panel, LocalizationManager.T("Performance.TopMemory"));
            var topLabel = new Label { Text = "…", AutoSize = true, MaximumSize = new Size(740, 0), Font = new Font("Consolas", 10f), ForeColor = UiTheme.TextSecondary, Margin = new Padding(0, 0, 0, 10) };
            panel.Controls.Add(topLabel);
            int topTick = 0; bool topBusy = false;

            // notification when CPU/RAM stay above 90% for a minute (works while the app lives in the tray)
            var alertsCheck = new FlatToggle { RowWidth = 700, Text = LocalizationManager.T("Performance.AlertsEnable"), Checked = AppSettings.Load().UsageAlertsEnabled, BackColor = UiTheme.PageBackground, Margin = new Padding(0, 4, 0, 10) };
            alertsCheck.CheckedChanged += (_, _) => { var a = AppSettings.Load(); a.UsageAlertsEnabled = alertsCheck.Checked; a.Save(); };
            panel.Controls.Add(alertsCheck);

            var timer = new System.Windows.Forms.Timer { Interval = 2000 };
            async Task RefreshTopProcesses()
            {
                topBusy = true;
                try
                {
                    var processes = await Task.Run(() => TopProcessesService.TopByMemory(5));
                    if (panel.IsDisposed || topLabel.IsDisposed) return;
                    string text = string.Join("\n", processes.Select((entry, index) =>
                        $"{index + 1}. {entry.Name,-28} {(entry.Mb >= 1024 ? (entry.Mb / 1024).ToString("0.0") + " GB" : entry.Mb.ToString("0") + " MB"),9}"));
                    if (topLabel.Text == text) return;
                    var scroll = panel.AutoScrollPosition;
                    topLabel.Text = text;
                    panel.AutoScrollPosition = new Point(-scroll.X, -scroll.Y);
                }
                catch (Exception ex) { RotatingLogger.Write($"Top processes: {ex.Message}"); }
                finally { topBusy = false; }
            }
            timer.Tick += (_, _) =>
            {
                if (!panel.Visible) return;
                var m = AdvancedSystemMonitorService.Instance.GetSnapshot();
                if (topTick++ % 3 == 0 && !topBusy) _ = RefreshTopProcesses();
                var cpuReading = m.CpuReading;
                var ramReading = m.RamReading;
                cpu.SetValue(cpuReading, cpuReading is double c ? $"{c:0.0}%" : unavailable);
                ram.SetValue(ramReading, ramReading.HasValue
                    ? string.Format(LocalizationManager.T("Performance.MemoryValueFormat"), $"{m.AvailableMemoryMb:0}", $"{m.TotalMemoryMb:0}", RamUsedPercent(m.AvailableMemoryMb, m.TotalMemoryMb))
                    : unavailable);
                var g = gpuMonitor.GetSnapshot();
                if (gpuMonitor.HasSample)
                {
                    double? load = g.Available && ResourceEvidence.Valid(g.LoadPercent) ? g.LoadPercent : null;
                    string value = load is double measured ? $"{measured:0.0}%" : unavailable;
                    if (g.Available && g.TemperatureC is double temp && double.IsFinite(temp)) value += $"   {temp:0}°C";
                    gpu.SetValue(load, value);
                }
                var down = m.DownloadReading;
                var up = m.UploadReading;
                net.Push(down, up, down.HasValue && up.HasValue
                    ? string.Format(LocalizationManager.T("Performance.NetworkValueFormat"), $"{down:0.0}", $"{up:0.0}")
                    : unavailable);
                var count = m.ProcessReading;
                procs.Push(count, null, count.HasValue
                    ? string.Format(LocalizationManager.T("Performance.ProcessesValueFormat"), count.Value) : unavailable);
                powerCard.Text = string.Format(LocalizationManager.T("Performance.RecommendedFormat"), m.BatteryMode);
                policyCard.ShowPolicy(PerformanceGovernor.CapturePolicy());
            };
            RunWhilePageVisible(panel, timer);
            panel.Disposed += (_, _) => timer.Dispose();
            SetPage("Page.Performance.Title", panel);
            FitReadouts();
        }

        private void ShowAutomation()
        {
            _currentPageKey = "Automation";
            var panel = CreatePagePanel();
            AddSection(panel, LocalizationManager.T("Page.Profiles.Title"));
            BuildProfilesSection(panel);
            AddSection(panel, LocalizationManager.T("Nav.Automation"));
            AddText(panel, LocalizationManager.T("Automation.Intro"));
            foreach (var rule in AutomationService.Instance.Rules)
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 4) };
                var check = new FlatCheckBox { Text = $"{rule.Name}  ·  {rule.TriggerProcess}  [{rule.PowerCondition}, ≤{rule.BatteryBelowPercent}%{(rule.MonitorCount > 0 ? ", " + StudioText("monitors", "οθόνες") + " " + rule.MonitorCount : "")}] →  {rule.Profile}", Checked = rule.Enabled, AutoSize = true, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 4, 0, 0) };
                check.CheckedChanged += (_, _) => { rule.Enabled = check.Checked; AutomationService.Instance.Save(); };
                row.Controls.Add(check);

                row.Controls.Add(StudioButton(LocalizationManager.T("Common.Edit"), () =>
                {
                    if (PromptAutomationRule(rule)) { AutomationService.Instance.Save(); ShowAutomation(); }
                }, 96));
                row.Controls.Add(StudioButton(LocalizationManager.T("Common.Delete"), () =>
                {
                    AutomationService.Instance.Rules.Remove(rule);
                    AutomationService.Instance.Save();
                    ShowAutomation();
                }, 96));

                panel.Controls.Add(row);
            }

            var addRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
            addRow.Controls.Add(NewHoverButton(LocalizationManager.T("Automation.AddRule"), () =>
            {
                var newRule = new AutomationRule { Name = LocalizationManager.T("Automation.NewRuleDefaultName"), TriggerProcess = "", Profile = "" };
                if (PromptAutomationRule(newRule)) { AutomationService.Instance.Rules.Add(newRule); AutomationService.Instance.Save(); ShowAutomation(); }
            }));
            addRow.Controls.Add(NewHoverButton(LocalizationManager.T("Automation.AddGamingRule"), () =>
            {
                AutomationService.Instance.Rules.Add(new AutomationRule { Name = LocalizationManager.T("Automation.GamingRuleName"), TriggerProcess = "steam.exe", Profile = "Gaming" });
                AutomationService.Instance.Save();
                ShowAutomation();
            }));
            addRow.Controls.Add(NewHoverButton(StudioText("Preview rules now", "Προεπισκόπηση κανόνων τώρα"), PreviewAutomationRules));
            panel.Controls.Add(addRow);

            SetPage("Page.Automation.Title", panel);
        }

        // Read-only: explains each rule against the current state and lists what the winning profile would change.
        private void PreviewAutomationRules()
        {
            try
            {
                RunningProcessCache.TryReadNames(out var names);
                var context = AutomationService.CurrentContext(names);
                var text = new System.Text.StringBuilder();
                text.AppendLine(StudioText("Preview only. Nothing is loaded or changed.", "Μόνο προεπισκόπηση. Δεν φορτώνεται και δεν αλλάζει τίποτα."));
                text.AppendLine();
                text.AppendLine(StudioText("Monitors now: ", "Οθόνες τώρα: ") + context.Monitors);
                foreach (var monitor in MonitorTopologyService.Current())
                    text.AppendLine($"  {monitor.DeviceName}: {monitor.Bounds.Width}×{monitor.Bounds.Height} @ ({monitor.Bounds.X}, {monitor.Bounds.Y}), {monitor.Dpi} DPI" +
                        (monitor.Primary ? StudioText(" (primary)", " (κύρια)") : ""));
                text.AppendLine();
                foreach (var item in AutomationService.Explain(AutomationService.Instance.Rules, context))
                {
                    text.AppendLine($"{item.Rule.Name} → {item.Rule.Profile}: " + DescribeRuleState(item.State) +
                        (item.Wins ? StudioText(" — this one would be used", " — αυτός θα χρησιμοποιηθεί") : ""));
                    if (!item.Wins) continue;
                    try
                    {
                        var review = WorkspaceProfileService.Review(item.Rule.Profile);
                        text.AppendLine($"  {StudioText("Widget changes", "Αλλαγές widget")}: {review.Changes.Count}, " +
                            $"{StudioText("zone changes", "αλλαγές ζωνών")}: {review.Zones.Count}");
                        foreach (var setting in review.Settings)
                            text.AppendLine($"  {setting.Key}: {setting.Before} → {setting.After}");
                    }
                    catch (Exception ex) { text.AppendLine("  " + ex.Message); }
                }
                MessageBox.Show(this, text.ToString(), StudioText("Rule preview", "Προεπισκόπηση κανόνων"));
            }
            catch (Exception ex) { ReportStatus(ex.Message, StatusKind.Error); }
        }

        private static string DescribeRuleState(AutomationService.RuleState state) => state switch
        {
            AutomationService.RuleState.Disabled => StudioText("off", "ανενεργός"),
            AutomationService.RuleState.Incomplete => StudioText("incomplete", "ελλιπής"),
            AutomationService.RuleState.PowerMismatch => StudioText("power source differs", "διαφορετική τροφοδοσία"),
            AutomationService.RuleState.BatteryMismatch => StudioText("battery not below the limit", "η μπαταρία δεν είναι κάτω από το όριο"),
            AutomationService.RuleState.MonitorMismatch => StudioText("different number of monitors", "διαφορετικός αριθμός οθονών"),
            AutomationService.RuleState.ProcessUnknown => StudioText("running programs unavailable", "μη διαθέσιμη λίστα προγραμμάτων"),
            AutomationService.RuleState.ProcessNotRunning => StudioText("program not running", "το πρόγραμμα δεν εκτελείται"),
            _ => StudioText("matches", "ισχύει")
        };

        private static HoverButton NewHoverButton(string text, Action onClick)
        {
            int width = Math.Clamp(TextRenderer.MeasureText(text, UiTheme.FontBody).Width + 28, 140, 320);
            var btn = new HoverButton(keyboard: true) { Text = text, Width = width, Height = CaptionHeight(text, width, 28, UiTheme.FontBody, 30), Font = UiTheme.FontBody, FlatStyle = FlatStyle.Flat, ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.SurfaceHover, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 8, 0) };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += (_, _) => onClick();
            return btn;
        }

        // Ζητήθηκε ρητά "εκτός από Add Gaming role να μπορώ να τον παραμετροποιώ & διαγράφω" —
        // ίδιο πρότυπο διαλόγου με το RenameContainer/PromptWeatherLocation, χρησιμοποιείται και
        // για Add (νέος, άδειος κανόνας) και για Edit (υπάρχων κανόνας) στο ίδιο dialog.
        private bool PromptAutomationRule(AutomationRule rule)
        {
            using var dialog = new MotionDesk.UI.AppDialog
            {
                Text = LocalizationManager.T("Automation.RuleDialogTitle"),
                StartPosition = FormStartPosition.CenterParent,
                Size = new Size(440, 372),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false,
                MaximizeBox = false,
                BackColor = UiTheme.Surface
            };
            var nameLabel = new Label { Text = LocalizationManager.T("Common.NameLabel"), Location = new Point(14, 14), AutoSize = true, ForeColor = UiTheme.TextPrimary };
            var nameBox = new TextBox { Location = new Point(14, 34), Width = 380, Text = rule.Name };
            var procLabel = new Label { Text = LocalizationManager.T("Automation.TriggerProcessLabel"), Location = new Point(14, 66), AutoSize = true, ForeColor = UiTheme.TextPrimary };
            var procBox = new TextBox { Location = new Point(14, 86), Width = 380, Text = rule.TriggerProcess };
            var profileLabel = new Label { Text = LocalizationManager.T("Automation.ProfileToLoadLabel"), Location = new Point(14, 118), AutoSize = true, ForeColor = UiTheme.TextPrimary };
            var profileBox = new ComboBox { Location = new Point(14, 138), Width = 380, DropDownStyle = ComboBoxStyle.DropDown };
            profileBox.Items.AddRange(WorkspaceProfileService.ListProfiles().Cast<object>().ToArray());
            profileBox.Text = rule.Profile;
            var powerLabel = new Label { Text = StudioText("Power condition", "Κατάσταση τροφοδοσίας"), Location = new Point(14, 170), AutoSize = true, ForeColor = UiTheme.TextPrimary };
            var powerCombo = new ComboBox { Location = new Point(14, 190), Width = 170, DropDownStyle = ComboBoxStyle.DropDownList };
            powerCombo.Items.AddRange(new object[] { "Any", "Battery", "AC" });
            powerCombo.SelectedItem = rule.PowerCondition is "Battery" or "AC" ? rule.PowerCondition : "Any";
            var belowLabel = new Label { Text = StudioText("Battery below % (0 = off)", "Μπαταρία κάτω από % (0 = χωρίς όριο)"),
                Location = new Point(195, 170), AutoSize = true, ForeColor = UiTheme.TextPrimary };
            var belowNumber = new NumericUpDown { Location = new Point(195, 190), Width = 160, Minimum = 0, Maximum = 100,
                Value = Math.Clamp(rule.BatteryBelowPercent, 0, 100) };
            var monitorLabel = new Label { Text = StudioText("Only with this many monitors (0 = any)", "Μόνο με τόσες οθόνες (0 = όσες να 'ναι)"),
                Location = new Point(14, 224), AutoSize = true, ForeColor = UiTheme.TextPrimary };
            var monitorNumber = new NumericUpDown { Location = new Point(14, 244), Width = 90, Minimum = 0, Maximum = 16,
                Value = Math.Clamp(rule.MonitorCount, 0, 16), AccessibleName = monitorLabel.Text };
            var okBtn = new Button { Text = LocalizationManager.T("Common.OK"), Location = new Point(228, 282), DialogResult = DialogResult.OK };
            var cancelBtn = new Button { Text = LocalizationManager.T("Common.Cancel"), Location = new Point(316, 282), DialogResult = DialogResult.Cancel };
            dialog.Controls.Add(nameLabel); dialog.Controls.Add(nameBox);
            dialog.Controls.Add(procLabel); dialog.Controls.Add(procBox);
            dialog.Controls.Add(profileLabel); dialog.Controls.Add(profileBox);
            dialog.Controls.Add(powerLabel); dialog.Controls.Add(powerCombo);
            dialog.Controls.Add(belowLabel); dialog.Controls.Add(belowNumber);
            dialog.Controls.Add(monitorLabel); dialog.Controls.Add(monitorNumber);
            dialog.Controls.Add(okBtn); dialog.Controls.Add(cancelBtn);
            dialog.AcceptButton = okBtn; dialog.CancelButton = cancelBtn;
            dialog.HandleCreated += (_, _) => GlassBlur.ApplyWindowDropShadow(dialog.Handle);

            if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(nameBox.Text)) return false;
            var draft = new AutomationRule { Name=nameBox.Text.Trim(), TriggerProcess=procBox.Text.Trim(),
                Profile=profileBox.Text.Trim(), PowerCondition=powerCombo.SelectedItem?.ToString() ?? "Any",
                BatteryBelowPercent=(int)belowNumber.Value, MonitorCount=(int)monitorNumber.Value, Enabled=rule.Enabled };
            try { AutomationService.ValidateTemplate(draft); }
            catch(Exception ex) { MessageBox.Show(this, ex.Message, "Opsis"); return false; }
            rule.Name=draft.Name; rule.TriggerProcess=draft.TriggerProcess; rule.Profile=draft.Profile;
            rule.PowerCondition=draft.PowerCondition; rule.BatteryBelowPercent=draft.BatteryBelowPercent;
            rule.MonitorCount=draft.MonitorCount;
            return true;
        }

        private static bool _gamingModeActive;
        internal void ToggleGamingMode() => LoadProfileFromQuickButton(_gamingModeActive ? "Work" : "Gaming", true);
        internal static void ToggleGamingWithoutWindow()
        {
            if (WorkspaceProfileService.Load(_gamingModeActive ? "Work" : "Gaming")) _gamingModeActive = !_gamingModeActive;
        }
        private void LoadProfileFromQuickButton(string profile, bool toggle = false)
        {
            if (WorkspaceProfileService.Load(profile)) { if (toggle) _gamingModeActive = !_gamingModeActive; _statusLabel.Text = string.Format(LocalizationManager.T("Automation.ProfileLoadedStatus"), profile); }
            else _statusLabel.Text = string.Format(LocalizationManager.T("Automation.ProfileNotFoundStatus"), profile);
        }

        // Ιστορικό εκδόσεων — απλή, in-code λίστα· ανοίγει σε ξεχωριστό (δευτερεύον) παράθυρο.
        // Οι σημειώσεις κάθε έκδοσης ζουν στα locale αρχεία (κλειδί "VersionNotes.<έκδοση>") ώστε να
        // ακολουθούν την επιλεγμένη γλώσσα — πριν ήταν hardcoded και μισές ελληνικά / μισές αγγλικά.
        // ΥΠΕΝΘΥΜΙΣΗ για κάθε μελλοντικό version bump: αυτός ο πίνακας ΔΕΝ ενημερώνεται αυτόματα από
        // το VersionNotes.* κλειδί — ξεχάστηκε 3 φορές στη σειρά (1.9.1/1.9.2/1.9.3), ο χρήστης το
        // έπιασε ζωντανά ("το ιστορικό μένει στην 1.9.0"). Πρόσθεσε ΚΑΙ εδώ τη νέα έκδοση.
        private static readonly (string Version, string Date)[] HistoricalVersions =
        {
            ("3.0.0.3625", "2026-12"), ("3.0.0.3620", "2026-12"), ("3.0.0.3600", "2026-12"),
            ("2.8.0.2511", "2026-11"), ("2.8.0.2510", "2026-11"), ("2.8.0.2500", "2026-11"),
            ("2.7.7.2402", "2026-11"), ("2.7.6.2401", "2026-11"), ("2.7.5.2400", "2026-11"), ("2.6.0-studio.23", "2026-11"), ("2.6.0-studio.22", "2026-11"), ("2.6.0-studio.21", "2026-11"), ("2.6.0-studio.20", "2026-11"), ("2.6.0-studio.19", "2026-11"), ("2.6.0", "2026-11"), ("2.4.6.1", "2026-11"), ("2.4.6", "2026-11"), ("2.4.5", "2026-11"), ("2.4.4", "2026-11"), ("2.4.3", "2026-11"), ("2.4.2", "2026-11"), ("2.4.1", "2026-11"), ("2.4.0", "2026-11"), ("2.3.1", "2026-10"), ("2.3.0", "2026-10"), ("2.2.6", "2026-10"), ("2.2.5", "2026-10"), ("2.2.0", "2026-10"), ("2.1.3", "2026-10"), ("2.1.2", "2026-10"), ("2.1.1", "2026-10"), ("2.1.0", "2026-10"), ("2.0.0", "2026-10"), ("1.9.12", "2026-10"), ("1.9.11", "2026-10"), ("1.9.10", "2026-10"), ("1.9.9", "2026-10"), ("1.9.8", "2026-10"), ("1.9.7", "2026-10"), ("1.9.6", "2026-10"), ("1.9.5", "2026-10"), ("1.9.4", "2026-10"), ("1.9.3", "2026-10"), ("1.9.2", "2026-10"), ("1.9.1", "2026-10"), ("1.9.0", "2026-10"), ("1.8.9", "2026-10"), ("1.8.8", "2026-10"), ("1.8.7", "2026-10"), ("1.8.6", "2026-10"), ("1.8.5", "2026-10"), ("1.7.8", "2026-10"), ("1.7.6", "2026-10"), ("1.7.5", "2026-10"), ("1.6.8", "2026-10"), ("1.6.2", "2026-10"), ("1.6.1", "2026-10"), ("1.6.0", "2026-09"), ("1.5.0", "2026-09"), ("1.4.1", "2026-09"), ("1.4.0", "2026-09"), ("1.3.0", "2026-09"), ("1.2.9", "2026-09"), ("1.2.8", "2026-09"), ("1.2.7", "2026-09"), ("1.2.6", "2026-09"), ("1.2.5", "2026-09"), ("1.2.4", "2026-09"), ("1.2.3", "2026-09"), ("1.2.2", "2026-09"), ("1.2.1", "2026-09"), ("1.2.0", "2026-09"), ("1.1.2", "2026-09"), ("1.1.1", "2026-09"), ("1.1.0", "2026-09"), ("1.0.0", "2026-09")
        };


        // VersionHistory follows the compiled version automatically; no separate
        // manually maintained current-version entry or beta label is required.
        private static IReadOnlyList<(string Version, string Date)> VersionHistory =>
            new[] { (Services.AppVersion.Short, "") }
            .Concat(HistoricalVersions.Where(v => v.Version != Services.AppVersion.Short)).ToArray();

        // "Audio Enhancement" — ζητήθηκε ρητά, εμπνευσμένο από τη ΛΟΓΙΚΗ του FXSound (github.com/
        // fxsound2/fxsound-app), όχι αντιγραφή του κώδικά του. Έρευνα στο ίδιο το repo (WebFetch)
        // επιβεβαίωσε ότι ΑΚΟΜΑ ΚΙ ΕΚΕΙ η πραγματική system-wide επεξεργασία γίνεται μέσω
        // ξεχωριστού, ΚΛΕΙΣΤΟΥ virtual audio driver — δεν είναι καν μέρος του δικού τους open-
        // source κώδικα, χρειάζεται kernel-mode driver signing (πέρα από απλό code-signing cert).
        // Η ΠΡΑΓΜΑΤΙΚΗ, εφικτή λύση βρέθηκε ερευνώντας παρόμοια GitHub projects (π.χ.
        // github.com/psidex/EACS): το Equalizer APO (equalizerapo.sourceforge.io) είναι ένα ήδη
        // δωρεάν, ανοιχτού κώδικα, ήδη-υπογεγραμμένο, system-wide Windows Audio Processing Object
        // — ελέγχεται προγραμματιστικά γράφοντας το δικό του config.txt (EqualizerApoService, ίδιο
        // μοτίβο ενσωμάτωσης εξωτερικού εργαλείου με FFmpeg/7-Zip σε αυτό το project). Όταν είναι
        // εγκατεστημένο, τα presets ΕΔΩ αλλάζουν πραγματικά τον ήχο ΟΛΩΝ των εφαρμογών· χωρίς αυτό,
        // εξακολουθούν έστω να ενισχύουν πραγματικά τον live visualizer (WASAPI loopback).
        private AudioSpectrumService? _enhancementSpectrum;
        // Media Suite owns player-local DSP. A Windows-wide APO write requires a fresh,
        // explicit opt-in; this is not evidence that the player is in bypass mode.
        private bool ConfirmSystemWideEq()
        {
            bool el = LocalizationManager.CurrentLanguage == "el";
            return MessageBox.Show(this, el
                ? "Η εφαρμογή EQ επηρεάζει την έξοδο ήχου των Windows. Αν είναι ενεργά τα εφέ του Media Suite, μπορεί να εφαρμοστούν δύο φορές. Απενεργοποίησε πρώτα τα εφέ του player εφόσον χρειάζεται. Θέλεις να συνεχίσεις;"
                : "This EQ affects Windows audio output. Active Media Suite player effects may stack with it. Bypass player effects first if needed. Apply system-wide EQ?",
                "Equalizer APO", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void ShowAudioEnhancement()
        {
            _currentPageKey = "AudioEnhancement";
            var panel = CreatePagePanel();
            AddText(panel, LocalizationManager.T("AudioEnhancement.Intro"));

            // ΔΙΟΡΘΩΣΗ πραγματικού bug: Dock=Fill (κείμενο) + Dock=Right (κουμπί) στον ίδιο γονέα
            // δεν μείωνε σωστά το πλάτος του Fill label — το κουμπί απλά ζωγραφιζόταν ΠΑΝΩ από το
            // κείμενο (BringToFront), όχι δίπλα του, αφού το layout δεν αφαιρούσε ποτέ πραγματικά
            // τον χώρο του κουμπιού. Λύση: κάθετη στοίβα (FlowLayoutPanel, TopDown) — κείμενο πάνω,
            // κουμπί από κάτω, ΠΟΤΕ στο ίδιο ύψος, άρα αδύνατο να επικαλυφθούν.
            bool apoInstalled = EqualizerApoService.IsInstalled;
            var noteCard = new Panel { Width = 720, BackColor = UiTheme.Surface, Padding = new Padding(14, 12, 14, 12), Margin = new Padding(0, 0, 0, 10) };
            UiTheme.ApplyRoundedRegion(noteCard, 8);
            var noteStack = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.Transparent };
            var statusLabel = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(690, 0),
                Text = apoInstalled
                    ? "✓ " + LocalizationManager.T("AudioEnhancement.ApoFound")
                    : LocalizationManager.T("AudioEnhancement.ApoMissing"),
                ForeColor = apoInstalled ? Color.FromArgb(60, 210, 140) : UiTheme.TextSecondary,
                Font = UiTheme.FontBody
            };
            noteStack.Controls.Add(statusLabel);
            if (!apoInstalled)
            {
                var installBtn = new HoverButton { Text = LocalizationManager.T("AudioEnhancement.ApoInstallBtn"), Width = 190, Height = 32, Margin = new Padding(0, 8, 0, 0), FlatStyle = FlatStyle.Flat, ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.AccentBlue, BaseColor = UiTheme.AccentBlue, HoverBackColor = ControlPaint.Light(UiTheme.AccentBlue, 0.15f), Cursor = Cursors.Hand };
                installBtn.FlatAppearance.BorderSize = 0;
                installBtn.Click += (_, _) => EqualizerApoService.OpenDownloadPage();
                noteStack.Controls.Add(installBtn);
            }
            noteCard.Controls.Add(noteStack);
            noteCard.Height = noteStack.PreferredSize.Height + noteCard.Padding.Vertical;
            panel.Controls.Add(noteCard);

            AddSection(panel, LocalizationManager.T("AudioEnhancement.SectionPresets"));
            var settings = AppSettings.Load();
            Dictionary<string, HoverButton>? presetButtons = null;
            var presetItems = AudioSpectrumService.Presets.Select(p =>
                (p.Name, (EventHandler)((_, _) =>
                {
                    AppSettings.Update(a => a.AudioEnhancementPreset = p.Name);
                    _enhancementSpectrum?.ApplyPreset(p.Name);
                    MarkActive(presetButtons!, p.Name);
                    if (apoInstalled && ConfirmSystemWideEq())
                    {
                        var (ok, msg) = EqualizerApoService.ApplyPreset(p.Name, confirmed: true);
                        _statusLabel.Text = ok ? string.Format(LocalizationManager.T("Status.AudioPresetSystemWideFormat"), p.Name) : $"Equalizer APO: {msg}";
                    }
                }))).ToArray();
            presetButtons = AddToggleButtonGrid(panel, presetItems);
            MarkActive(presetButtons, settings.AudioEnhancementPreset);
            AddText(panel, LocalizationManager.T("AudioEnhancement.PresetsNote"));

            BuildEqStudioSection(panel, apoInstalled);

            AddSection(panel, LocalizationManager.T("AudioEnhancement.SectionVisualizer"));
            var equalizer = new EqualizerControl { Width = 700, Height = 200, Style = "WMP", Margin = new Padding(0, 0, 0, 8) };
            panel.Controls.Add(equalizer);

            var styleRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
            var wmpBtn = new HoverButton { Text = "WMP Legacy", Width = 130, Height = 30, FlatStyle = FlatStyle.Flat, ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.SurfaceHover, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 8, 0) };
            var winampBtn = new HoverButton { Text = "Winamp", Width = 130, Height = 30, FlatStyle = FlatStyle.Flat, ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.Surface, Cursor = Cursors.Hand };
            wmpBtn.FlatAppearance.BorderSize = 0; winampBtn.FlatAppearance.BorderSize = 0;
            wmpBtn.Click += (_, _) => { equalizer.Style = "WMP"; wmpBtn.BackColor = wmpBtn.BaseColor = UiTheme.SurfaceHover; winampBtn.BackColor = winampBtn.BaseColor = UiTheme.Surface; };
            winampBtn.Click += (_, _) => { equalizer.Style = "Winamp"; winampBtn.BackColor = winampBtn.BaseColor = UiTheme.SurfaceHover; wmpBtn.BackColor = wmpBtn.BaseColor = UiTheme.Surface; };
            styleRow.Controls.Add(wmpBtn);
            styleRow.Controls.Add(winampBtn);
            panel.Controls.Add(styleRow);

            _enhancementSpectrum?.Dispose();
            var spectrum = new AudioSpectrumService(20);
            _enhancementSpectrum = spectrum;
            spectrum.ApplyPreset(settings.AudioEnhancementPreset);
            var timer = new System.Windows.Forms.Timer { Interval = 40 };
            // Το closure πιάνει το δικό του "spectrum" local (όχι το κοινόχρηστο πεδίο
            // _enhancementSpectrum) ώστε ΚΑΘΕ επίσκεψη στη σελίδα να έχει το δικό της, απομονωμένο
            // instance — ακόμη κι αν ο Timer μιας παλιότερης επίσκεψης καθυστερήσει να σταματήσει.
            timer.Tick += (_, _) => { if (!equalizer.IsDisposed) equalizer.PushBands(spectrum.GetBands()); };
            RunWhilePageVisible(panel, timer, spectrum.SetActive);
            panel.Disposed += (_, _) =>
            {
                timer.Stop(); timer.Dispose(); spectrum.Dispose();
                if (ReferenceEquals(_enhancementSpectrum, spectrum)) _enhancementSpectrum = null;
            };

            SetPage("AudioEnhancement.Title", panel);
        }


        // ---- Ισοσταθμιστής 10 ζωνών ΣΕ ΟΛΟ ΤΟ ΣΥΣΤΗΜΑ (Equalizer APO) + ανταλλαγή presets με το Waveframe ----
        private void BuildEqStudioSection(FlowLayoutPanel panel, bool apoInstalled)
        {
            string Ld(string el, string en) => LocalizationManager.CurrentLanguage == "el" ? el : en;
            AddSection(panel, Ld("Ισοσταθμιστής 10 ζωνών (σε όλο το σύστημα)", "10-band equalizer (system-wide)"));
            AddText(panel, Ld(
                "Επεξεργασία και εισαγωγή μόνο σε προεπισκόπηση. Μόνο η ρητή επιλογή εφαρμογής αλλάζει τον ήχο των Windows μέσω Equalizer APO. Τα εφέ αναπαραγωγής ανήκουν στο Media Suite.",
                "Editing and importing only stage a preview. Only explicit Apply changes Windows audio through Equalizer APO. Playback effects belong to Media Suite."));

            var settings = AppSettings.Load();
            var eq = new EqBandsControl { Width = 700, Height = 220, Margin = new Padding(0, 0, 0, 8) };
            var current = new AudioEqProfile { Name = Ld("Τρέχον", "Current") };
            var saved = settings.CustomEqProfiles.FirstOrDefault(p => p.Name == settings.ActiveEqProfile);
            if (saved != null) current = saved.Clone();
            eq.Bands = current.Bands;
            panel.Controls.Add(eq);

            void PreviewChanged()
            {
                current.Bands = eq.Bands;
                _statusLabel.Text = Ld("Προεπισκόπηση — δεν άλλαξε το EQ των Windows.", "Preview — Windows EQ unchanged.");
            }
            void ApplyNow()
            {
                current.Bands = eq.Bands;
                if (!EqualizerApoService.IsInstalled) { _statusLabel.Text = LocalizationManager.T("AudioEnhancement.ApoMissing"); return; }
                if (!ConfirmSystemWideEq()) return;
                var (ok, msg) = EqualizerApoService.ApplyProfile(current, confirmed: true);
                _statusLabel.Text = ok ? Ld($"Οι ρυθμίσεις EQ γράφτηκαν στο Equalizer APO: {current.Name}", $"EQ settings written to Equalizer APO: {current.Name}") : $"Equalizer APO: {msg}";
            }
            eq.BandsChanged += (_, _) => PreviewChanged();

            HoverButton Btn(string text, int width, EventHandler click)
            {
                var b = new HoverButton { Text = text, Width = width, Height = 32, Margin = new Padding(0, 0, 8, 6), FlatStyle = FlatStyle.Flat, ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.SurfaceHover, Cursor = Cursors.Hand };
                b.FlatAppearance.BorderSize = 0; b.Click += click; return b;
            }

            // Presets: τα 16 του Opsis Media Suite + τα δικά σου
            var combo = new FlatComboBox { Width = 260, Margin = new Padding(0, 0, 8, 6) };
            List<(string Label, AudioEqProfile Profile)> entries = new();
            void FillCombo(string? select)
            {
                entries = AudioEqProfile.BuiltIn.Select(b => (Ld(b.El, b.En), new AudioEqProfile { Name = Ld(b.El, b.En), Bands = (double[])b.Bands.Clone() })).ToList();
                foreach (var c in AppSettings.Load().CustomEqProfiles) entries.Add(("★ " + c.Name, c.Clone()));
                combo.SetItems(entries.Select(x => x.Label).ToArray(), select != null && entries.Any(x => x.Label == select) ? select : null);
            }
            FillCombo(null);
            combo.SelectedIndexChanged += (_, _) =>
            {
                if (combo.SelectedIndex < 0 || combo.SelectedIndex >= entries.Count) return;
                current = entries[combo.SelectedIndex].Profile.Clone();
                eq.Bands = current.Bands;
                var a2 = AppSettings.Load(); a2.ActiveEqProfile = current.Name; a2.Save();
                PreviewChanged();
            };

            var row1 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 4) };
            row1.Controls.Add(combo);
            row1.Controls.Add(Btn(Ld("Μηδενισμός", "Reset to flat"), 120, (_, _) => { current = new AudioEqProfile { Name = Ld("Επίπεδο", "Flat") }; eq.Bands = current.Bands; PreviewChanged(); }));
            row1.Controls.Add(Btn(Ld("Αποθήκευση ως…", "Save as…"), 130, (_, _) =>
            {
                string? name = PromptForText(Ld("Όνομα preset", "Preset name"), current.Name.Length > 0 ? current.Name : Ld("Το preset μου", "My preset"));
                if (string.IsNullOrWhiteSpace(name)) return;
                var st = AppSettings.Load();
                var p = current.Clone(); p.Name = name.Trim(); p.Bands = eq.Bands;
                st.CustomEqProfiles.RemoveAll(x => x.Name == p.Name); st.CustomEqProfiles.Add(p); st.ActiveEqProfile = p.Name; st.Save();
                current = p; FillCombo("★ " + p.Name);
            }));
            row1.Controls.Add(Btn(Ld("Διαγραφή", "Delete"), 100, (_, _) =>
            {
                var st = AppSettings.Load();
                if (st.CustomEqProfiles.RemoveAll(x => x.Name == current.Name) > 0) { st.Save(); FillCombo(null); }
            }));
            panel.Controls.Add(row1);

            var row2 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
            row2.Controls.Add(Btn(Ld("Εισαγωγή (Opsis Media Suite / Equalizer APO)…", "Import (Opsis Media Suite / Equalizer APO)…"), 290, (_, _) =>
            {
                using var dlg = new OpenFileDialog { Filter = "Opsis Media Suite / Equalizer APO (*.txt;*.json)|*.txt;*.json|*.*|*.*", Title = Ld("Εισαγωγή EQ", "Import EQ") };
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var info = new FileInfo(dlg.FileName);
                    if (info.Length > 256 * 1024) { _statusLabel.Text = Ld("Το αρχείο είναι πολύ μεγάλο για preset EQ.", "The file is too large to be an EQ preset."); return; }
                    var imported = AudioEqProfile.Import(File.ReadAllText(dlg.FileName), Path.GetFileNameWithoutExtension(dlg.FileName));
                    if (imported == null) { _statusLabel.Text = Ld("Δεν βρέθηκαν φίλτρα EQ σε αυτό το αρχείο.", "No EQ filters found in this file."); return; }
                    current = imported; eq.Bands = current.Bands;
                    _statusLabel.Text = imported.MediaSuiteImportIsPartial
                        ? Ld("Προεπισκόπηση: μόνο EQ/μπάσα του πρώτου preset. Τα πρόσθετα εφέ παραμένουν στο Media Suite.", "Preview: first preset EQ/bass only. Additional effects remain in Media Suite.")
                        : Ld($"Προεπισκόπηση: {current.Name} — δεν άλλαξε το EQ των Windows.", $"Preview: {current.Name} — Windows EQ unchanged.");
                }
                catch (Exception ex) { _statusLabel.Text = ex.Message; }
            }));
            row2.Controls.Add(Btn(Ld("Εξαγωγή (.txt)…", "Export (.txt)…"), 150, (_, _) =>
            {
                using var dlg = new SaveFileDialog { Filter = "Equalizer APO (*.txt)|*.txt", FileName = "opsis-eq.txt", Title = Ld("Εξαγωγή EQ", "Export EQ") };
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try { current.Bands = eq.Bands; File.WriteAllText(dlg.FileName, current.ToEqualizerApo()); _statusLabel.Text = Ld("Αποθηκεύτηκε.", "Saved."); }
                catch (Exception ex) { _statusLabel.Text = ex.Message; }
            }));
            panel.Controls.Add(row2);
            var apply = Btn(Ld("Εφαρμογή EQ στα Windows…", "Apply Windows EQ…"), 260, (_, _) => ApplyNow());
            panel.Controls.Add(apply);
        }

        private string? PromptForText(string prompt, string initial)
        {
            using var f = new MotionDesk.UI.AppDialog { Text = "Opsis", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, Width = 380, Height = 160, MinimizeBox = false, MaximizeBox = false, BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary };
            var l = new Label { Text = prompt, Left = 12, Top = 12, AutoSize = true };
            var t = new TextBox { Left = 12, Top = 36, Width = 340, Text = initial };
            var ok = new Button { Text = "OK", Left = 196, Top = 72, Width = 75, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = LocalizationManager.T("Common.Cancel"), Left = 277, Top = 72, Width = 75, DialogResult = DialogResult.Cancel };
            f.Controls.AddRange(new Control[] { l, t, ok, cancel }); f.AcceptButton = ok; f.CancelButton = cancel;
            return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
        }


        // Παράθυρο επιλογής: ποια εικονίδια ΜΕΝΟΥΝ όταν το διπλό κλικ κρύβει την επιφάνεια εργασίας.
        private void ShowKeepIconsDialog()
        {
            string Ld(string el, string en) => LocalizationManager.CurrentLanguage == "el" ? el : en;
            var settings = AppSettings.Load();
            using var dialog = new MotionDesk.UI.AppDialog
            {
                Text = Ld("Εικονίδια που μένουν ορατά", "Icons that stay visible"),
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(460, 470), FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false, MaximizeBox = false, BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary
            };
            var intro = new Label { Text = Ld("Τσέκαρε ό,τι θέλεις να ΜΕΝΕΙ ορατό όταν κάνεις διπλό κλικ σε κενό σημείο της επιφάνειας εργασίας. Τα υπόλοιπα κρύβονται (και ξαναφαίνονται με νέο διπλό κλικ).",
                "Tick what should STAY visible when you double-click an empty spot of the desktop. Everything else is hidden (and comes back with another double-click)."),
                Left = 12, Top = 10, Width = 436, Height = 52, ForeColor = UiTheme.TextSecondary };
            var list = new CheckedListBox { Left = 12, Top = 66, Width = 436, Height = 340, CheckOnClick = true, BackColor = UiTheme.PageBackground, ForeColor = UiTheme.TextPrimary, BorderStyle = BorderStyle.FixedSingle };

            var special = new (string Label, Guid Id, Func<bool> Get, Action<bool> Set)[]
            {
                (Ld("Αυτός ο υπολογιστής", "This PC"), DesktopIconVisibilityEngine.ThisPcId, () => settings.QuickHideKeepThisPc, v => settings.QuickHideKeepThisPc = v),
                (Ld("Φάκελος χρήστη", "User folder"), DesktopIconVisibilityEngine.ProfileId, () => settings.QuickHideKeepUserFolder, v => settings.QuickHideKeepUserFolder = v),
                (Ld("Πίνακας Ελέγχου", "Control Panel"), DesktopIconVisibilityEngine.ControlPanelId, () => settings.QuickHideKeepControlPanel, v => settings.QuickHideKeepControlPanel = v),
                (Ld("Κάδος Ανακύκλωσης", "Recycle Bin"), DesktopIconVisibilityEngine.RecycleBinId, () => settings.QuickHideKeepRecycleBin, v => settings.QuickHideKeepRecycleBin = v),
            };
            var specialNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sp in special)
            {
                specialNames.UnionWith(DesktopIconVisibilityEngine.SpecialIconNames(sp.Id));
                specialNames.Add(sp.Label);
                list.Items.Add(sp.Label, sp.Get());
            }
            var savedExtras = (settings.QuickHideExtraKept ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var extra in DesktopIconVisibilityEngine.ListDesktopItemNames().Concat(savedExtras)
                .Where(name => !specialNames.Contains(name)).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase))
                list.Items.Add(extra, savedExtras.Contains(extra));
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 262, Top = 424, Width = 90, Height = 32 };
            var cancel = new Button { Text = LocalizationManager.T("Common.Cancel"), DialogResult = DialogResult.Cancel, Left = 358, Top = 424, Width = 90, Height = 32 };
            dialog.Controls.AddRange(new Control[] { intro, list, ok, cancel });
            dialog.AcceptButton = ok; dialog.CancelButton = cancel;
            dialog.HandleCreated += (_, _) => GlassBlur.ApplyWindowDropShadow(dialog.Handle);
            StyleStudioDialog(dialog);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            for (int i = 0; i < special.Length; i++) special[i].Set(list.GetItemChecked(i));
            var extras = new List<string>();
            for (int i = special.Length; i < list.Items.Count; i++) if (list.GetItemChecked(i)) extras.Add(list.Items[i]?.ToString() ?? "");
            settings.QuickHideExtraKept = extras.Where(x => x.Length > 0).ToList();
            settings.Save();
            DesktopIconVisibilityEngine.Instance.ApplyKeepSettings();
        }

        private void ShowSourceCredits()
        {
            using var dialog = new Form { Text = StudioText("Sources & licenses — OPSIS Spectrum", "Πηγές και άδειες — OPSIS Spectrum"), StartPosition = FormStartPosition.CenterParent, Size = new Size(900, 660), MinimumSize = new Size(480, 340), ShowInTaskbar = false, BackColor = UiTheme.Background, ForeColor = UiTheme.TextPrimary, Font = UiTheme.FontBody };
            var sections = new[] { "ATTRIBUTION.md", "THIRD_PARTY_NOTICES.md", "LICENSE", Path.Combine("widgets", "wallpaper", "landmarks", "ATTRIBUTION.md"), Path.Combine("widgets", "wallpaper", "scenes", "ATTRIBUTION.md") };
            var text = new System.Text.StringBuilder();
            foreach (var relative in sections)
            {
                text.AppendLine(relative).AppendLine(new string('─', 42));
                try
                {
                    var path = Path.Combine(AppContext.BaseDirectory, relative);
                    if (!File.Exists(path) || new FileInfo(path).Length > 4L * 1024 * 1024) throw new IOException("Notice unavailable");
                    MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
                    text.AppendLine(File.ReadAllText(path));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    text.AppendLine(StudioText("Notice unavailable in this installation.", "Η αναφορά δεν είναι διαθέσιμη σε αυτή την εγκατάσταση."));
                }
                text.AppendLine();
            }
            var body = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = false, WordWrap = true, BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary, Font = UiTheme.FontBody, Text = text.ToString(), AccessibleName = dialog.Text };
            var close = new Button { Dock = DockStyle.Bottom, Height = 40, Text = StudioText("Close", "Κλείσιμο"), DialogResult = DialogResult.Cancel };
            dialog.Controls.Add(body); dialog.Controls.Add(close); dialog.CancelButton = close;
            dialog.ShowDialog(this);
        }

        private void ShowAbout()
        {
            _currentPageKey = "About";
            var panel = CreatePagePanel();
            var appCard = AddCardSection(panel, "OPSIS Spectrum");
            AddText(appCard, string.Format(LocalizationManager.T("About.VersionLine"), AppVersion.Label));
            AddText(appCard, LocalizationManager.T("About.Body"));
            // what this version brings (the family section is further down, from the shared catalogue; the full history is behind the button)
            // the notes of the RUNNING version (never a fixed old version number)
            var currentNotes = LocalizationManager.T("VersionNotes." + AppVersion.Short);
            if (!string.IsNullOrWhiteSpace(currentNotes) && !currentNotes.StartsWith("VersionNotes.")) { AddSection(appCard, string.Format(LocalizationManager.T("About.WhatBrings"), AppVersion.Label)); AddText(appCard, currentNotes); }

            AddSection(appCard, LocalizationManager.T("About.SectionCapabilities"));
            AddText(appCard, LocalizationManager.T("About.CapabilitiesList"));
            AddText(appCard, string.Format(LocalizationManager.T("About.RuntimeLine"), WidgetHostEngine.Instance.GetActiveWidgets().Count));
            var capabilityActions = ActionGrid();
            var help = StudioButton(StudioText("Help, history & license", "Οδηγίες, ιστορικό & άδεια χρήσης"), () => HelpForm.ShowSingle(this, VersionHistory), 280);
            help.Name = "open-opsis-help";
            var find = StudioButton(StudioText("Find a feature (Ctrl+K)", "Εύρεση λειτουργίας (Ctrl+K)"), OpenCommandPalette, 215);
            find.Name = "open-opsis-feature-search";
            capabilityActions.Controls.AddRange([help, find]);
            appCard.Controls.Add(capabilityActions);
            FitActionGrid(appCard, capabilityActions, 225, 32, 42);

            var buildCard = AddCardSection(panel, StudioText("Build and updates", "Έκδοση και ενημερώσεις"));
            AddText(buildCard, $"OPSIS Spectrum {AppVersion.Label}");
            AddOpsisUpdateAction(buildCard);
            AddText(buildCard, StudioText("System dependencies are managed in Settings.", "Οι εξαρτήσεις συστήματος βρίσκονται στις Ρυθμίσεις."));

            // the Opsis family: only the apps of the shared catalogue (suite/apps.json), with their state
            var familyCard = AddCardSection(panel, LocalizationManager.T("Tray.Family"));
            foreach (var app in FamilyApp.Load().Where(a => a.Id != "opsis"))
                AddText(familyCard, $"{app.Name}  {(app.InstalledPath != null ? "✓" : "")}\n{app.Tagline}");
            AddButtonGrid(familyCard, (LocalizationManager.T("Tray.Family"), (_, _) => FamilyWindows.ShowFamily()));

            // #97: source-controlled compatibility matrix, with honest validation status.
            // Showing a branch name or intended ABI here must never imply an E2E pass.
            var pluginCard = AddCardSection(panel, LocalizationManager.T("About.SectionPlugins"));
            AddSection(pluginCard, StudioText("Plugin compatibility for " + AppVersion.Short,
                "Συμβατότητα plugins για " + AppVersion.Short));
            foreach (var plugin in PluginCompatibilityCatalog.Read())
            {
                var observed = PluginCompatibilityCatalog.Probe(plugin);
                AddText(pluginCard, $"{plugin.Name} · {plugin.Integration}\n" +
                    $"{plugin.Repository} [{plugin.Branch}]\n" +
                    $"{(plugin.Dll == null ? "standalone" : plugin.Dll + " · ABI " + (plugin.AssemblyVersion ?? "pending"))}\n" +
                    observed.State + " · " + plugin.Validation);
                if (observed.FoundDll is { } file)
                {
                    var path = Path.GetDirectoryName(file)!;
                    string state = PluginHost.Instance.InstalledPackageState(path) switch
                    {
                        "excluded" => StudioText("Installed — excluded in Settings", "Εγκατεστημένο — αποκλεισμένο στις Ρυθμίσεις"),
                        "global-disabled" => StudioText("Installed — plugins disabled globally", "Εγκατεστημένο — γενική απενεργοποίηση plugins"),
                        "held" => StudioText("Installed — safe mode or compatibility hold", "Εγκατεστημένο — αναστολή ασφαλείας ή συμβατότητας"),
                        "approval" => StudioText("Installed — waiting for approval", "Εγκατεστημένο — αναμονή έγκρισης"),
                        "revoked" => StudioText("Installed — approval revoked", "Εγκατεστημένο — ανάκληση έγκρισης"),
                        "quarantined" => StudioText("Installed — temporarily quarantined after failures", "Εγκατεστημένο — προσωρινή απομόνωση λόγω σφαλμάτων"),
                        "disabled" => StudioText("Installed — disabled", "Εγκατεστημένο — απενεργοποιημένο"),
                        "active" => StudioText("Installed and active", "Εγκατεστημένο και ενεργό"),
                        "inactive" => StudioText("Installed — loaded but not running", "Εγκατεστημένο — φορτωμένο αλλά ανενεργό"),
                        "deferred" => StudioText("Installed — discovery deferred", "Εγκατεστημένο — αναβολή φόρτωσης"),
                        _ => StudioText("Installed — not loaded; inspect plugins.log", "Εγκατεστημένο — δεν φορτώθηκε, δείτε plugins.log")
                    };
                    AddText(pluginCard, state + "\n" + path);
                }
            }

            if (PluginHost.CurrentCrawlerFolder() != null && PluginHost.Instance.CurrentCrawlerPageKey() == null)
                pluginCard.Controls.Add(NewHoverButton(StudioText("Activate installed News Crawler", "Ενεργοποίηση εγκατεστημένου News Crawler"),
                    () => FamilyWindows.OpenIntegratedCrawler(this, LocalizationManager.CurrentLanguage == "el", closeFamily: false)));
            var pendingPackages = PluginHost.Instance.PendingApprovals;
            if (pendingPackages.Count > 0)
            {
                AddSection(pluginCard, StudioText("Installed packages awaiting approval", "Εγκατεστημένα πακέτα σε αναμονή έγκρισης"));
                foreach (var request in pendingPackages)
                    AddText(pluginCard, request.Name + "\n" + request.Folder + "\n" + request.Capabilities);
                var review = StudioButton(StudioText("Review pending plugins", "Έλεγχος και έγκριση plugins"), () =>
                {
                    TrayApplicationContext.ReviewPendingPlugins(this);
                    RefreshPluginNavigation();
                }, 260, emphasized: true);
                review.Name = "review-pending-plugins";
                pluginCard.Controls.Add(review);
            }

            // ---- plugins (π.χ. News Crawler): ιδιότητες, βοήθεια, οδηγίες, ιστορικό και άδεια ζουν ΕΔΩ, όχι στη σελίδα του plugin
            var pluginInfos = Services.PluginHost.Instance.GetAboutInfos();
            if (pluginInfos.Count == 0)
            {
                AddText(pluginCard, StudioText("No loaded plugins. Installed packages may still be awaiting approval or held.", "Δεν υπάρχουν φορτωμένα plugins. Εγκατεστημένα πακέτα μπορεί να περιμένουν έγκριση ή να βρίσκονται σε αναστολή."));
                if (AppSettings.Peek().DeferPluginsUntilRequested || AppSettings.Peek().ReducedStartup)
                    AddText(pluginCard, StudioText("If deferred at startup, use Load saved plugins now in the tray.",
                        "Αν αναβλήθηκε η φόρτωση στην εκκίνηση, επιλέξτε Φόρτωση αποθηκευμένων plugins τώρα από το tray."));
            }
            if (pluginInfos.Count > 0)
            {
                AddSection(pluginCard, StudioText("Installed plugins", "Εγκατεστημένα plugins"));
                bool greek = LocalizationManager.CurrentLanguage == "el";
                foreach (var (id, info) in pluginInfos)
                {
                    var captured = info;
                    var capturedId = id;
                    var details = AddCardSection(pluginCard, captured.Name + "  v" + captured.Version, 710);
                    AddText(details, $"{captured.Name}  v{captured.Version}\n{(greek ? captured.DescriptionEl : captured.DescriptionEn)}\n{captured.Author} · {captured.License}");

                    // Ζητήθηκε ρητά: ξεχωριστό κουμπί ενεργοποίησης/απενεργοποίησης ΓΙΑ ΑΥΤΟ το plugin
                    // (όχι μόνο ο γενικός διακόπτης "Φόρτωση plugins" στις Ρυθμίσεις). Αλλαγές στα
                    // στοιχεία πλοήγησης/tray χρειάζονται επανεκκίνηση· το ίδιο το plugin σταματά/ξεκινά αμέσως.
                    var enableToggle = new FlatCheckBox
                    {
                        Text = LocalizationManager.T("About.PluginEnabled"),
                        AutoSize = true,
                        Checked = Services.PluginHost.Instance.IsPluginEnabled(capturedId),
                        BackColor = UiTheme.Surface,
                        Margin = new Padding(0, 0, 0, 6)
                    };
                    bool refreshingPluginToggle = false;
                    enableToggle.CheckedChanged += (_, _) =>
                    {
                        if (refreshingPluginToggle) return;
                        try
                        {
                            if (enableToggle.Checked && PluginHost.SamePluginId(capturedId, PluginHost.CurrentCrawlerId))
                                FamilyWindows.OpenIntegratedCrawler(this, LocalizationManager.CurrentLanguage == "el", closeFamily: false);
                            else Services.PluginHost.Instance.SetPluginEnabled(capturedId, enableToggle.Checked);
                            if (!enableToggle.IsDisposed)
                            {
                                refreshingPluginToggle = true;
                                try { enableToggle.Checked = Services.PluginHost.Instance.IsPluginEnabled(capturedId); }
                                finally { refreshingPluginToggle = false; }
                            }
                        }
                        catch (Exception ex)
                        {
                            refreshingPluginToggle = true;
                            try { enableToggle.Checked = Services.PluginHost.Instance.IsPluginEnabled(capturedId); }
                            finally { refreshingPluginToggle = false; }
                            MessageBox.Show(this, ex.Message, "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    };
                    details.Controls.Add(enableToggle);
                    AddPluginUpdateAction(details, capturedId, captured.Name, captured.Version);
                    AddText(details, StudioText("Declared plugin capabilities: ", "Δηλωμένες δυνατότητες plugin: ")
                        + Services.PluginHost.Instance.PluginPermissions(capturedId));
                    var signatureButton = NewHoverButton(StudioText("Inspect publisher and signature", "Έλεγχος εκδότη και υπογραφής"), () => { });
                    signatureButton.Click += async (_, _) =>
                    {
                        if (!signatureButton.Enabled) return;
                        signatureButton.Enabled = false;
                        try
                        {
                            string report = await Services.PluginHost.Instance.InspectPluginPublisherAsync(capturedId);
                            if (!signatureButton.IsDisposed && !IsDisposed && !Disposing)
                                ShowTextDialog(captured.Name, StudioText("Package signature", "Υπογραφή πακέτου"), report);
                        }
                        catch (Exception ex)
                        {
                            if (!signatureButton.IsDisposed && !IsDisposed && !Disposing)
                                MessageBox.Show(this, ex.Message, "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        finally { if (!signatureButton.IsDisposed) signatureButton.Enabled = true; }
                    };
                    details.Controls.Add(signatureButton);
                    if (Services.PluginHost.Instance.HasIsolatedFeed(capturedId))
                    {
                        var previewFeed = NewHoverButton(StudioText("Preview isolated plugin feed", "Προεπισκόπηση απομονωμένης ροής plugin"), () => { });
                        previewFeed.Click += async (_, _) =>
                        {
                            if (!previewFeed.Enabled) return;
                            previewFeed.Enabled = false;
                            try
                            {
                                var items = await Services.PluginHost.Instance.ReadIsolatedFeedAsync(capturedId);
                                string content = items.Count == 0 ? StudioText("No items returned.", "Δεν επιστράφηκαν στοιχεία.") :
                                    string.Join(Environment.NewLine + Environment.NewLine, items.Select(x=>x.Text));
                                if (!previewFeed.IsDisposed && !IsDisposed && !Disposing)
                                    ShowTextDialog(captured.Name, StudioText("Isolated feed — read only", "Απομονωμένη ροή — μόνο ανάγνωση"), content);
                            }
                            catch (Exception ex)
                            {
                                if (!previewFeed.IsDisposed && !IsDisposed && !Disposing)
                                    MessageBox.Show(this, ex.Message, "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                            finally { if (!previewFeed.IsDisposed) previewFeed.Enabled = true; }
                        };
                        details.Controls.Add(previewFeed);
                    }
                    var revokeBtn = NewHoverButton(StudioText("Revoke plugin approval", "Ανάκληση έγκρισης plugin"), () =>
                    {
                        if (MessageBox.Show(this, StudioText(
                            "Stop this plugin and revoke its approval? Restart Opsis to unload the DLL completely.",
                            "Να σταματήσει το plugin και να ανακληθεί η έγκριση; Απαιτείται επανεκκίνηση του Opsis για πλήρη αποφόρτωση του DLL."),
                            "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                        Services.PluginHost.Instance.RevokePluginTrust(capturedId);
                        ShowAbout();
                    });
                    details.Controls.Add(revokeBtn);

                    // Ζητήθηκε (σύγκριση με τον μηχανισμό plugin του Kombos): αφαίρεση plugin από
                    // μέσα στο Opsis, όχι μόνο ενεργό/ανενεργό. Ο φάκελος διαγράφεται αμέσως αν
                    // γίνεται (δεν θα γίνεται συνήθως — το .dll είναι ήδη φορτωμένο σε αυτή τη
                    // διεργασία), αλλιώς προγραμματίζεται καθαρή διαγραφή στην επόμενη εκκίνηση.
                    var uninstallBtn = NewHoverButton(LocalizationManager.T("About.PluginUninstall"), () =>
                    {
                        var choice = MessageBox.Show(
                            string.Format(LocalizationManager.T("About.PluginUninstallConfirmBody"), captured.Name),
                            LocalizationManager.T("About.PluginUninstallConfirmTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                        if (choice != DialogResult.Yes) return;
                        try
                        {
                            bool removedNow = Services.PluginHost.Instance.UninstallPlugin(capturedId);
                            _statusLabel.Text = LocalizationManager.T(removedNow ? "About.PluginUninstalledNow" : "About.PluginUninstallQueued");
                            ShowAbout();
                        }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    });
                    uninstallBtn.Margin = new Padding(0, 0, 0, 6);
                    details.Controls.Add(uninstallBtn);

                    var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(660, 0), Margin = new Padding(0, 0, 0, 12) };
                    foreach (var section in captured.Sections)
                    {
                        var s = section;
                        var title = greek ? s.TitleEl : s.TitleEn;
                        row.Controls.Add(NewHoverButton(title, () => ShowTextDialog(captured.Name + " — " + title, captured.Name + " v" + captured.Version, s.Text)));
                    }
                    details.Controls.Add(row);
                }
            }

            var guideCard = AddCardSection(panel, LocalizationManager.T("About.SectionInstructions"));
            AddText(guideCard, LocalizationManager.T("About.InstructionsList"));
            AddSection(guideCard, LocalizationManager.T("Nav.Widgets"));
            AddText(guideCard, LocalizationManager.T("Widgets.Intro"));
            AddSection(guideCard, LocalizationManager.T("Nav.DeskZones"));
            AddText(guideCard, LocalizationManager.T("DeskZones.Intro"));
            AddSection(guideCard, LocalizationManager.T("DeskZones.SectionContainers"));
            AddText(guideCard, LocalizationManager.T("DeskZones.ContainersIntro"));
            AddSection(guideCard, LocalizationManager.T("About.DeskContainersGuideTitle"));
            AddText(guideCard, LocalizationManager.T("About.DeskContainersGuide"));
            AddSection(guideCard, LocalizationManager.T("Nav.Wallpaper"));
            AddText(guideCard, LocalizationManager.T("Wallpaper.Intro"));
            AddSection(guideCard, LocalizationManager.T("Nav.Personalization"));
            AddText(guideCard, LocalizationManager.T("Personalization.Intro"));
            AddSection(guideCard, LocalizationManager.T("Nav.Automation"));
            AddText(guideCard, LocalizationManager.T("Automation.Intro"));

            AddSection(guideCard, LocalizationManager.T("About.SectionShortcuts"));
            guideCard.Controls.Add(new ShortcutsCard(LocalizationManager.T("About.ShortcutsList")) { Margin = new Padding(0, 0, 0, 14) });

            AddSection(appCard, LocalizationManager.T("About.SectionLicense"));
            AddText(appCard, LocalizationManager.T("About.LicenseSummary"));
            AddText(appCard, LocalizationManager.T("About.LandmarkCredits"));
            AddSection(appCard, StudioText("Sources & third-party credits", "Πηγές και αναφορές δημιουργών"));
            AddText(appCard, StudioText("View external assets, authors, sources, licenses and modifications. Review-only cinematic assets are distinguished from distributed content.", "Προβολή εξωτερικού υλικού, δημιουργών, πηγών, αδειών και τροποποιήσεων. Το δοκιμαστικό κινηματογραφικό υλικό διακρίνεται από το διανεμόμενο."));
            appCard.Controls.Add(StudioButton(StudioText("Sources & licenses", "Πηγές και άδειες"), ShowSourceCredits, 260));
            SetPage("Page.About.Title", panel);
        }

        // Ζητήθηκε ρητά "βελτίωσε το κείμενο και την εμφάνιση του παραθύρου άδειας χρήσης" — πριν
        // ήταν ένα flat TextBox με το LICENSE file χυμένο μέσα ως ένα αδιαφοροποίητο μπλοκ μονοσπέικ
        // κειμένου (χωρίς ιεραρχία ανάμεσα στην περίληψη, τη νομική ρήτρα και τα third-party
        // components). Τώρα: επικεφαλίδα με εικονίδιο+τίτλο, RichTextBox που ξεχωρίζει οπτικά τις 4
        // ενότητες του LICENSE (διαχωρισμένες ήδη με "----" γραμμές στο ίδιο το αρχείο) — επικεφαλίδα
        // κάθε ενότητας σε accent χρώμα/bold, το ίδιο το νομικό κείμενο MIT σε μικρότερη γραμματοσειρά
        // (είναι το λιγότερο σημαντικό για τον μέσο χρήστη να διαβάσει προσεκτικά) — plus pill κουμπί
        // συνεπές με το υπόλοιπο MediaPlayerPro-style πέρασμα της εφαρμογής.
        // Γενικό themed παράθυρο κειμένου (βοήθεια/οδηγίες/ιστορικό/άδεια plugin). Ίδια αισθητική με το παράθυρο άδειας.
        private void ShowTextDialog(string title, string subtitle, string text)
        {
            using var dialog = new MotionDesk.UI.AppDialog
            {
                Text = title,
                StartPosition = FormStartPosition.CenterParent,
                Size = new Size(720, 640),
                BackColor = UiTheme.PageBackground,
                ForeColor = UiTheme.TextPrimary,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false
            };
            dialog.HandleCreated += (_, _) => { int d = UiTheme.Background.GetBrightness() < 0.5f ? 1 : 0; try { DwmSetWindowAttribute(dialog.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref d, sizeof(int)); } catch (DllNotFoundException) { } };

            var header = new Panel { Dock = DockStyle.Top, Height = 60, BackColor = UiTheme.Surface };
            header.Controls.Add(new Label { Text = title, Font = new Font("Segoe UI Semibold", 13f, FontStyle.Bold), ForeColor = UiTheme.TextPrimary, AutoSize = true, Location = new Point(20, 8) });
            header.Controls.Add(new Label { Text = subtitle, Font = UiTheme.FontBody, ForeColor = UiTheme.TextSecondary, AutoSize = true, Location = new Point(20, 34) });

            var box = new RichTextBox
            {
                Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = UiTheme.PageBackground,
                ForeColor = UiTheme.TextPrimary, Font = new Font("Segoe UI", 10f), DetectUrls = false, Text = text.Replace("\r\n", "\n")
            };
            var footer = new Panel { Dock = DockStyle.Bottom, Size = new Size(dialog.ClientSize.Width, 56), BackColor = UiTheme.PageBackground };
            var ok = new HoverButton { Text = "OK", Width = 110, Height = 34, FlatStyle = FlatStyle.Flat, BackColor = UiTheme.AccentCyan, ForeColor = Color.White, Cursor = Cursors.Hand, DialogResult = DialogResult.OK, Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(footer.ClientSize.Width - 126, 10) };
            ok.FlatAppearance.BorderSize = 0;
            footer.Controls.Add(ok);
            dialog.Controls.Add(box);
            dialog.Controls.Add(footer);
            dialog.Controls.Add(header);
            dialog.AcceptButton = ok;
            dialog.ShowDialog(this);
        }

        internal static void SaveHelpPreview(string png, int tab) => HelpForm.SavePreview(png, VersionHistory, tab);

        // A scrolling page that does NOT jump when a control inside it gets the focus or changes size (the "auto scroll-up" bug: WinForms scrolls a focused child
        // into view, which on a tall page throws the user back to the top while they are working further down).
        private sealed class NoJumpFlowPanel : FlowLayoutPanel
        {
            protected override Point ScrollToControl(Control activeControl) => DisplayRectangle.Location;
        }

        private string? _lastPageKey;

        private FlowLayoutPanel CreatePagePanel()
        {
            var panel = new NoJumpFlowPanel
            {
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(4),
                BackColor = UiTheme.PageBackground
            };
            // Ζητήθηκε ρητά "να μην είναι το scrollbar λευκό στο dark mode".
            GlassBlur.ApplyScrollbarTheme(panel, UiTheme.Background.GetBrightness() < 0.5f);
            // ΔΙΟΡΘΩΣΗ πραγματικού bug, live-verified ("scroll up issues στις καρτέλες"): τα Windows
            // στέλνουν WM_MOUSEWHEEL στο control ΚΑΤΩ από τον κέρσορα, όχι απαραίτητα στο
            // AutoScroll FlowLayoutPanel της σελίδας — μόλις ο κέρσορας βρεθεί πάνω από ένα Button/
            // CheckBox/Label (πρακτικά αναπόφευκτο σε μια σελίδα γεμάτη κουμπιά), η κύλιση φαινόταν
            // να "κολλάει" εκεί, ενώ στην πραγματικότητα απλώς δεν έφτανε ΠΟΤΕ στο panel. Λύση:
            // προώθηση του MouseWheel από ΚΑΘΕ child control (καθώς προστίθεται, αναδρομικά) πίσω
            // στο scroll του page panel — εκτός από controls με δικό τους νόημα για το wheel
            // (TextBox/ComboBox/NumericUpDown, ή ήδη ξεχωριστά AutoScroll containers).
            EnableWheelPassthrough(panel);
            return panel;
        }

        private static void EnableWheelPassthrough(ScrollableControl scrollHost)
        {
            void Hook(Control c)
            {
                bool hasOwnWheelMeaning = c is TextBoxBase || c is ListControl || c is NumericUpDown
                    || (c is ScrollableControl inner && !ReferenceEquals(inner, scrollHost) && inner.AutoScroll);
                if (!ReferenceEquals(c, scrollHost) && !hasOwnWheelMeaning)
                {
                    c.MouseWheel += (_, e) =>
                    {
                        if (e is HandledMouseEventArgs hme) hme.Handled = true;
                        var pos = scrollHost.AutoScrollPosition;
                        int newY = Math.Max(0, -pos.Y - e.Delta);
                        scrollHost.AutoScrollPosition = new Point(-pos.X, newY);
                    };
                }
                if (!hasOwnWheelMeaning)
                {
                    c.ControlAdded += (_, ce) => { if (ce.Control != null) Hook(ce.Control); };
                    foreach (Control child in c.Controls) Hook(child);
                }
            }
            Hook(scrollHost);
        }

        private static void AddHeading(Control parent, string text)
        {
            parent.Controls.Add(new Label
            {
                AutoSize = true,
                Width = 760,
                Text = text,
                Font = UiTheme.FontHeading,
                ForeColor = UiTheme.TextPrimary,
                Margin = new Padding(0, 0, 0, 4)
            });
        }

        private static Label AddText(Control parent, string text)
        {
            var label = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(parent is FixedWidthFlowPanel fw ? Math.Max(1, fw.FixedWidth - 4) : 780, 0),
                Text = text,
                Font = parent is FixedWidthFlowPanel ? UiTheme.FontCard : UiTheme.FontBody,
                ForeColor = UiTheme.TextSecondary,
                Margin = new Padding(0, 0, 0, 14)
            };
            parent.Controls.Add(label);
            return label;
        }

        private static void AddSection(Control parent, string text, Action? reset = null)
        {
            var title = new Label
            {
                AutoSize = true,
                Text = UiTheme.UpperNoAccents(text),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = UiTheme.AccentCyan,
                Margin = new Padding(0, 14, 0, 6)
            };
            if (reset == null) { parent.Controls.Add(title); return; }
            // card title with a "Reset" button on the right: puts the settings of this section back to their defaults (after a confirmation)
            var row = new Panel { Width = 700, Height = 40, Margin = new Padding(0, 6, 0, 2), BackColor = Color.Transparent };
            title.Margin = new Padding(0); title.Location = new Point(0, 12);
            var btn = new FlatButton { Text = OpsisStrings.T("ui.reset"), Width = 96, Height = 28, Location = new Point(700 - 96, 6) };
            btn.Click += (_, _) =>
            {
                var owner = btn.FindForm();
                if (MessageBox.Show(owner, LocalizationManager.T("Settings.ResetConfirm"), text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                reset();
                (owner as MainWindow)?.NavigateTo("Settings");
            };
            row.Controls.Add(title); row.Controls.Add(btn);
            parent.Controls.Add(row);
        }

        private sealed class FixedWidthPanel : Panel
        {
            private bool _hovered;

            public FixedWidthPanel() { DoubleBuffered = true; }
            public int FixedWidth { get; set; }

            public override Size GetPreferredSize(Size proposedSize) =>
                new(FixedWidth, base.GetPreferredSize(new Size(FixedWidth, proposedSize.Height)).Height);

            protected override void OnSizeChanged(EventArgs e)
            {
                base.OnSizeChanged(e);
                if (Width > 2 && Height > 2) UiTheme.ApplyRoundedRegion(this, 12);
            }

            public void TrackHover(Control child)
            {
                child.MouseEnter += EnterCard;
                child.MouseLeave += LeaveCard;
                child.ControlAdded += (_, args) => { if (args.Control is { } next) TrackHover(next); };
                foreach (Control nested in child.Controls) TrackHover(nested);
            }

            private void EnterCard(object? sender, EventArgs e) => SetHovered(true);

            private void LeaveCard(object? sender, EventArgs e)
            {
                if (!ClientRectangle.Contains(PointToClient(Cursor.Position))) SetHovered(false);
            }

            private void SetHovered(bool hovered)
            {
                if (_hovered == hovered || IsDisposed || Disposing) return;
                _hovered = hovered;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (Width < 8 || Height < 8) return;
                int top = _hovered ? 1 : 3;
                using var outline = UiTheme.RoundedPath(new Rectangle(1, top, Width - 3, Height - 5), 11);
                using var pen = new Pen(_hovered ? BlendChrome(UiTheme.Border, UiTheme.AccentCyan, .32f) : UiTheme.Border);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, outline);
            }
        }

        private sealed class FixedWidthFlowPanel : FlowLayoutPanel
        {
            public FixedWidthFlowPanel() { DoubleBuffered = true; }
            public int FixedWidth { get; set; }
            public override Size GetPreferredSize(Size proposedSize)
            {
                var baseSize = base.GetPreferredSize(new Size(FixedWidth, proposedSize.Height));
                return new Size(FixedWidth, baseSize.Height);
            }
        }

        private static FlowLayoutPanel AddCardSection(Control parent, string title, int width = 760)
        {
            var inner = new FixedWidthFlowPanel { FixedWidth = width - 36, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Width = width - 36 };
            inner.Controls.Add(new Label
            {
                AutoSize = true,
                Text = UiTheme.UpperNoAccents(title),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = UiTheme.AccentCyan,
                Margin = new Padding(0, 0, 0, 10)
            });

            var card = new FixedWidthPanel
            {
                FixedWidth = width,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = UiTheme.Surface,
                Padding = new Padding(18, 14, 18, 16),
                Margin = new Padding(0, 0, 0, 16)
            };
            // A plain Panel does not automatically inset an undocked child.
            // Keep the content within the rounded outline and its padding.
            inner.Location = new Point(card.Padding.Left, card.Padding.Top);
            inner.Margin = Padding.Empty;
            card.Controls.Add(inner);
            var natural = new Dictionary<Control, (int Width, Size Maximum, bool AutoSize, int Height, bool Wrap, int RowWidth)>();
            bool fittingChildren = false;
            void FitChildren()
            {
                if (fittingChildren || inner.IsDisposed) return;
                fittingChildren = true;
                inner.SuspendLayout();
                try
                {
                    foreach (Control child in inner.Controls)
                    {
                        if (child.IsDisposed || child.Name == "action-grid") continue;
                        if (!natural.TryGetValue(child, out var original))
                        {
                            original = (child.Width, child.MaximumSize, child.AutoSize, child.Height,
                                child is FlowLayoutPanel flow && flow.WrapContents,
                                child is FlatToggle toggle ? toggle.RowWidth : 0);
                            natural[child] = original;
                        }
                        int room = Math.Max(1, inner.FixedWidth - inner.Padding.Horizontal - child.Margin.Horizontal);
                        if (child is FlatToggle toggleRow)
                        {
                            int rowWidth = Math.Min(Math.Max(1, original.RowWidth), room);
                            if (toggleRow.RowWidth != rowWidth) toggleRow.RowWidth = rowWidth;
                            if (toggleRow.Width != rowWidth) toggleRow.Width = rowWidth;
                        }
                        else if (child is Label { AutoSize: true } label)
                        {
                            label.MaximumSize = new Size(original.Maximum.Width > 0 ? Math.Min(original.Maximum.Width, room) : room, original.Maximum.Height);
                        }
                        else if (child is FlowLayoutPanel row && row.FlowDirection == FlowDirection.LeftToRight)
                        {
                            int cap = original.Maximum.Width > 0 ? Math.Min(original.Maximum.Width, room) : room;
                            row.MaximumSize = new Size(cap, original.Maximum.Height);
                            bool narrow = original.Width > room;
                            row.WrapContents = original.Wrap || narrow;
                            row.AutoSize = !row.AutoScroll && (original.AutoSize || narrow);
                            if (!row.AutoSize) row.Size = new Size(Math.Min(original.Width, room), original.Height);
                            else if (row.Width > room) row.Width = room;
                        }
                        else if (child is ListView or ListBox or TextBoxBase or ComboBox or Button)
                        {
                            if (!original.AutoSize) child.Width = Math.Min(original.Width, room);
                        }
                    }
                }
                finally
                {
                    inner.ResumeLayout(true);
                    fittingChildren = false;
                }
            }
            inner.ControlAdded += (_, _) => FitChildren();
            inner.ControlRemoved += (_, args) => { if (args.Control != null) natural.Remove(args.Control); };
            card.TrackHover(card);
            parent.Controls.Add(card);
            FitChildren();
            if (parent is NoJumpFlowPanel)
            {
                void FitCard(object? sender, EventArgs args)
                {
                    int available = parent.ClientSize.Width - parent.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth;
                    if (available < 500) return; // ordinary design-time size before the page is mounted
                    int fit = Math.Min(width == 760 ? 1080 : width, available);
                    if (fit != card.FixedWidth)
                    {
                        card.SuspendLayout();
                        try
                        {
                            card.FixedWidth = fit;
                            inner.FixedWidth = Math.Max(1, fit - card.Padding.Horizontal);
                            inner.Width = inner.FixedWidth;
                            card.Width = fit;
                            FitChildren();
                        }
                        finally { card.ResumeLayout(true); }
                    }
                    else FitChildren();
                }
                parent.ClientSizeChanged += FitCard;
                card.Disposed += (_, _) => parent.ClientSizeChanged -= FitCard;
                FitCard(null, EventArgs.Empty);
            }
            return inner;
        }

        private static StatCard AddCard(Control parent, string title, string value, Action? onClick = null)
        {
            var card = new StatCard(title, value) { Width = 760, Height = 80, Margin = new Padding(0, 0, 0, 10) };
            if (onClick != null)
            {
                card.Cursor = Cursors.Hand;
                card.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) onClick(); };
            }
            parent.Controls.Add(card);
            return card;
        }

        private static MeterCard AddMeter(Control parent, string title, double initial)
        {
            var card = new MeterCard(title, initial) { Width = 760, Height = 90, Margin = new Padding(0, 0, 0, 10) };
            parent.Controls.Add(card);
            return card;
        }

        // Πλήρως owner-draw στατιστική κάρτα (τίτλος + τιμή) — τα παιδιά-Label μέσα σε
        // Panel/FlowLayoutPanel εμφάνιζαν σποραδικά αόρατο κείμενο σε αυτό το build/runtime
        // (ίδιας οικογένειας quirk με το NavButton), οπότε ζωγραφίζουμε το κείμενο απευθείας.
        // Συντομεύσεις πληκτρολογίου σε ΕΝΑ ενιαίο στοιχείο: ομάδες, "πλήκτρα" (keycaps) αριστερά και περιγραφή ευθυγραμμισμένη δεξιά.
        // Πηγή: το locale κλειδί About.ShortcutsList — γραμμή "# Τίτλος" = νέα ομάδα, αλλιώς "Πλήκτρα  Περιγραφή" (διπλό κενό ως διαχωριστικό).
        private sealed class ShortcutsCard : Control
        {
            private readonly List<(bool IsHeader, string Left, string Right)> _rows = new();
            private const int CardWidth = 760, KeysX = 20, DescX = 330, RowH = 32, HeaderH = 36, PadTop = 12, PadBottom = 14;

            public ShortcutsCard(string source)
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                foreach (var raw in source.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var line = raw.Trim();
                    if (line.StartsWith("# ")) { _rows.Add((true, line[2..].Trim(), "")); continue; }
                    int sep = line.IndexOf("  ", StringComparison.Ordinal);
                    if (sep <= 0) continue;
                    _rows.Add((false, line[..sep].Trim(), line[(sep + 2)..].Trim()));
                }
                int h = PadTop + PadBottom + _rows.Sum(r => r.IsHeader ? HeaderH : RowH);
                Size = new Size(CardWidth, h);
            }

            protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); UiTheme.ApplyRoundedRegion(this, 8); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(UiTheme.Surface); // Clear, not an antialiased FillRectangle: that leaves a faint line on the edge pixels

                using var headerFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                using var keyFont = new Font("Segoe UI Semibold", 9f);
                using var descFont = new Font("Segoe UI", 10f);
                using var accent = new SolidBrush(UiTheme.AccentCyan);
                using var descBrush = new SolidBrush(UiTheme.TextSecondary);
                using var keyText = new SolidBrush(UiTheme.TextPrimary);
                using var keyFill = new SolidBrush(UiTheme.PageBackground);
                using var keyBorder = new Pen(UiTheme.Border, 1f);
                using var plusBrush = new SolidBrush(UiTheme.TextMuted);
                using var sepPen = new Pen(Color.FromArgb(40, UiTheme.TextMuted), 1f);
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

                int y = PadTop;
                bool first = true;
                foreach (var row in _rows)
                {
                    if (row.IsHeader)
                    {
                        if (!first) g.DrawLine(sepPen, KeysX, y + 2, Width - KeysX, y + 2);
                        g.DrawString(UiTheme.UpperNoAccents(row.Left), headerFont, accent, KeysX, y + 12);
                        y += HeaderH;
                        first = false;
                        continue;
                    }
                    first = false;
                    // keycaps: κάθε κομμάτι πριν/μετά το '+' ως ξεχωριστό "πλήκτρο"
                    int x = KeysX;
                    var parts = row.Left.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (row.Left.EndsWith("+,")) parts = row.Left[..^2].Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Append(",").ToArray();
                    for (int i = 0; i < parts.Length; i++)
                    {
                        var size = TextRenderer.MeasureText(parts[i], keyFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                        int w = Math.Max(26, size.Width + 16);
                        var capRect = new Rectangle(x, y + 3, w, RowH - 8);
                        using (var path = UiTheme.RoundedPath(capRect, 6))
                        {
                            g.FillPath(keyFill, path);
                            g.DrawPath(keyBorder, path);
                        }
                        g.DrawString(parts[i], keyFont, keyText, new RectangleF(capRect.X, capRect.Y, capRect.Width, capRect.Height), sf);
                        x += w;
                        if (i < parts.Length - 1) { g.DrawString("+", descFont, plusBrush, x + 1, y + 5); x += 16; }
                    }
                    g.DrawString(row.Right, descFont, descBrush, new RectangleF(DescX, y + 3, Width - DescX - KeysX, RowH - 6), new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
                    y += RowH;
                }
            }
        }

        private sealed class StatCard : Panel
        {
            private readonly string _title;
            private string _value;

            public StatCard(string title, string value)
            {
                _title = UiTheme.UpperNoAccents(title);
                _value = value;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }

            public new string Text
            {
                get => _value;
                set { _value = value; Invalidate(); }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                g.Clear(UiTheme.Surface); // Clear, not an antialiased FillRectangle: that leaves a faint line on the edge pixels

                using (var accent = new SolidBrush(UiTheme.AccentCyan))
                    g.FillRectangle(accent, 0, 0, 3, Height);

                using var titleFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                using (var titleBrush = new SolidBrush(UiTheme.TextMuted))
                    g.DrawString(_title, titleFont, titleBrush, 18, 12);

                using var valueFont = new Font("Segoe UI", 13f);
                using (var valueBrush = new SolidBrush(UiTheme.TextPrimary))
                    g.DrawString(_value, valueFont, valueBrush, 18, 36);
            }
        }

        // Κάρτα μέτρησης με δυναμική, χρωματιστή μπάρα (πράσινο → κίτρινο → κόκκινο ανάλογα με %).
        // Πραγματικό sparkline chart (area fill + γραμμή + τελευταίο σημείο τονισμένο) αντί για
        // απλό κείμενο — ζητήθηκε ρητά "όμορφα γραφήματα" για Network/Processes/Power. Στηρίζεται
        // αυτόματα στη μεγαλύτερη τιμή του ιστορικού (min floor) ώστε να μη χρειάζεται fixed cap.
        internal sealed class SparklineCard : Panel
        {
            private readonly string _title;
            private readonly double _minScaleFloor;
            private readonly int _maxPoints;
            private readonly Queue<double?> _series1 = new();
            private readonly Queue<double?>? _series2;
            private readonly bool _hasSeries2;
            private string _valueText = "";

            public SparklineCard(string title, int seriesCount, double minScaleFloor, int maxPoints = 30)
            {
                _title = title;
                _minScaleFloor = minScaleFloor;
                _maxPoints = maxPoints;
                _hasSeries2 = seriesCount >= 2;
                if (_hasSeries2) _series2 = new Queue<double?>();
                AccessibleName = title;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }

            internal double?[] PrimaryHistory => _series1.ToArray();
            internal double?[] SecondaryHistory => _series2?.ToArray() ?? [];
            internal static double? ValidSample(double? value) =>
                value is double n && double.IsFinite(n) && n >= 0 ? n : null;

            internal void SetStatus(string valueText)
            {
                _valueText = valueText;
                AccessibleDescription = valueText;
                Invalidate();
            }

            public void Push(double? value1, double? value2, string valueText)
            {
                _series1.Enqueue(ValidSample(value1));
                while (_series1.Count > _maxPoints) _series1.Dequeue();
                if (_hasSeries2)
                {
                    _series2!.Enqueue(ValidSample(value2));
                    while (_series2.Count > _maxPoints) _series2.Dequeue();
                }
                SetStatus(valueText);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(UiTheme.Surface); // Clear, not an antialiased FillRectangle: that leaves a faint line on the edge pixels
                using (var accent = new SolidBrush(UiTheme.AccentCyan))
                    g.FillRectangle(accent, 0, 0, 3, Height);

                using var titleFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                using (var titleBrush = new SolidBrush(UiTheme.TextMuted))
                    g.DrawString(_title, titleFont, titleBrush, 18, 10);
                using var valueFont = new Font("Segoe UI", 11.5f);
                using (var valueBrush = new SolidBrush(UiTheme.TextPrimary))
                    g.DrawString(_valueText, valueFont, valueBrush, 18, 28);

                if (_series1.Count == 0) return;
                int chartX = 18, chartY = 54, chartW = Math.Max(10, Width - 36), chartH = Math.Max(10, Height - 66);

                using (var gridPen = new Pen(UiTheme.Border))
                    for (int i = 0; i <= 2; i++)
                    {
                        int y = chartY + chartH * i / 2;
                        g.DrawLine(gridPen, chartX, y, chartX + chartW, y);
                    }

                double scaleMax = Math.Max(_minScaleFloor, Math.Max(MaxOf(_series1), _hasSeries2 ? MaxOf(_series2!) : 0));
                DrawSeries(g, _series1, chartX, chartY, chartW, chartH, scaleMax, UiTheme.AccentCyan, true);
                if (_hasSeries2) DrawSeries(g, _series2!, chartX, chartY, chartW, chartH, scaleMax, UiTheme.AccentBlue, false);
            }

            private static double MaxOf(Queue<double?> q) => q.Where(v=>v.HasValue).Select(v=>v!.Value).DefaultIfEmpty(0).Max();

            // Split at unavailable samples: never connect a line across a gap
            // or fabricate a zero. The newest slot stays at the right edge.
            private void DrawSeries(Graphics g, Queue<double?> series, int chartX, int chartY, int chartW, int chartH, double scaleMax, Color color, bool fillArea)
            {
                var values = series.ToArray();
                var points = new List<PointF>();
                void DrawRun()
                {
                    if (points.Count == 0) return;
                    if (points.Count > 1)
                    {
                        if (fillArea)
                        {
                            var area = points.Concat(new[]{new PointF(points[^1].X,chartY+chartH),new PointF(points[0].X,chartY+chartH)}).ToArray();
                            using var brush = new LinearGradientBrush(new RectangleF(chartX,chartY,chartW,chartH),Color.FromArgb(70,color),Color.FromArgb(0,color),90f);
                            g.FillPolygon(brush,area);
                        }
                        using var pen = new Pen(color,1.8f){LineJoin=LineJoin.Round};
                        g.DrawLines(pen,points.ToArray());
                    }
                    using var dot = new SolidBrush(color);
                    var last=points[^1];
                    g.FillEllipse(dot,last.X-2,last.Y-2,4,4);
                    points.Clear();
                }
                for(int i=0;i<values.Length;i++)
                {
                    if(values[i] is not double value){DrawRun();continue;}
                    float x=chartX+chartW*(_maxPoints-values.Length+i)/(float)Math.Max(1,_maxPoints-1);
                    double fraction=scaleMax>0?Math.Clamp(value/scaleMax,0,1):0;
                    points.Add(new PointF(x,chartY+chartH-(float)(fraction*chartH)));
                }
                DrawRun();
            }
        }

        internal sealed class MeterCard : Panel
        {
            private readonly string _title;
            private double? _percent;
            private string _valueText;
            internal bool HasReading => _percent.HasValue;

            public MeterCard(string title, double percent)
            {
                _title = UiTheme.UpperNoAccents(title);
                _percent = ResourceEvidence.Valid(percent) ? percent : null;
                _valueText = "";
                AccessibleRole = AccessibleRole.Indicator;
                AccessibleName = title;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }

            public void SetValue(double? percent, string valueText)
            {
                _percent = ResourceEvidence.Valid(percent) ? percent : null;
                _valueText = valueText;
                AccessibleDescription = valueText;
                Invalidate();
            }

            private static Color BarColor(double percent)
            {
                if (percent < 50) return Color.FromArgb(46, 204, 113);   // green
                if (percent < 80) return Color.FromArgb(241, 196, 15);   // yellow
                return Color.FromArgb(231, 76, 60);                      // red
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                g.Clear(UiTheme.Surface); // Clear, not an antialiased FillRectangle: that leaves a faint line on the edge pixels
                using (var accent = new SolidBrush(UiTheme.AccentCyan))
                    g.FillRectangle(accent, 0, 0, 3, Height);

                // Ζητήθηκε ρητά "τα στατιστικά απόδοσης δίπλα στον τίτλο και όχι από κάτω" —
                // τίτλος αριστερά, τιμή δεξιά-στοιχισμένη, στην ΙΔΙΑ γραμμή αντί για από κάτω.
                using var titleFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                // Split title and value into nonoverlapping columns; preserve the
                // requested same-line layout even in a narrow window.
                float titleWidth = Math.Min(Width * .4f, Math.Max(0, Width - 36));
                using (var titleBrush = new SolidBrush(UiTheme.TextMuted))
                using (var titleFormat = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(_title, titleFont, titleBrush, new RectangleF(18, 12, titleWidth, 24), titleFormat);

                using var valueFont = new Font("Segoe UI", 13f);
                using var valueFormat = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                var valueRect = new RectangleF(22 + titleWidth, 2, Math.Max(0, Width - 40 - titleWidth), 28);
                using (var valueBrush = new SolidBrush(UiTheme.TextPrimary))
                    g.DrawString(_valueText, valueFont, valueBrush, valueRect, valueFormat);

                var barRect = new Rectangle(18, Height - 22, Width - 36, 8);
                using (var track = new SolidBrush(UiTheme.SurfaceHover))
                using (var trackPath = UiTheme.RoundedPath(barRect, 4))
                    g.FillPath(track, trackPath);

                int fillWidth = _percent is double p ? (int)(barRect.Width * (p / 100.0)) : 0;
                if (fillWidth > 4)
                {
                    var fillRect = new Rectangle(barRect.X, barRect.Y, fillWidth, barRect.Height);
                    using var fillBrush = new SolidBrush(BarColor(_percent!.Value));
                    using var fillPath = UiTheme.RoundedPath(fillRect, 4);
                    g.FillPath(fillBrush, fillPath);
                }
            }
        }

        // Δύο-στηλη σειρά κουμπιών (π.χ. Quick Launch / Workspace) για εξοικονόμηση κάθετου χώρου.
        private static FlowLayoutPanel ActionGrid() => new()
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = Padding.Empty
        };

        private static void FitActionGrid(Control parent, FlowLayoutPanel grid, int preferredWidth, int captionInset, int minimumHeight, bool square = false)
        {
            grid.Name = "action-grid";
            bool fitting = false;
            int currentColumns = 1;
            // Keep each row tall enough even when a caller or DPI change resizes
            // an individual button without resizing its parent.
            void FitExistingWidths(object? sender, EventArgs args)
            {
                if (fitting || grid.IsDisposed) return;
                fitting = true;
                grid.SuspendLayout();
                try
                {
                    var buttons = grid.Controls.OfType<Button>().ToArray();
                    if (square)
                    {
                        foreach (var button in buttons)
                            if (button.Height != button.Width) button.Height = button.Width;
                        return;
                    }
                    for (int row = 0; row < buttons.Length; row += currentColumns)
                    {
                        int end = Math.Min(row + currentColumns, buttons.Length);
                        int height = 0;
                        for (int i = row; i < end; i++)
                        {
                            var button = buttons[i];
                            int inset = Math.Max(button.Padding.Horizontal, grid.LogicalToDeviceUnits(captionInset));
                            height = Math.Max(height, CaptionHeight(button.Text, Math.Max(1, button.ClientSize.Width), inset, button.Font,
                                grid.LogicalToDeviceUnits(minimumHeight), grid.LogicalToDeviceUnits(14)));
                        }
                        for (int i = row; i < end; i++)
                            if (buttons[i].Height != height) buttons[i].Height = height;
                    }
                }
                finally { grid.ResumeLayout(); fitting = false; }
            }
            void Fit(object? sender, EventArgs args)
            {
                if (fitting || grid.IsDisposed || parent.ClientSize.Width <= 0) return;
                fitting = true;
                grid.SuspendLayout();
                try
                {
                    int available = parent is FixedWidthFlowPanel card
                        ? card.FixedWidth
                        : parent.ClientSize.Width - parent.Padding.Horizontal
                            - (parent is ScrollableControl { AutoScroll: true } ? SystemInformation.VerticalScrollBarWidth : 0);
                    int maxWidth = grid.LogicalToDeviceUnits(1044);
                    available = Math.Clamp(available, 1, maxWidth);
                    grid.MaximumSize = new Size(available, 0);
                    var buttons = grid.Controls.OfType<Button>().ToArray();
                    if (buttons.Length == 0) return;
                    int gap = buttons.Max(button => button.Margin.Horizontal);
                    int desired = grid.LogicalToDeviceUnits(preferredWidth);
                    int columns = Math.Max(1, Math.Min(Math.Min(buttons.Length, square ? 7 : 4),
                        available / (grid.LogicalToDeviceUnits(square ? 132 : 180) + gap)));
                    currentColumns = columns;
                    int width = Math.Max(1, Math.Min(desired, available / columns - gap));
                    for (int row = 0; row < buttons.Length; row += columns)
                    {
                        int end = Math.Min(row + columns, buttons.Length);
                        int height = 0;
                        for (int i = row; i < end; i++)
                            height = Math.Max(height, CaptionHeight(buttons[i].Text, width,
                                Math.Max(buttons[i].Padding.Horizontal, grid.LogicalToDeviceUnits(captionInset)), buttons[i].Font,
                                grid.LogicalToDeviceUnits(minimumHeight), grid.LogicalToDeviceUnits(14)));
                        for (int i = row; i < end; i++)
                            buttons[i].Size = new Size(width, square ? width : height);
                    }
                }
                finally
                {
                    grid.ResumeLayout();
                    fitting = false;
                }
            }
            parent.ClientSizeChanged += Fit;
            grid.DpiChangedAfterParent += Fit;
            foreach (Control button in grid.Controls)
            {
                button.TextChanged += FitExistingWidths;
                button.SizeChanged += FitExistingWidths;
                button.FontChanged += FitExistingWidths;
                button.PaddingChanged += FitExistingWidths;
            }
            grid.Disposed += (_, _) => parent.ClientSizeChanged -= Fit;
            Fit(null, EventArgs.Empty);
        }

        private const TextFormatFlags ActionCaptionFlags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;

        private static int CaptionHeight(string text, int width, int horizontalInset, Font font, int minimum = 40, int verticalInset = 14) =>
            Math.Max(minimum, TextRenderer.MeasureText(text, font, new Size(Math.Max(1, width - horizontalInset), int.MaxValue),
                ActionCaptionFlags).Height + verticalInset);

        // U88: standalone actions identified by the physical caption audit.
        // Reuse the same text metrics as the existing rounded action renderer.
        // Keep the selected width and adapt only height, including after DPI,
        // font or responsive-width changes. No polling or new layout engine.
        private static void FitStandaloneActionCaption(Button button, int minimumHeight = 34)
        {
            button.AutoSize = false;
            void Fit(object? sender, EventArgs e)
            {
                if (button.IsDisposed || button.ClientSize.Width <= 0) return;
                int inset = Math.Max(button.Padding.Horizontal, button.LogicalToDeviceUnits(28));
                int height = CaptionHeight(button.Text, button.ClientSize.Width, inset, button.Font,
                    button.LogicalToDeviceUnits(minimumHeight), button.LogicalToDeviceUnits(14));
                if (button.Height != height) button.Height = height;
            }
            button.SizeChanged += Fit;
            button.FontChanged += Fit;
            button.TextChanged += Fit;
            button.PaddingChanged += Fit;
            button.DpiChangedAfterParent += Fit;
            Fit(null, EventArgs.Empty);
        }

        private static void AddButtonGrid(Control parent, params (string Text, EventHandler Action)[] items)
        {
            var grid = ActionGrid();
            foreach (var (text, action) in items)
            {
                var button = new HoverButton(keyboard: true)
                {
                    Text = text,
                    // ΔΙΟΡΘΩΣΗ "μέσα στα πλαίσια έχεις μεγάλο μέγεθος κουμπιών, δεν φαίνεται το 3ο
                    // κουμπί": 372px x2 + περιθώριο ξεπερνούσε το (πλέον σταθερό, βλ. AddCardSection)
                    // εσωτερικό πλάτος της κάρτας (724px) - δύο κουμπιά δίπλα-δίπλα ήδη δεν χωρούσαν
                    // καθαρά, πόσο μάλλον τρία να τυλιχτούν σε 2η γραμμή. 350px x2 + 8px περιθώριο =
                    // 708px, χωράει άνετα μέσα στο 724px.
                    Width = 350,
                    Height = CaptionHeight(text, 350, 32, UiTheme.FontBody),
                    Font = UiTheme.FontBody,
                    UseCompatibleTextRendering = true,
                    FlatStyle = FlatStyle.Flat,
                    ForeColor = UiTheme.TextPrimary,
                    BackColor = UiTheme.Surface,
                    Margin = new Padding(0, 3, 8, 3),
                    Cursor = Cursors.Hand
                };
                button.FlatAppearance.BorderSize = 0;
                button.Click += (sender, e) => action(sender, e);
                grid.Controls.Add(button);
            }
            parent.Controls.Add(grid);
            FitActionGrid(parent, grid, 350, 32, 40);
        }

        // Ίδιο με το AddButtonGrid, αλλά επιστρέφει τα ίδια τα κουμπιά ώστε ο caller να μπορεί να
        // "σημαδέψει" ποιο/ποια είναι αυτή τη στιγμή ενεργά (π.χ. το τρέχον performance mode) —
        // ζητήθηκε ρητά: ενεργές επιλογές πρέπει να έχουν αντίστοιχη οπτική σήμανση στο κουμπί.
        private static Dictionary<string, HoverButton> AddToggleButtonGrid(Control parent, params (string Text, EventHandler Action)[] items)
        {
            var map = new Dictionary<string, HoverButton>();
            var grid = ActionGrid();
            foreach (var (text, action) in items)
            {
                var button = new HoverButton(keyboard: true)
                {
                    Text = text,
                    Width = 180,
                    Height = CaptionHeight(text, 180, 28, UiTheme.FontBody, 38),
                    Font = UiTheme.FontBody,
                    UseCompatibleTextRendering = true,
                    FlatStyle = FlatStyle.Flat,
                    ForeColor = UiTheme.TextPrimary,
                    BackColor = UiTheme.Surface,
                    Margin = new Padding(0, 3, 8, 3),
                    Cursor = Cursors.Hand
                };
                button.FlatAppearance.BorderSize = 0;
                button.Click += (sender, e) => action(sender, e);
                grid.Controls.Add(button);
                map[text] = button;
            }
            parent.Controls.Add(grid);
            FitActionGrid(parent, grid, 180, 28, 38);
            return map;
        }

        // Εφαρμόζει οπτική σήμανση στο ενεργό κουμπί ενός AddToggleButtonGrid — ζητήθηκε ρητά
        // "ενσωμάτωσε την παρουσίαση ενός media player": το ενεργό κουμπί γεμίζει πλήρως με το
        // accent χρώμα (λευκό κείμενο), ίδιο "hero button" στυλ με το γεμάτο Play/Pause κουμπί
        // του MediaPlayerPro, αντί για το προηγούμενο ημιδιάφανο tint + λεπτό περίγραμμα.
        private static void MarkActive(Dictionary<string, HoverButton> buttons, string? activeKey)
        {
            foreach (var (key, btn) in buttons)
            {
                bool active = key == activeKey;
                // ΔΙΟΡΘΩΣΗ πραγματικού bug ("μόνο το τικ φαίνεται, όχι το μπλε χρώμα"): εδώ οριζόταν
                // μόνο το BackColor απευθείας - το HoverButton.MouseLeave όμως το επαναφέρει πάντα σε
                // BaseColor (βλ. σχόλιο στο HoverButton), που έμενε στο προεπιλεγμένο Surface αφού
                // κανείς δεν το ενημέρωνε ποτέ εδώ. Αποτέλεσμα: το μπλε χρωμα του επιλεγμένου κουμπιού
                // εξαφανιζόταν μόλις το ποντίκι έμπαινε και έβγαινε από πάνω του - έμενε μόνο το "✓".
                // Τώρα ενημερώνονται ΚΑΙ το BaseColor/HoverBackColor, ώστε το επιλεγμένο κουμπί να
                // παραμένει μπλε (με ελαφρώς πιο ανοιχτό μπλε στο hover αντί να πέφτει πίσω σε γκρι).
                btn.BaseColor = active ? UiTheme.AccentCyan : UiTheme.Surface;
                btn.HoverBackColor = active ? ControlPaint.Light(UiTheme.AccentCyan, 0.15f) : UiTheme.SurfaceHover;
                btn.BackColor = btn.BaseColor;
                btn.ForeColor = active ? AccentCaptionColor(btn.BackColor) : UiTheme.TextPrimary;
                btn.FlatAppearance.BorderSize = 0;
                btn.Text = active ? "✓  " + key : key;
            }
        }

        // Ίδια διάταξη δύο-στηλών με το AddButtonGrid, αλλά με διανυσματικό εικονίδιο (IconRenderer)
        // αντί για μόνο κείμενο — π.χ. τα κουμπιά "+ System Monitor" της Widget Gallery δεν είχαν
        // κανένα πραγματικό εικονίδιο, μόνο τον χαρακτήρα "＋".
        // 2.6.0: Previous / Pause-Play / Next for the video library (plan 2.1.9).
        private static void AddPlaybackControls(Control parent)
        {
            var row = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 2, 0, 6) };
            var tips = new ToolTip();
            row.Disposed += (_, _) => tips.Dispose();
            FlatButton Make(string glyph, string tip, Action action)
            {
                var b = new FlatButton { AutoSize = false, Width = 72, Height = 36, Text = glyph, Margin = new Padding(0, 0, 8, 0), Font = new Font("Segoe UI Symbol", 11f) };
                tips.SetToolTip(b, tip);
                b.AccessibleName = tip;
                b.Click += (_, _) => action();
                return b;
            }
            row.Controls.Add(Make("\u23EE", LocalizationManager.T("Wallpaper.PreviousVideo"), () => WallpaperHostEngine.Instance.StepVideo(false)));
            var pause = Make(WallpaperHostEngine.UserPaused ? "\u25B6" : "\u23F8", LocalizationManager.T("Wallpaper.PauseVideo"), () => { });
            pause.Click += (_, _) => { WallpaperHostEngine.Instance.TogglePause(); pause.Text = WallpaperHostEngine.UserPaused ? "\u25B6" : "\u23F8"; };
            row.Controls.Add(pause);
            row.Controls.Add(Make("\u23ED", LocalizationManager.T("Wallpaper.NextVideo"), () => WallpaperHostEngine.Instance.StepVideo(true)));
            parent.Controls.Add(row);
        }

        private static void AddIconButtonGrid(Control parent, params (string IconKey, string Text, EventHandler Action)[] items) => AddIconButtonGrid(parent, 350, items);

        // 2.6.0: the width is a parameter. Three 350 px buttons did not fit one row in the default window (the third wrapped or was cut off, plan R.1); the video library
        // uses narrower ones so all three stay on one line.
        private static void AddIconButtonGrid(Control parent, int buttonWidth, params (string IconKey, string Text, EventHandler Action)[] items)
        {
            var grid = ActionGrid();
            foreach (var (iconKey, text, action) in items)
            {
                var button = new IconButton(iconKey, text);
                button.Click += action;
                grid.Controls.Add(button);
            }
            parent.Controls.Add(grid);
            FitActionGrid(parent, grid, buttonWidth, 62, 44);
        }

        private sealed class IconButton : Button
        {
            private static readonly Font CaptionFont = new("Segoe UI", 10f);
            private readonly string _iconKey;
            private readonly bool _squareTile;
            private bool _hovered;
            public bool SelectedCategory { get; init; }

            public IconButton(string iconKey, string text, bool squareTile = false)
            {
                _iconKey = iconKey;
                _squareTile = squareTile;
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                UseVisualStyleBackColor = false;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
                BackColor = Color.Transparent;
                Font = CaptionFont;
                Text = text;
                Cursor = Cursors.Hand;
                AccessibleRole = AccessibleRole.PushButton;
                UseMnemonic = false;
                Margin = new Padding(0, 3, 8, 3);
                SizeChanged += (_, _) => ClipTile();
                ClipTile();
            }

            private void ClipTile()
            {
                if (ClientSize.Width < 3 || ClientSize.Height < 3) return;
                if (_squareTile) UiTheme.ApplyRoundedRegion(this, LogicalToDeviceUnits(8));
                else ClipActionButton(this);
            }

            protected override void OnPaintBackground(PaintEventArgs e) => PaintActionBackdrop(this, e);

            private int Px(int value) => LogicalToDeviceUnits(value);

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hovered = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hovered = false;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (Width < 8 || Height < 8) return;
                var g = e.Graphics;
                var previous = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int radius = _squareTile ? Px(8) : Math.Min(Width, Height) / 2;
                using var outline = UiTheme.RoundedPath(ClientRectangle, radius);
                var colors = (FindForm() as MainWindow)?.CurrentSkinColors ?? ColorsFromTheme(ThemeManager.Current);
                var fill = SystemInformation.HighContrast ? SystemColors.Control : Enabled && _hovered ? colors.Hover : colors.Surface;
                using var background = new SolidBrush(fill);
                g.FillPath(background, outline);
                var edgeBounds = Rectangle.Inflate(ClientRectangle, -1, -1);
                using var edge = UiTheme.RoundedPath(edgeBounds, Math.Max(1, radius - 1));
                using var edgePen = new Pen(ActionOutline(SelectedCategory || _hovered ? colors.Accent : colors.Border, fill), SelectedCategory ? 2f : 1f);
                g.DrawPath(edgePen, edge);

                int iconSize = _squareTile ? Math.Min(Px(48), Math.Max(12, Height / 3)) : Px(22);
                float iconX = _squareTile ? (Width - iconSize) / 2f : Px(14);
                float iconY = _squareTile ? Math.Max(2, Height / 6) : (Height - iconSize) / 2f;
                IconRenderer.Draw(g, _iconKey, new RectangleF(iconX, iconY, iconSize, iconSize),
                    Services.TextContrast.Readable(Enabled ? colors.Accent : colors.Muted, fill));
                if (Focused && ShowFocusCues)
                {
                    var bounds = Rectangle.Inflate(ClientRectangle, -3, -3);
                    using var focus = UiTheme.RoundedPath(bounds, Math.Min(bounds.Width, bounds.Height) / 2);
                    using var pen = new Pen(ActionOutline(colors.Accent, fill));
                    g.DrawPath(pen, focus);
                }

                g.SmoothingMode = previous;
                int captionTop = _squareTile ? (int)iconY + iconSize + Px(5) : 0;
                var caption = _squareTile
                    ? new Rectangle(Px(7), captionTop, Math.Max(1, Width - Px(14)), Math.Max(1, Height - captionTop - Px(6)))
                    : new Rectangle(Px(46), 0, Math.Max(1, Width - Px(62)), Height);
                DrawActionCaption(g, Text, Font, caption, Services.TextContrast.Readable(Enabled ? colors.Text : colors.Muted, fill),
                    _squareTile ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left);
            }
        }

        private static Button AddButton(Control parent, string text, EventHandler action)
        {
            var button = new HoverButton(keyboard: true)
            {
                Text = text,
                Width = 300,
                Height = CaptionHeight(text, 300, 28, UiTheme.FontBody),
                Font = UiTheme.FontBody,
                UseCompatibleTextRendering = true,
                FlatStyle = FlatStyle.Flat,
                ForeColor = UiTheme.TextPrimary,
                BackColor = UiTheme.Surface,
                Margin = new Padding(0, 3, 0, 3),
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (sender, e) => action(sender, e);
            parent.Controls.Add(button);
            return button;
        }

        private sealed class HoverButton : Button
        {
            private bool _hovered;
            public Color BaseColor { get; set; } = UiTheme.Surface;
            public Color HoverBackColor { get; set; } = UiTheme.SurfaceHover;

            public HoverButton(bool keyboard = false)
            {
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                UseVisualStyleBackColor = false;
                UseMnemonic = false;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, keyboard);
                TabStop = keyboard;
                SizeChanged += (_, _) => ClipActionButton(this);
                ClipActionButton(this);
                MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
                MouseLeave += (_, _) => { _hovered = false; Invalidate(); };
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                // Match the parent surface under antialiased edge pixels.
                PaintActionBackdrop(this, e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var colors = (FindForm() as MainWindow)?.CurrentSkinColors ?? ColorsFromTheme(ThemeManager.Current);
                PaintActionButton(this, e.Graphics, Enabled && _hovered ? HoverBackColor : BackColor,
                    Enabled ? ForeColor : colors.Muted, colors.Accent);
            }
        }

        internal static void ClipActionButton(Button button)
        {
            if (button.ClientSize.Width > 2 && button.ClientSize.Height > 2)
                UiTheme.ApplyRoundedRegion(button, Math.Min(button.ClientSize.Width, button.ClientSize.Height) / 2);
        }

        internal static void PaintActionBackdrop(Button button, PaintEventArgs e)
        {
            Control? parent = button.Parent;
            while (parent != null && parent.BackColor.A < 255) parent = parent.Parent;
            using var brush = new SolidBrush(parent?.BackColor ?? UiTheme.PageBackground);
            e.Graphics.FillRectangle(brush, e.ClipRectangle);
        }

        private static void DrawActionCaption(Graphics graphics, string text, Font font, Rectangle bounds, Color color,
            TextFormatFlags alignment)
        {
            var measured = TextRenderer.MeasureText(graphics, text, font,
                new Size(bounds.Width, int.MaxValue), ActionCaptionFlags);
            int shift = Math.Max(0, (bounds.Height - measured.Height) / 2);
            bounds.Y += shift;
            bounds.Height -= shift;
            TextRenderer.DrawText(graphics, text, font, bounds, color,
                ActionCaptionFlags | alignment | TextFormatFlags.PreserveGraphicsClipping);
        }

        internal static Color ActionOutline(Color preferred, Color fill) =>
            SystemInformation.HighContrast ? SystemColors.WindowText : Services.TextContrast.Readable(preferred, fill, 3.0);

        internal static Color ActionCaptionInk(Color preferred, Color fill, bool enabled) =>
            SystemInformation.HighContrast ? (enabled ? SystemColors.ControlText : SystemColors.GrayText) :
                Services.TextContrast.Readable(preferred, fill);

        internal static void PaintActionButton(Button button, Graphics g, Color fill, Color text, Color accent)
        {
            if (button.Width < 8 || button.Height < 8) return;
            if (SystemInformation.HighContrast) fill = SystemColors.Control;
            text = ActionCaptionInk(text, fill, button.Enabled);
            var bounds = button.ClientRectangle;
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var shape = UiTheme.RoundedPath(bounds, Math.Min(bounds.Width, bounds.Height) / 2);
            if (AppSettings.Peek().ThemeMode == "SignatureGlass" && !SystemInformation.HighContrast && bounds.Width > 4 && bounds.Height > 4)
            {
                using var glass = new System.Drawing.Drawing2D.LinearGradientBrush(bounds,
                    Color.FromArgb(Math.Min(255, fill.R + 24), Math.Min(255, fill.G + 32), Math.Min(255, fill.B + 38)),
                    fill, System.Drawing.Drawing2D.LinearGradientMode.Vertical);
                g.FillPath(glass, shape);
                var rimBounds = Rectangle.Inflate(bounds, -1, -1);
                using var rimPath = UiTheme.RoundedPath(rimBounds, Math.Min(rimBounds.Width, rimBounds.Height) / 2);
                using var rimPen = new Pen(Color.FromArgb(150, 126, 219, 255), 1f);
                g.DrawPath(rimPen, rimPath);
            }
            else
            {
                using var brush = new SolidBrush(fill);
                g.FillPath(brush, shape);
            }
            // Always draw a thin visible outline, even for legacy zero-border callers.
            {
                var border = Rectangle.Inflate(bounds, -1, -1);
                using var edge = UiTheme.RoundedPath(border, Math.Min(border.Width, border.Height) / 2);
                var preferred = button.FlatAppearance.BorderColor.IsEmpty ? UiTheme.Border : button.FlatAppearance.BorderColor;
                using var pen = new Pen(ActionOutline(preferred, fill), 1f);
                g.DrawPath(pen, edge);
            }
            if (button.Focused && button.TabStop)
            {
                var inset = Rectangle.Inflate(bounds, -3, -3);
                using var focus = UiTheme.RoundedPath(inset, Math.Min(inset.Width, inset.Height) / 2);
                using var pen = new Pen(ActionOutline(fill == accent ? text : accent, fill));
                g.DrawPath(pen, focus);
            }
            g.Restore(state);

            int padding = Math.Max(Math.Max(button.Padding.Left, button.Padding.Right), button.LogicalToDeviceUnits(14));
            var caption = Rectangle.Inflate(bounds, -Math.Min(padding, (bounds.Width - 1) / 2), -2);
            var alignment = button.TextAlign switch
            {
                ContentAlignment.MiddleLeft => TextFormatFlags.Left,
                ContentAlignment.MiddleRight => TextFormatFlags.Right,
                _ => TextFormatFlags.HorizontalCenter
            };
            DrawActionCaption(g, button.Text, button.Font, caption, text, alignment);
        }

        private static void SaveAppSettings()
        {
            var a = AppSettings.Load();
            a.GridSnap = WidgetSnapEngine.EnableGridSnap;
            a.SnapThreshold = WidgetSnapEngine.SnapThreshold;
            a.GridSize = WidgetSnapEngine.GridSize;
            a.Save();
        }

        private void UpdateStatus()
        {
            RefreshSeasonalBranding();
            var m = SystemMonitorService.Instance.GetSnapshot();
            _statusLabel.Text = string.Format(LocalizationManager.T("Status.SystemFormat"), m.CpuPercent.ToString("0.0"), m.AvailableMemoryMb.ToString("0"), RamUsedPercent(m.AvailableMemoryMb, m.TotalMemoryMb));
        }

        // Ποσοστό χρήσης RAM (χρησιμοποιούμενη/συνολική) — εμφανίζεται δίπλα στα MB στην Αρχική, στη γραμμή κατάστασης, στο Performance και στο widget.
        private static string RamUsedPercent(double availableMb, double totalMb) =>
            totalMb > 0 ? Math.Clamp((totalMb - availableMb) / totalMb * 100.0, 0, 100).ToString("0") : "0";

        internal sealed class SettingsView : Panel
        {
            public SettingsView()
            {
                DoubleBuffered = true;
                BackColor = UiTheme.PageBackground;
                AutoScroll = true;
                GlassBlur.ApplyScrollbarTheme(this, UiTheme.Background.GetBrightness() < 0.5f);
                AutoScroll = false;
                var page = new NoJumpFlowPanel
                {
                    Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown,
                    WrapContents = false, Padding = new Padding(4), BackColor = UiTheme.PageBackground
                };
                GlassBlur.ApplyScrollbarTheme(page, UiTheme.Background.GetBrightness() < 0.5f);
                EnableWheelPassthrough(page);
                AddText(page, LocalizationManager.T("Settings.Intro"));
                Controls.Add(page);

                var discovery = AddCardSection(page, StudioText("Find and use features", "Εύρεση και χρήση λειτουργιών"));
                AddText(discovery, StudioText(
                    "Use search to locate settings and tools. Each feature has its own category; press F1 on a focused control for contextual help.",
                    "Χρησιμοποίησε την αναζήτηση για ρυθμίσεις και εργαλεία. Κάθε λειτουργία έχει τη δική της κατηγορία· πάτησε F1 σε επιλεγμένο στοιχείο για σχετική βοήθεια."));
                AddButton(discovery, StudioText("Find a feature (Ctrl+K)", "Εύρεση λειτουργίας (Ctrl+K)"), (_, _) =>
                    (FindForm() as MainWindow)?.OpenCommandPalette());
                AddButton(discovery, StudioText("Help, history & license (F1)", "Οδηγίες, ιστορικό & άδεια (F1)"), (_, _) =>
                    HelpForm.ShowSingle(FindForm(), VersionHistory, HelpSection.Instructions, "Settings"));

                FlowLayoutPanel NewCard(string title, Action? reset = null)
                {
                    var card = AddCardSection(page, title);
                    if (reset != null)
                    {
                        card.Controls.Add(StudioButton(OpsisStrings.T("ui.reset"), () =>
                        {
                            var owner = FindForm();
                            if (MessageBox.Show(owner, LocalizationManager.T("Settings.ResetConfirm"), title,
                                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                            reset();
                            (owner as MainWindow)?.NavigateTo("Settings");
                        }));
                    }
                    return card;
                }

                // ---- Appearance
                var appearance = NewCard(LocalizationManager.T("Settings.Appearance"));
                appearance.Controls.Add(Checkbox(LocalizationManager.T("Settings.FollowWindowsAccent"), AppSettings.Load().FollowWindowsAccent,
                    v => ThemeManager.SetFollowWindowsAccent(v)));
                appearance.Controls.Add(BuildLanguageRow());
                appearance.Controls.Add(BuildUiScaleRow());
                appearance.Controls.Add(BuildCardFontScaleRow());
                appearance.Controls.Add(Checkbox(LocalizationManager.T("Settings.UiSoundCues"), AppSettings.Load().UiSoundsEnabled,
                    v => { var a = AppSettings.Load(); a.UiSoundsEnabled = v; a.Save(); }));
                appearance.Controls.Add(BuildOpacityRow());
                appearance.Controls.Add(Checkbox(StudioText("Automatic seasonal OPSIS logo", "Αυτόματο εποχικό λογότυπο OPSIS"),
                    AppSettings.Load().SeasonalBrandingEnabled,
                    v => { var a = AppSettings.Load(); a.SeasonalBrandingEnabled = v; a.Save();
                        (FindForm() as MainWindow)?.PreviewSeasonalDate(null); }));
                var seasonalRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 8) };
                var seasonalDate = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 135,
                    MinDate = new DateTime(1900, 1, 1), MaxDate = new DateTime(2099, 12, 31),
                    Value = DateTime.Today, Name = "seasonal-logo-date", AccessibleName = StudioText("Logo preview date", "Ημερομηνία προεπισκόπησης λογοτύπου") };
                seasonalRow.Controls.Add(seasonalDate);
                var previewSeasonal = NewHoverButton(StudioText("Preview date", "Προεπισκόπηση"), () =>
                    (FindForm() as MainWindow)?.PreviewSeasonalDate(seasonalDate.Value));
                previewSeasonal.Name = "seasonal-logo-preview";
                seasonalRow.Controls.Add(previewSeasonal);
                var resetSeasonal = NewHoverButton(StudioText("Today", "Σήμερα"), () =>
                {
                    seasonalDate.Value = DateTime.Today;
                    (FindForm() as MainWindow)?.PreviewSeasonalDate(null);
                });
                resetSeasonal.Name = "seasonal-logo-today";
                seasonalRow.Controls.Add(resetSeasonal);
                appearance.Controls.Add(seasonalRow);
                AddText(appearance, StudioText("Preview is temporary; the app icon and Windows theme stay unchanged.",
                    "Η προεπισκόπηση είναι προσωρινή· το εικονίδιο της εφαρμογής και το θέμα Windows δεν αλλάζουν."));

                var appearanceAdvanced = new StudioAdvancedSection();
                {
                    // GPU glass of widgets / DeskStrip / containers: Auto (default) decides from the computer and the current load; the line below says what is used now and why
                    var modes = new[] { "Auto", "Always", "Blur", "Solid" };
                    var names = new[] { Lx("Αυτόματο (προτεινόμενο)", "Automatic (recommended)"), Lx("Πάντα glass", "Always glass"), Lx("Απλό blur", "Simple blur"), Lx("Συμπαγές", "Solid") };
                    var cur = GlassPolicy.ParseMode(AppSettings.Load().GpuGlassMode, AppSettings.Load().UseGpuGlass).ToString();
                    var status = new Label { AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Margin = new Padding(0, 0, 0, 8), MaximumSize = new Size(640, 0), Text = Lx("Τώρα: ", "Now: ") + GlassService.Describe() };
                    var holder = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
                    FxCombo(holder, Lx("Glass σε widgets / DeskStrip / containers", "Glass for widgets / DeskStrip / containers"), names, names[Math.Max(0, Array.IndexOf(modes, cur))],
                        v => { var a = AppSettings.Load(); a.GpuGlassMode = modes[Math.Max(0, Array.IndexOf(names, v))]; a.Save(); status.Text = Lx("Τώρα: ", "Now: ") + GlassService.Describe(); });
                    holder.Controls.Add(status);
                    appearanceAdvanced.AddControl(holder);
                }
                appearanceAdvanced.AddControl(Checkbox(LocalizationManager.T("Settings.DesktopMenu"), AppSettings.Load().DesktopMenuEnabled,
                    v => { var a = AppSettings.Load(); a.DesktopMenuEnabled = v; a.Save(); DesktopMenu.Apply(v); }, LocalizationManager.T("Settings.DesktopMenuDesc")));
                appearanceAdvanced.AddControl(BuildDarkIntensityRow());
                appearance.Controls.Add(appearanceAdvanced);

                // ---- Startup
                var startup = NewCard(LocalizationManager.T("Settings.SectionStartup"), () =>
                {
                    var d = new AppSettings(); var a = AppSettings.Load();
                    a.RestoreLastSession = d.RestoreLastSession; a.EnableAnimations = d.EnableAnimations; a.MinimizeToTray = d.MinimizeToTray; a.Save();
                    AnimationsSettingChanged?.Invoke();
                });
                startup.Controls.Add(Checkbox(LocalizationManager.T("Settings.StartWithWindows"), StartupManager.IsStartupEnabled(), StartupManager.SetStartup, LocalizationManager.T("Settings.StartWithWindowsDesc")));
                startup.Controls.Add(Checkbox(LocalizationManager.T("Settings.StartEarly"), StartupTask.IsEnabled(), v => System.Threading.Tasks.Task.Run(() => StartupTask.Set(v)), LocalizationManager.T("Settings.StartEarlyDesc")));
                startup.Controls.Add(Checkbox(LocalizationManager.T("Settings.RestoreLastSession"), AppSettings.Load().RestoreLastSession,
                    v => { var a = AppSettings.Load(); a.RestoreLastSession = v; a.Save(); }));
                startup.Controls.Add(Checkbox(StudioText("Reduced startup (optional services suspended)", "Ελαφριά εκκίνηση (αναστολή προαιρετικών υπηρεσιών)"),
                    AppSettings.Load().ReducedStartup,
                    v => { var a = AppSettings.Load(); a.ReducedStartup = v; a.Save(); },
                    StudioText("After restart, use the tray service controls to allow selected groups. Plugins load only on request. Containers and ungated services retain their settings.",
                        "Μετά την επανεκκίνηση, ενεργοποιήστε τις επιθυμητές ομάδες από το tray. Τα plugins φορτώνονται κατόπιν αιτήματος. Τα containers και οι λοιπές υπηρεσίες διατηρούν τις ρυθμίσεις τους."),
                    restart: true));
                startup.Controls.Add(Checkbox(StudioText("Containers only at startup", "Μόνο Containers κατά την εκκίνηση"),
                    AppSettings.Load().ContainersOnlyStartup,
                    v => { var a = AppSettings.Load(); a.ContainersOnlyStartup = v; a.Save(); },
                    StudioText("Requires Native Containers. On restart only the native host and its tray controls start; normal startup can be restored from that tray menu. Other saved preferences are preserved.",
                        "Απαιτεί Native Containers. Μετά την επανεκκίνηση λειτουργούν μόνο ο εγγενής πυρήνας και το μενού του tray. Η κανονική εκκίνηση επανέρχεται από το ίδιο μενού. Οι υπόλοιπες ρυθμίσεις διατηρούνται."),
                    restart: true));
                startup.Controls.Add(Checkbox(LocalizationManager.T("Settings.EnableAnimations"), AppSettings.Load().EnableAnimations,
                    v => { var a = AppSettings.Load(); a.EnableAnimations = v; a.Save(); AnimationsSettingChanged?.Invoke(); }));
                startup.Controls.Add(Checkbox(LocalizationManager.T("Settings.MinimizeToTray"), AppSettings.Load().MinimizeToTray,
                    v => { var a = AppSettings.Load(); a.MinimizeToTray = v; a.Save(); }));

                // ---- Plugins and integrations (Advanced: rarely changed)
                var integrations = NewCard(OpsisStrings.T("ui.about.plugins"));
                integrations.Controls.Add(Checkbox(LocalizationManager.T("Settings.PluginsEnabled"), AppSettings.Load().PluginsEnabled,
                    v => { var a = AppSettings.Load(); a.PluginsEnabled = v; a.Save(); }, restart: true));
                integrations.Controls.Add(Checkbox(StudioText("Defer plugin loading until requested", "Αναβολή φόρτωσης plugins μέχρι να ζητηθεί"),
                    AppSettings.Load().DeferPluginsUntilRequested,
                    v => { var a = AppSettings.Load(); a.DeferPluginsUntilRequested = v; a.Save(); },
                    StudioText("After restart, use Load saved plugins now in the tray. No plugin discovery or DLL loading before that command.",
                        "Μετά την επανεκκίνηση, επιλέξτε Φόρτωση αποθηκευμένων plugins τώρα από το tray. Δεν προηγείται αναζήτηση ή φόρτωση DLL."),
                    restart: true));
                var packageSelection = NewHoverButton(StudioText("Select plugin packages for startup", "Επιλογή πακέτων plugins για εκκίνηση"), () =>
                {
                    using var dialog = new Form
                    {
                        Text = StudioText("Plugin packages — startup selection", "Πακέτα plugins — επιλογή εκκίνησης"),
                        StartPosition = FormStartPosition.CenterParent,
                        ClientSize = new Size(740, 410), MinimumSize = new Size(480, 300)
                    };
                    var list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
                    var note = new Label { Dock = DockStyle.Top, Height = 85, Padding = new Padding(8),
                        Text = StudioText("Checked packages may load after restart, subject to approval and global plugin settings. Unchecked packages are excluded before DLL loading. Already loaded code requires restart. This list is metadata only.",
                            "Τα επιλεγμένα πακέτα μπορούν να φορτωθούν μετά την επανεκκίνηση, με έγκριση και τις γενικές ρυθμίσεις. Τα μη επιλεγμένα αποκλείονται πριν τη φόρτωση DLL. Για ήδη φορτωμένο κώδικα απαιτείται επανεκκίνηση. Η λίστα αφορά μόνο μεταδεδομένα.") };
                    var save = new Button { Dock = DockStyle.Bottom, Height = 38, Enabled = false,
                        Text = StudioText("Save for next restart", "Αποθήκευση για επανεκκίνηση") };
                    dialog.Controls.Add(list); dialog.Controls.Add(note); dialog.Controls.Add(save);
                    string[] paths = Array.Empty<string>();
                    dialog.Shown += async (_, _) =>
                    {
                        try
                        {
                            var found = await Task.Run(() => PluginHost.EnumerateCandidateFolders()
                                .Where(p => Directory.EnumerateFiles(p.Folder, "*Plugin.dll").Take(1).Any())
                                .Select(p => PluginHost.PackageIdentity(p.Folder))
                                .Distinct(StringComparer.OrdinalIgnoreCase).Take(251).ToArray());
                            if (dialog.IsDisposed || dialog.Disposing) return;
                            if (found.Length > 250) note.Text += " · " + StudioText("First 250 packages shown.", "Εμφανίζονται τα πρώτα 250 πακέτα.");
                            paths = found.Take(250).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
                            var excluded = AppSettings.Peek().ExcludedPluginFolders;
                            foreach (var path in paths) list.Items.Add(path, !PluginHost.IsPackageExcluded(path, excluded));
                            save.Enabled = paths.Length > 0;
                        }
                        catch (Exception ex) { if (!dialog.IsDisposed && !dialog.Disposing) note.Text = ex.Message; }
                    };
                    save.Click += (_, _) =>
                    {
                        try
                        {
                            var a = AppSettings.Load();
                            var next = new System.Collections.Generic.HashSet<string>(a.ExcludedPluginFolders ?? new(), StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < paths.Length; i++)
                            {
                                string path = paths[i];
                                next.RemoveWhere(candidate => PluginHost.IsPackageExcluded(path, new[] { candidate }));
                                if (!list.GetItemChecked(i)) next.Add(path);
                            }
                            a.ExcludedPluginFolders = next;
                            a.Save();
                            dialog.Close();
                        }
                        catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Opsis"); }
                    };
                    dialog.ShowDialog(this);
                });
                integrations.Controls.Add(packageSelection);
                integrations.Controls.Add(NewHoverButton(StudioText("Activate News Crawler 0.31.0", "Ενεργοποίηση News Crawler 0.31.0"),
                    () => FamilyWindows.OpenIntegratedCrawler(this, LocalizationManager.CurrentLanguage == "el", closeFamily: false)));
                var maintenance = NewHoverButton(StudioText("Local plugin update / rollback", "Τοπική ενημέρωση / επαναφορά plugin"), () =>
                {
                    using var dialog = new Form { Text = StudioText("Plugin package maintenance", "Συντήρηση πακέτων plugin"),
                        StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(660, 300) };
                    var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12), AutoScroll = true };
                    var info = new Label { Width = 610, Height = 115, AutoEllipsis = true };
                    var update = new Button { AutoSize = true, Text = StudioText("Stage local replacement", "Προετοιμασία τοπικής αντικατάστασης") };
                    var rollback = new Button { AutoSize = true, Text = StudioText("Schedule previous package", "Επαναφορά προηγούμενου πακέτου") };
                    var forget = new Button { AutoSize = true, Text = StudioText("Delete verified rollback archive", "Διαγραφή επαληθευμένου αντιγράφου") };
                    bool busy = false;
                    void RefreshStatus()
                    {
                        try
                        {
                            var state = PluginPackageMaintenance.Status();
                            info.Text = state == null
                                ? StudioText("Select an existing Opsis user-owned plugin folder and a separate extracted replacement. Changes occur on a later startup; approval remains required.", "Επιλέξτε υπάρχον πακέτο στον φάκελο plugins του χρήστη και ξεχωριστό αποσυμπιεσμένο πακέτο. Αλλαγές σε επόμενη εκκίνηση με κανονική έγκριση.")
                                : state.Name + " · " + (state.Pending ? StudioText("Pending restart", "Αναμονή επανεκκίνησης") : StudioText("Verified rollback available", "Διαθέσιμο επαληθευμένο αντίγραφο"));
                            update.Enabled = !busy && state == null;
                            rollback.Enabled = forget.Enabled = !busy && state is { Pending: false };
                        }
                        catch (Exception ex) { info.Text = ex.Message; update.Enabled = rollback.Enabled = forget.Enabled = false; }
                    }
                    async Task RunMaintenance(Action operation)
                    {
                        busy = true; update.Enabled = rollback.Enabled = forget.Enabled = false;
                        try { await Task.Run(operation); }
                        catch (Exception ex) { if (!dialog.IsDisposed && !dialog.Disposing) MessageBox.Show(dialog, ex.Message, "Opsis"); }
                        finally { busy = false; if (!dialog.IsDisposed && !dialog.Disposing) RefreshStatus(); }
                    }
                    update.Click += async (_, _) =>
                    {
                        using var target = new FolderBrowserDialog { Description = "Existing user-owned Opsis plugin package", SelectedPath = Path.Combine(AppPaths.AppDataFolder, "plugins") };
                        if (target.ShowDialog(dialog) != DialogResult.OK) return;
                        using var source = new FolderBrowserDialog { Description = "Separate extracted replacement package" };
                        if (source.ShowDialog(dialog) != DialogResult.OK) return;
                        string oldFolder = target.SelectedPath, newFolder = source.SelectedPath;
                        if (MessageBox.Show(dialog, oldFolder + "\n← " + newFolder + "\nStage for next startup? Existing trust is not transferred.", "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                        await RunMaintenance(() => PluginPackageMaintenance.Stage(oldFolder, newFolder));
                    };
                    rollback.Click += async (_, _) =>
                    {
                        if (MessageBox.Show(dialog, "Restore the archived package on next startup?", "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                            await RunMaintenance(PluginPackageMaintenance.ScheduleRollback);
                    };
                    forget.Click += async (_, _) =>
                    {
                        if (MessageBox.Show(dialog, "Permanently delete the verified rollback copy? Current plugin is retained.", "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                            await RunMaintenance(PluginPackageMaintenance.ForgetArchive);
                    };
                    dialog.FormClosing += (_, e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
                    body.Controls.Add(info); body.Controls.Add(update); body.Controls.Add(rollback); body.Controls.Add(forget);
                    dialog.Controls.Add(body); RefreshStatus(); dialog.ShowDialog(this);
                });
                integrations.Controls.Add(maintenance);
                var integrationsAdvanced = new StudioAdvancedSection();
                {
                    // (plan 2.1.1: the "default look of plugins" setting was removed - plugins always follow the Opsis theme; the Crawler bars follow Windows by their own rule)
                    var discordHost = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
                    BuildDiscordRows(discordHost);
                    integrationsAdvanced.AddControl(discordHost);
                }
                integrations.Controls.Add(integrationsAdvanced);

                // Ζητήθηκε ρητά "ρύθμιση για διαφάνεια παραθύρων των Windows και γρήγορη εκκίνηση
                // στον πίνακα ελέγχου" — πραγματικές ρυθμίσεις των ίδιων των Windows (μητρώο),
                // όχι δικές μας· βλ. WindowsSystemSettings.cs.
                var windowsCard = NewCard(LocalizationManager.T("Settings.SectionWindows"));
                windowsCard.Controls.Add(Checkbox(LocalizationManager.T("Settings.FastStartup"), WindowsSystemSettings.GetFastStartupEnabled(),
                    v =>
                    {
                        if (!WindowsSystemSettings.TrySetFastStartupEnabled(v))
                            MessageBox.Show(this, LocalizationManager.T("Settings.FastStartupAdminRequired"), LocalizationManager.T("Page.Settings.Title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }));

                // Ζητήθηκε ρητά: ο installer εγκαθιστά ήδη το WebView2 Runtime/.NET 11 Runtime μία
                // φορά, αλλά ο χρήστης πρέπει να μπορεί να δει/εγκαταστήσει ξανά τα εξωτερικά
                // dependencies (π.χ. FFmpeg για .wmv) και από μέσα από την εφαρμογή, χωρίς να
                // ξανατρέξει τον installer.
                var dependencies = NewCard(LocalizationManager.T("Settings.SectionDependencies"));
                var dependenciesAdvanced = new StudioAdvancedSection();
                var dependencyRows=DependencyManagerService.All.Select(dep=>BuildDependencyRow(dep)).ToArray();
                foreach(var row in dependencyRows)dependenciesAdvanced.AddControl(row);
                dependencies.Controls.Add(dependenciesAdvanced);
                void FitDependencyRows()
                {
                    if(dependencies.IsDisposed)return;
                    int width=Math.Clamp(dependencies.ClientSize.Width-8,280,700);
                    foreach(var row in dependencyRows)if(!row.IsDisposed&&row.Width!=width)row.LayoutFor(width);
                }
                dependencies.ClientSizeChanged+=(_,_)=>FitDependencyRows();
                FitDependencyRows();
            }

            internal static SettingsRow BuildDependencyRow(DependencyInfo dep,
                Func<Task<DependencyStatus>>? probeFixture=null,
                Func<CancellationToken,Task<(bool Success,string Output)>>? installFixture=null)
            {
                // Use the exact shared Opsis.UI 0.7 SettingsRow owner, which
                // moves the editor below text on narrow layouts.
                var row=new SettingsRow{Name="dependency-"+dep.Id,Width=700,Font=UiTheme.FontBody,
                    Title=dep.Name,Description=dep.Description,MoreText=dep.Description,
                    Margin=new Padding(0,0,0,8),AccessibleName=dep.Name};
                var editor=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                    FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=Padding.Empty,Padding=Padding.Empty};
                var status=new Label{Name="dependency-status-"+dep.Id,AutoSize=true,MaximumSize=new Size(220,0),
                    ForeColor=UiTheme.TextSecondary,Font=UiTheme.FontBody,Margin=new Padding(0,0,0,4),
                    AccessibleName=StudioText("Detection status","Κατάσταση ανίχνευσης")};
                editor.Controls.Add(status);
                var actions=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=Padding.Empty};
                var refresh=StudioButton(StudioText("Check again","Έλεγχος"),()=>{},width:100);
                refresh.Name="dependency-check-"+dep.Id;refresh.Margin=new Padding(0,0,6,0);
                Button? install=null;
                var installCaptions=new[]{LocalizationManager.T("Settings.DependencyInstall"),
                    LocalizationManager.T("Settings.DependencyReinstall"),StudioText("Cancel","Ακύρωση")};
                int InstallWidth(Font font)=>Math.Max(110,installCaptions.Max(c=>
                    TextRenderer.MeasureText(c,font,Size.Empty,TextFormatFlags.NoPadding).Width)+32);
                void SetInstallCaption(string caption)
                {
                    if(install==null||install.IsDisposed)return;
                    install.Text=caption;install.AccessibleName=caption;
                    install.Width=InstallWidth(install.Font);
                    install.Height=installCaptions.Max(c=>CaptionHeight(c,install.Width,32,install.Font));
                }
                actions.Controls.Add(refresh);
                editor.Controls.Add(actions);
                if(dep.WingetId!=null)
                {
                    install=StudioButton(installCaptions[0],()=>{},width:InstallWidth(UiTheme.FontBody));
                    install.Name="dependency-install-"+dep.Id;install.Margin=Padding.Empty;
                    SetInstallCaption(installCaptions[0]);
                    install.FontChanged+=(_,_)=>{SetInstallCaption(install.Text);if(!row.IsDisposed)row.LayoutFor(row.Width);};
                    // Keep the action on a separate line; its longer localized
                    // Reinstall caption does not overlap the detection message.
                    editor.Controls.Add(install);
                }
                row.Editor=editor;
                CancellationTokenSource? active=null;
                bool checking=false,initialized=false;
                bool Alive()=>!row.IsDisposed&&!row.Disposing;
                void Status(string message)
                {
                    if(!Alive())return;
                    status.Text=message;status.AccessibleDescription=message;
                    row.AccessibleDescription=message;
                    row.LayoutFor(row.Width);
                }
                void ShowResult(DependencyStatus state,string? outcome=null)
                {
                    if(!Alive())return;
                    string result=state switch
                    {
                        DependencyStatus.Installed=>StudioText("Detected","Εντοπίστηκε"),
                        DependencyStatus.Missing=>StudioText("Not detected","Δεν εντοπίστηκε"),
                        _=>StudioText("Detection unavailable","Μη διαθέσιμη ανίχνευση")
                    };
                    if(install!=null)
                    {
                        SetInstallCaption(state==DependencyStatus.Installed?installCaptions[1]:installCaptions[0]);
                        install.AccessibleDescription=StudioText("Explicit package installation request; detection is not functional certification.",
                            "Ρητό αίτημα εγκατάστασης πακέτου· η ανίχνευση δεν πιστοποιεί τη λειτουργία.");
                        install.Enabled=true;
                    }
                    refresh.Enabled=true;
                    Status(outcome==null?result:outcome+Environment.NewLine+result);
                }
                async Task<DependencyStatus> Probe()
                {
                    try{return await (probeFixture?.Invoke()??dep.CheckStatusAsync());}
                    catch(Exception){return DependencyStatus.Unknown;}
                }
                async Task Check()
                {
                    if(!Alive()||checking||active!=null)return;
                    checking=true;refresh.Enabled=false;if(install!=null)install.Enabled=false;
                    Status(LocalizationManager.T("Settings.DependencyChecking"));
                    var state=await Probe();
                    checking=false;
                    ShowResult(state);
                }
                refresh.Click+=async(_,_)=>await Check();
                if(install!=null&&dep.WingetId is string wingetId)
                {
                    install.Click+=async(_,_) =>
                    {
                        if(!Alive()||checking)return;
                        if(active is {} pending)
                        {
                            // Cancel may resume the awaited operation immediately.
                            // Publish pending state first, never overwrite its final readback.
                            install.Enabled=false;
                            Status(StudioText("Cancellation requested; checking actual state afterwards.",
                                "Ζητήθηκε ακύρωση· θα ελεγχθεί η πραγματική κατάσταση."));
                            pending.Cancel();
                            return;
                        }
                        if(installFixture==null)
                        {
                            if(AppSettings.IsIsolatedForTests()||Environment.GetEnvironmentVariable("OPSIS_E2E")=="1"||
                                RuntimeSessionPolicy.IsTerminating)
                            {
                                Status(StudioText("Installation unavailable in this session.","Η εγκατάσταση δεν είναι διαθέσιμη σε αυτή τη συνεδρία."));
                                return;
                            }
                            if(MessageBox.Show(row.FindForm(),StudioText("Request installation or reinstallation of ","Αίτημα εγκατάστασης ή επανεγκατάστασης: ")+dep.Name+" ("+wingetId+")?",
                                "OPSIS",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                        }
                        using var current=new CancellationTokenSource();
                        active=current;refresh.Enabled=false;SetInstallCaption(installCaptions[2]);install.Enabled=true;
                        Status(LocalizationManager.T("Settings.DependencyInstalling"));
                        bool success=false;
                        try
                        {
                            var result=await (installFixture?.Invoke(current.Token)??DependencyManagerService.InstallViaWingetAsync(wingetId,current.Token));
                            success=result.Success;
                        }
                        catch(Exception ex){RotatingLogger.Write("Dependency request: "+ex.GetType().Name);}
                        if(!Alive()){active=null;return;}
                        install.Enabled=false;
                        Status(StudioText("Checking detected state after request…","Έλεγχος κατάστασης μετά το αίτημα…"));
                        var state=await Probe();
                        bool cancelled=current.IsCancellationRequested;
                        active=null;
                        if(!Alive())return;
                        ShowResult(state,cancelled?StudioText("Request cancelled; changes may remain.","Ακυρώθηκε το αίτημα· πιθανόν να έχουν γίνει αλλαγές."):
                            success&&state==DependencyStatus.Installed?StudioText("Request completed.","Το αίτημα ολοκληρώθηκε."):
                            StudioText("Request not confirmed.","Το αίτημα δεν επιβεβαιώθηκε."));
                    };
                }
                row.Disposed+=(_,_)=>active?.Cancel();
                row.HandleCreated+=async(_,_)=>{if(initialized)return;initialized=true;await Check();};
                refresh.Enabled=false;if(install!=null)install.Enabled=false;
                Status(LocalizationManager.T("Settings.DependencyChecking"));
                return row;
            }

            internal static Panel BuildWidgetsThemeRow()
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 10) };
                row.Controls.Add(new Label { Text = LocalizationManager.T("Settings.WidgetsThemeLabel"), AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 8, 0) });
                var combo = new FlatComboBox { Width = 260 };
                // ΔΙΟΡΘΩΣΗ "δυσκολεύεσαι όταν ακολουθεί το θέμα των Windows να είναι full λευκό ή
                // μαύρο": αντί να προσπαθεί να γίνει ΠΡΑΓΜΑΤΙΚΟ blur-through το περιεχόμενο (απαιτεί
                // WS_EX_LAYERED σε κάθε widget control - μεγάλη αλλαγή αρχιτεκτονικής, μεγάλο ρίσκο),
                // νέα ρητή επιλογή "Πλήρης διαφάνεια": απλά ΔΕΝ ζωγραφίζεται ΚΑΝΕΝΑ φόντο στο
                // περιεχόμενο του widget - ό,τι ήδη δείχνει το glass-blur του ίδιου του παραθύρου
                // (GlassBlur.Apply, το ίδιο μηχανισμό με το ήδη σωστό DeskStrip) μένει ορατό χωρίς
                // κανένα συμπαγές μπλε/άσπρο/μαύρο πλαίσιο από πάνω.
                string[] modes = { "App", "Windows", "Dark", "Light", "Transparent" };
                string[] labels = { LocalizationManager.T("Settings.WidgetsThemeFollowApp"), LocalizationManager.T("Settings.WidgetsThemeFollowWindows"), LocalizationManager.T("Settings.WidgetsThemeAlwaysDark"), LocalizationManager.T("Settings.WidgetsThemeAlwaysLight"), LocalizationManager.T("Settings.WidgetsThemeTransparent") };
                var current = AppSettings.Load().WidgetsThemeMode;
                int idx = Array.IndexOf(modes, current); if (idx < 0) idx = 0;
                combo.SetItems(labels, labels[idx]);
                combo.SelectedIndexChanged += (_, _) =>
                {
                    var a = AppSettings.Load(); a.WidgetsThemeMode = modes[Math.Max(0, combo.SelectedIndex)]; a.Save();
                    ThemeManager.NotifyChanged();
                };
                row.Controls.Add(combo);
                return row;
            }

            // Χειροκίνητο override του HardwareProfileService (v2.0 handoff, Φάση 1 §Α) — "Αυτόματο"
            // αφήνει την ανίχνευση RAM/πυρήνων/GPU να αποφασίσει, οι άλλες επιλογές το παρακάμπτουν
            // μόνιμα (αποθηκεύεται, όχι μόνο για αυτή τη συνεδρία).
            internal static Panel BuildHardwareProfileRow()
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 10) };
                row.Controls.Add(new Label { Text = LocalizationManager.T("Settings.HardwareProfileLabel"), AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 8, 0) });
                var combo = new FlatComboBox { Name = "performance-hardware-tier", Width = 260, AccessibleName = LocalizationManager.T("Settings.HardwareProfileLabel") };
                string[] modes = { "Auto", "Low", "Balanced", "High" };
                string[] labels =
                {
                    LocalizationManager.T("Settings.HardwareProfileAuto"),
                    LocalizationManager.T("Settings.HardwareProfileLow"),
                    LocalizationManager.T("Settings.HardwareProfileBalanced"),
                    LocalizationManager.T("Settings.HardwareProfileHigh"),
                };
                var current = HardwareProfileService.GetOverride()?.ToString() ?? "Auto";
                int idx = Array.IndexOf(modes, current); if (idx < 0) idx = 0;
                combo.SetItems(labels, labels[idx]);
                combo.SelectedIndexChanged += (_, _) =>
                {
                    var selected = modes[Math.Max(0, combo.SelectedIndex)];
                    HardwareProfileService.SetOverride(selected == "Auto" ? null : Enum.Parse<HardwareTier>(selected));
                };
                row.Controls.Add(combo);
                return row;
            }

            internal static Panel BuildWmvOutputRow()
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 10) };
                row.Controls.Add(new Label { Text = LocalizationManager.T("Settings.WmvOutputLabel"), AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 8, 0) });
                var pathLabel = new Label { Text = WmvConversionService.CacheDir, AutoSize = false, Width = 380, Height = 24, ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody, AutoEllipsis = true, Padding = new Padding(0, 4, 0, 0) };
                row.Controls.Add(pathLabel);
                var changeBtn = StudioButton(LocalizationManager.T("Settings.ChangeFolder"), () =>
                {
                    using var dlg = new FolderBrowserDialog { Description = LocalizationManager.T("Settings.WmvOutputFolderPrompt"), SelectedPath = WmvConversionService.CacheDir };
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        var a = AppSettings.Load(); a.WmvConversionOutputDir = dlg.SelectedPath; a.Save();
                        pathLabel.Text = WmvConversionService.CacheDir;
                    }
                }, 136);
                row.Controls.Add(changeBtn);
                return row;
            }

            // 2.6.0: UI scale / text size. Applies to the shared fonts (headings, body, icons); pages are rebuilt so it shows at once. Text with a fixed size inside a control stays as it is.
            private static Panel BuildUiScaleRow()
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 10) };
                row.Controls.Add(new Label { Text = OpsisStrings.T("ui.uiScale") + ":", AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 12, 0) });
                var combo = new FlatComboBox { Width = 200 };
                var labels = UiScale.Presets.Select(p => p + "%").ToArray();
                var cur = Array.IndexOf(UiScale.Presets, AppSettings.Load().UiScalePercent); if (cur < 0) cur = 0;
                combo.SetItems(labels, labels[cur]);
                combo.SelectedIndexChanged += (_, _) =>
                {
                    var percent = UiScale.Presets[Math.Max(0, combo.SelectedIndex)];
                    ApplySetting(OpsisStrings.T("ui.uiScale"), () => { var a = AppSettings.Load(); a.UiScalePercent = percent; a.Save(); UiTheme.ApplyScale(percent); ThemeManager.NotifyChanged(); });
                };
                row.Controls.Add(combo);
                return row;
            }

            // #87: separate text size for card descriptions, while the sidebar and
            // main window keep the regular UI scale.
            private static Panel BuildCardFontScaleRow()
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 10) };
                row.Controls.Add(new Label { Text = MainWindow.StudioText("Settings card text size:", "Μέγεθος κειμένου καρτών:"),
                    AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 12, 0) });
                var combo = new FlatComboBox { Width = 145 };
                var presets = new[] { 85, 100, 110, 125, 150 };
                var labels = presets.Select(n => n + "%").ToArray();
                int current = Array.IndexOf(presets, Math.Clamp(AppSettings.Load().CardFontScalePercent, 85, 150));
                combo.SetItems(labels, labels[current < 0 ? 1 : current]);
                combo.SelectedIndexChanged += (_, _) =>
                {
                    int scale = presets[Math.Max(0, combo.SelectedIndex)];
                    ApplySetting(MainWindow.StudioText("Card text", "Κείμενο καρτών"), () =>
                    {
                        var a = AppSettings.Load(); a.CardFontScalePercent = scale; a.Save();
                        UiTheme.ApplyCardFontScale(scale);
                        ThemeManager.NotifyChanged();
                    });
                };
                row.Controls.Add(combo);
                return row;
            }

            // Πραγματικές emoji σημαίες: χρειάζονται τη γραμματοσειρά "Segoe UI Emoji" για να
            // αποδοθούν ως έγχρωμα εικονίδια αντί για γράμματα περιφερειακού δείκτη (GR/GB) —
            // αυτό ήταν το ζητούμενο πρόβλημα ("δεν έχεις βάλει τις σημαίες στο dropdown").
            private static Panel BuildLanguageRow()
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 10) };
                row.Controls.Add(new Label { Text = LocalizationManager.T("Settings.Language") + ":", AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 8, 0) });
                // Σημαίες ως πραγματικά bitmap (βλ. FlagIcons.cs) - τα unicode emoji σημαίες δεν αποδίδονται έγχρωμα σε WinForms.
                // 1.7.8: ΟΛΕΣ οι 14 γλώσσες του GearWin + "Follow Windows" (πρώτη θέση).
                var combo = new FlatComboBox { Width = 240 };
                var codes = new List<string> { "Follow" };
                var labels = new List<string> { LocalizationManager.T("Settings.LanguageFollow") };
                var icons = new List<Image> { FlagIcons.Globe() };
                foreach (var (code, _, native) in LocalizationManager.Supported)
                {
                    codes.Add(code);
                    labels.Add(native);
                    icons.Add(FlagIcons.For(code));
                }
                var currentLang = AppSettings.Load().Language;
                var idx = codes.IndexOf(currentLang);
                combo.SetItems(labels, icons, labels[idx < 0 ? 0 : idx]);
                combo.SelectedIndexChanged += (_, _) => LocalizationManager.SetLanguage(codes[combo.SelectedIndex]);
                row.Controls.Add(combo);
                return row;
            }

            // Ζητήθηκε ρητά "ενσωμάτωσε την παρουσίαση ενός media player" (MediaPlayerPro, αδελφό
            // project) στα checkboxes/κουμπιά — FlatCheckBox (custom-σχεδιασμένο, στο ίδιο πνεύμα)
            // αντικαθιστά εδώ το προεπιλεγμένο CheckBox των Windows σε ΟΛΗ τη σελίδα Ρυθμίσεων με
            // μία αλλαγή, αφού κάθε checkbox της σελίδας περνάει από αυτό το ίδιο helper.
            // Windows 11 style row: the text on the left, the switch at the right end (Opsis.UI.FlatToggle). `description` is one muted sentence under the
            // text; `restart` adds the "Restart needed" tag (everything else applies immediately).
            internal static CheckBox Checkbox(string text, bool initial, Action<bool> onChange, string description = "", bool restart = false)
            {
                var box = new FlatToggle
                {
                    Text = text,
                    Description = description,
                    Badge = restart ? OpsisStrings.T("ui.restartNeeded") : "",
                    RowWidth = 700,
                    Checked = initial,
                    BackColor = UiTheme.PageBackground,
                    Margin = new Padding(0, 2, 0, 2)
                };
                box.CheckedChanged += (_, _) =>
                {
                    ApplySetting(text, () => onChange(box.Checked));
                    // never prompt (or relaunch!) in the automated UI audit / e2e runs: they click every switch
                    if (restart && Environment.GetEnvironmentVariable("OPSIS_E2E") != "1")
                    {
                        // 2.6.0: the shared mechanism of Opsis.UI - "Restart now / Later" and an automatic relaunch (through the normal exit path: save session, stop plugins, hotkeys).
                        RestartCoordinator.Require(CleanLabel(text));
                        RestartPrompt.AskIfPending(box.FindForm(), MotionDesk.Widgets.TrayApplicationContext.RequestExit);
                    }
                };
                return box;
            }

            // "Διαφάνεια εφαρμογής" ανάλογη της γνωστής επιλογής διαφάνειας παραθύρων των Windows —
            // εδώ εφαρμόζεται στο ΚΥΡΙΟ παράθυρο μέσω Form.Opacity (πραγματική λειτουργία, όχι
            // απλή προσομοίωση), με ζωντανό preview καθώς σέρνεις το slider.
            private FlowLayoutPanel BuildOpacityRow()
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 4) };
                row.Controls.Add(new Label { Text = LocalizationManager.T("Settings.WindowOpacityLabel"), AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 8, 0) });
                int initial = (int)Math.Round(WindowOpacityPolicy.Normalize(AppSettings.Load().WindowOpacity) * 100);
                var track = new FlatSlider { Name = "settings-window-opacity", Minimum = 60, Maximum = 100,
                    Value = initial, Width = 200, SmallChange = 1, LargeChange = 5,
                    AccessibleName = LocalizationManager.T("Settings.WindowOpacityLabel").TrimEnd(':') };
                static string DescribeOpacity(int percent) => StudioText($"{percent}% opaque", $"{percent}% αδιαφάνεια");
                var valueLabel = new Label { Text = DescribeOpacity(initial), AutoSize = true, ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody, Padding = new Padding(8, 6, 0, 0) };
                track.ValueChanged += (_, _) =>
                {
                    valueLabel.Text = DescribeOpacity(track.Value);
                    if (FindForm() is MainWindow form) form.ApplyWindowOpacity(track.Value / 100.0, save: true);
                };
                row.Controls.Add(track);
                row.Controls.Add(valueLabel);
                return row;
            }

            // Πόσο σκούρο είναι το dark theme — ζητήθηκε ρητά. 0 = πιο ανοιχτό σκούρο, 100 = σχεδόν
            // μαύρο, 50 = η αρχική, αμετάβλητη βάση.
            //
            // Bug fix: πριν, κάθε Scroll tick (δεκάδες/δευτερόλεπτο ενώ σέρνεις) καλούσε απευθείας
            // το ΑΚΡΙΒΟ SetDarkIntensity (save σε δίσκο + πλήρης ανακατασκευή σελίδας/sidebar) —
            // ανέφερε "τρεμόπαιγμα" και "πηγαίνει κάθε 5%" επειδή το ίδιο το TrackBar καταστρεφόταν
            // και ξαναφτιαχνόταν ενώ ο χρήστης ακόμη το έσερνε. Τώρα: Scroll κάνει μόνο ΦΤΗΝΗ
            // προεπισκόπηση (PreviewDarkIntensity — Invalidate, καμία ανακατασκευή), και η ακριβή
            // εφαρμογή/αποθήκευση γίνεται ΜΙΑ φορά στο MouseUp (όταν αφήνει το slider).
            private FlowLayoutPanel BuildDarkIntensityRow()
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 4) };
                row.Controls.Add(new Label { Text = LocalizationManager.T("Settings.DarkIntensity") + ":", AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 8, 0) });
                int initial = Math.Clamp((int)Math.Round(AppSettings.Load().DarkIntensity * 100), 0, 100);
                var track = new FlatSlider { Minimum = 0, Maximum = 100, Value = initial, Width = 200, SmallChange = 1, LargeChange = 5 };
                var valueLabel = new Label { Text = $"{initial}%", AutoSize = true, ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody, Padding = new Padding(8, 6, 0, 0) };
                track.Scroll += (_, _) =>
                {
                    valueLabel.Text = $"{track.Value}%";
                    ThemeManager.PreviewDarkIntensity(track.Value / 100.0);
                };
                track.MouseUp += (_, _) => ThemeManager.SetDarkIntensity(track.Value / 100.0);
                track.KeyUp += (_, _) => ThemeManager.SetDarkIntensity(track.Value / 100.0); // πληκτρολόγιο/βελάκια: δεν έχουν MouseUp
                row.Controls.Add(track);
                row.Controls.Add(valueLabel);
                return row;
            }

            internal static FlowLayoutPanel NumericRow(string label, int value, int min, int max, Action<int> onChange, int marginLeft = 0, string unit = "px")
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(marginLeft, 2, 0, 4) };
                row.Controls.Add(new Label { Text = label + ":", AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 8, 0) });
                var numeric = new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Width = 80 };   // a stored value outside the range must never break the page
                numeric.ValueChanged += (_, _) => ApplySetting(label, () => onChange((int)numeric.Value));
                row.Controls.Add(numeric);
                row.Controls.Add(new Label { Text = unit, AutoSize = true, ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody, Padding = new Padding(8, 6, 0, 0) });
                return row;
            }
        }


    }
}
