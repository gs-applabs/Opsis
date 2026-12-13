using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.Widgets;

namespace MotionDesk.UI;

public sealed partial class MainWindow
{
    /// <summary>All studios use the same page/theme, settings and recovery services.</summary>
    private void BuildEcosystemStudios(Panel panel, string section)
    {
        if (section == "ecosystem")
        {
            var integrationCard = AddCardSection(panel,
                StudioText("3.0 — Original feature and plugin inventory", "3.0 — Απογραφή αρχικών λειτουργιών και plugins"));
            AddText(integrationCard, StudioText(
                "Read-only audit of native 2.8.0.2510 owners, current modules, installed/loaded plugin contributions and shell compatibility. It does not load or execute plugins.",
                "Απογραφή των μηχανισμών 2.8.0.2510, των modules, των εγκατεστημένων/φορτωμένων plugins και πιθανών συγκρούσεων. Δεν εκτελεί κώδικα plugins."));
            AddButtonGrid(integrationCard,
                (StudioText("Run ecosystem conflict audit", "Έλεγχος διπλοτύπων και συγκρούσεων"), async (_, _) =>
                {
                    try
                    {
                        var report = await System.Threading.Tasks.Task.Run(OpsisIntegrationAudit.Inspect);
                        var lines = new System.Text.StringBuilder();
                        lines.AppendLine("Baseline: " + report.BaselineVersion +
                            "  →  Target: " + report.TargetVersion);
                        lines.AppendLine("Native 2.8 features mapped: " + report.Baseline.Count);
                        lines.AppendLine("Current module registry: " + report.RegisteredModules);
                        lines.AppendLine("Installed plugin package folders: " + report.InstalledPluginFolders.Count);
                        lines.AppendLine("Pending plugin approvals: " + report.AwaitingPluginApprovals);
                        lines.AppendLine("Inspected plugin DLLs: " + report.InstalledBinaries.Count);
                        foreach (var binary in report.InstalledBinaries.Take(60))
                            lines.AppendLine("  DLL " + binary.FolderName + "/" + binary.Dll +
                                " v" + binary.AssemblyVersion + " · " + binary.Status +
                                Environment.NewLine + "    " + binary.Explanation);
                        lines.AppendLine("Loaded plugin identities: " + report.LoadedPlugins.Count);
                        lines.AppendLine("Contributed Gallery assets: " + report.GalleryContributions);
                        foreach (var folder in report.InstalledPluginFolders.Take(40))
                            lines.AppendLine("  Package " + System.IO.Path.GetFileName(folder));
                        foreach (var plugin in report.LoadedPlugins)
                            lines.AppendLine("  Plugin " + plugin.Id + " v" + plugin.Version +
                                (plugin.Enabled ? " [enabled]" : " [disabled]"));
                        if (report.Collisions.Count == 0) lines.AppendLine("No known duplicates or shell conflicts detected.");
                        else foreach (var issue in report.Collisions.Take(60))
                            lines.AppendLine(issue.Severity + " · " + issue.Domain +
                                ": " + issue.Description + Environment.NewLine + issue.Resolution);
                        MessageBox.Show(this, lines.ToString(), "Opsis 3.0 Integration Audit",
                            MessageBoxButtons.OK, report.Collisions.Any(x => x.Severity == "Block")
                                ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "Opsis integration audit",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }));
        }

        if (section == "recovery")
        {
            var legacyRegistry = AddCardSection(panel, StudioText("Legacy Registry Cleanup", "Καθαρισμός παλαιών καταχωρίσεων Registry"));
            AddText(legacyRegistry, StudioText(
                "Find redundant Opsis startup aliases only. Preview and approve before removal; a verified rollback copy is saved first. No Windows or other application settings are changed.",
                "Εντοπισμός αποκλειστικά διπλών καταχωρίσεων εκκίνησης Opsis. Προεπισκόπηση και έγκριση πριν τη διαγραφή, με αποθήκευση αντιγράφου επαναφοράς. Δεν αλλάζουν ρυθμίσεις Windows ή άλλων εφαρμογών."));
            AddButtonGrid(legacyRegistry,
                (StudioText("Preview legacy cleanup", "Προεπισκόπηση καθαρισμού"), (_, _) => ShowLegacyRegistryCleanup()),
                (StudioText("Rollback registry cleanup", "Επαναφορά καταχωρίσεων"), (_, _) => ShowLegacyRegistryRollback()));

            var guard = AddCardSection(panel, StudioText("Windows Compatibility Guard", "Έλεγχος συμβατότητας Windows"));
            AddText(guard, StudioText(
                "Opsis remembers the approved Windows build and pauses risky shell activation after a feature update. Wallpapers and independent widgets remain usable. Windows-protected files are never overwritten.",
                "Το Opsis θυμάται την εγκεκριμένη έκδοση Windows και αναστέλλει επεμβατικές λειτουργίες Shell μετά από ενημέρωση. Τα ανεξάρτητα widgets και wallpapers συνεχίζουν. Δεν αντικαθίστανται προστατευμένα αρχεία Windows."));
            var guardStatus = new Label { AutoSize = true, ForeColor = UiTheme.TextPrimary, Margin = new Padding(8) };
            guard.Controls.Add(guardStatus);
            void RefreshGuard()
            {
                try
                {
                    var state = WindowsUpdateGuard.Read();
                    guardStatus.Text = (WindowsUpdateGuard.RestartRequired
                        ? StudioText("Build approved: restart Opsis to re-enable shell features", "Η έκδοση εγκρίθηκε: κάνε επανεκκίνηση του Opsis για να ενεργοποιηθούν τα χαρακτηριστικά shell")
                        : WindowsUpdateGuard.RequiresReview
                        ? StudioText("Action required: review Windows changes", "Απαιτείται έλεγχος αλλαγών Windows")
                        : StudioText("Compatibility baseline approved", "Εγκεκριμένη βάση συμβατότητας")) +
                        Environment.NewLine + "Current: " + OpsisRecoveryHub.WindowsFingerprint() +
                        Environment.NewLine + "Last approved: " + state.LastApprovedFingerprint;
                }
                catch (Exception ex) { guardStatus.Text = "Guard: " + ex.Message; }
            }
            RefreshGuard();
            AddButtonGrid(guard,
                (StudioText("Inspect Windows changes", "Έλεγχος αλλαγών Windows"), (_, _) =>
                {
                    try
                    {
                        MessageBox.Show(this, OpsisRecoveryHub.ReadLastUpdateImpact() + Environment.NewLine + Environment.NewLine +
                            "Current scan: " + OpsisRecoveryHub.InspectUpdateImpact(),
                            "Opsis Compatibility Guard", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        RefreshGuard();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Guard", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Approve current build", "Έγκριση τρέχουσας έκδοσης"), (_, _) =>
                {
                    if (MessageBox.Show(this,
                        StudioText("Only approve after checking Explorer, Taskbar, widgets and plugins. No system file will be modified. Proceed?",
                            "Ενέκρινε μόνο αφού ελέγξεις Explorer, Taskbar, widgets και plugins. Δεν αλλάζουν αρχεία συστήματος. Συνέχεια;"),
                        "Opsis Compatibility Guard", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    try
                    {
                        WindowsUpdateGuard.ApproveCurrentBuild();
                        RefreshGuard();
                        MessageBox.Show(this, WindowsUpdateGuard.RestartRequired
                            ? StudioText("Approval saved and verified. Exit OPSIS completely and start it again.", "Η έγκριση αποθηκεύτηκε και επαληθεύτηκε. Κλείστε πλήρως το OPSIS και ανοίξτε το ξανά.")
                            : StudioText("Approval saved and verified.", "Η έγκριση αποθηκεύτηκε και επαληθεύτηκε."),
                            "Opsis Compatibility Guard", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        RotatingLogger.WriteException("Windows compatibility approval failed", ex);
                        RefreshGuard();
                        MessageBox.Show(this, StudioText("Approval could not be saved or verified: ", "Η έγκριση δεν αποθηκεύτηκε ή δεν επαληθεύτηκε: ") + ex.Message,
                            "Opsis Guard", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }),
                (StudioText("System Protection settings", "Ρυθμίσεις Προστασίας Συστήματος"), (_, _) =>
                {
                    try { WindowsProtectionService.OpenProtectionSettings(); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Windows Protection", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Archive original Windows shell files", "Backup αυθεντικών αρχείων Shell"), async (_, _) =>
                {
                    if (MessageBox.Show(this,
                        StudioText("Archive a small, verified set of original Windows shell binaries for audit? The copies must never be manually pasted over live system files.",
                            "Να αποθηκευτεί μικρό σύνολο αυθεντικών αρχείων Shell με ελέγχους SHA-256; Δεν πρέπει να αντιγραφούν χειροκίνητα πάνω σε ενεργά αρχεία Windows."),
                        "Opsis Recovery Hub", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    try
                    {
                        var inventory = await System.Threading.Tasks.Task.Run(OpsisRecoveryHub.BackupMonitoredWindowsOriginals);
                        MessageBox.Show(this, "Archived " + inventory.Files.Count(x => x.Available) +
                            " files in " + OpsisRecoveryHub.Root + "\\WindowsOriginals" +
                            Environment.NewLine + "Use Windows DISM/SFC or System Restore for actual repair.",
                            "Opsis Recovery Hub", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Recovery Hub", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Create restore point", "Δημιουργία σημείου επαναφοράς"), async (_, _) =>
                {
                    if (MessageBox.Show(this,
                        StudioText("Ask Windows to create a restore point? This may require UAC, enabled System Protection and may be limited to one per 24 hours.",
                            "Να ζητηθεί σημείο επαναφοράς Windows; Απαιτείται πιθανώς UAC και ενεργή Προστασία Συστήματος· ισχύουν χρονικοί περιορισμοί."),
                        "Windows System Restore", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    try
                    {
                        var exitCode = await WindowsProtectionService.RequestSystemRestorePointAsync();
                        MessageBox.Show(this, exitCode == 0
                            ? StudioText("Windows accepted the restore point command.", "Τα Windows δέχθηκαν την εντολή σημείου επαναφοράς.")
                            : StudioText("Windows reported failure: ", "Τα Windows ανέφεραν αποτυχία: ") + exitCode,
                            "Windows System Restore", MessageBoxButtons.OK,
                            exitCode == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Windows System Restore", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }));
        }

        if (section == "wallpaper-widgets")
        {
            var sceneCard = AddCardSection(panel, StudioText("Weather Scene Composer", "Συνθέτης σκηνών καιρού"));
            AddText(sceneCard, StudioText(
                "Combine existing weather, hour, wind and Greek landmark controls into reusable scenes. No extra renderer or background service.",
                "Συνδύασε καιρό, ώρα, άνεμο και ελληνικά τοπία σε επαναχρησιμοποιήσιμες σκηνές του υπάρχοντος renderer."));
            var sceneName = new TextBox { Width = 170, PlaceholderText = StudioText("Scene name", "Όνομα σκηνής") };
            var scenePicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
            var weather = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
            weather.Items.AddRange(new object[] { "Auto", "Clear", "PartlyCloudy", "Cloudy", "Drizzle", "Rain", "HeavyRain", "Thunderstorm", "Snow", "Fog" });
            var hour = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
            hour.Items.AddRange(new object[] { "Auto", "Dawn", "Day", "Dusk", "Night" });
            var wind = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
            wind.Items.AddRange(new object[] { "Auto", "Calm", "LightBreeze", "FreshBreeze", "Strong", "Gale" });
            var landmark = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
            landmark.Items.Add("Auto"); landmark.Items.Add("Off");
            foreach (var entry in LandmarkCatalog.Scenes) landmark.Items.Add(entry.Id);
            var currentWallpaper = WallpaperSettings.Load();
            weather.SelectedItem = currentWallpaper.WeatherSimulation;
            hour.SelectedItem = currentWallpaper.TimeSimulation;
            wind.SelectedItem = currentWallpaper.WindSimulation;
            landmark.SelectedItem = currentWallpaper.WeatherLandmarkId;
            if (weather.SelectedIndex < 0) weather.SelectedIndex = 0;
            if (hour.SelectedIndex < 0) hour.SelectedIndex = 0;
            if (wind.SelectedIndex < 0) wind.SelectedIndex = 0;
            if (landmark.SelectedIndex < 0) landmark.SelectedIndex = 0;
            var photoFocus = new NumericUpDown { Minimum = 0, Maximum = 100, Value = Math.Clamp(currentWallpaper.WeatherPhotoFocusX, 0, 100), Width = 70 };
            var rainLandscape = new NumericUpDown { Minimum = 0, Maximum = 200, Value = Math.Clamp(currentWallpaper.RainLandscapeIntensity, 0, 200), Width = 70 };
            var rainGlass = new NumericUpDown { Minimum = 0, Maximum = 200, Value = Math.Clamp(currentWallpaper.RainGlassIntensity, 0, 200), Width = 70 };
            var glass = new CheckBox { Text = StudioText("Glass", "Γυαλί"), Checked = currentWallpaper.WeatherGlass, AutoSize = true };
            var showInfo = new CheckBox { Text = StudioText("Weather information", "Πληροφορίες καιρού"), Checked = currentWallpaper.WeatherShowInfo, AutoSize = true };
            var sceneRow = new FlowLayoutPanel { Width = 720, AutoSize = true, WrapContents = true };
            foreach (var control in new Control[] { sceneName, scenePicker, weather, hour, wind, landmark })
                sceneRow.Controls.Add(control);
            sceneCard.Controls.Add(sceneRow);
            var detailRow = new FlowLayoutPanel { Width = 720, AutoSize = true, WrapContents = true };
            void AddSceneNumber(string caption, NumericUpDown number)
            {
                number.AccessibleName = caption;
                detailRow.Controls.Add(new Label { Text = caption, AutoSize = true, Margin = new Padding(4, 8, 2, 0) });
                detailRow.Controls.Add(number);
            }
            AddSceneNumber(StudioText("Photo focus %", "Εστίαση φωτογραφίας %"), photoFocus);
            AddSceneNumber(StudioText("Landscape rain %", "Βροχή τοπίου %"), rainLandscape);
            AddSceneNumber(StudioText("Glass rain %", "Βροχή στο γυαλί %"), rainGlass);
            detailRow.Controls.AddRange([glass, showInfo]); sceneCard.Controls.Add(detailRow);
            var sceneSummary = new Label { Width = 720, AutoSize = true, ForeColor = UiTheme.TextSecondary };
            sceneCard.Controls.Add(sceneSummary);
            void RefreshScenes()
            {
                var current = scenePicker.SelectedItem?.ToString();
                scenePicker.Items.Clear();
                foreach (var s in WeatherSceneComposer.List()) scenePicker.Items.Add(s);
                if (current != null && scenePicker.Items.Contains(current)) scenePicker.SelectedItem = current;
                else if (scenePicker.Items.Count > 0) scenePicker.SelectedIndex = 0;
            }
            void ShowScenePreview()
            {
                sceneSummary.Text = $"Weather: {weather.SelectedItem}  |  Time: {hour.SelectedItem}  |  Wind: {wind.SelectedItem}  |  Landmark: {landmark.SelectedItem}" +
                    Environment.NewLine + $"Focus: {photoFocus.Value}% · Rain: {rainLandscape.Value}% / {rainGlass.Value}% · Glass: {glass.Checked} · Info: {showInfo.Checked}";
            }
            WeatherSceneComposer.Scene EditedScene(string name) => new()
            {
                Name = name.Trim(), Weather = weather.SelectedItem?.ToString() ?? "Auto",
                Time = hour.SelectedItem?.ToString() ?? "Auto", Wind = wind.SelectedItem?.ToString() ?? "Auto",
                Landmark = landmark.SelectedItem?.ToString() ?? "Auto", PhotoFocus = (int)photoFocus.Value,
                RainLandscape = (int)rainLandscape.Value, RainGlass = (int)rainGlass.Value,
                Glass = glass.Checked, ShowInfo = showInfo.Checked
            };
            void LoadSceneEditor(WeatherSceneComposer.Scene scene)
            {
                sceneName.Text = scene.Name; weather.SelectedItem = scene.Weather; hour.SelectedItem = scene.Time;
                wind.SelectedItem = scene.Wind;
                if (!landmark.Items.Contains(scene.Landmark)) landmark.Items.Add(scene.Landmark);
                landmark.SelectedItem = scene.Landmark;
                photoFocus.Value = scene.PhotoFocus; rainLandscape.Value = scene.RainLandscape; rainGlass.Value = scene.RainGlass;
                glass.Checked = scene.Glass; showInfo.Checked = scene.ShowInfo;
                ShowScenePreview();
            }
            foreach (var picker in new[] { weather, hour, wind, landmark })
                picker.SelectedIndexChanged += (_, _) => ShowScenePreview();
            foreach (var number in new[] { photoFocus, rainLandscape, rainGlass }) number.ValueChanged += (_, _) => ShowScenePreview();
            glass.CheckedChanged += (_, _) => ShowScenePreview();
            showInfo.CheckedChanged += (_, _) => ShowScenePreview();
            ShowScenePreview();
            RefreshScenes();
            AddButtonGrid(sceneCard,
                (StudioText("Save scene", "Αποθήκευση σκηνής"), (_, _) =>
                {
                    try
                    {
                        var created = EditedScene(sceneName.Text);
                        WeatherSceneComposer.Save(created); RefreshScenes(); scenePicker.SelectedItem = created.Name;
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Weather Scene Composer", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Load into editor", "Φόρτωση στον επεξεργαστή"), (_, _) =>
                {
                    if (scenePicker.SelectedItem is not string selected) return;
                    try { LoadSceneEditor(WeatherSceneComposer.Read(selected)); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Weather Scene Composer"); }
                }),
                (StudioText("Update scene", "Ενημέρωση σκηνής"), (_, _) =>
                {
                    if (scenePicker.SelectedItem is not string selected) return;
                    if (sceneName.Text.Trim() != selected) { MessageBox.Show(this, StudioText("Load the scene first or use Save scene for a new name.", "Φόρτωσε πρώτα τη σκηνή ή αποθήκευσε με νέο όνομα.")); return; }
                    if (MessageBox.Show(this, selected + "?", "Weather Scene Composer", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    try { WeatherSceneComposer.Update(selected, EditedScene(selected)); RefreshScenes(); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Weather Scene Composer"); }
                }),
                (StudioText("Apply selected scene", "Εφαρμογή σκηνής"), (_, _) =>
                {
                    if (scenePicker.SelectedItem is not string selected) return;
                    if (MessageBox.Show(this, selected + "?", "Weather Scene Composer",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    try { WeatherSceneComposer.Apply(selected); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Weather Scene Composer", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Delete scene", "Διαγραφή σκηνής"), (_, _) =>
                {
                    if (scenePicker.SelectedItem is not string selected) return;
                    if (MessageBox.Show(this, selected + "?", "Weather Scene Composer",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    try { WeatherSceneComposer.Delete(selected); RefreshScenes(); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Weather Scene Composer", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }));

            AddButtonGrid(sceneCard,
                (StudioText("Import scene JSON", "Εισαγωγή σκηνής JSON"), (_, _) =>
                {
                    using var picker = new OpenFileDialog { Filter = "Scene JSON (*.json)|*.json", CheckFileExists = true };
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        var scene = WeatherSceneComposer.ReadPortable(picker.FileName);
                        LoadSceneEditor(scene);
                        MessageBox.Show(this, StudioText("Loaded for review only. Choose a name and Save scene to keep it.", "Φορτώθηκε μόνο για έλεγχο. Επίλεξε όνομα και Αποθήκευση σκηνής."), "Opsis");
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Weather Scene Composer"); }
                }),
                (StudioText("Export scene JSON", "Εξαγωγή σκηνής JSON"), (_, _) =>
                {
                    if (scenePicker.SelectedItem is not string name) return;
                    using var picker = new SaveFileDialog { Filter = "Scene JSON (*.json)|*.json", FileName = name + ".json", OverwritePrompt = false };
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    try { WeatherSceneComposer.ExportPortable(name, picker.FileName); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Weather Scene Composer"); }
                }));
            AddButtonGrid(sceneCard,
                (StudioText("Export current theme", "Εξαγωγή τρέχοντος θέματος"), (_, _) =>
                {
                    using var dialog = new SaveFileDialog
                    {
                        Filter = "Opsis Theme (*.opsis-theme)|*.opsis-theme",
                        FileName = "OpsisTheme.opsis-theme"
                    };
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        OpsisThemeBundle.ExportCurrent(System.IO.Path.GetFileNameWithoutExtension(dialog.FileName), dialog.FileName);
                        MessageBox.Show(this, StudioText("Theme exported. The bundle contains declarative settings only.",
                            "Το θέμα εξήχθη με ασφαλή αρχεία ρυθμίσεων, χωρίς εκτελέσιμο κώδικα."),
                            "Opsis Theme Bundle", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Theme Bundle", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Import theme bundle", "Εισαγωγή θέματος"), (_, _) =>
                {
                    using var dialog = new OpenFileDialog
                    {
                        Filter = "Opsis Theme (*.opsis-theme)|*.opsis-theme"
                    };
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        var name = OpsisThemeBundle.Import(dialog.FileName);
                        RefreshScenes();
                        MessageBox.Show(this,
                            StudioText("Imported without applying system changes: ", "Εισήχθη χωρίς αλλαγές συστήματος: ") + name +
                            Environment.NewLine + StudioText("Apply its scene and appearance profile separately after reviewing.",
                                "Εφάρμοσε τη σκηνή και το προφίλ εμφάνισης ξεχωριστά μετά από έλεγχο."),
                            "Opsis Theme Bundle", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Theme Bundle", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }));
        }

        if (section == "wallpaper-widgets")
        {
            var widgetCard = AddCardSection(panel, StudioText("Widget Layout Studio", "Στούντιο σχεδίασης Widget"));
            AddText(widgetCard, StudioText(
                "Build reusable native desktop clocks, dates and labels. This initial safe designer uses the common Opsis theme without independent plugin services.",
                "Δημιούργησε επαναχρησιμοποιήσιμα ρολόγια, ημερομηνίες και ετικέτες. Χρησιμοποιείται το κοινό θέμα Opsis, χωρίς ξεχωριστές υπηρεσίες plugins."));
            var widgetName = new TextBox { Width = 150, PlaceholderText = StudioText("Widget name", "Όνομα widget") };
            var widgetBinding = new ComboBox { Width = 110, DropDownStyle = ComboBoxStyle.DropDownList };
            widgetBinding.Items.AddRange(new object[] { "Clock", "Date", "Text", "CPU", "RAM", "Battery" }); widgetBinding.SelectedIndex = 0;
            var widgetText = new TextBox { Width = 150, PlaceholderText = StudioText("Static text", "Στατικό κείμενο") };
            var widgetHex = new TextBox { Width = 86, Text = "#00D2FF" };
            var widgetFont = new NumericUpDown { Width = 68, Minimum = 12, Maximum = 80, Value = 30 };
            var widgetPicker = new ComboBox { Width = 150, DropDownStyle = ComboBoxStyle.DropDownList };
            var widgetRow = new FlowLayoutPanel { Width = 720, AutoSize = true, WrapContents = true };
            foreach (var part in new Control[] { widgetName, widgetBinding, widgetText, widgetHex, widgetFont, widgetPicker })
                widgetRow.Controls.Add(part);
            widgetCard.Controls.Add(widgetRow);
            var widgetInfo = new Label { AutoSize = true, ForeColor = UiTheme.TextSecondary,
                Text = StudioText("Widget preview is a native WinForms window.", "Η προεπισκόπηση widget είναι εγγενές παράθυρο WinForms.") };
            widgetCard.Controls.Add(widgetInfo);
            void RefreshWidgets()
            {
                var current = widgetPicker.SelectedItem?.ToString();
                widgetPicker.Items.Clear();
                foreach (var name in OpsisWidgetDesigner.List()) widgetPicker.Items.Add(name);
                if (current != null && widgetPicker.Items.Contains(current)) widgetPicker.SelectedItem = current;
                else if (widgetPicker.Items.Count > 0) widgetPicker.SelectedIndex = 0;
            }
            RefreshWidgets();
            AddButtonGrid(widgetCard,
                (StudioText("Save widget", "Αποθήκευση widget"), (_, _) =>
                {
                    try
                    {
                        var layout = new OpsisWidgetDesigner.Layout
                        {
                            Name = widgetName.Text.Trim(), Binding = widgetBinding.SelectedItem?.ToString() ?? "Clock",
                            Text = widgetText.Text, AccentHex = widgetHex.Text.Trim(),
                            FontSize = (int)widgetFont.Value
                        };
                        OpsisWidgetDesigner.Save(layout);
                        RefreshWidgets(); widgetPicker.SelectedItem = layout.Name;
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Widget Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Visual editor", "Οπτικός επεξεργαστής"), (_, _) =>
                {
                    if (widgetPicker.SelectedItem is not string selected) return;
                    try
                    {
                        using var editor = new OpsisWidgetVisualDesignerForm(OpsisWidgetDesigner.Read(selected));
                        editor.ShowDialog(this);
                        RefreshWidgets();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Widget Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Duplicate widget", "Αντιγραφή widget"), (_, _) =>
                {
                    if (widgetPicker.SelectedItem is not string selected) return;
                    string? name = PromptForText(StudioText("New widget name", "Νέο όνομα widget"), selected + " copy");
                    if (string.IsNullOrWhiteSpace(name)) return;
                    try
                    {
                        var layout = OpsisWidgetDesigner.Copy(OpsisWidgetDesigner.Read(selected));
                        layout.Name = name.Trim();
                        OpsisWidgetDesigner.Save(layout); RefreshWidgets(); widgetPicker.SelectedItem = layout.Name;
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Widget Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Open widget", "Άνοιγμα widget"), (_, _) =>
                {
                    if (widgetPicker.SelectedItem is not string selected) return;
                    try
                    {
                        OpsisCustomWidgetWindow.OpenSaved(selected);
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Widget Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Delete widget", "Διαγραφή widget"), (_, _) =>
                {
                    if (widgetPicker.SelectedItem is not string selected) return;
                    if (MessageBox.Show(this, selected + "?", "Opsis Widget Studio",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    try { OpsisWidgetDesigner.Delete(selected); RefreshWidgets(); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Widget Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }));

            AddButtonGrid(widgetCard,
                (StudioText("Import widget JSON", "Εισαγωγή widget JSON"), (_, _) =>
                {
                    using var picker = new OpenFileDialog { Filter = "Opsis Widget (*.json)|*.json", CheckFileExists = true };
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    try { var layout = OpsisWidgetDesigner.ReadPortable(picker.FileName); OpsisWidgetDesigner.Save(layout); RefreshWidgets(); widgetPicker.SelectedItem = layout.Name; }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Widget Studio"); }
                }),
                (StudioText("Export widget JSON", "Εξαγωγή widget JSON"), (_, _) =>
                {
                    if (widgetPicker.SelectedItem is not string name) return;
                    using var picker = new SaveFileDialog { Filter = "Opsis Widget (*.json)|*.json", FileName = name + ".json", OverwritePrompt = false };
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    try { OpsisWidgetDesigner.Export(name, picker.FileName); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Widget Studio"); }
                }));

            AddButtonGrid(widgetCard,
                (StudioText("Import Rainmeter INI", "Εισαγωγή Rainmeter INI"), (_, _) =>
                {
                    using var chooser = new OpenFileDialog
                    {
                        Filter = "Rainmeter skin (*.ini)|*.ini",
                        CheckFileExists = true
                    };
                    if (chooser.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        var info = OpsisRainmeterSkinImporter.PreviewFile(chooser.FileName);
                        var layout = OpsisRainmeterSkinImporter.ToLayout(info);
                        using var review = new Form { Text = StudioText("Review Rainmeter conversion", "Έλεγχος μετατροπής Rainmeter"),
                            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(720, 600), MinimumSize = new Size(520, 450) };
                        var outputName = new TextBox { Dock = DockStyle.Top, Text = info.Name, MaxLength = 60,
                            AccessibleName = StudioText("Widget name", "Όνομα widget") };
                        var report = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
                        report.Text = StudioText("Native data-only conversion. Text, built-in measures, bars and histograms use stacked rows; standalone images and shape-only canvases are supported. No scripts, plugins, bangs or dynamic expressions. Mixed visual meters use stacked rows, not free-positioned Rainmeter layouts.",
                            "Εγγενής μετατροπή δεδομένων. Κείμενα, ενσωματωμένες μετρήσεις, μπάρες και ιστογράμματα σε γραμμές· υποστηρίζονται μεμονωμένες εικόνες και καμβάδες σχημάτων. Χωρίς scripts, plugins, bangs ή δυναμικές εκφράσεις. Οι μικτοί τύποι εμφανίζονται σε διαδοχικές γραμμές, όχι σε ελεύθερες θέσεις Rainmeter.") +
                            Environment.NewLine + Environment.NewLine + $"{info.Width} × {info.Height}" + Environment.NewLine +
                            (info.Rows != null ? string.Join(Environment.NewLine, info.Rows.Select(r => r.Shapes != null ? r.Shapes.Length + " shapes" : r.WebpBase64 != null ? "Local image → WebP" : r.Binding + " · " + r.Text + " · " + r.AccentHex)) :
                                info.Shapes != null ? info.Shapes.Length + " shapes" : info.WebpBase64 != null ? "Local image → WebP" : info.Binding + " · " + info.Text);
                        using var previewImage = OpsisCustomWidgetWindow.RenderPreview(layout);
                        var inlinePreview = new PictureBox { Dock = DockStyle.Bottom, Height = 175, SizeMode = PictureBoxSizeMode.Zoom,
                            Image = previewImage, BackColor = UiTheme.Surface, AccessibleName = StudioText("Converted widget — sample data", "Μετατρεπόμενο widget — ενδεικτικά δεδομένα") };
                        var sampleLabel = new Label { Dock = DockStyle.Bottom, Height = 24,
                            Text = StudioText("Converted preview (sample data, not active)", "Προεπισκόπηση μετατροπής (ενδεικτικά δεδομένα, όχι ενεργό widget)") };
                        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, WrapContents = true };
                        var preview = new Button { Text = StudioText("Preview native widget", "Προεπισκόπηση widget"), AutoSize = true };
                        preview.Click += (_, _) =>
                        {
                            using var enlarged = new Form { Text = sampleLabel.Text, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(820, 520) };
                            enlarged.Controls.Add(new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Image = previewImage });
                            enlarged.ShowDialog(review);
                        };
                        var import = new Button { Text = StudioText("Import", "Εισαγωγή"), DialogResult = DialogResult.OK, AutoSize = true };
                        var cancel = new Button { Text = StudioText("Cancel", "Ακύρωση"), DialogResult = DialogResult.Cancel, AutoSize = true };
                        buttons.Controls.AddRange([preview, import, cancel]);
                        review.Controls.Add(report); review.Controls.Add(outputName); review.Controls.Add(inlinePreview);
                        review.Controls.Add(sampleLabel); review.Controls.Add(buttons); review.CancelButton = cancel;
                        if (review.ShowDialog(this) != DialogResult.OK) return;
                        var name = OpsisRainmeterSkinImporter.ImportPreview(info, outputName.Text.Trim());
                        RefreshWidgets();
                        widgetPicker.SelectedItem = name;
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "Opsis Rainmeter Import",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }));
            AddButtonGrid(widgetCard,
                (StudioText("Batch Rainmeter conversion", "Μαζική μετατροπή Rainmeter"), (_, _) =>
                {
                    using var chooser=new OpenFileDialog { Filter="Rainmeter skin (*.ini)|*.ini",CheckFileExists=true,Multiselect=true };
                    if(chooser.ShowDialog(this)!=DialogResult.OK)return;
                    using var review=new Form { Text=StudioText("Rainmeter batch review","Έλεγχος μαζικής μετατροπής"),StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(820,640),MinimumSize=new Size(550,480),BackColor=UiTheme.PageBackground,ForeColor=UiTheme.TextPrimary };
                    using var cancellation=new System.Threading.CancellationTokenSource();
                    var token=cancellation.Token;var files=chooser.FileNames;
                    review.FormClosing+=(_,_)=>cancellation.Cancel();
                    var items=new CheckedListBox { Dock=DockStyle.Fill,CheckOnClick=true,HorizontalScrollbar=true };
                    var details=new TextBox { Dock=DockStyle.Bottom,Height=85,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical };
                    var inline=new PictureBox { Dock=DockStyle.Bottom,Height=165,SizeMode=PictureBoxSizeMode.Zoom,BackColor=UiTheme.Surface,
                        AccessibleName=StudioText("Selected conversion preview","Προεπισκόπηση επιλεγμένης μετατροπής") };
                    var sample=new Label { Dock=DockStyle.Bottom,Height=24,
                        Text=StudioText("Selected skin — sample data, no active widget","Επιλεγμένο skin — ενδεικτικά δεδομένα, όχι ενεργό widget") };
                    void ClearImage(){var old=inline.Image;inline.Image=null;old?.Dispose();}
                    review.Disposed+=(_,_)=>{inline.Image?.Dispose();};
                    var buttons=new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=48,AutoScroll=true };
                    var preview=new Button { Text=StudioText("Preview widget","Προεπισκόπηση widget"),AutoSize=true,Enabled=false };
                    var apply=new Button { Text=StudioText("Import checked","Εισαγωγή επιλογής"),AutoSize=true,Enabled=false };
                    var close=new Button { Text=StudioText("Close","Κλείσιμο"),AutoSize=true };
                    buttons.Controls.AddRange([preview,apply,close]);review.Controls.Add(items);review.Controls.Add(details);review.Controls.Add(inline);review.Controls.Add(sample);review.Controls.Add(buttons);
                    IReadOnlyList<OpsisRainmeterSkinImporter.BatchPreview> rows=Array.Empty<OpsisRainmeterSkinImporter.BatchPreview>();
                    var completed=new HashSet<int>();
                    details.Text=StudioText("Analyzing selected INI files…","Ανάλυση επιλεγμένων INI…");
                    close.Click+=(_,_)=>review.Close();
                    items.SelectedIndexChanged+=(_,_) =>
                    {
                        ClearImage();preview.Enabled=false;
                        if(items.SelectedIndex<0||items.SelectedIndex>=rows.Count)return;
                        var row=rows[items.SelectedIndex];
                        details.Text=row.Error??$"{row.Conversion!.Name} · {row.Conversion.Width} × {row.Conversion.Height} · {row.Conversion.Binding}";
                        if(row.Conversion==null)return;
                        try {inline.Image=OpsisCustomWidgetWindow.RenderPreview(OpsisRainmeterSkinImporter.ToLayout(row.Conversion));preview.Enabled=true;}
                        catch(Exception ex){details.Text+=Environment.NewLine+ex.Message;}
                    };
                    items.ItemCheck+=(_,e)=>{if(e.NewValue==CheckState.Checked&&(e.Index>=rows.Count||rows[e.Index].Conversion==null||completed.Contains(e.Index)))e.NewValue=CheckState.Unchecked;};
                    preview.Click+=(_,_) =>
                    {
                        if(inline.Image==null)return;
                        using var enlarged=new Form {Text=sample.Text,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(820,520)};
                        enlarged.Controls.Add(new PictureBox {Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Image=inline.Image});
                        enlarged.ShowDialog(review);
                    };
                    apply.Click+=(_,_) =>
                    {
                        var selected=items.CheckedIndices.Cast<int>().ToArray();
                        var report=new List<string>();
                        foreach(int i in selected)
                        {
                            if(completed.Contains(i)||rows[i].Conversion is not {} conversion)continue;
                            try
                            {
                                string name=OpsisRainmeterSkinImporter.ImportPreview(conversion);
                                completed.Add(i);items.SetItemChecked(i,false);report.Add("OK · "+name);
                            }
                            catch(Exception ex){report.Add(rows[i].FileName+" · "+ex.Message);}
                        }
                        if(!IsDisposed&&!Disposing)RefreshWidgets();
                        details.Text=string.Join(Environment.NewLine,report);
                        apply.Enabled=rows.Where((row,i)=>row.Conversion!=null&&!completed.Contains(i)).Any();
                    };
                    review.Shown+=async (_,_) =>
                    {
                        try
                        {
                            var result=await Task.Run(()=>OpsisRainmeterSkinImporter.PreviewBatch(files,token));
                            if(review.IsDisposed||review.Disposing||token.IsCancellationRequested)return;
                            rows=result;
                            foreach(var row in rows)items.Items.Add((row.Conversion!=null?"✓ ":"× ")+row.FileName,row.Conversion!=null);
                            apply.Enabled=rows.Any(row=>row.Conversion!=null);
                            details.Text=StudioText("Select supported skins. Existing widget names are not overwritten. Imports are independent.","Επίλεξε συμβατά skins. Τα υπάρχοντα ονόματα δεν αντικαθίστανται. Οι εισαγωγές είναι ανεξάρτητες.");
                            if(items.Items.Count>0)items.SelectedIndex=0;
                        }
                        catch(OperationCanceledException){}
                        catch(Exception ex){if(!review.IsDisposed&&!review.Disposing)details.Text=ex.Message;}
                    };
                    review.ShowDialog(this);
                }));
        }

        if (section == "shell")
        {
            var shellDesignerCard = AddCardSection(panel, StudioText("Unified Shell Studio", "Ενιαίο στούντιο Shell"));
            AddText(shellDesignerCard, StudioText(
                "One coherent entry point for native Start preferences, Opsis taskbar layout and supported Explorer options. Reversible profiles, no Windows binary injection.",
                "Ενιαίος χώρος για Start, σχεδίαση γραμμής εργασιών Opsis και υποστηριζόμενες επιλογές Explorer. Αναστρέψιμα προφίλ, χωρίς επεμβάσεις σε αρχεία Windows."));
            AddButtonGrid(shellDesignerCard,
                (StudioText("Scan Windhawk/Rainmeter conflicts", "Έλεγχος συμβατότητας mods"), (_, _) =>
                {
                    try
                    {
                        var results = OpsisModCompatibility.Scan();
                        var message = results.Count == 0
                            ? StudioText("No known competing shell tools detected in installed applications or processes.",
                                "Δεν εντοπίστηκαν γνωστά εργαλεία Shell στις εγκατεστημένες εφαρμογές ή διεργασίες.")
                            : string.Join(Environment.NewLine + Environment.NewLine,
                                results.Select(f => f.Product + " [" + f.Risk + "] — " + f.Area +
                                    Environment.NewLine + f.Advice));
                        MessageBox.Show(this, message, "Opsis Shell Compatibility",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Compatibility",
                        MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Taskbar visual designer", "Οπτικός σχεδιαστής Taskbar"), (_, _) =>
                {
                    try { using var designer = new OpsisTaskbarDesignerForm(); designer.ShowDialog(this); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Taskbar Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Start Studio", "Στούντιο Έναρξης"), (_, _) =>
                {
                    try { using var start = new StartStudioForm(); start.ShowDialog(this); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Start Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Explorer visual studio", "Οπτικός σχεδιαστής Explorer"), (_, _) =>
                {
                    try { using var explorer = new OpsisExplorerStudioForm(); explorer.ShowDialog(this); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Explorer Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Windows Start settings", "Ρυθμίσεις Έναρξης Windows"), (_, _) =>
                {
                    try { TaskbarViewProfiles.OpenWindowsStartSettings(); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Windows Start", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }));
        }

        if (section == "desktop")
        {
            var screensaverCard = AddCardSection(panel, StudioText("Screensaver Studio", "Στούντιο προφύλαξης οθόνης"));
            AddText(screensaverCard, StudioText("Built-in clock and image scenes; optional installed Opsis.scr. Windows keeps control of timeout, activation and secure resume.",
                "Ενσωματωμένες σκηνές ρολογιού και εικόνας, με προαιρετική επιλογή Opsis.scr. Τα Windows διαχειρίζονται χρόνο αναμονής, ενεργοποίηση και ασφαλή επαναφορά."));
            AddButtonGrid(screensaverCard,
                (StudioText("Open Screensaver Studio", "Άνοιγμα στούντιο προφύλαξης"), (_, _) =>
                {
                    using var dialog = new OpsisScreensaverSettingsForm(); dialog.ShowDialog(this);
                }),
                (StudioText("Windows screensaver settings", "Προφύλαξη οθόνης Windows"), (_, _) =>
                {
                    try { DesktopEffects.OpenScreenSaverSettings(); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Windows Screensaver", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }));
        }

        if (section == "shell")
        {
            var menuCard = AddCardSection(panel, StudioText("Context Menu Studio", "Μενού δεξιού κλικ"));
            AddText(menuCard, StudioText(
                "An optional Opsis launcher on Windows desktop and Explorer folder background menus. HKCU only; no DLL extension, system-file edits or Explorer restart.",
                "Προαιρετική εντολή Opsis στο δεξί κλικ της επιφάνειας εργασίας και του Explorer. Μόνο HKCU, χωρίς DLL, αλλαγές αρχείων Windows ή επανεκκίνηση Explorer."));
            var contextStatus = new Label { AutoSize = true, ForeColor = UiTheme.TextSecondary,
                Text = OpsisContextMenuStudio.Describe() };
            menuCard.Controls.Add(contextStatus);
            AddButtonGrid(menuCard,
                (StudioText("Enable Opsis context menu", "Ενεργοποίηση μενού Opsis"), (_, _) =>
                {
                    try
                    {
                        if (MessageBox.Show(this, StudioText("Add Opsis Desktop Studio to your right-click menus?",
                            "Να προστεθεί το Opsis στο δεξί κλικ;"), "Opsis Context Menu",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        OpsisContextMenuStudio.Enable();
                        contextStatus.Text = OpsisContextMenuStudio.Describe();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Context Menu Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Remove Opsis context menu", "Αφαίρεση μενού Opsis"), (_, _) =>
                {
                    try
                    {
                        OpsisContextMenuStudio.Disable();
                        contextStatus.Text = OpsisContextMenuStudio.Describe();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Context Menu Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }));
        }

        if (section == "wallpaper-widgets")
        {
            var accentCard = AddCardSection(panel, StudioText("Wallpaper Dynamic Accent", "Δυναμικά χρώματα Wallpaper"));
            AddText(accentCard, StudioText(
                "Extract a balanced accent from a local image wallpaper, apply to the shared Opsis palette, without changing Windows system accent. Explicit user activation only.",
                "Εξαγωγή χρώματος από το ενεργό τοπικό wallpaper και εφαρμογή στην κοινή παλέτα Opsis, χωρίς αλλαγή χρωμάτων Windows. Μόνο με επιλογή χρήστη."));
            var accentValue = new Label { AutoSize = true, ForeColor = UiTheme.TextPrimary,
                Text = AppSettings.Load().WallpaperAccentEnabled
                    ? AppSettings.Load().WallpaperAccentHex
                    : StudioText("Disabled", "Ανενεργό") };
            accentCard.Controls.Add(accentValue);
            AddButtonGrid(accentCard,
                (StudioText("Preview image accent", "Προεπισκόπηση χρώματος"), (_, _) =>
                {
                    try
                    {
                        var hex = WallpaperAccentEngine.PreviewCurrent();
                        accentValue.Text = hex + StudioText(" (preview only)", " (μόνο προεπισκόπηση)");
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Dynamic Accent", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Apply image accent", "Εφαρμογή χρώματος"), (_, _) =>
                {
                    try
                    {
                        WallpaperAccentEngine.ApplyCurrent();
                        accentValue.Text = AppSettings.Load().WallpaperAccentHex;
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Dynamic Accent", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Restore default accent", "Επαναφορά χρώματος"), (_, _) =>
                {
                    try
                    {
                        WallpaperAccentEngine.Disable();
                        accentValue.Text = StudioText("Disabled", "Ανενεργό");
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Dynamic Accent", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }));
        }

        if (section == "desktop")
        {
            var cursorCard = AddCardSection(panel, StudioText("Cursor FX Studio", "Εφέ δείκτη ποντικιού"));
            AddText(cursorCard, StudioText(
                "Optional halo and click ripple around the pointer. No mouse hooks or shell DLL injection. Pauses in fullscreen and on battery when configured.",
                "Προαιρετική φωτεινή άλω και κύκλος στο κλικ. Χωρίς hooks ή DLL injection, με παύση σε πλήρη οθόνη και λειτουργία μπαταρίας."));
            var cursorStyle = new ComboBox { Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
            cursorStyle.Items.AddRange(new object[] { "Halo", "Ripple", "Both" });
            cursorStyle.SelectedItem = AppSettings.Load().CursorFxStyle;
            if (cursorStyle.SelectedIndex < 0) cursorStyle.SelectedItem = "Both";
            var cursorIntensity = new NumericUpDown
            {
                Minimum = 20, Maximum = 100, Increment = 5, Width = 82,
                Value = Math.Clamp(AppSettings.Load().CursorFxIntensity, 20, 100)
            };
            var cursorRow = new FlowLayoutPanel { Width = 720, AutoSize = true };
            cursorRow.Controls.Add(new Label { Text = StudioText("Effect", "Εφέ"), AutoSize = true,
                Margin = new Padding(5, 9, 1, 0), ForeColor = UiTheme.TextPrimary });
            cursorRow.Controls.Add(cursorStyle);
            cursorRow.Controls.Add(new Label { Text = StudioText("Intensity", "Ένταση"), AutoSize = true,
                Margin = new Padding(5, 9, 1, 0), ForeColor = UiTheme.TextPrimary });
            cursorRow.Controls.Add(cursorIntensity);
            cursorCard.Controls.Add(cursorRow);
            AddButtonGrid(cursorCard,
                (StudioText("Enable Cursor FX", "Ενεργοποίηση εφέ"), (_, _) =>
                {
                    try
                    {
                        if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview)
                            throw new InvalidOperationException("Windows compatibility review is required.");
                        var s = AppSettings.Load();
                        s.CursorFxStyle = cursorStyle.SelectedItem?.ToString() ?? "Both";
                        s.CursorFxIntensity = (int)cursorIntensity.Value;
                        s.Save();
                        OpsisFeatureSwitcher.Set("cursor.effects", true);
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Cursor FX", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Disable Cursor FX", "Απενεργοποίηση εφέ"), (_, _) =>
                {
                    try { OpsisFeatureSwitcher.Set("cursor.effects", false); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Cursor FX", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Apply effect settings", "Εφαρμογή ρυθμίσεων"), (_, _) =>
                {
                    try
                    {
                        var s = AppSettings.Load();
                        s.CursorFxStyle = cursorStyle.SelectedItem?.ToString() ?? "Both";
                        s.CursorFxIntensity = (int)cursorIntensity.Value;
                        s.Save();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Cursor FX", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }));
        }

        if (section == "automation")
        {
            var windowCard = AddCardSection(panel, StudioText("Window Rules", "Κανόνες παραθύρων"));
            AddText(windowCard, StudioText(
                "Control position and always-on-top for explicitly named applications. Only the foreground window is inspected, no global hooks or DLL injection. All original positions are restored on exit.",
                "Έλεγξε θέση και παραμονή επάνω για συγκεκριμένες εφαρμογές. Ελέγχεται μόνο το ενεργό παράθυρο, χωρίς hooks ή DLL injection. Στην έξοδο γίνεται προσπάθεια επαναφοράς αρχικών θέσεων."));
            var windowEnabled = new CheckBox { AutoSize = true, ForeColor = UiTheme.TextPrimary,
                Text = StudioText("Enable Window Rules", "Ενεργοποίηση κανόνων παραθύρων"),
                Checked = AppSettings.Load().WindowRulesEnabled };
            bool syncingWindowRules = false;
            windowEnabled.CheckedChanged += (_, _) =>
            {
                if (syncingWindowRules) return;
                try { WindowRulesEngine.Instance.SetEnabled(windowEnabled.Checked); }
                catch (Exception ex)
                {
                    syncingWindowRules = true;
                    try { windowEnabled.Checked = AppSettings.Peek().WindowRulesEnabled; }
                    finally { syncingWindowRules = false; }
                    MessageBox.Show(this, ex.Message, "Window Rules", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            windowCard.Controls.Add(windowEnabled);
            var appName = new TextBox { Width = 145, PlaceholderText = "notepad" };
            NumericUpDown Numeric(int minimum, int maximum, int current, int width = 74) =>
                new() { Minimum = minimum, Maximum = maximum, Value = current, Width = width };
            var xPos = Numeric(-20000, 20000, 100);
            var yPos = Numeric(-20000, 20000, 100);
            var winWidth = Numeric(300, 10000, 960);
            var winHeight = Numeric(240, 10000, 640);
            var move = new CheckBox { Text = StudioText("Set bounds", "Θέση/μέγεθος"), AutoSize = true,
                ForeColor = UiTheme.TextPrimary, Checked = true };
            var topMost = new CheckBox { Text = "Always on top", AutoSize = true,
                ForeColor = UiTheme.TextPrimary };
            var windowForm = new FlowLayoutPanel { Width = 720, AutoSize = true, WrapContents = true };
            foreach (var part in new Control[] { appName, xPos, yPos, winWidth, winHeight, move, topMost })
                windowForm.Controls.Add(part);
            windowCard.Controls.Add(windowForm);
            var windowRulesList = new ListBox { Width = 700, Height = 110 };
            windowCard.Controls.Add(windowRulesList);
            void RefreshWindowRules()
            {
                windowRulesList.Items.Clear();
                foreach (var r in WindowRulesEngine.Read())
                    windowRulesList.Items.Add((r.Enabled ? "● " : "○ ") + r.Process + " · " +
                        (r.MoveAndResize ? $"{r.X},{r.Y} {r.Width}×{r.Height}" : "No move") +
                        (r.AlwaysOnTop ? " · Always on top" : ""));
            }
            try { RefreshWindowRules(); }
            catch (Exception ex) { windowRulesList.Items.Add("Error: " + ex.Message); }
            AddButtonGrid(windowCard,
                (StudioText("Add rule", "Προσθήκη κανόνα"), (_, _) =>
                {
                    try
                    {
                        var list = WindowRulesEngine.Read().ToList();
                        list.Add(new WindowRulesEngine.Rule
                        {
                            Process = appName.Text.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase),
                            Enabled = false, MoveAndResize = move.Checked,
                            X = (int)xPos.Value, Y = (int)yPos.Value, Width = (int)winWidth.Value,
                            Height = (int)winHeight.Value, AlwaysOnTop = topMost.Checked
                        });
                        WindowRulesEngine.Save(list); RefreshWindowRules();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Window Rules", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Enable / disable", "Ενεργοποίηση / απενεργοποίηση"), (_, _) =>
                {
                    if (windowRulesList.SelectedIndex < 0) return;
                    try
                    {
                        var list = WindowRulesEngine.Read().ToList();
                        list[windowRulesList.SelectedIndex].Enabled = !list[windowRulesList.SelectedIndex].Enabled;
                        WindowRulesEngine.Instance.Restore();
                        WindowRulesEngine.Save(list); RefreshWindowRules();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Window Rules", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Delete rule", "Διαγραφή κανόνα"), (_, _) =>
                {
                    if (windowRulesList.SelectedIndex < 0) return;
                    try
                    {
                        var list = WindowRulesEngine.Read().ToList();
                        list.RemoveAt(windowRulesList.SelectedIndex);
                        WindowRulesEngine.Instance.Restore();
                        WindowRulesEngine.Save(list); RefreshWindowRules();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Window Rules", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Restore window positions", "Επαναφορά θέσεων παραθύρων"), (_, _) =>
                    WindowRulesEngine.Instance.Restore()));
        }

        if (section == "automation")
        {
            var automationCard = AddCardSection(panel, StudioText("Automation Studio", "Στούντιο αυτοματισμών"));
            AddText(automationCard, StudioText(
                "Local schedules only. Rules are disabled by default and never execute shell commands, arbitrary scripts or downloaded code.",
                "Τοπικοί αυτοματισμοί με ασφαλείς ενέργειες. Αρχικά ανενεργοί, χωρίς αυθαίρετα scripts ή εντολές συστήματος."));
            var enabledToggle = new CheckBox { AutoSize = true, Margin = new Padding(8),
                Text = StudioText("Enable scheduled automations", "Ενεργοποίηση προγραμματισμένων αυτοματισμών"),
                Checked = AppSettings.Load().OpsisAutomationsEnabled, ForeColor = UiTheme.TextPrimary };
            enabledToggle.CheckedChanged += (_, _) =>
            {
                try { var s = AppSettings.Load(); s.OpsisAutomationsEnabled = enabledToggle.Checked; s.Save(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Automation Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            automationCard.Controls.Add(enabledToggle);
            var ruleName = new TextBox { Width = 160, PlaceholderText = StudioText("Rule name", "Όνομα κανόνα") };
            var trigger = new ComboBox { Width = 112, DropDownStyle = ComboBoxStyle.DropDownList };
            trigger.Items.AddRange(new object[] { "Startup", "DailyAt", "WeekdayAt", "WeekendAt", "SelectedDaysAt" }); trigger.SelectedIndex = 1;
            var time = new DateTimePicker { Width = 110, Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true };
            var days = new CheckedListBox { Width = 115, Height = 110, CheckOnClick = true,
                AccessibleName = StudioText("Selected days", "Επιλεγμένες ημέρες"), Visible = false };
            var dayNames = new[] { StudioText("Mon", "Δευ"), StudioText("Tue", "Τρι"), StudioText("Wed", "Τετ"),
                StudioText("Thu", "Πεμ"), StudioText("Fri", "Παρ"), StudioText("Sat", "Σαβ"), StudioText("Sun", "Κυρ") };
            foreach (var day in dayNames) days.Items.Add(day, true);
            int DaysMask() { int mask = 0; for (int i = 0; i < 7; i++) if (days.GetItemChecked(i)) mask |= 1 << i; return mask; }
            trigger.SelectedIndexChanged += (_, _) =>
            {
                time.Enabled = trigger.SelectedItem?.ToString() != "Startup";
                days.Visible = trigger.SelectedItem?.ToString() == "SelectedDaysAt";
            };
            var action = new ComboBox { Width = 150, DropDownStyle = ComboBoxStyle.DropDownList };
            action.Items.AddRange(new object[] { "Scene", "AppearancePreset", "ThemeMode", "HotCorners", "WorkspaceProfile" });
            action.SelectedIndex = 2;
            var target = new ComboBox { Width = 170, DropDownStyle = ComboBoxStyle.DropDownList };
            void RefreshTargets()
            {
                target.Items.Clear();
                var values = action.SelectedItem?.ToString() switch
                {
                    "Scene" => WeatherSceneComposer.List(),
                    "AppearancePreset" => AppearancePresets.List(),
                    "WorkspaceProfile" => WorkspaceProfileService.ListProfiles().Where(p => AutomationService.IsExactProfileName(p) &&
                        !p.Equals("Last Session", StringComparison.OrdinalIgnoreCase) && !p.StartsWith("__opsis", StringComparison.OrdinalIgnoreCase)).ToArray(),
                    "ThemeMode" => new[] { "Follow", "Light", "Dark" },
                    "HotCorners" => new[] { "Off", "On" },
                    _ => Array.Empty<string>()
                };
                foreach (var item in values) target.Items.Add(item);
                if (target.Items.Count > 0) target.SelectedIndex = 0;
            }
            action.SelectedIndexChanged += (_, _) => RefreshTargets();
            RefreshTargets();
            var ruleEditor = new FlowLayoutPanel { Width = 720, AutoSize = true, WrapContents = true };
            foreach (var control in new Control[] { ruleName, trigger, time, action, target, days })
                ruleEditor.Controls.Add(control);
            automationCard.Controls.Add(ruleEditor);
            var rulesBox = new ListBox { Width = 690, Height = 130 };
            automationCard.Controls.Add(rulesBox);
            var displayedRules = new List<OpsisAutomationStudio.Rule>();
            void RefreshRules(string? selectedId = null)
            {
                var configuration = OpsisAutomationStudio.Read();
                displayedRules.Clear();
                rulesBox.Items.Clear();
                foreach (var rule in configuration.Rules)
                {
                    displayedRules.Add(rule);
                    rulesBox.Items.Add((rule.Enabled ? "● " : "○ ") + rule.Name + "  |  " +
                        rule.Trigger + (rule.Trigger == "Startup" ? "" : " " + rule.Hour.ToString("00") + ":" + rule.Minute.ToString("00")) +
                        (rule.Trigger == "SelectedDaysAt" ? " [" + string.Join(",", dayNames.Where((_, i) => (rule.DaysMask & (1 << i)) != 0)) + "]" : "") +
                        "  → " + rule.Action + " / " + rule.Target);
                }
                if (selectedId != null)
                    rulesBox.SelectedIndex = displayedRules.FindIndex(r => r.Id == selectedId);
            }
            OpsisAutomationStudio.Rule CurrentRule(OpsisAutomationStudio.Configuration conf)
            {
                int index = rulesBox.SelectedIndex;
                if (index < 0 || index >= displayedRules.Count)
                    throw new InvalidOperationException("Select an automation rule.");
                var shown = displayedRules[index];
                var current = conf.Rules.SingleOrDefault(r => r.Id == shown.Id);
                if (current == null || System.Text.Json.JsonSerializer.Serialize(current) != System.Text.Json.JsonSerializer.Serialize(shown))
                    throw new InvalidOperationException("The selected rule changed. Refresh the list before editing.");
                return current;
            }
            rulesBox.SelectedIndexChanged += (_, _) =>
            {
                int index = rulesBox.SelectedIndex;
                if (index < 0 || index >= displayedRules.Count) return;
                var rule = displayedRules[index];
                ruleName.Text = rule.Name;
                trigger.SelectedItem = rule.Trigger;
                time.Value = DateTime.Today.AddHours(rule.Hour).AddMinutes(rule.Minute);
                for (int i = 0; i < 7; i++) days.SetItemChecked(i, (rule.DaysMask & (1 << i)) != 0);
                action.SelectedItem = rule.Action;
                RefreshTargets();
                target.SelectedIndex = target.Items.IndexOf(rule.Target);
            };
            try { RefreshRules(); }
            catch (Exception ex) { rulesBox.Items.Add("Error: " + ex.Message); }
            AddButtonGrid(automationCard,
                (StudioText("Add rule", "Προσθήκη κανόνα"), (_, _) =>
                {
                    try
                    {
                        var conf = OpsisAutomationStudio.Read();
                        conf.Rules.Add(new OpsisAutomationStudio.Rule
                        {
                            Name = ruleName.Text.Trim(), Enabled = false,
                            Trigger = trigger.SelectedItem?.ToString() ?? "DailyAt",
                            Hour = time.Value.Hour, Minute = time.Value.Minute,
                            DaysMask = trigger.SelectedItem?.ToString() == "SelectedDaysAt" ? DaysMask() : 127,
                            Action = action.SelectedItem?.ToString() ?? "ThemeMode",
                            Target = target.SelectedItem?.ToString() ?? ""
                        });
                        OpsisAutomationStudio.Save(conf); RefreshRules();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Automation Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Save changes", "Αποθήκευση αλλαγών"), (_, _) =>
                {
                    if (rulesBox.SelectedIndex < 0) return;
                    try
                    {
                        var conf = OpsisAutomationStudio.Read();
                        var rule = CurrentRule(conf);
                        if (target.SelectedItem == null)
                            throw new InvalidOperationException("Choose an available action target.");
                        if (rule.Enabled && MessageBox.Show(this, StudioText("Update this active rule?", "Ενημέρωση ενεργού κανόνα;"),
                            "Automation Studio", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                        rule.Name = ruleName.Text.Trim();
                        rule.Trigger = trigger.SelectedItem?.ToString() ?? "DailyAt";
                        rule.Hour = time.Value.Hour; rule.Minute = time.Value.Minute;
                        rule.DaysMask = rule.Trigger == "SelectedDaysAt" ? DaysMask() : 127;
                        rule.Action = action.SelectedItem?.ToString() ?? "ThemeMode";
                        rule.Target = target.SelectedItem.ToString()!;
                        OpsisAutomationStudio.Save(conf); RefreshRules(rule.Id);
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Automation Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Refresh rules", "Ανανέωση κανόνων"), (_, _) =>
                {
                    try { RefreshRules(); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Automation Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Enable / disable rule", "Ενεργοποίηση / απενεργοποίηση"), (_, _) =>
                {
                    if (rulesBox.SelectedIndex < 0) return;
                    try
                    {
                        var conf = OpsisAutomationStudio.Read();
                        var rule = CurrentRule(conf);
                        rule.Enabled = !rule.Enabled;
                        OpsisAutomationStudio.Save(conf); RefreshRules(rule.Id);
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Automation Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }),
                (StudioText("Remove rule", "Διαγραφή κανόνα"), (_, _) =>
                {
                    if (rulesBox.SelectedIndex < 0) return;
                    try
                    {
                        var conf = OpsisAutomationStudio.Read();
                        conf.Rules.Remove(CurrentRule(conf));
                        OpsisAutomationStudio.Save(conf); RefreshRules();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Automation Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }));
            AddButtonGrid(automationCard,
                (StudioText("Export rules JSON", "Εξαγωγή κανόνων JSON"), (_, _) =>
                {
                    using var picker = new SaveFileDialog { Filter = "Automation JSON (*.json)|*.json", FileName = "opsis-automations.json", OverwritePrompt = false };
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    try { OpsisAutomationStudio.ExportPortable(picker.FileName); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Automation Studio"); }
                }),
                (StudioText("Import disabled rules", "Εισαγωγή ανενεργών κανόνων"), (_, _) =>
                {
                    using var picker = new OpenFileDialog { Filter = "Automation JSON (*.json)|*.json", CheckFileExists = true };
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        var incoming = OpsisAutomationStudio.ReadPortable(picker.FileName);
                        using var review = new Form { Text = StudioText("Review automation import", "Έλεγχος εισαγωγής αυτοματισμών"),
                            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(620, 350) };
                        var text = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false };
                        text.Text = string.Join(Environment.NewLine, incoming.Rules.Select(r => r.Name + " | " + r.Trigger + " " +
                            r.Hour.ToString("00") + ":" + r.Minute.ToString("00") + " | " + r.Action + " → " + r.Target));
                        var accept = new Button { Dock = DockStyle.Bottom, Height = 40, DialogResult = DialogResult.OK,
                            Text = StudioText("Import as disabled — no execution", "Εισαγωγή ανενεργών — χωρίς εκτέλεση") };
                        review.Controls.Add(text); review.Controls.Add(accept);
                        if (review.ShowDialog(this) != DialogResult.OK) return;
                        OpsisAutomationStudio.ImportDisabled(incoming); RefreshRules();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Automation Studio"); }
                }));
        }


    }
}
