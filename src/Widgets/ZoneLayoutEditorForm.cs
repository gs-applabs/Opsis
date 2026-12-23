using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.UI;

namespace MotionDesk.Widgets
{
    // Κλώνος του πραγματικού PowerToys FancyZones Editor: επιλογή οθόνης (αν υπάρχουν πολλές) +
    // gallery από templates (No layout/Focus/Columns/Rows/Grid/Priority Grid) με μίνι
    // προεπισκόπιση ζωνών σε κάθε κάρτα, όπως ζητήθηκε ρητά μετά από screenshots.
    public sealed class ZoneLayoutEditorForm : Form
    {
        // Templates που έχουν ρυθμιζόμενο πλήθος στηλών/σειρών — ζητήθηκε ρητά: δεν υπήρχε τρόπος
        // να διαλέξεις π.χ. 2 στήλες/σειρές αντί για το hardcoded 3, ούτε κάποιο "Custom".
        private static readonly string[] Templates = { "No layout", "Focus", "Columns", "Rows", "Grid", "Priority Grid", "Code & Docs", "Custom" };

        private Screen _selectedScreen;
        private string _selectedTemplate;
        private int _cols = 3;
        private int _rows = 2;
        // Imported layouts are preview-only until the user explicitly clicks Apply.
        private ZoneLayoutData? _importedLayout;
        private readonly FlowLayoutPanel _cardGrid;
        private readonly ZonePreviewPanel _bigPreview;
        private readonly Label _colsLabel;
        private readonly Label _rowsLabel;
        private readonly NumericUpDown _colsStepper;
        private readonly NumericUpDown _rowsStepper;

        public ZoneLayoutEditorForm(Screen? initialScreen = null)
        {
            Flicker.Attach(this);
            Icon = MotionDesk.UI.AppWindowIcon.Value;
            _selectedScreen = initialScreen ?? Screen.PrimaryScreen ?? Screen.AllScreens[0];
            _selectedTemplate = ZoneLayoutStore.GetLayout(_selectedScreen.DeviceName).Template;
            LoadStepperValuesFromLayout();
            // The stored geometry is authoritative until the user deliberately edits it.
            _importedLayout = ZoneLayoutStore.GetLayout(_selectedScreen.DeviceName);

            Text = LocalizationManager.T("DeskZones.EditorTitle");
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(920, 610);
            MinimumSize = new Size(760, 510);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = UiTheme.Background;
            ForeColor = UiTheme.TextPrimary;
            HandleCreated += (_, _) => GlassBlur.ApplyWindowDropShadow(Handle);
            KeyPreview = true;
            KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.F1) return;
                e.Handled = true;
                MessageBox.Show(this,
                    MainWindow.StudioText("Choose a template with Tab and Enter, adjust columns and rows, then Apply. Import previews a JSON layout without changing the desktop until Apply. Export saves only zones, never private monitor names.",
                        "Επίλεξε διάταξη με Tab και Enter, ρύθμισε στήλες/σειρές και πάτησε Εφαρμογή. Η εισαγωγή JSON προεπισκοπείται χωρίς να μεταβάλει την επιφάνεια εργασίας μέχρι την εφαρμογή. Η εξαγωγή δεν περιέχει ονόματα οθονών."),
                    "Opsis · DeskZones", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Padding = new Padding(20) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            // ---- Screen selector (αν υπάρχουν >1 οθόνες) ----
            if (Screen.AllScreens.Length > 1)
            {
                var screenRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 10) };
                foreach (var screen in Screen.AllScreens)
                {
                    var tile = new ScreenTile(screen, screen.DeviceName == _selectedScreen.DeviceName);
                    tile.Click += (_, _) =>
                    {
                        _importedLayout = null;
                        _selectedScreen = screen;
                        _selectedTemplate = ZoneLayoutStore.GetLayout(screen.DeviceName).Template;
                        LoadStepperValuesFromLayout();
                        if (_colsStepper != null) _colsStepper.Value = _cols;
                        if (_rowsStepper != null) _rowsStepper.Value = _rows;
                        // ValueChanged may clear the preview during programmatic initialization.
                        _importedLayout = ZoneLayoutStore.GetLayout(screen.DeviceName);
                        foreach (Control c in screenRow.Controls) if (c is ScreenTile t) t.SetSelected(t == tile);
                        RefreshBigPreview();
                        RefreshCardSelection();
                        RefreshStepperVisibility();
                    };
                    screenRow.Controls.Add(tile);
                }
                root.Controls.Add(screenRow, 0, 0);
            }
            else
            {
                root.Controls.Add(new Label { AutoSize = true, Text = LocalizationManager.T("DeskZones.EditorSingleScreen"), ForeColor = UiTheme.TextMuted, Font = UiTheme.FontBody }, 0, 0);
            }

            // ---- Μεγάλη προεπισκόπιση της τρέχουσας επιλογής ----
            _bigPreview = new ZonePreviewPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10),
                TabStop = true, AccessibleName = "Zone preview · use arrow keys to inspect zones" };
            _bigPreview.PreviewKeyDown += (_, e) => { if (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down) e.IsInputKey = true; };
            _bigPreview.KeyDown += (_, e) =>
            {
                int count = BuildSelected().Zones.Count;
                if (count == 0) return;
                if (e.KeyCode is Keys.Left or Keys.Up) _bigPreview.SelectedZone = (_bigPreview.SelectedZone < 0 ? count - 1 : (_bigPreview.SelectedZone + count - 1) % count);
                else if (e.KeyCode is Keys.Right or Keys.Down) _bigPreview.SelectedZone = (_bigPreview.SelectedZone + 1) % count;
                else if (e.KeyCode == Keys.Home) _bigPreview.SelectedZone = 0;
                else if (e.KeyCode == Keys.End) _bigPreview.SelectedZone = count - 1;
                else return;
                e.Handled = e.SuppressKeyPress = true;
            };
            root.Controls.Add(_bigPreview, 0, 1);

            // ---- Ρυθμιζόμενο πλήθος στηλών/σειρών — μόνο για Columns/Rows/Grid/Custom ----
            var stepperRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
            _colsLabel = new Label { Text = LocalizationManager.T("DeskZones.EditorColumns") + ":", AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(0, 6, 6, 0) };
            _colsStepper = new NumericUpDown { Minimum = 1, Maximum = 6, Value = _cols, Width = 56 };
            _colsStepper.ValueChanged += (_, _) => { _cols = (int)_colsStepper.Value; _importedLayout = null; RefreshBigPreview(); };
            _rowsLabel = new Label { Text = LocalizationManager.T("DeskZones.EditorRows") + ":", AutoSize = true, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody, Padding = new Padding(16, 6, 6, 0) };
            _rowsStepper = new NumericUpDown { Minimum = 1, Maximum = 4, Value = _rows, Width = 56 };
            _rowsStepper.ValueChanged += (_, _) => { _rows = (int)_rowsStepper.Value; _importedLayout = null; RefreshBigPreview(); };
            stepperRow.Controls.Add(_colsLabel);
            stepperRow.Controls.Add(_colsStepper);
            stepperRow.Controls.Add(_rowsLabel);
            stepperRow.Controls.Add(_rowsStepper);
            root.Controls.Add(stepperRow, 0, 2);

            // ---- Template gallery ----
            _cardGrid = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true, FlowDirection = FlowDirection.LeftToRight };
            GlassBlur.ApplyScrollbarTheme(_cardGrid, UiTheme.Background.GetBrightness() < 0.5f);
            int templateTabOrder = 20;
            foreach (var t in Templates)
            {
                var card = new TemplateCard(t, t == _selectedTemplate) { TabIndex = templateTabOrder++ };
                card.Click += (_, _) =>
                {
                    _importedLayout = null;
                    _selectedTemplate = t;
                    RefreshCardSelection();
                    RefreshBigPreview();
                    RefreshStepperVisibility();
                };
                _cardGrid.Controls.Add(card);
            }
            root.Controls.Add(_cardGrid, 1, 1);
            root.SetRowSpan(_cardGrid, 2);

            // ---- Κουμπιά ----
            var buttonRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, FlowDirection = FlowDirection.RightToLeft };
            var applyBtn = new PillButton { Text = LocalizationManager.T("DeskZones.EditorApply"), Width = 140, Height = 34, BackColor = UiTheme.AccentCyan, ForeColor = Color.Black };
            applyBtn.Click += (_, _) =>
            {
                ZoneLayoutStore.SetLayout(_selectedScreen.DeviceName, BuildSelected());
                DialogResult = DialogResult.OK;
                Close();
            };
            var cancelBtn = new PillButton { Text = LocalizationManager.T("Common.Close"), Width = 110, Height = 34, BackColor = UiTheme.SurfaceHover, ForeColor = UiTheme.TextPrimary };
            cancelBtn.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            buttonRow.Controls.Add(applyBtn);
            buttonRow.Controls.Add(cancelBtn);

            // Roadmap #47: explicit JSON export / preview import, never silently
            // applies imported window positions to the user's live desktop.
            var exportBtn = new PillButton
            {
                Text = MainWindow.StudioText("Export JSON…", "Εξαγωγή JSON…"),
                Width = 138, Height = 34, BackColor = UiTheme.SurfaceHover, ForeColor = UiTheme.TextPrimary,
                AccessibleName = MainWindow.StudioText("Export zone layout", "Εξαγωγή διάταξης ζωνών")
            };
            exportBtn.Click += (_, _) =>
            {
                using var save = new SaveFileDialog
                {
                    Filter = "JSON (*.json)|*.json", DefaultExt = "json", AddExtension = true,
                    FileName = "opsis-deskzones.json"
                };
                if (save.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(save.FileName, ZoneLayoutStore.ExportLayoutJson(BuildSelected())); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                { MessageBox.Show(this, ex.Message, "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            var importBtn = new PillButton
            {
                Text = MainWindow.StudioText("Import JSON…", "Εισαγωγή JSON…"),
                Width = 138, Height = 34, BackColor = UiTheme.SurfaceHover, ForeColor = UiTheme.TextPrimary,
                AccessibleName = MainWindow.StudioText("Preview imported zone layout", "Προεπισκόπηση εισαγόμενης διάταξης ζωνών")
            };
            importBtn.Click += (_, _) =>
            {
                using var open = new OpenFileDialog { Filter = "JSON (*.json)|*.json", CheckFileExists = true };
                if (open.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var info = new FileInfo(open.FileName);
                    if (info.Length > 65536) throw new InvalidDataException("Layout file exceeds 64 KiB.");
                    if (!ZoneLayoutStore.TryImportLayoutJson(File.ReadAllText(open.FileName), out var imported, out var problem))
                        throw new InvalidDataException(problem);
                    _selectedTemplate = imported.Template;
                    _importedLayout = imported;
                    RefreshCardSelection(); RefreshBigPreview(); RefreshStepperVisibility();
                    MessageBox.Show(this,
                        MainWindow.StudioText("Imported layout is shown in the preview. Click Apply to use it on this monitor, or select another template to discard it.",
                            "Η εισαγόμενη διάταξη εμφανίζεται στην προεπισκόπηση. Πάτησε Εφαρμογή για αυτή την οθόνη ή επίλεξε άλλο πρότυπο για ακύρωση."),
                        "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
                { MessageBox.Show(this, ex.Message, "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            buttonRow.Controls.Add(exportBtn);
            buttonRow.Controls.Add(importBtn);
            var copyMonitor = new PillButton
            {
                Text = MainWindow.StudioText("Copy monitor layout…", "Αντιγραφή διάταξης οθόνης…"),
                Width = 178, Height = 34, BackColor = UiTheme.SurfaceHover, ForeColor = UiTheme.TextPrimary,
                Enabled = Screen.AllScreens.Length > 1
            };
            copyMonitor.Click += (_, _) =>
            {
                var sources = Screen.AllScreens.Where(screen => screen.DeviceName != _selectedScreen.DeviceName).ToArray();
                if (sources.Length == 0) return;
                using var picker = new Form { Text = copyMonitor.Text, StartPosition = FormStartPosition.CenterParent,
                    ClientSize = new Size(420, 200), BackColor = UiTheme.Background, ForeColor = UiTheme.TextPrimary };
                var list = new ListBox { Dock = DockStyle.Fill };
                foreach (var source in sources)
                    list.Items.Add(source.DeviceName + " · " + source.Bounds.Width + "×" + source.Bounds.Height);
                var use = new Button { Dock = DockStyle.Bottom, Text = MainWindow.StudioText("Preview only", "Μόνο προεπισκόπηση"),
                    DialogResult = DialogResult.OK, Height = 36 };
                picker.Controls.Add(list); picker.Controls.Add(use); picker.AcceptButton = use;
                list.SelectedIndex = 0;
                if (picker.ShowDialog(this) != DialogResult.OK || list.SelectedIndex < 0) return;
                try
                {
                    var source = ZoneLayoutStore.GetLayout(sources[list.SelectedIndex].DeviceName);
                    // Round-trip through the same validated portable geometry contract.
                    if (!ZoneLayoutStore.TryImportLayoutJson(ZoneLayoutStore.ExportLayoutJson(source), out var copied, out var error))
                        throw new InvalidDataException(error);
                    _selectedTemplate = copied.Template;
                    _importedLayout = copied;
                    RefreshCardSelection(); RefreshBigPreview(); RefreshStepperVisibility();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
                { MessageBox.Show(this, ex.Message, "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            buttonRow.Controls.Add(copyMonitor);
            var applyMonitors=new PillButton { Text=MainWindow.StudioText("Apply to monitors…","Εφαρμογή σε οθόνες…"),
                Width=180,Height=34,BackColor=UiTheme.SurfaceHover,ForeColor=UiTheme.TextPrimary };
            applyMonitors.Click+=(_,_) =>
            {
                try
                {
                    var layout=BuildSelected();
                    var targets=Screen.AllScreens.Select(x=>(Device:x.DeviceName,Width:x.Bounds.Width,Height:x.Bounds.Height)).ToArray();
                    using var review=new Form { Text=applyMonitors.Text,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(500,340),BackColor=UiTheme.Background,ForeColor=UiTheme.TextPrimary };
                    var list=new CheckedListBox { Dock=DockStyle.Fill,CheckOnClick=true };
                    foreach(var target in targets)list.Items.Add($"{target.Device} · {target.Width}×{target.Height}",target.Device==_selectedScreen.DeviceName);
                    var info=new Label { Dock=DockStyle.Top,Height=55,Text=MainWindow.StudioText("Apply the current preview to checked monitors. Existing windows are not moved.","Εφαρμογή της προεπισκόπησης στις επιλεγμένες οθόνες. Δεν μετακινούνται παράθυρα.") };
                    var apply=new Button { Dock=DockStyle.Bottom,Height=36,Text=MainWindow.StudioText("Apply checked","Εφαρμογή επιλογής"),DialogResult=DialogResult.OK };
                    review.Controls.Add(list);review.Controls.Add(info);review.Controls.Add(apply);review.AcceptButton=apply;
                    if(review.ShowDialog(this)!=DialogResult.OK)return;
                    var selected=list.CheckedIndices.Cast<int>().Select(i=>targets[i]).ToArray();
                    if(selected.Length==0)return;
                    ZoneLayoutStore.ApplyReviewedMonitorLayouts(layout,selected);
                    DialogResult=DialogResult.OK;Close();
                }
                catch(Exception ex){MessageBox.Show(this,ex.Message,"Opsis",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            };
            buttonRow.Controls.Add(applyMonitors);
            var libraryButton = new PillButton
            {
                Text = MainWindow.StudioText("Layout library…", "Βιβλιοθήκη διατάξεων…"),
                Width = 170, Height = 34, BackColor = UiTheme.SurfaceHover, ForeColor = UiTheme.TextPrimary
            };
            libraryButton.Click += (_, _) =>
            {
                using var dialog = new Form { Text = libraryButton.Text, ClientSize = new Size(540, 330),
                    StartPosition = FormStartPosition.CenterParent, BackColor = UiTheme.Background, ForeColor = UiTheme.TextPrimary };
                var names = new ListBox { Dock = DockStyle.Fill };
                var name = new TextBox { Dock = DockStyle.Top, MaxLength = 60,
                    PlaceholderText = MainWindow.StudioText("Preset name", "Όνομα διάταξης") };
                var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 75, WrapContents = true };
                void Reload(string? select = null)
                {
                    names.Items.Clear(); names.Items.AddRange(ZoneLayoutStore.ListNamed().Cast<object>().ToArray());
                    if (select != null) names.SelectedItem = select;
                }
                void ActionButton(string caption, Action action)
                {
                    var button = new Button { Text = caption, AutoSize = true };
                    button.Click += (_, _) => { try { action(); } catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Opsis"); } };
                    row.Controls.Add(button);
                }
                names.SelectedIndexChanged += (_, _) => { if (names.SelectedItem is string selected) name.Text = selected; };
                ActionButton(MainWindow.StudioText("Save current preview", "Αποθήκευση προεπισκόπησης"), () =>
                {
                    string requested = name.Text.Trim();
                    bool exists = ZoneLayoutStore.ListNamed().Contains(requested, StringComparer.OrdinalIgnoreCase);
                    if (exists && MessageBox.Show(dialog, requested + "?", "Opsis", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    ZoneLayoutStore.SaveNamed(requested, BuildSelected(), exists); Reload(requested);
                });
                ActionButton(MainWindow.StudioText("Load preview", "Φόρτωση προεπισκόπησης"), () =>
                {
                    if (names.SelectedItem is not string selected) return;
                    var preset = ZoneLayoutStore.ReadNamed(selected);
                    _selectedTemplate = preset.Template; _importedLayout = preset;
                    RefreshCardSelection(); RefreshBigPreview(); RefreshStepperVisibility();
                    dialog.Close();
                });
                ActionButton(MainWindow.StudioText("Delete preset", "Διαγραφή διάταξης"), () =>
                {
                    if (names.SelectedItem is not string selected ||
                        MessageBox.Show(dialog, selected + "?", "Opsis", MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    ZoneLayoutStore.DeleteNamed(selected); Reload();
                });
                dialog.Controls.Add(names); dialog.Controls.Add(name); dialog.Controls.Add(row);
                try { Reload(); dialog.ShowDialog(this); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis"); }
            };
            buttonRow.Controls.Add(libraryButton);
            var borderButton = new PillButton { Text = MainWindow.StudioText("Move shared border…", "Μετακίνηση κοινού ορίου…"),
                Width = 172, Height = 34, BackColor = UiTheme.SurfaceHover, ForeColor = UiTheme.TextPrimary };
            borderButton.Click += (_, _) =>
            {
                using var dlg = new Form { Text = borderButton.Text, Size = new Size(430, 205), StartPosition = FormStartPosition.CenterParent };
                var a = new NumericUpDown { Minimum = 1, Maximum = 48, Width = 55, Value = 1 };
                var b = new NumericUpDown { Minimum = 1, Maximum = 48, Width = 55, Value = 2 };
                var delta = new NumericUpDown { Minimum = -30, Maximum = 30, Value = 5, Width = 80 };
                var row = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true };
                row.Controls.Add(new Label { Text = "Zone A", AutoSize = true }); row.Controls.Add(a);
                row.Controls.Add(new Label { Text = "Zone B", AutoSize = true }); row.Controls.Add(b);
                row.Controls.Add(new Label { Text = "Δ border (%)", AutoSize = true }); row.Controls.Add(delta);
                var applyBorder = new Button { Text = MainWindow.StudioText("Preview border", "Προεπισκόπηση ορίου"), AutoSize = true };
                applyBorder.Click += (_, _) =>
                {
                    if (!ZoneLayoutStore.TryResizeSharedBorder(BuildSelected(), (int)a.Value-1, (int)b.Value-1,
                        (double)delta.Value/100, out var resized))
                    { MessageBox.Show(dlg, MainWindow.StudioText("The zones must share a complete border.",
                        "Οι ζώνες πρέπει να έχουν κοινό πλήρες όριο.")); return; }
                    _importedLayout = resized; _selectedTemplate = "Custom";
                    RefreshBigPreview(); RefreshCardSelection(); dlg.Close();
                };
                row.Controls.Add(applyBorder); dlg.Controls.Add(row); dlg.ShowDialog(this);
            };
            buttonRow.Controls.Add(borderButton);
            var spanButton = new PillButton { Text = MainWindow.StudioText("Temporary window span…", "Προσωρινή επέκταση…"),
                Width = 185, Height = 34, BackColor = UiTheme.SurfaceHover, ForeColor = UiTheme.TextPrimary };
            spanButton.Click += (_, _) =>
            {
                // Span only a user-selected window and two explicitly chosen zones.
                var candidates = WinApi.EnumerateAppWindows().Where(x =>
                    Screen.FromHandle(x.Handle).DeviceName == _selectedScreen.DeviceName &&
                    !string.Equals(x.ExePath, Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)).ToArray();
                if (candidates.Length == 0) { MessageBox.Show(this, "No eligible windows."); return; }
                using var dialog = new Form { Text = spanButton.Text, Size = new Size(560, 230), StartPosition = FormStartPosition.CenterParent };
                var windows = new ComboBox { Width = 510, DropDownStyle = ComboBoxStyle.DropDownList };
                windows.Items.AddRange(candidates.Select(x => x.Title).ToArray()); windows.SelectedIndex = 0;
                var a = new NumericUpDown { Minimum=1,Maximum=48,Value=1,Width=60 };
                var b = new NumericUpDown { Minimum=1,Maximum=48,Value=2,Width=60 };
                var row = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true };
                row.Controls.Add(windows); row.Controls.Add(a); row.Controls.Add(b);
                var use = new Button { Text = MainWindow.StudioText("Expand once", "Επέκταση"), AutoSize = true };
                use.Click += (_, _) =>
                {
                    if (!AutoTileService.TrySpanWindow(candidates[windows.SelectedIndex].Handle,_selectedScreen,
                        BuildSelected(),(int)a.Value-1,(int)b.Value-1))
                        MessageBox.Show(dialog, MainWindow.StudioText("The selected zones or window are not eligible.",
                            "Οι επιλεγμένες ζώνες ή το παράθυρο δεν επιτρέπουν επέκταση."));
                    else dialog.Close();
                };
                row.Controls.Add(use);
                var restore = new Button { Text = MainWindow.StudioText("Restore", "Επαναφορά"), AutoSize = true };
                restore.Click += (_, _) => AutoTileService.RestoreSpan(candidates[windows.SelectedIndex].Handle);
                row.Controls.Add(restore); dialog.Controls.Add(row); dialog.ShowDialog(this);
            };
            buttonRow.Controls.Add(spanButton);
            root.Controls.Add(buttonRow, 0, 3);
            root.SetColumnSpan(buttonRow, 2);

            AcceptButton = applyBtn;
            CancelButton = cancelBtn;

            RefreshStepperVisibility();
            RefreshBigPreview();
        }

        private void RefreshCardSelection()
        {
            foreach (Control c in _cardGrid.Controls)
                if (c is TemplateCard card) card.SetSelected(card.Template == _selectedTemplate);
        }

        // ΔΙΟΡΘΩΣΗ πραγματικού bug (ζητήθηκε ρητά): "επέλεξα δύο σειρές, μου δείχνει τρεις
        // στήλες" — το "Rows" preset ήταν ΚΛΕΙΔΩΜΕΝΟ σε σταθερό πλήθος (χωρίς stepper), οπότε ο
        // μόνος τρόπος να αλλάξει ο χρήστης το πλήθος σειρών ήταν να περάσει σε "Custom" — αλλά
        // το "Custom" εφαρμόζει ΠΑΝΤΑ πλήρες πλέγμα (στήλες ΚΑΙ σειρές μαζί, ίδιος κώδικας με το
        // "Grid"), οπότε αλλάζοντας μόνο το stepper σειρών εμφανιζόταν αναπάντεχα ΚΑΙ η
        // προεπιλεγμένη στήλωση (3 στήλες) μαζί με τις 2 σειρές — αυτό έβλεπε ο χρήστης ως
        // "3 στήλες" αντί για τις 2 σειρές που περίμενε. Τώρα το κάθε preset δείχνει ΜΟΝΟ το
        // δικό του σχετικό stepper (Columns->στήλες, Rows->σειρές, Grid/Custom->και τα δύο) και
        // BuildSelected() περνάει πάντα τις τρέχουσες τιμές — το "Rows" με 2 σειρές είναι πλέον
        // πραγματικά 2 πλήρους-πλάτους σειρές, όχι πλέγμα.
        private void RefreshStepperVisibility()
        {
            bool showCols = _selectedTemplate is "Columns" or "Grid" or "Custom";
            bool showRows = _selectedTemplate is "Rows" or "Grid" or "Custom";
            _colsLabel.Visible = _colsStepper.Visible = showCols;
            _rowsLabel.Visible = _rowsStepper.Visible = showRows;
        }

        // Οι τιμές στηλών/σειρών δεν αποθηκεύονται ξεχωριστά — πριν, κάθε άνοιγμα του editor τις επανέφερε στο
        // 3×2 και ένα "Εφαρμογή" πάνω σε υπάρχον Custom/Grid layout το άλλαζε σιωπηλά. Τις συμπεραίνουμε από
        // το αποθηκευμένο layout (πλήθος διακριτών X/Y θέσεων των ζωνών).
        private void LoadStepperValuesFromLayout()
        {
            var layout = ZoneLayoutStore.GetLayout(_selectedScreen.DeviceName);
            if (layout.Zones.Count == 0) return;
            int distinctX = layout.Zones.Select(z => Math.Round(z.X, 3)).Distinct().Count();
            int distinctY = layout.Zones.Select(z => Math.Round(z.Y, 3)).Distinct().Count();
            switch (layout.Template)
            {
                case "Columns": _cols = Math.Clamp(layout.Zones.Count, 1, 6); break;
                case "Rows": _rows = Math.Clamp(layout.Zones.Count, 1, 4); break;
                case "Grid":
                case "Custom": _cols = Math.Clamp(distinctX, 1, 6); _rows = Math.Clamp(distinctY, 1, 4); break;
            }
        }

        private ZoneLayoutData BuildSelected() => _importedLayout ?? (_selectedTemplate is "Columns" or "Rows" or "Grid" or "Custom"
            ? ZoneLayoutStore.BuildTemplate(_selectedTemplate, _cols, _rows)
            : ZoneLayoutStore.BuildTemplate(_selectedTemplate));

        private void RefreshBigPreview() => _bigPreview.SetLayout(BuildSelected());

        // Μικρή "pill" κάρτα οθόνης (π.χ. "1  1920×1080") — μιμείται το πραγματικό FancyZones Editor.
        private sealed class ScreenTile : Panel
        {
            private readonly Screen _screen;
            private bool _selected;
            public ScreenTile(Screen screen, bool selected)
            {
                _screen = screen; _selected = selected;
                Size = new Size(140, 60);
                Margin = new Padding(0, 0, 10, 0);
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }
            public void SetSelected(bool s) { _selected = s; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = UiTheme.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 8);
                using var fill = new SolidBrush(_selected ? UiTheme.AccentSoft : UiTheme.Surface);
                using var border = new Pen(_selected ? UiTheme.AccentCyan : UiTheme.Border, _selected ? 2f : 1f);
                g.FillPath(fill, path); g.DrawPath(border, path);
                using var font = new Font("Segoe UI", 9f);
                using var brush = new SolidBrush(_selected ? UiTheme.AccentCyan : UiTheme.TextSecondary);
                var text = $"{_screen.Bounds.Width}×{_screen.Bounds.Height}" + (_screen.Primary ? "\n(primary)" : "");
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(text, font, brush, new RectangleF(0, 0, Width, Height), sf);
            }
        }

        // Κάρτα template με μίνι owner-draw προεπισκόπιση ζωνών — ίδια ιδέα με τις μικρές
        // εικόνες προεπισκόπησης στο πραγματικό FancyZones Editor (No layout/Focus/Columns/...).
        private sealed class TemplateCard : Panel
        {
            public string Template { get; }
            private bool _selected;
            private readonly ZonePreviewPanel _mini;
            private readonly Label _label;

            public TemplateCard(string template, bool selected)
            {
                Template = template; _selected = selected;
                // Bug fix: με 150x110 και μονογράμμιο label (Height=22), μεγαλύτερα ονόματα
                // (π.χ. "Πλέγμα Προτεραιότητας") έκαναν word-wrap σε 2 γραμμές αλλά η 2η γραμμή
                // έκοβε αόρατη έξω από το ύψος του label. Φαρδύτερη κάρτα + ψηλότερο, δίγραμμο
                // label διορθώνει και τα δύο.
                Size = new Size(176, 122);
                Margin = new Padding(6);
                Cursor = Cursors.Hand;
                BackColor = Color.Transparent;
                AccessibleRole = AccessibleRole.RadioButton;
                AccessibleName = template == "Code & Docs" ? MainWindow.StudioText("Code and documentation layout", "Διάταξη κώδικα και τεκμηρίωσης") : template;
                TabStop = true;
                SetStyle(ControlStyles.Selectable, true);
                KeyDown += (_, e) =>
                {
                    if (e.KeyCode is not (Keys.Space or Keys.Enter)) return;
                    e.SuppressKeyPress = true;
                    OnClick(EventArgs.Empty);
                };
                GotFocus += (_, _) => Invalidate();
                LostFocus += (_, _) => Invalidate();
                MouseDown += (_, _) => Focus();

                _mini = new ZonePreviewPanel { Location = new Point(8, 8), Size = new Size(160, 76), Enabled = false };
                _mini.SetLayout(ZoneLayoutStore.BuildTemplate(template));
                Controls.Add(_mini);

                _label = new Label { Text = template == "Code & Docs"
                    ? MainWindow.StudioText("Code & documentation", "Κώδικας & τεκμηρίωση")
                    : LocalizationManager.T("DeskZones.Template." + template.Replace(" ", "")), AutoSize = false, Size = new Size(176, 34), Location = new Point(0, 86), TextAlign = ContentAlignment.MiddleCenter, ForeColor = UiTheme.TextSecondary, Font = UiTheme.FontBody };
                Controls.Add(_label);

                // ΚΡΙΣΙΜΟ bug fix: "this" ΔΕΝ πρέπει να είναι σε αυτή τη λίστα — το card παίρνει
                // ήδη πραγματικά Click events από τα Windows όταν κλικαριστεί απευθείας (π.χ. στο
                // περιθώριο γύρω από τα _mini/_label). Το να κάνεις this.Click += (_,_) =>
                // OnClick(...) είναι ΑΠΕΙΡΗ ΑΝΑΔΡΟΜΗ: το OnClick() είναι ακριβώς η μέθοδος που
                // ΠΥΡΟΔΟΤΕΙ το ίδιο το Click event, άρα ο handler καλούσε συνεχώς τον εαυτό του —
                // StackOverflowException, μη-πιάσιμο από .NET, τερματίζει αμέσως όλη τη
                // διεργασία χωρίς κανένα exception log (αυτό ήταν το "η εφαρμογή έκλεινε σιωπηλά
                // όταν πατούσα οποιαδήποτε κάρτα template" — επιβεβαιώθηκε με προσωρινό debug
                // log: ο handler δεν πρόλαβε καν να γράψει το πρώτο του μήνυμα). Μόνο τα ΠΑΙΔΙΑ
                // (_mini/_label) χρειάζονται αυτή τη χειροκίνητη προώθηση, αφού αλλιώς θα
                // "κατάπιναν" το κλικ χωρίς να φτάσει ποτέ στο ίδιο το card.
                foreach (Control c in new Control[] { _mini, _label })
                {
                    c.Click += (_, _) => OnClick(EventArgs.Empty);
                    c.Cursor = Cursors.Hand;
                }
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }

            public void SetSelected(bool s) { _selected = s; _label.ForeColor = s ? UiTheme.AccentCyan : UiTheme.TextSecondary; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = UiTheme.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 10);
                using var fill = new SolidBrush(_selected ? UiTheme.AccentSoft : UiTheme.Surface);
                using var border = new Pen(_selected || Focused ? UiTheme.AccentCyan : UiTheme.Border, _selected || Focused ? 2.5f : 1f);
                g.FillPath(fill, path); g.DrawPath(border, path);
                if (Focused) ControlPaint.DrawFocusRectangle(g, new Rectangle(4, 4, Width - 8, Height - 8));
            }
        }

    }

    // Draw-only panel: ζωγραφίζει ένα ZoneLayoutData μέσα στα δικά του όρια — reused στη μεγάλη
    // προεπισκόπιση του editor, στις μίνι κάρτες template, ΚΑΙ στη σελίδα DeskZones.
    public sealed class ZonePreviewPanel : Panel
    {
        private ZoneLayoutData _layout = new();
        private int _selectedZone = -1;
        public int SelectedZone
        {
            get => _selectedZone;
            set { _selectedZone = _layout.Zones.Count == 0 ? -1 : Math.Clamp(value, 0, _layout.Zones.Count - 1); Invalidate(); }
        }
        public ZonePreviewPanel() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); BackColor = Color.Transparent; }
        public void SetLayout(ZoneLayoutData layout) { _layout = layout; _selectedZone = -1; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            DrawLayout(e.Graphics, ClientRectangle, _layout, _selectedZone);
        }

        // Shared drawing path for the real editor, template cards, workspace
        // review and the read-only module preview. Use the same edge rounding
        // as the snap engine rather than rounding zone widths independently.
        internal static Rectangle PreviewBounds(ZoneRect zone, Rectangle area)
            => Rectangle.Intersect(area, zone.ToAbsolute(area));

        internal static void DrawLayout(Graphics g, Rectangle area, ZoneLayoutData layout, int selectedZone = -1)
        {
            if (area.Width < 10 || area.Height < 10) return;
            var state = g.Save();
            try
            {
                g.SetClip(area, CombineMode.Intersect);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool hc = SystemInformation.HighContrast;
                var surface = hc ? SystemColors.Window : UiTheme.Background;
                var accent = hc ? SystemColors.Highlight : UiTheme.AccentCyan;
                var text = hc ? SystemColors.WindowText : UiTheme.TextPrimary;
                using var bg = new SolidBrush(surface);
                using var bgPath = UiTheme.RoundedPath(area, 6);
                g.FillPath(bg, bgPath);
                var inner = Rectangle.Inflate(area, -2, -2);
                for (int n = 0; n < layout.Zones.Count; n++)
                {
                    var rect = PreviewBounds(layout.Zones[n], inner);
                    if (rect.Width <= 2 || rect.Height <= 2) continue;
                    bool chosen = n == selectedZone;
                    using var fill = new SolidBrush(hc ? (chosen ? SystemColors.Highlight : SystemColors.Window) : Color.FromArgb(chosen ? 145 : 70, accent));
                    using var border = new Pen(chosen ? (hc ? SystemColors.WindowText : Color.White) : accent, chosen ? 2f : 1.4f);
                    using var path = UiTheme.RoundedPath(rect, Math.Min(4, Math.Min(rect.Width, rect.Height) / 2));
                    g.FillPath(fill, path);
                    g.DrawPath(border, path);
                    if (rect.Width >= 32 && rect.Height >= 26)
                        TextRenderer.DrawText(g, (n + 1).ToString(), UiTheme.FontBody, rect,
                            hc && chosen ? SystemColors.HighlightText : text,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
                if (layout.Zones.Count == 0)
                {
                    var outline = Rectangle.Inflate(area, -4, -4);
                    using var mutedPen = new Pen(hc ? SystemColors.WindowText : UiTheme.Border, 1.4f) { DashStyle = DashStyle.Dash };
                    g.DrawRectangle(mutedPen, outline);
                }
            }
            finally { g.Restore(state); }
        }

    }

    // Πλήρως στρογγυλεμένο ("pill") κουμπί — ζητήθηκε ρητά ώστε τα ορθογώνια κουμπιά να γίνουν pills.
    internal sealed class PillButton : Button
    {
        public PillButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
            UseMnemonic = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            MouseEnter += (_, _) => Invalidate();
            MouseLeave += (_, _) => Invalidate();
            MainWindow.ClipActionButton(this);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            MainWindow.ClipActionButton(this);
        }

        protected override void OnPaintBackground(PaintEventArgs e) => MainWindow.PaintActionBackdrop(this, e);

        protected override void OnPaint(PaintEventArgs e)
        {
            bool hovered = Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position));
            MainWindow.PaintActionButton(this, e.Graphics, hovered ? ControlPaint.Light(BackColor, .12f) : BackColor,
                Enabled ? ForeColor : UiTheme.TextSecondary, UiTheme.AccentCyan);
        }
    }
}
