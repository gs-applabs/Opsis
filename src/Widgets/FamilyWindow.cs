using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.UI;

namespace MotionDesk.Widgets
{
    /// <summary>One app of the Opsis family as listed in suite/apps.json.</summary>
    public sealed record FamilyApp(string Id, string Name, string Repo, string Tagline, string[] Paths, string Owner)
    {
        public string[] Capabilities { get; init; } = [];
        public string? InstallerAssetPattern { get; init; }
        public bool DevelopmentPreview { get; init; }
        public string[] PreviewPaths { get; init; } = [];
        public string? InstalledPreviewPath => SelectExecutablePath(PreviewPaths, File.Exists);
        public string? PluginDll { get; init; }
        public string? PluginId { get; init; }
        public static string? SelectExecutablePath(IEnumerable<string> paths, Func<string, bool> exists) =>
            paths.Where(p => Path.GetExtension(p).Equals(".exe", StringComparison.OrdinalIgnoreCase))
                 .Select(Environment.ExpandEnvironmentVariables).FirstOrDefault(exists);
        internal bool IsCrawler => string.Equals(Repo, "OpsisNewsCrawler", StringComparison.OrdinalIgnoreCase) && string.Equals(Id, "newscrawler", StringComparison.OrdinalIgnoreCase);
        public bool PluginPresent => IsCrawler ? PluginHost.CurrentCrawlerFolder() != null : PluginDll != null && PluginHost.HasInstalledEntrypoint(PluginDll);
        public bool PluginActive => PluginId != null && PluginHost.Instance.IsPluginActive(PluginId);

        /// <summary>First existing install path (environment variables expanded), or null when the app is not installed.</summary>
        public string? InstalledPath => IsCrawler ? null : SelectExecutablePath(Paths, File.Exists);

        /// <summary>
        /// DeskStrip auto-pin (pure, testable): the installed family apps (other than Opsis itself) that should be pinned now. Each app is offered ONCE (its id goes into
        /// <paramref name="alreadyOffered"/>), so an app the user unpins by hand is never pinned again. <paramref name="installedPathOf"/> maps an app to its install path or null.
        /// </summary>
        public static List<(string Id, string Path)> AutoPinCandidates(IEnumerable<FamilyApp> apps, ISet<string> alreadyOffered, Func<FamilyApp, string?> installedPathOf)
        {
            var result = new List<(string, string)>();
            foreach (var a in apps)
            {
                if (a.Id.Equals("opsis", StringComparison.OrdinalIgnoreCase) || alreadyOffered.Contains(a.Id)) continue;
                var path = installedPathOf(a);
                if (string.IsNullOrEmpty(path) || !Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                result.Add((a.Id, path));
            }
            return result;
        }

        public string ReleasesUrl => Repo == "san-shmera" ? $"https://github.com/{Owner}/{Repo}/releases/tag/v2.0.0" : $"https://github.com/{Owner}/{Repo}/releases/latest";

        /// <summary>Reads the family list (pure, testable). Unknown / broken entries are skipped.</summary>
        public static IReadOnlyList<FamilyApp> Parse(string json, string language)
        {
            var list = new List<FamilyApp>();
            try
            {
                using var doc = JsonDocument.Parse(json);
                string owner = doc.RootElement.TryGetProperty("owner", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() ?? "" : "";
                foreach (var a in doc.RootElement.GetProperty("apps").EnumerateArray().Take(100))
                {
                    if (a.ValueKind != JsonValueKind.Object) continue;
                    string id = a.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String ? i.GetString() ?? "" : "";
                    string name = a.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
                    string repo = a.TryGetProperty("repo", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() ?? "" : "";
                    if (id.Length == 0 || name.Length == 0 || list.Any(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase))) continue;
                    string tagline = "";
                    if (a.TryGetProperty("tagline", out var t) && t.ValueKind == JsonValueKind.Object)
                        tagline = (t.TryGetProperty(language, out var tl) && tl.ValueKind == JsonValueKind.String ? tl.GetString() : null) ?? (t.TryGetProperty("en", out var te) && te.ValueKind == JsonValueKind.String ? te.GetString() : null) ?? "";
                    var paths = a.TryGetProperty("paths", out var p) && p.ValueKind == JsonValueKind.Array
                        ? p.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(x => !string.IsNullOrWhiteSpace(x)).Take(32).ToArray()
                        : Array.Empty<string>();
                    var previewPaths = a.TryGetProperty("previewPaths", out var pp) && pp.ValueKind == JsonValueKind.Array
                        ? pp.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(x => !string.IsNullOrWhiteSpace(x)).Take(32).ToArray()
                        : Array.Empty<string>();
                    string[] capabilities = [];
                    if (a.TryGetProperty("capabilities", out var descriptions) && descriptions.ValueKind == JsonValueKind.Object &&
                        (descriptions.TryGetProperty(language, out var features) || descriptions.TryGetProperty("en", out features)) &&
                        features.ValueKind == JsonValueKind.Array)
                    {
                        capabilities = features.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
                            .Select(x => x.GetString()!).Where(x => !string.IsNullOrWhiteSpace(x)).Take(5).ToArray();
                    }
                    string? pluginDll = a.TryGetProperty("pluginDll", out var pd) && pd.ValueKind == JsonValueKind.String ? pd.GetString() : null;
                    string? pluginId = a.TryGetProperty("pluginId", out var pi) && pi.ValueKind == JsonValueKind.String ? pi.GetString() : null;
                    string? installer = a.TryGetProperty("installerAsset", out var ia) && ia.ValueKind == JsonValueKind.String ? ia.GetString() : null;
                    bool development = a.TryGetProperty("developmentPreview", out var dp) && dp.ValueKind == JsonValueKind.True;
                    list.Add(new FamilyApp(id, name, repo, tagline, paths, owner) { Capabilities = capabilities, PreviewPaths = previewPaths, PluginDll = pluginDll, PluginId = pluginId, InstallerAssetPattern = installer, DevelopmentPreview = development });
                }
            }
            catch (Exception) { }
            return list;
        }

        public static IReadOnlyList<FamilyApp> Load()
        {
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "suite", "apps.json");
                return File.Exists(path) ? Parse(File.ReadAllText(path), LocalizationManager.CurrentLanguage) : Array.Empty<FamilyApp>();
            }
            catch (Exception) { return Array.Empty<FamilyApp>(); }
        }
    }

    /// <summary>The "Opsis family" window and the "Welcome guide" window: both belong to Opsis itself (plugins do not offer them when they are hosted by Opsis).</summary>
    internal static class FamilyWindows
    {
        private static Form NewForm(string title, Size size) => new()
        {
            Text = title, Size = size, StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            BackColor = UiTheme.Background, ForeColor = UiTheme.TextPrimary, Font = UiTheme.FontBody, ShowInTaskbar = true, Icon = AppWindowIcon.Value,
        };

        public static void ShowFamily()
        {
            var open = Application.OpenForms.OfType<Form>().FirstOrDefault(f => f.Tag as string == "opsis-family");
            if (open != null)
            {
                if (open.WindowState == FormWindowState.Minimized) open.WindowState = FormWindowState.Normal;
                open.Activate();
                return;
            }
            var apps = FamilyApp.Load();
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            var title = OpsisStrings.T("ui.familyTitle");
            var f = new Opsis.UI.OpsisWindow
            {
                Text = title, Icon = AppWindowIcon.Value, Tag = "opsis-family", StartPosition = FormStartPosition.Manual,
                Size = new Size(Math.Min(1070, screen.Width), Math.Min(770, screen.Height)),
                BackColor = UiTheme.Background, ForeColor = UiTheme.TextPrimary, Font = UiTheme.FontBody,
                KeyPreview = true, MaximizeBox = false
            };
            f.Location = new Point(screen.X + (screen.Width - f.Width) / 2, screen.Y + (screen.Height - f.Height) / 2);
            f.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) f.Close(); };
            var header = new TableLayoutPanel { Dock = DockStyle.Top, Height = 88, ColumnCount = 2, RowCount = 2, Padding = new Padding(21, 12, 21, 8) };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 114));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            header.Controls.Add(new Label { Text = title, Font = UiTheme.FontHeading, AutoSize = true }, 0, 0);
            header.Controls.Add(new Label { Text = LocalizationManager.T("Family.Subtitle"), ForeColor = UiTheme.TextSecondary, Dock = DockStyle.Fill }, 0, 1);
            var close = FamilyButton(LocalizationManager.T("Family.Close"), false, f.Close);
            header.Controls.Add(close, 1, 0);
            header.SetRowSpan(close, 2);

            var list = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoScroll = true, Padding = new Padding(18, 6, 18, 18) };
            foreach (var app in apps) list.Controls.Add(BuildFamilyCard(app));
            if (apps.Count == 0) list.Controls.Add(new Label { Text = LocalizationManager.T("Family.NoList"), AutoSize = true, ForeColor = UiTheme.TextSecondary });
            f.Controls.Add(list);
            f.Controls.Add(header);
            list.BringToFront();
            f.Load += (_, _) => LockToColumns(f, list, screen);
            f.DpiChanged += (_, _) =>
            {
                f.MinimumSize = f.MaximumSize = Size.Empty;
                f.BeginInvoke(new Action(() => LockToColumns(f, list, Screen.FromControl(f).WorkingArea)));
            };
            f.Shown += (_, _) => { f.ActiveControl = close; list.AutoScrollPosition = Point.Empty; };   // open at the first row
            f.Show();
            GlassBlur.ApplyScrollbarTheme(list, ThemeManager.Current.IsDark);
        }

        internal const int FamilyColumns = 4;

        // The window is exactly four cards wide and cannot be resized; on a narrow screen the cards get narrower instead.
        private static void LockToColumns(Form form, FlowLayoutPanel list, Rectangle screen)
        {
            var cards = list.Controls.OfType<TableLayoutPanel>().ToArray();
            if (cards.Length == 0) return;
            int gap = cards[0].Margin.Horizontal;
            int spare = list.Padding.Horizontal + SystemInformation.VerticalScrollBarWidth + 4;
            int frame = form.Width - list.ClientSize.Width - (list.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0);
            int cardWidth = Math.Min(cards[0].Width, (screen.Width - frame - spare) / FamilyColumns - gap);
            // one height for all cards, tall enough for the longest feature list
            int tallest = 0;
            foreach (var card in cards)
            {
                card.Width = cardWidth;
                var features = card.Controls.OfType<Label>().First(l => l.Name.StartsWith("Features_", StringComparison.Ordinal));
                int text = TextRenderer.MeasureText(features.Text, features.Font, new Size(cardWidth - card.Padding.Horizontal - features.Margin.Horizontal, int.MaxValue),
                    TextFormatFlags.WordBreak).Height + features.Margin.Vertical + 8;
                float others = card.RowStyles.Cast<RowStyle>().Where(r => r.SizeType == SizeType.Absolute).Sum(r => r.Height);
                tallest = Math.Max(tallest, (int)others + card.Padding.Vertical + text);
            }
            foreach (var card in cards) card.Height = Math.Max(card.Height, tallest);
            form.Width = Math.Min(screen.Width, FamilyColumns * (cardWidth + gap) + spare + frame);
            form.Left = screen.X + (screen.Width - form.Width) / 2;
            form.MinimumSize = form.MaximumSize = form.Size;
        }

        private static Control BuildFamilyCard(FamilyApp app)
        {
            bool self = app.Id == "opsis";
            string? installed = self ? null : app.InstalledPath;
            bool launchable = installed != null && SafeLaunch.IsAllowed(installed, requireExe: true);
            string? preview = self ? null : app.InstalledPreviewPath;
            bool previewLaunchable = preview != null && SafeLaunch.IsAllowed(preview, requireExe: true);
            bool directInstall = !self && !app.IsCrawler && !app.DevelopmentPreview && installed == null && !previewLaunchable && FamilyInstallerService.Supports(app);
            var card = new TableLayoutPanel
            {
                Name = $"Family_{app.Id}", AccessibleName = app.Name, BackColor = UiTheme.Surface,
                Width = 308, Height = previewLaunchable || directInstall ? 400 : 362, Margin = new Padding(6), Padding = new Padding(16), ColumnCount = 2, RowCount = 5
            };
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 63));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 28, 49, 29 }) card.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, previewLaunchable || directInstall ? 76 : 38));
            card.Paint += (_, e) =>
            {
                if (card.Width < 8 || card.Height < 8) return;
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var pen = new Pen(self ? UiTheme.AccentCyan : UiTheme.Border);
                using var edge = UiTheme.RoundedPath(new Rectangle(1, 1, card.Width - 3, card.Height - 3), 9);
                e.Graphics.DrawPath(pen, edge);
            };
            var image = new PictureBox { Name = $"Icon_{app.Id}", Size = new Size(54, 54), Margin = new Padding(1, 3, 8, 0), SizeMode = PictureBoxSizeMode.Zoom };
            if (app.Id.Length > 0 && app.Id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            {
                try
                {
                    using var icon = new Icon(Path.Combine(AppContext.BaseDirectory, "suite", "icons", app.Id + ".ico"), 64, 64);
                    image.Image = icon.ToBitmap();
                }
                catch (Exception ex) when (ex is IOException or ArgumentException or System.Runtime.InteropServices.ExternalException) { }
            }
            image.Image ??= SystemIcons.Application.ToBitmap();
            image.Disposed += (_, _) => image.Image?.Dispose();
            card.Controls.Add(image, 0, 0);
            card.SetRowSpan(image, 2);
            card.Controls.Add(new Label { Text = app.Name, Font = UiTheme.FontSubheading, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 1, 0);
            card.Controls.Add(new Label { Text = app.Tagline, ForeColor = UiTheme.TextSecondary, Dock = DockStyle.Fill }, 1, 1);
            bool pluginActive = app.PluginActive;
            bool pluginPresent = pluginActive || app.PluginPresent;
            string status = self ? "Family.Current" : installed == null && !pluginPresent ? "Family.NotInstalled" : "Family.Installed";
            bool greek = LocalizationManager.CurrentLanguage == "el";
            string stateText = pluginActive ? (greek ? "Ενεργό plugin" : "Active plugin")
                : pluginPresent ? (greek ? "Plugin εγκατεστημένο (όχι ενεργό)" : "Plugin installed (not active)")
                : LocalizationManager.T(status);
            if (app.IsCrawler)
            {
                var currentFolder = PluginHost.CurrentCrawlerFolder();
                stateText = "Crawler " + PluginHost.CurrentCrawlerVersion + " · " + (pluginActive
                    ? (greek ? "Ενεργό plugin" : "Active plugin")
                    : currentFolder == null
                        ? (greek ? "Απαιτείται ενσωματωμένη εγκατάσταση" : "Integrated installation required")
                        : (PluginHost.Instance.InstalledPackageState(currentFolder) switch
                        {
                            "approval" => greek ? "Αναμονή έγκρισης" : "Awaiting approval",
                            "disabled" => greek ? "Απενεργοποιημένο" : "Disabled",
                            "global-disabled" => greek ? "Plugins απενεργοποιημένα" : "Plugins disabled",
                            "excluded" => greek ? "Αποκλεισμένο στις Ρυθμίσεις" : "Excluded in Settings",
                            "held" => greek ? "Αναστολή ασφαλείας" : "Safety hold",
                            _ => greek ? "Εγκατεστημένο — όχι ενεργό" : "Installed — not active"
                        }));
            }
            if (app.DevelopmentPreview && installed == null && !pluginPresent) stateText = greek ? "Υπό ανάπτυξη / Beta" : "Development / Beta";
            if (installed != null && pluginPresent) stateText += greek ? " · Αυτόνομη εφαρμογή" : " · Standalone app";
            if (previewLaunchable) stateText = installed == null && !pluginPresent
                ? (greek ? "Εγκατεστημένο Preview" : "Preview installed")
                : stateText + " · Preview";
            var state = new Label { Text = stateText, ForeColor = self ? UiTheme.AccentCyan : UiTheme.TextSecondary, Dock = DockStyle.Fill };
            card.Controls.Add(state, 0, 2);
            card.SetColumnSpan(state, 2);
            var features = new Label { Name = $"Features_{app.Id}", Text = string.Join("\n", app.Capabilities.Select(x => "• " + x)), Dock = DockStyle.Fill };
            card.Controls.Add(features, 0, 3);
            card.SetColumnSpan(features, 2);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = previewLaunchable || directInstall, Margin = new Padding(0) };
            if (app.IsCrawler)
                actions.Controls.Add(FamilyButton(pluginActive ? OpsisStrings.T("ui.open")
                    : pluginPresent ? (greek ? "Ενεργοποίηση" : "Activate")
                    : (greek ? "Εγκατάσταση" : "Install"), true, () => OpenIntegratedCrawler(card, greek)));
            else if (launchable)
                actions.Controls.Add(FamilyButton(OpsisStrings.T("ui.open"), true, () => OpenExecutable(installed!)));
            else if (directInstall)
            {
                var install = new Opsis.UI.FlatButton
                {
                    Text = greek ? "Λήψη και εγκατάσταση" : "Download and install",
                    AccessibleName = greek ? "Λήψη και εγκατάσταση " + app.Name : "Download and install " + app.Name,
                    Primary = true, Width = 252, Height = 32, Margin = new Padding(0, 0, 8, 3)
                };
                install.Click += async (_, _) => await InstallFamilyAppAsync(app, card, install, state, greek);
                actions.Controls.Add(install);
            }
            else if (!app.DevelopmentPreview && installed == null && !previewLaunchable && !pluginPresent && !self && app.Repo.Length > 0 && app.Owner.Length > 0)
                actions.Controls.Add(FamilyButton(OpsisStrings.T("ui.download"), true, () => OpenTarget(app.ReleasesUrl)));
            if (previewLaunchable)
                actions.Controls.Add(FamilyButton(greek ? "Άνοιγμα Preview" : "Open Preview", !launchable, () => OpenExecutable(preview!)));
            if (app.Repo.Length > 0 && app.Owner.Length > 0)
                actions.Controls.Add(FamilyButton(LocalizationManager.T("Family.Details"), false, () => OpenTarget($"https://github.com/{app.Owner}/{app.Repo}")));
            card.Controls.Add(actions, 0, 4);
            card.SetColumnSpan(actions, 2);
            return card;
        }

        internal static void OpenIntegratedCrawler(Control card, bool greek, bool closeFamily = true)
        {
            var owner = card.FindForm();
            var host = PluginHost.Instance;
            if (PluginHost.CurrentCrawlerFolder() == null)
            {
                MessageBox.Show(owner, greek
                    ? "Απαιτείται News Crawler 0.31.0 ως plugin. Κλείστε πλήρως το OPSIS από το tray και επιλέξτε ενσωματωμένη εγκατάσταση στον επίσημο installer. Η παλιά αυτόνομη έκδοση δεν θα ανοιχτεί."
                    : "News Crawler 0.31.0 must be installed as a plugin. Exit OPSIS from the tray and select integrated installation in the official installer. The old standalone version will not be opened.", "OPSIS");
                OpenTarget("https://github.com/gs-applabs/OpsisNewsCrawler/releases/tag/v0.31.0");
                return;
            }
            string state = "not-loaded";
            try
            {
                if (host.CurrentCrawlerPageKey() == null)
                {
                    if (MessageBox.Show(owner, greek
                        ? "Να επιτραπεί η φόρτωση του συγκεκριμένου πακέτου News Crawler 0.31.0, να αφαιρεθεί τυχόν αποκλεισμός του και να ενεργοποιηθεί; Θα διατηρηθούν οι έλεγχοι ασφαλείας και η έγκριση του πακέτου."
                        : "Allow this News Crawler 0.31.0 package, remove its startup exclusion and activate it? Existing security checks and package approval are retained.",
                        "OPSIS", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    state = host.ActivateCurrentCrawlerForUser(folder =>
                    {
                        if (owner != null) TrayApplicationContext.ReviewPendingPlugins(owner, folder);
                    });
                }
                var key = host.CurrentCrawlerPageKey();
                if (key != null)
                {
                    if (closeFamily && owner?.Tag as string == "opsis-family") owner.Close();
                    TrayApplicationContext.OpenPage?.Invoke("plugin:" + key);
                    return;
                }
            }
            catch (Exception ex)
            {
                RotatingLogger.Write("Crawler activation: " + ex);
                MessageBox.Show(owner, ex.Message, "OPSIS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string? safetyReason = state is "safety-hold" or "held" ? host.CrawlerSafetyHoldReason() : null;
            string reason = state switch
            {
                "global-disabled" => greek ? "Η γενική φόρτωση plugins είναι απενεργοποιημένη. Ενεργοποιήστε την στις Ρυθμίσεις και επανεκκινήστε." : "Global plugins are disabled. Enable them in Settings and restart.",
                "restart-required" => greek ? "Απαιτείται πλήρης επανεκκίνηση του OPSIS. Το πακέτο δεν μπορεί να ξαναφορτωθεί με ασφάλεια στην τρέχουσα διεργασία." : "A full OPSIS restart is required; the package cannot be safely reloaded in this process.",
                "safety-hold" or "held" => safetyReason switch
                {
                    "safe-mode" => greek ? "Το OPSIS είναι σε ασφαλή λειτουργία. Αφού σταθεροποιηθεί, κλείστε το κανονικά και ανοίξτε το ξανά χωρίς πατημένο Shift." : "OPSIS is in Safe Mode. After a stable session, exit normally and start again without holding Shift.",
                    "windows-review" => greek ? "Απαιτείται έλεγχος συμβατότητας Windows. Ανοίξτε Εξατομίκευση → Ανάκτηση & ασφάλεια και ελέγξτε τις αλλαγές πριν την έγκριση." : "Windows compatibility review required. Open Personalization → Recovery & safety and review changes before approval.",
                    "compatibility-restart" => greek ? "Απαιτείται επανεκκίνηση του OPSIS μετά την έγκριση συμβατότητας." : "Restart OPSIS after compatibility approval.",
                    _ => greek ? "Υπάρχει ενεργή αναστολή ασφαλείας ή συμβατότητας Windows." : "A safety or Windows compatibility hold is active."
                },
                "approval" => greek ? "Το πακέτο περιμένει έγκριση." : "The package is waiting for approval.",
                "quarantined" => greek ? "Το plugin έχει απομονωθεί λόγω αποτυχιών." : "The plugin is quarantined after failures.",
                _ => greek ? "Το plugin δεν φορτώθηκε. Δείτε το plugins.log για την ακριβή αιτία." : "The plugin did not load. Inspect plugins.log for the exact reason."
            };
            MessageBox.Show(owner, reason + Environment.NewLine + "Status: " + (safetyReason ?? state), "OPSIS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            TrayApplicationContext.OpenPage?.Invoke(safetyReason is "windows-review" or "compatibility-restart" ? "RecoverySafety" : "About");
        }

        private static async Task InstallFamilyAppAsync(FamilyApp app, Control card, Opsis.UI.FlatButton button, Label state, bool greek)
        {
            if (!button.Enabled) return;
            button.Enabled = false;
            using var cancel = new CancellationTokenSource();
            void Cancel(object? sender, EventArgs e) => cancel.Cancel();
            card.Disposed += Cancel;
            string initial = state.Text;
            try
            {
                state.Text = greek ? "Έλεγχος έκδοσης…" : "Checking release…";
                var release = await FamilyInstallerService.FindAsync(app, cancel.Token);
                if (card.IsDisposed) return;
                if (release == null)
                {
                    MessageBox.Show(card.FindForm(), greek ? "Δεν βρέθηκε μοναδικός installer σταθερής έκδοσης με SHA-256. Χρησιμοποιήστε την επίσημη σελίδα εκδόσεων."
                        : "No unique stable installer with SHA-256 was found. Use the official releases page.", app.Name);
                    return;
                }
                if (MessageBox.Show(card.FindForm(),
                    (greek ? "Λήψη του installer για έλεγχο SHA-256 και ψηφιακής υπογραφής; Θα ζητηθεί νέα έγκριση πριν από την εκτέλεση."
                        : "Download the installer for SHA-256 and signature inspection? Execution will require separate approval.") +
                    Environment.NewLine + app.Owner + "/" + app.Repo + " · " + release.Tag +
                    Environment.NewLine + release.Name + Environment.NewLine + "SHA-256: " + release.Sha256,
                    app.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                var progress = new Progress<double>(p =>
                {
                    if (!card.IsDisposed && !state.IsDisposed) state.Text = (greek ? "Λήψη: " : "Downloading: ") + p.ToString("P0");
                });
                int? code = await FamilyInstallerService.InstallAsync(release, progress, review =>
                {
                    if (card.IsDisposed || cancel.IsCancellationRequested) return false;
                    state.Text = greek ? "Έγκριση εκτέλεσης…" : "Review before execution…";
                    return MessageBox.Show(card.FindForm(),
                        (greek ? "Το SHA-256 συμφωνεί με τη δηλωμένη τιμή του release. Τα στοιχεία πιστοποιητικού δεν αποδεικνύουν από μόνα τους την ταυτότητα του εκδότη. Ο έλεγχος υπογραφής είναι offline, χωρίς έλεγχο ανάκλησης."
                            : "SHA-256 matches the release digest. Certificate metadata alone does not establish publisher identity. Signature verification is offline; revocation was not checked.") +
                        Environment.NewLine + app.Owner + "/" + app.Repo + " · " + release.Tag +
                        Environment.NewLine + release.Name + Environment.NewLine + "SHA-256: " + release.Sha256 +
                        Environment.NewLine + (greek ? "Στοιχεία εκδότη: " : "Publisher metadata: ") + review.PublisherMetadata +
                        Environment.NewLine + (greek ? "Υπογραφή: " : "Signature: ") + review.SignatureStatus +
                        Environment.NewLine + (greek ? "Εκτέλεση του installer;" : "Run this installer?"),
                        app.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                }, cancel.Token);
                if (card.IsDisposed || code == null) return;
                bool installed = app.InstalledPath != null;
                state.Text = code == 0
                    ? installed ? (greek ? "Εγκατεστημένο" : "Installed") : (greek ? "Installer: επιτυχής έξοδος" : "Installer exited successfully")
                    : (greek ? "Installer: κωδικός " : "Installer exit code: ") + code;
                initial = state.Text;
                if (code == 0 && installed)
                {
                    MessageBox.Show(card.FindForm(), greek ? "Η εφαρμογή εντοπίστηκε. Ανοίξτε ξανά το παράθυρο οικογένειας για τις ενημερωμένες επιλογές."
                        : "The application was detected. Reopen the family window for updated actions.", app.Name);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!card.IsDisposed) MessageBox.Show(card.FindForm(), ex.Message, app.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                card.Disposed -= Cancel;
                if (!card.IsDisposed) { button.Enabled = true; state.Text = initial; }
            }
        }

        private static Opsis.UI.FlatButton FamilyButton(string text, bool primary, Action click)
        {
            var button = new Opsis.UI.FlatButton { Text = text, Primary = primary, Width = 112, Height = 32, Margin = new Padding(0, 0, 8, 3) };
            button.Click += (_, _) => click();
            return button;
        }

        private static void OpenExecutable(string path)
        {
            // Revalidate at click time, not just when rendering the family card.
            if (!SafeLaunch.IsAllowed(path, requireExe: true))
            {
                RotatingLogger.Write("Family window: executable no longer available or allowed.");
                return;
            }
            OpenTarget(path);
        }

        private static void OpenTarget(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { RotatingLogger.Write("Family window: " + ex.Message); }
        }
    }
}
