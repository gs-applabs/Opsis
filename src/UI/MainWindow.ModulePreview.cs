using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI
{
    public sealed partial class MainWindow
    {
        private void BuildModulePreviewGallery(FlowLayoutPanel card)
        {
            var groups = OpsisModCore.Catalog.Select(x => x.Group).Distinct().OrderBy(x => x).ToArray();
            var filters = new FlowLayoutPanel { Width = 720, AutoSize = true, WrapContents = true };
            var search = new TextBox { Width = 300, PlaceholderText = StudioText("Search modules", "Αναζήτηση mods"), MaxLength = 100,
                AccessibleName = StudioText("Search modules", "Αναζήτηση mods") };
            var group = new ComboBox { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList,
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
            var visual = new Panel { Width = 720, Height = 220, BackColor = UiTheme.Surface,
                AccessibleName = StudioText("Illustrative preview, not live Windows state", "Ενδεικτική προεπισκόπηση, όχι ζωντανή κατάσταση Windows") };
            var actions = new FlowLayoutPanel { Width = 720, AutoSize = true, WrapContents = true };
            var toggle = new Button { AutoSize = true, Enabled = false };
            var settings = new Button { AutoSize = true, Text = StudioText("Open settings category", "Άνοιγμα κατηγορίας ρυθμίσεων") };
            var check = new Button { AutoSize = true, Text = StudioText("Check compatibility", "Έλεγχος συμβατότητας") };
            actions.Controls.AddRange([toggle, settings, check]);
            OpsisModCore.ModuleDefinition? selected = null;
            bool el = LocalizationManager.CurrentLanguage == "el";
            Bitmap? widgetPreview = null;
            string startStyle = "Spectrum Original";
            OpsisTaskbarDesigner.Profile? taskbarProfile = null;
            visual.Disposed += (_, _) => { widgetPreview?.Dispose(); widgetPreview = null; };
            void SelectModule(OpsisModCore.ModuleDefinition? module)
            {
                selected = module;
                widgetPreview?.Dispose(); widgetPreview = null; taskbarProfile = null;
                if (module != null)
                {
                    try
                    {
                        if (module.Group is "Start" or "Taskbar") startStyle = StartStudioPreferences.Read().StartButtonStyle;
                        if (module.Group == "Taskbar") taskbarProfile = OpsisTaskbarDesigner.Read();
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
                heading.Text = widgetPreview != null
                    ? StudioText("Native widget preview — sample data", "Εγγενής προεπισκόπηση widget — ενδεικτικά δεδομένα")
                    : StudioText("Effect diagram — not a live screenshot", "Διάγραμμα αλλαγής — όχι ζωντανό στιγμιότυπο");
                toggle.Enabled = module != null && OpsisFeatureSwitcher.CanSwitch(module.Id);
                settings.Enabled = module != null && module.Group is not ("Plugins" or "Control Center");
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
                    tile.FlatAppearance.BorderSize = active ? 3 : 1;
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
                    foreach (var m in modules)
                    {
                        var tile = new Button { Name = "module-" + m.Id, Tag = m, Width = 216, Height = 94,
                            Margin = new Padding(5), FlatStyle = FlatStyle.Flat, BackColor = UiTheme.Surface,
                            ForeColor = UiTheme.TextPrimary, AccessibleName = m.Label,
                            Text = m.Group + Environment.NewLine + m.Label + Environment.NewLine +
                                (m.HasNativeImplementation ? StudioText("Built-in", "Εγγενές") : StudioText("Planned / partial", "Σχεδιαζόμενο / μερικό")) };
                        tile.Click += (_, _) => SelectModule(m);
                        gallery.Controls.Add(tile);
                    }
                    SelectModule(modules.Contains(selected) ? selected : modules.FirstOrDefault());
                }
                finally { gallery.ResumeLayout(); }
            }
            visual.SizeChanged += (_, _) => visual.Invalidate();
            visual.Paint += (_, e) =>
            {
                if (selected == null) return;
                var g = e.Graphics;
                var rect = Rectangle.Inflate(visual.ClientRectangle, -8, -8);
                if (rect.Width < 60 || rect.Height < 40) return;
                if (widgetPreview != null)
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
            card.Controls.AddRange([filters, gallery, heading, visual, preview, actions]);
            search.TextChanged += (_, _) => Rebuild(); group.SelectedIndexChanged += (_, _) => Rebuild();
            Rebuild();
        }
    }
}
