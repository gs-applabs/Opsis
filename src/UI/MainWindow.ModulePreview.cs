using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.Widgets;

namespace MotionDesk.UI
{
    public sealed partial class MainWindow
    {
        private void BuildModulePreviewGallery(FlowLayoutPanel card)
        {
            var groups = OpsisModCore.Catalog.Select(x => x.Group).Distinct().OrderBy(x => x).ToArray();
            var filters = new FlowLayoutPanel { Width = 720, AutoSize = true, WrapContents = true };
            var search = new TextBox { Name = "opsis-module-search", Width = 300, PlaceholderText = StudioText("Search modules", "Αναζήτηση mods"), MaxLength = 100,
                AccessibleName = StudioText("Search modules", "Αναζήτηση mods") };
            var group = new ComboBox { Name = "opsis-module-category", Width = 200, DropDownStyle = ComboBoxStyle.DropDownList,
                AccessibleName = StudioText("Category", "Κατηγορία") };
            group.Items.Add(StudioText("All categories", "Όλες οι κατηγορίες"));
            group.Items.AddRange(groups.Cast<object>().ToArray()); group.SelectedIndex = 0;
            filters.Controls.AddRange([search, group]);
            var gallery = new FlowLayoutPanel { Name = "opsis-module-tiles", Width = 720, Height = 326,
                AutoScroll = true, WrapContents = true, BackColor = UiTheme.PageBackground, Padding = new Padding(4) };
            var heading = new Label { Width = 720, AutoSize = true, Font = UiTheme.FontBody,
                Text = StudioText("Selected module — preview", "Επιλεγμένο mod — προεπισκόπηση"), ForeColor = UiTheme.TextPrimary };
            var preview = new TextBox { Name = "opsis-module-preview", Width = 720, Height = 155, Multiline = true,
                ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary };
            var visual = new Panel { Name = "opsis-module-visual", Width = 720, Height = 220, BackColor = UiTheme.Surface,
                AccessibleName = StudioText("Illustrative preview, not live Windows state", "Ενδεικτική προεπισκόπηση, όχι ζωντανή κατάσταση Windows") };
            var taskbarPlacement = new TaskbarPlacementPreview { Name = "module-taskbar-placement", Dock = DockStyle.Fill, Visible = false };
            visual.Controls.Add(taskbarPlacement);
            var actions = new FlowLayoutPanel { Width = 720, AutoSize = true, WrapContents = true };
            var countLabel = new Label { Name = "opsis-module-count", AutoSize = true, ForeColor = UiTheme.TextSecondary, UseMnemonic = false };
            var toggle = new Button { Name = "opsis-module-toggle", AutoSize = true, Enabled = false };
            var settings = new Button { Name = "opsis-module-settings", AutoSize = true, Text = StudioText("Open settings category", "Άνοιγμα κατηγορίας ρυθμίσεων") };
            var check = new Button { Name = "opsis-module-compatibility", AutoSize = true, Text = StudioText("Check compatibility", "Έλεγχος συμβατότητας") };
            actions.Controls.AddRange([toggle, settings, check]);
            OpsisModCore.ModuleDefinition? selected = null;
            bool el = LocalizationManager.CurrentLanguage == "el";
            Bitmap? widgetPreview = null;
            Bitmap? screensaverPreview = null;
            bool screensaverUnavailable = false;
            ZoneLayoutData? zoneLayout = null;
            Rectangle zoneWorkArea = Rectangle.Empty;
            string zoneCaption = "";
            System.Collections.Generic.Dictionary<string,int>? explorerOptions = null;
            bool nativeSettingsUnavailable = false;
            StartStudioPreferences.Data? launcherSnapshot = null;
            System.Collections.Generic.Dictionary<string,int?>? nativeStartSnapshot = null;
            string startStyle = "Spectrum Original";
            OpsisTaskbarDesigner.Profile? taskbarProfile = null;
            visual.Disposed += (_, _) => { widgetPreview?.Dispose(); widgetPreview = null; screensaverPreview?.Dispose(); screensaverPreview = null; };
            void FitPreviewHeight()
            {
                bool placement=selected?.Id is "taskbar.designer" or "taskbar.animation" or "taskbar.opsis-replacement";
                int minimum=visual.LogicalToDeviceUnits(placement?220:100);
                int maximum=visual.LogicalToDeviceUnits(placement?300:260);
                visual.Height=Math.Clamp(visual.Width/3+visual.LogicalToDeviceUnits(16),minimum,maximum);
            }
            void SelectModule(OpsisModCore.ModuleDefinition? module)
            {
                selected = module;
                widgetPreview?.Dispose(); widgetPreview = null; taskbarProfile = null;
                screensaverPreview?.Dispose(); screensaverPreview = null; screensaverUnavailable = false;
                zoneLayout = null; zoneWorkArea = Rectangle.Empty; zoneCaption = "";
                explorerOptions = null; nativeSettingsUnavailable = false;
                launcherSnapshot = null; nativeStartSnapshot = null;
                taskbarPlacement.Visible = false; taskbarPlacement.SetPlacement(null);
                TaskbarPlacementPreview.Placement? taskbarGeometry = null;
                if (module != null)
                {
                    try
                    {
                        if (module.Id == "start.launcher")
                        {
                            nativeSettingsUnavailable = true;
                            launcherSnapshot = StartStudioPreferences.Read();
                            startStyle = launcherSnapshot.StartButtonStyle;
                            nativeSettingsUnavailable = false;
                        }
                        else if (module.Id == "start.native-preferences")
                        {
                            nativeSettingsUnavailable = true;
                            if (!NativeStartPreferences.IsSupported) throw new PlatformNotSupportedException("Native Start settings unavailable.");
                            nativeStartSnapshot = NativeStartPreferences.Read();
                            nativeSettingsUnavailable = false;
                        }
                        else if (module.Group is "Start" or "Taskbar") startStyle = StartStudioPreferences.Read().StartButtonStyle;
                        if (module.Group == "Taskbar") taskbarProfile = OpsisTaskbarDesigner.Read();
                        if (module.Id is "taskbar.designer" or "taskbar.animation" or "taskbar.opsis-replacement")
                        {
                            nativeSettingsUnavailable = true;
                            var displays = MonitorTopologyService.Current();
                            var device = Screen.FromControl(this).DeviceName;
                            var display = displays.Single(d => d.DeviceName == device);
                            var overrides = OpsisTaskbarDesigner.ReadMonitorProfiles();
                            var local = overrides.TryGetValue(OpsisTaskbarDesigner.MonitorKey(display, displays), out var savedProfile);
                            var effective = local ? savedProfile! : taskbarProfile!;
                            var caption = display.DeviceName + " · " + (local ?
                                StudioText("Monitor profile", "Προφίλ οθόνης") : StudioText("Global profile", "Κοινό προφίλ"));
                            var context = TaskbarPlacementPreview.CaptureContext(display, caption);
                            // Same sample item count as the designer's initial preview.
                            taskbarGeometry = TaskbarPlacementPreview.Calculate(effective, context, 3);
                            taskbarPlacement.SetPlacement(taskbarGeometry);
                            taskbarPlacement.Visible = true;
                            nativeSettingsUnavailable = false;
                        }
                        if (module.Id == "desktop.snap-layouts")
                        {
                            nativeSettingsUnavailable = true;
                            var screen = Screen.FromControl(this);
                            zoneWorkArea = screen.WorkingArea;
                            // CaptureExplicit never adopts an orphan or saves a profile.
                            var saved = ZoneLayoutStore.CaptureExplicit(new[] { screen.DeviceName })[screen.DeviceName];
                            zoneLayout = saved ?? ZoneLayoutStore.RecommendedLayout(zoneWorkArea.Width, zoneWorkArea.Height);
                            zoneCaption = screen.DeviceName + " · " + (saved == null ?
                                StudioText("Recommended layout", "Προτεινόμενη διάταξη") : StudioText("Saved layout", "Αποθηκευμένη διάταξη")) +
                                " · " + zoneLayout.Zones.Count + " " + StudioText("zones", "ζώνες");
                            nativeSettingsUnavailable = false;
                        }
                        if (module.Id == "explorer.native")
                        {
                            nativeSettingsUnavailable = true;
                            var observed = ExplorerViewProfiles.ReadOptions();
                            if (observed.Any(pair => !ExplorerViewProfiles.IsValid(pair.Key, pair.Value)))
                                throw new InvalidOperationException("Unsupported Explorer preference.");
                            explorerOptions = observed;
                            nativeSettingsUnavailable = false;
                        }
                        if (module.Id is "screensaver.creator" or "screensaver.preview")
                        {
                            screensaverUnavailable = true;
                            screensaverPreview = OpsisScreensaverPreviewForm.RenderCatalogPreview(OpsisScreensaverStudio.Read(), new Size(960, 540), DateTime.Now);
                            screensaverUnavailable = false;
                        }
                        if (module.Group == "Widgets")
                        {
                            var sample = new OpsisWidgetDesigner.Layout { Name = "Preview sample", Binding = "Clock", Width = 450, Height = 180 };
                            if (module.Id is "widgets.rainmeter-bridge" or "widgets.rainmeter-ini-import" or "widgets.designer" or "widgets.layout-studio")
                                sample.Rows = [
                                    new OpsisWidgetDesigner.Row("Clock", "", "#00D2FF", 24, Bounds:new(12,12,205,74)),
                                    new OpsisWidgetDesigner.Row("CPU", "", "#00D2FF", 18, BarOrientation:"Horizontal", Bounds:new(232,85,200,76))];
                            else sample.Rows = [
                                new OpsisWidgetDesigner.Row("Clock", "", "#00D2FF", 24),
                                new OpsisWidgetDesigner.Row("CPU", "", "#00D2FF", 18, BarOrientation: "Horizontal")];
                            widgetPreview = OpsisCustomWidgetWindow.RenderPreview(sample);
                        }
                    }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                }
                heading.Text = module == null ? StudioText("No module selected", "Δεν επιλέχθηκε λειτουργία") :
                    launcherSnapshot != null ? StudioText("Start Studio — saved launcher preferences and pins", "Start Studio — αποθηκευμένες ρυθμίσεις και pins") :
                    nativeStartSnapshot != null ? StudioText("Start — current-user preferences, not live Windows Start", "Έναρξη — ρυθμίσεις χρήστη, όχι ζωντανή Έναρξη Windows") :
                    taskbarGeometry != null ? StudioText("Taskbar — calculated placement, sample items", "Γραμμή εργασιών — υπολογισμένη τοποθέτηση, ενδεικτικά στοιχεία") :
                    zoneLayout != null ? StudioText("DeskZones — actual layout geometry", "DeskZones — πραγματική γεωμετρία διάταξης") :
                    explorerOptions != null ? StudioText("Explorer — current settings diagram, sample files", "Explorer — διάγραμμα τρεχουσών ρυθμίσεων, ενδεικτικά αρχεία") :
                    nativeSettingsUnavailable ? StudioText("Current settings unavailable", "Μη διαθέσιμες τρέχουσες ρυθμίσεις") :
                    screensaverPreview != null ? StudioText("Native screensaver — saved profile snapshot", "Εγγενής προφύλαξη — στιγμιότυπο αποθηκευμένου προφίλ") :
                    screensaverUnavailable ? StudioText("Saved screensaver preview unavailable", "Μη διαθέσιμη προεπισκόπηση αποθηκευμένου προφίλ") : widgetPreview != null
                    ? StudioText("Native widget preview — sample data", "Εγγενής προεπισκόπηση widget — ενδεικτικά δεδομένα")
                    : StudioText("Effect diagram — not a live screenshot", "Διάγραμμα αλλαγής — όχι ζωντανό στιγμιότυπο");
                FitPreviewHeight();
                visual.AccessibleName = heading.Text;
                visual.AccessibleDescription = taskbarGeometry != null ? TaskbarPlacementPreview.Describe(taskbarGeometry) : zoneLayout != null ? zoneCaption : heading.Text;
                toggle.Enabled = module != null && OpsisFeatureSwitcher.CanSwitch(module.Id);
                settings.Enabled = module != null && module.Group is not ("Plugins" or "Control Center");
                check.Enabled = module != null;
                if (module == null)
                {
                    preview.Text = StudioText("No matching module.", "Δεν βρέθηκε αντίστοιχο mod.");
                    toggle.Text = StudioText("Toggle", "Εναλλαγή"); visual.Invalidate(); return;
                }
                var implementation = module.HasNativeImplementation
                    ? StudioText("Native implementation; full acceptance separate", "Εγγενής υλοποίηση· η πλήρης πιστοποίηση είναι ξεχωριστή")
                    : StudioText("Planned / partial, not fully implemented", "Σχεδιαζόμενο / μερικό, όχι πλήρης υλοποίηση");
                string state = StudioText("Dedicated settings; no direct toggle", "Ειδικές ρυθμίσεις· χωρίς άμεσο διακόπτη");
                if (toggle.Enabled)
                {
                    try
                    {
                        bool on = OpsisFeatureSwitcher.IsEnabled(module.Id);
                        state = on ? StudioText("Enabled", "Ενεργό") : StudioText("Disabled", "Ανενεργό");
                        toggle.Text = on ? StudioText("Disable", "Απενεργοποίηση") : StudioText("Enable", "Ενεργοποίηση");
                    }
                    catch (Exception ex) { state = ex.Message; toggle.Enabled = false; }
                }
                if (!toggle.Enabled) toggle.Text = StudioText("Toggle unavailable", "Μη διαθέσιμος διακόπτης");
                preview.Text = module.Label + Environment.NewLine + implementation + Environment.NewLine +
                    StudioText("Expected effect: ", "Αναμενόμενη αλλαγή: ") + OpsisModulePreview.Describe(module.Id, el) + Environment.NewLine +
                    StudioText("Current adapter state: ", "Κατάσταση διακόπτη: ") + state + Environment.NewLine +
                    "ID: " + module.Id + " · Windows build ≥ " + module.MinimumBuild + Environment.NewLine +
                    StudioText("Dependencies: ", "Εξαρτήσεις: ") + string.Join(", ", module.Requires) + Environment.NewLine +
                    StudioText("Conflicts: ", "Συγκρούσεις: ") + string.Join(", ", module.Conflicts);
                foreach (Button tile in gallery.Controls.OfType<Button>())
                {
                    if (tile.Tag is not OpsisModCore.ModuleDefinition item) continue;
                    bool active = Equals(item, module);
                    string implementationLabel = item.HasNativeImplementation
                        ? StudioText("Built-in", "Εγγενές") : StudioText("Planned / partial", "Σχεδιαζόμενο / μερικό");
                    tile.FlatAppearance.BorderSize = active ? 2 : 1;
                    tile.BackColor = SystemInformation.HighContrast ? (active ? SystemColors.Highlight : SystemColors.Window) : (active ? UiTheme.SurfaceHover : UiTheme.Surface);
                    tile.ForeColor = SystemInformation.HighContrast ? (active ? SystemColors.HighlightText : SystemColors.WindowText) : UiTheme.TextPrimary;
                    tile.FlatAppearance.BorderColor = active
                        ? (SystemInformation.HighContrast ? SystemColors.Highlight : UiTheme.TextPrimary)
                        : UiTheme.Surface;
                    tile.Text = (active ? "✓ " : "") + item.Group + Environment.NewLine + item.Label + Environment.NewLine + implementationLabel;
                    tile.AccessibleName = item.Label + " · " + implementationLabel + (active ? " · " + StudioText("Selected", "Επιλεγμένο") : "");
                }
                visual.Invalidate();
            }
            void Rebuild()
            {
                gallery.SuspendLayout();
                try
                {
                    foreach (Control old in gallery.Controls.Cast<Control>().ToArray()) old.Dispose();
                    string query = search.Text.Trim();
                    var modules = OpsisModCore.Catalog.Where(m =>
                        (group.SelectedIndex == 0 || m.Group == group.SelectedItem as string) &&
                        (query.Length == 0 || (m.Id + " " + m.Label + " " + m.Group + " " + OpsisModulePreview.Describe(m.Id, el))
                            .Contains(query, StringComparison.CurrentCultureIgnoreCase)))
                        .OrderBy(m => m.Group).ThenBy(m => m.Label).ToArray();
                    countLabel.Text = $"{modules.Length} / {OpsisModCore.Catalog.Count} " + StudioText("modules", "λειτουργίες");
                    foreach (var m in modules)
                    {
                        var tile = new Button { Name = "module-" + m.Id, Tag = m, Width = 216, Height = 104,
                            TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(9), UseMnemonic = false,
                            Margin = new Padding(5), FlatStyle = FlatStyle.Flat, BackColor = UiTheme.Surface,
                            ForeColor = UiTheme.TextPrimary, AccessibleName = m.Label,
                            Text = m.Group + Environment.NewLine + m.Label + Environment.NewLine +
                                (m.HasNativeImplementation ? StudioText("Built-in", "Εγγενές") : StudioText("Planned / partial", "Σχεδιαζόμενο / μερικό")) };
                        tile.Click += (_, _) => SelectModule(m);
                        gallery.Controls.Add(tile);
                    }
                    SelectModule(modules.Contains(selected) ? selected : modules.FirstOrDefault());
                    FitModuleLayout();
                }
                finally { gallery.ResumeLayout(); }
            }
            bool fitting = false;
            void FitModuleLayout()
            {
                if (fitting || card.IsDisposed || gallery.IsDisposed) return;
                fitting = true;
                try
                {
                    int room = Math.Max(1, card.ClientSize.Width - card.Padding.Horizontal);
                    foreach (Control child in new Control[] { filters, gallery, visual, preview, actions })
                        child.Width = Math.Max(1, room - child.Margin.Horizontal);
                    gallery.AutoSize = false;
                    gallery.WrapContents = true;
                    gallery.Height = gallery.LogicalToDeviceUnits(326);
                    int inside = Math.Max(1, gallery.ClientSize.Width - gallery.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
                    int columns = Math.Clamp(inside / Math.Max(1, gallery.LogicalToDeviceUnits(235)), 1, 3);
                    foreach (Button tile in gallery.Controls.OfType<Button>())
                    {
                        tile.Width = Math.Max(1, inside / columns - tile.Margin.Horizontal);
                        tile.Height = tile.LogicalToDeviceUnits(104);
                    }
                    search.Width = Math.Min(search.LogicalToDeviceUnits(300), Math.Max(1, filters.Width - search.Margin.Horizontal));
                    group.Width = Math.Min(group.LogicalToDeviceUnits(200), Math.Max(1, filters.Width - group.Margin.Horizontal));
                    FitPreviewHeight();
                    heading.MaximumSize = new Size(room, 0);
                    countLabel.MaximumSize = new Size(room, 0);
                }
                finally { fitting = false; }
            }
            card.ClientSizeChanged += (_, _) => FitModuleLayout();
            gallery.ClientSizeChanged += (_, _) => FitModuleLayout();
            visual.SizeChanged += (_, _) => visual.Invalidate();
            visual.Paint += (_, e) =>
            {
                if (selected == null)
                {
                    TextRenderer.DrawText(e.Graphics, StudioText("Choose a module to see its preview.", "Επίλεξε λειτουργία για προεπισκόπηση."), UiTheme.FontBody, visual.ClientRectangle,
                        SystemInformation.HighContrast ? SystemColors.WindowText : UiTheme.TextSecondary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                    return;
                }
                var g = e.Graphics;
                var rect = Rectangle.Inflate(visual.ClientRectangle, -8, -8);
                if (rect.Width < 60 || rect.Height < 40) return;
                if (launcherSnapshot != null || nativeStartSnapshot != null)
                {
                    int width = Math.Min(rect.Width, rect.Height * 3);
                    int height = width / 3;
                    OpsisModuleVisualPreview.DrawStartSnapshot(g, new Rectangle(rect.X+(rect.Width-width)/2,rect.Y+(rect.Height-height)/2,width,height),
                        launcherSnapshot,nativeStartSnapshot,el);
                }
                else if (zoneLayout != null && zoneWorkArea.Width > 0 && zoneWorkArea.Height > 0)
                {
                    var viewport = new Rectangle(rect.X, rect.Y + 24, rect.Width, Math.Max(1, rect.Height - 24));
                    float scale = Math.Min(viewport.Width / (float)zoneWorkArea.Width, viewport.Height / (float)zoneWorkArea.Height);
                    int width = Math.Max(1, (int)(zoneWorkArea.Width * scale)), height = Math.Max(1, (int)(zoneWorkArea.Height * scale));
                    var fit = new Rectangle(viewport.X + (viewport.Width - width) / 2, viewport.Y + (viewport.Height - height) / 2, width, height);
                    TextRenderer.DrawText(g, zoneCaption, UiTheme.FontBody, new Rectangle(rect.X, rect.Y, rect.Width, 24),
                        SystemInformation.HighContrast ? SystemColors.WindowText : UiTheme.TextPrimary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    ZonePreviewPanel.DrawLayout(g, fit, zoneLayout);
                }
                else if (explorerOptions != null)
                {
                    int width = Math.Min(rect.Width, rect.Height * 300 / 165);
                    int height = width * 165 / 300;
                    ExplorerPreferencePreview.Draw(g, new Rectangle(rect.X + (rect.Width - width) / 2, rect.Y + (rect.Height - height) / 2, width, height),
                        explorerOptions, StudioText("Current preferences", "Τρέχουσες ρυθμίσεις"));
                }
                else if (nativeSettingsUnavailable)
                    TextRenderer.DrawText(g, heading.Text, UiTheme.FontBody, rect,
                        SystemInformation.HighContrast ? SystemColors.WindowText : UiTheme.TextSecondary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                else if (screensaverPreview != null)
                {
                    float scale = Math.Min((float)rect.Width / screensaverPreview.Width, (float)rect.Height / screensaverPreview.Height);
                    int width = Math.Max(1, (int)(screensaverPreview.Width * scale)), height = Math.Max(1, (int)(screensaverPreview.Height * scale));
                    g.DrawImage(screensaverPreview, new Rectangle(rect.X + (rect.Width - width) / 2, rect.Y + (rect.Height - height) / 2, width, height));
                }
                else if (screensaverUnavailable)
                    TextRenderer.DrawText(g, StudioText("Check the saved screensaver image in its settings.", "Έλεγξε την αποθηκευμένη εικόνα στις ρυθμίσεις προφύλαξης."), UiTheme.FontBody, rect,
                        SystemInformation.HighContrast ? SystemColors.WindowText : UiTheme.TextSecondary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                else if (widgetPreview != null)
                    OpsisCustomWidgetWindow.PaintWidgetImage(g, rect, widgetPreview);
                else
                {
                    // The diagram uses a 600 × 200 logical coordinate system.
                    // Preserve its proportions rather than stretching icons and text.
                    var width = Math.Min(rect.Width, rect.Height * 3);
                    var height = width / 3;
                    var fit = new Rectangle(rect.X + (rect.Width - width) / 2,
                        rect.Y + (rect.Height - height) / 2, width, height);
                    OpsisModuleVisualPreview.Draw(g, fit, selected.Id, el, startStyle, taskbarProfile);
                }
            };
            toggle.Click += (_, _) =>
            {
                if (selected == null || !OpsisFeatureSwitcher.CanSwitch(selected.Id)) return;
                try
                {
                    bool next = !OpsisFeatureSwitcher.IsEnabled(selected.Id);
                    if (MessageBox.Show(this, (next ? StudioText("Enable ", "Ενεργοποίηση ") : StudioText("Disable ", "Απενεργοποίηση ")) +
                        selected.Label + "?", "Opsis Core", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    OpsisFeatureSwitcher.Set(selected.Id, next); SelectModule(selected);
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Core", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            settings.Click += (_, _) =>
            {
                if (selected == null) return;
                // Directly open the existing specialist owner where available.
                try
                {
                    switch (selected.Id)
                    {
                        case "start.launcher": case "start.shell-replacement":
                            using (var form = new StartStudioForm()) form.ShowDialog(this); return;
                        case "start.native-preferences":
                            using (var form = new NativeStartSettingsForm()) form.ShowDialog(this); return;
                        case "taskbar.designer": case "taskbar.animation":
                            using (var form = new OpsisTaskbarDesignerForm()) form.ShowDialog(this); return;
                        case "explorer.native": case "explorer.advanced":
                            using (var form = new OpsisExplorerStudioForm()) form.ShowDialog(this); return;
                        case "desktop.snap-layouts": NavigateTo("DeskZones"); return;
                        case "widgets.opsis": NavigateTo("Widgets"); return;
                        case "wallpaper.performance": case "wallpaper.gpu-manager": NavigateTo("Performance"); return;
                    }
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis"); return; }
                string section = selected.Group switch
                {
                    "Safety" => "recovery", "Start" or "Taskbar" => "start-taskbar", "Explorer" => "explorer",
                    "Desktop" or "Mouse" => "desktop", "Themes" => "appearance",
                    "Wallpaper" or "Widgets" => "wallpaper-widgets", "Automation" => "automation", _ => "ecosystem"
                };
                if (section != "ecosystem") NavigatePersonalizationSection(section);
            };
            check.Click += (_, _) =>
            {
                try
                {
                    var issues = OpsisFeatureSwitcher.InspectCompatibility();
                    MessageBox.Show(this, issues.Count == 0 ? StudioText("No issues in the current compatibility checks. This is not full certification.", "Δεν εντοπίστηκαν προβλήματα στους τρέχοντες ελέγχους συμβατότητας. Δεν αποτελεί πλήρη πιστοποίηση.") :
                        string.Join(Environment.NewLine, issues), "Opsis Core", MessageBoxButtons.OK,
                        issues.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Core", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            card.Controls.AddRange([filters, countLabel, gallery, heading, visual, preview, actions]);
            search.TextChanged += (_, _) => Rebuild(); group.SelectedIndexChanged += (_, _) => Rebuild();
            Rebuild();
        }
    }
}
