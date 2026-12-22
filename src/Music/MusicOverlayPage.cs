using MotionDesk.Services;

namespace OpsisMusicOverlay;

internal sealed class MusicOverlayPage : TableLayoutPanel
{
    private readonly Func<DesktopMusicController?> getController;
    private readonly Opsis.UI.FlatToggle enabled;
    private readonly Opsis.UI.FlatToggle hideTrackMetadata;
    private readonly ChoiceBox presets;
    private readonly ChoiceBox typefaces;
    private readonly string[] fonts;
    private readonly ChoiceBox display;
    private readonly ChoiceBox audioInput;
    private readonly NumericUpDown horizontal;
    private readonly NumericUpDown vertical;
    private readonly NumericUpDown width;
    private readonly NumericUpDown height;
    private readonly Button[] swatches = new Button[4];
    private readonly Button resetPalette;
    private readonly Button customColor;
    private readonly HueBar hueBar;
    private int activeSwatch;
    private readonly Color paletteSurface;
    private readonly string defaultDisplay;
    private readonly bool greek;
    private string L(string el, string en) => greek ? el : en;
    private readonly Button preview;
    private readonly Button reset;
    private readonly System.Windows.Forms.Timer stateRefresh = new() { Interval = 5000 };
    private long nextDeviceRefresh;
    private readonly RadioButton[] anchors = new RadioButton[9];
    private bool loading;

    public MusicOverlayPage(Func<DesktopMusicController?> getController, bool greek, string[] fonts, Color background, Color surface, Color text)
    {
        this.getController = getController;
        this.fonts = fonts;
        paletteSurface = surface;
        this.greek = greek;
        defaultDisplay = L("Κύρια οθόνη", "Primary monitor");
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(18, 14, 18, 12);
        Margin = new Padding(0, 8, 0, 16);
        ColumnCount = 1;
        GrowStyle = TableLayoutPanelGrowStyle.AddRows;
        BackColor = background;
        ForeColor = text;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        TableLayoutPanel? section = null;
        BeginSection("visualizer-general", L("Λειτουργία και ιδιωτικότητα", "Operation and privacy"));
        enabled = new Opsis.UI.FlatToggle
        {
            Text = L("Ενεργοποίηση μουσικού visualizer", "Enable music visualizer"),
            RowWidth = 440,
            AutoSize = true,
            Margin = new Padding(3, 0, 3, 6)
        };
        Add(enabled);
        hideTrackMetadata = new Opsis.UI.FlatToggle
        {
            RowWidth = 440,
            Text = L("Απόκρυψη τίτλου, καλλιτέχνη και εξωφύλλου κατά την κοινή χρήση οθόνης",
                "Hide song details and cover while sharing your screen"),
            AutoSize = true,
            Margin = new Padding(3, 0, 3, 10),
            AccessibleDescription = L("Ενεργοποίησέ το πριν παρουσιάσεις την οθόνη. Επαναφορά με αποεπιλογή.",
                "Enable before screen sharing and uncheck to reveal song details again.")
        };
        Add(hideTrackMetadata);
        Add(new Label
        {
            Text = L("Το visualizer σχεδιάζεται στο wallpaper όταν παίζει μουσική.",
                "The visualizer is drawn in the wallpaper during playback."),
            Dock = DockStyle.Fill,
            AutoSize = true,
            Margin = new Padding(3, 0, 3, 18)
        });

        BeginSection("visualizer-appearance", L("Εμφάνιση και οπτικά εφέ", "Appearance and effects"));
        Add(new Label { Text = L("Οπτικοποίηση", "Visualization"), AutoSize = true });
        presets = Picker();
        presets.SetValues(VisualPresets.All.Select(preset => (object)preset.Title));
        Add(presets);
        var galleryButton = Button(L("Συλλογή εφέ — προεπισκόπηση πριν την εφαρμογή", "Effect gallery — preview before applying"));
        galleryButton.Click += (_, _) => ShowPresetGallery();
        Add(galleryButton);
        Add(new Label { Text = L("Το Stereo Phase Constellation απαιτεί πραγματική δικάναλη πηγή. Χωρίς αυτή εμφανίζει μόνο άξονες.", "Stereo Phase Constellation requires a real two-channel source. Without one it shows axes only."), AutoSize = true, MaximumSize = new Size(420, 0) });
        Add(new Label { Text = L("Χρώματα οπτικοποίησης", "Visualization colors"), AutoSize = true });
        var palette = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        for (var i = 0; i < swatches.Length; i++)
        {
            int index = i;
            var colorLabel = $"{L("Χρώμα", "Color")} {i + 1}";
            var swatch = new Button
            {
                AccessibleName = colorLabel,
                Text = (i + 1).ToString(),
                Size = new Size(34, 31),
                UseVisualStyleBackColor = false
            };
            swatch.FlatStyle = FlatStyle.Flat;
            swatch.Click += (_, _) => { activeSwatch = index; UpdateFromSettings(); };
            swatches[i] = swatch;
            palette.Controls.Add(swatch);
        }
        customColor = Button(L("Προσαρμογή…", "Custom color…"));
        customColor.Click += (_, _) => ChooseColor(activeSwatch);
        palette.Controls.Add(customColor);
        resetPalette = Button(L("Επαναφορά χρωμάτων", "Reset colors"));
        resetPalette.Click += (_, _) =>
        {
            getController()?.ResetPalette();
            UpdateFromSettings();
        };
        palette.Controls.Add(resetPalette);
        var copyPalette = Button(L("Αντιγραφή παλέτας…", "Copy palette…"));
        copyPalette.Click += (_, _) =>
        {
            var controller = getController();
            if (controller == null) return;
            var choices = VisualPresets.All.Where(p => p.Preset != controller.Settings.Preset).ToArray();
            using var dialog = new Form { Text = copyPalette.Text, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(360, 280) };
            var list = new ListBox { Dock = DockStyle.Fill };
            list.Items.AddRange(choices.Select(p => (object)p.Title).ToArray());
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            var apply = new Button { Dock = DockStyle.Bottom, Height = 38,
                Text = L("Αντιγραφή / αντικατάσταση", "Copy / replace"), DialogResult = DialogResult.OK };
            dialog.Controls.Add(list); dialog.Controls.Add(apply); dialog.AcceptButton = apply;
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK || list.SelectedIndex < 0) return;
            controller.CopyPaletteTo(choices[list.SelectedIndex].Preset);
            UpdateFromSettings();
        };
        palette.Controls.Add(copyPalette);
        Add(palette);
        hueBar = new HueBar { Dock = DockStyle.Fill, Height = 28, MinimumSize = new Size(230, 28),
            BackColor = paletteSurface, Margin = new Padding(3, 2, 3, 12),
            AccessibleName = L("Μπάρα επιλογής χρώματος", "Color spectrum") };
        hueBar.ColorSelected += color =>
        {
            getController()?.SetColor(activeSwatch, color);
            UpdateFromSettings();
        };
        Add(hueBar);

        Add(new Label { Text = L("Γραμματοσειρά τίτλου", "Title font"), AutoSize = true });
        typefaces = Picker();
        typefaces.SetValues(new[] { L("Προεπιλογή", "Default") }.Concat(fonts));
        Add(typefaces);

        BeginSection("visualizer-audio", L("Οθόνη και πηγή ήχου", "Display and audio input"));
        Add(new Label { Text = L("Οθόνη", "Monitor"), AutoSize = true });
        display = Picker();
        Add(display);
        Add(new Label { Text = L("Πηγή ήχου visualizer", "Visualizer audio source"), AutoSize = true });
        audioInput = Picker();
        Add(audioInput);
        Add(new Label { Text = L("Προεπιλογή: έξοδος συστήματος. Επίλεξε ρητά μικρόφωνο για λήψη εισόδου.",
            "Default: system output. Explicitly choose a microphone to capture input."), AutoSize = true });

        BeginSection("visualizer-placement", L("Θέση στην επιφάνεια εργασίας", "Desktop placement"));
        Add(new Label { Text = L("Διάλεξε θέση στο πλέγμα ή ρύθμισε τα ποσοστά. Η ώρα και ο καιρός έχουν προτεραιότητα· η αυτόματη μετατόπιση δεν αλλάζει τη θέση σου.", "Choose an anchor or fine-tune the percentages. Clock and weather take priority; automatic relocation does not change your saved position."), AutoSize = true, MaximumSize = new Size(630, 0) });
        horizontal = Coordinate();
        vertical = Coordinate();
        horizontal.AccessibleName = L("Οριζόντια θέση (%)", "Horizontal position (%)");
        vertical.AccessibleName = L("Κατακόρυφη θέση (%)", "Vertical position (%)");
        var anchorGrid = new TableLayoutPanel { ColumnCount = 3, RowCount = 3, AutoSize = true, Margin = new Padding(3, 5, 3, 10), AccessibleName = L("Επιλογή θέσης", "Position anchors") };
        string[] columns = [L("Αριστερά", "Left"), L("Κέντρο", "Center"), L("Δεξιά", "Right")];
        string[] rows = [L("Πάνω", "Top"), L("Μέση", "Middle"), L("Κάτω", "Bottom")];
        for (int i = 0; i < anchors.Length; i++)
        {
            int index = i;
            var anchor = new AnchorPill { Size = new Size(142, 36), Margin = new Padding(3), Font = MotionDesk.UI.UiTheme.FontBody,
                Text = rows[i / 3] + " " + columns[i % 3], AccessibleName = rows[i / 3] + " " + columns[i % 3] };
            anchor.CheckedChanged += (_, _) =>
            {
                if (loading || !anchor.Checked || display.SelectedIndex < 0) return;
                double x = index % 3 * .5, y = index / 3 * .5;
                getController()?.SetPosition((display.SelectedValue as DisplayChoice)?.Id, x, y);
                UpdateFromSettings();
            };
            anchors[i] = anchor;
            anchorGrid.Controls.Add(anchor, i % 3, i / 3);
        }
        Add(anchorGrid);
        var position = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        position.Controls.Add(new Label { Text = L("Οριζόντια %", "Horizontal %"), AutoSize = true, Margin = new(3, 6, 2, 0) });
        position.Controls.Add(horizontal);
        position.Controls.Add(new Label { Text = L("Κατακόρυφα %", "Vertical %"), AutoSize = true, Margin = new(12, 6, 2, 0) });
        position.Controls.Add(vertical);
        Add(position);

        width = Coordinate(MusicOverlaySettings.MinSize, MusicOverlaySettings.MaxSize);
        height = Coordinate(MusicOverlaySettings.MinSize, MusicOverlaySettings.MaxSize);
        width.AccessibleName = L("Πλάτος (%)", "Width (%)");
        height.AccessibleName = L("Ύψος (%)", "Height (%)");
        var dimensions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        dimensions.Controls.Add(new Label { Text = L("Πλάτος %", "Width %"), AutoSize = true, Margin = new(3, 6, 2, 0) });
        dimensions.Controls.Add(width);
        dimensions.Controls.Add(new Label { Text = L("Ύψος %", "Height %"), AutoSize = true, Margin = new(12, 6, 2, 0) });
        dimensions.Controls.Add(height);
        Add(dimensions);

        BeginSection("visualizer-preview", L("Προεπισκόπηση και επαναφορά", "Preview and reset"));
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 3, 0, 8)
        };
        preview = Button(L("Προεπισκόπηση στο wallpaper", "Preview on wallpaper"), emphasized: true);
        reset = Button(L("Προεπιλεγμένη θέση", "Default position"));
        actions.Controls.Add(preview);
        var stopPreview = Button(L("Διακοπή προεπισκόπησης", "Stop preview"));
        stopPreview.Click += (_, _) => getController()?.StopPreview();
        actions.Controls.Add(stopPreview);
        actions.Controls.Add(reset);
        Add(actions);
        var portable = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        var exportStyle = Button(L("Εξαγωγή στυλ", "Export style"));
        var importStyle = Button(L("Εισαγωγή στυλ", "Import style"));
        exportStyle.Click += (_, _) =>
        {
            var controller = getController(); if (controller == null) return;
            using var picker = new SaveFileDialog { Filter = "Visualizer style (*.json)|*.json",
                FileName = "opsis-visualizer.json", OverwritePrompt = false };
            if (picker.ShowDialog(FindForm()) != DialogResult.OK) return;
            try { controller.ExportStyle(picker.FileName); }
            catch (Exception ex) { MessageBox.Show(FindForm(), ex.Message, "Opsis"); }
        };
        importStyle.Click += (_, _) =>
        {
            var controller = getController(); if (controller == null) return;
            using var picker = new OpenFileDialog { Filter = "Visualizer style (*.json)|*.json", CheckFileExists = true };
            if (picker.ShowDialog(FindForm()) != DialogResult.OK) return;
            try
            {
                var style = DesktopMusicController.ReadStyle(picker.FileName);
                var title = VisualPresets.All.First(x => x.Preset == style.Preset).Title;
                string details = title + Environment.NewLine + $"{style.WidthPercent}% × {style.HeightPercent}% · X={style.X:P0}, Y={style.Y:P0}" +
                    Environment.NewLine + string.Join(" / ", style.Palette) + Environment.NewLine +
                    L("Μόνο εμφάνιση. Δεν αλλάζει οθόνη, ήχο ή ιδιωτικότητα.", "Appearance only. Display, audio and privacy remain unchanged.");
                if (MessageBox.Show(FindForm(), details, "Opsis", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                controller.ApplyStyle(style); UpdateFromSettings();
            }
            catch (Exception ex) { MessageBox.Show(FindForm(), ex.Message, "Opsis"); }
        };
        portable.Controls.Add(exportStyle); portable.Controls.Add(importStyle); Add(portable);
        Add(new Label
        {
            Text = L("Η προεπισκόπηση προβάλλεται για 15 δευτερόλεπτα. Δες την στην επιφάνεια εργασίας.",
                "The preview appears on the desktop for 15 seconds."),
            Dock = DockStyle.Fill,
            AutoSize = true,
            Margin = new Padding(3, 3, 3, 10)
        });

        hideTrackMetadata.CheckedChanged += (_, _) =>
        {
            if (loading) return;
            getController()?.SetTrackPrivacy(hideTrackMetadata.Checked);
        };
        enabled.CheckedChanged += (_, _) =>
        {
            if (loading) return;
            getController()?.SetEnabled(enabled.Checked);
            UpdateFromSettings();
        };
        presets.SelectedIndexChanged += (_, _) =>
        {
            if (loading || presets.SelectedIndex < 0) return;
            getController()?.SetPreset(VisualPresets.All[presets.SelectedIndex].Preset);
            UpdateFromSettings();
        };
        typefaces.SelectedIndexChanged += (_, _) =>
        {
            if (!loading && typefaces.SelectedIndex >= 0)
                getController()?.SetTypeface(typefaces.SelectedIndex == 0 ? null : fonts[typefaces.SelectedIndex - 1]);
        };
        audioInput.SelectedIndexChanged += (_, _) =>
        {
            if (loading || audioInput.SelectedIndex < 0) return;
            var controller = getController();
            if (controller == null || audioInput.SelectedValue is not InputDeviceItem choice) return;
            string? selected = choice.Id;
            if (selected == controller.Settings.InputDeviceId) return;
            if (!choice.Available) { UpdateFromSettings(); return; }
            if (selected != null && MessageBox.Show(FindForm(),
                L("Το μικρόφωνο μπορεί να καταγράψει ιδιωτικούς ήχους. Να χρησιμοποιηθεί μόνο τοπικά για οπτικοποίηση;",
                  "A microphone can capture private sound. Use it locally for visualization?"),
                "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            { UpdateFromSettings(); return; }
            controller.SetAudioInput(selected);
            UpdateFromSettings();
        };
        display.SelectedIndexChanged += (_, _) =>
        {
            if (loading || display.SelectedValue is not DisplayChoice choice) return;
            var controller = getController();
            if (controller == null) return;
            var current = controller.Settings;
            controller.SetPosition(choice.Id, current.X, current.Y);
            RefreshAnchors(current.X, current.Y, true);
        };
        horizontal.ValueChanged += (_, _) => SaveCoordinate((double)horizontal.Value / 100, null);
        vertical.ValueChanged += (_, _) => SaveCoordinate(null, (double)vertical.Value / 100);
        preview.Click += (_, _) => getController()?.Preview();
        width.ValueChanged += (_, _) => SaveSize();
        height.ValueChanged += (_, _) => SaveSize();
        reset.Click += (_, _) =>
        {
            getController()?.ResetPosition();
            UpdateFromSettings();
        };

        // Never interrupt an open picker or an in-progress keyboard/numeric edit.
        stateRefresh.Tick += (_, _) => { if (!ContainsFocus) UpdateFromSettings(); };
        VisibleChanged += (_, _) =>
        {
            if (IsDisposed || Disposing) return;
            if (Visible) { UpdateFromSettings(); stateRefresh.Start(); }
            else stateRefresh.Stop();
        };
        UpdateFromSettings();
        if (Visible) stateRefresh.Start();

        void SaveCoordinate(double? x, double? y)
        {
            if (loading || display.SelectedIndex < 0) return;
            var controller = getController();
            if (controller == null) return;
            var current = controller.Settings;
            var position = PositionForEdit(current, x, y);
            controller.SetPosition(current.Display, position.X, position.Y);
            RefreshAnchors(position.X, position.Y, true);
        }

        void SaveSize()
        {
            if (!loading) getController()?.SetSize((int)width.Value, (int)height.Value);
        }

        void ChooseColor(int index)
        {
            using var picker = new ColorDialog { Color = swatches[index].BackColor, FullOpen = true };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            getController()?.SetColor(index, picker.Color);
            UpdateFromSettings();
        }

        NumericUpDown Coordinate(int min = 0, int max = 100) => new()
        {
            Minimum = min,
            Maximum = max,
            Width = 62,
            BackColor = background,
            ForeColor = text
        };

        void BeginSection(string name, string title)
        {
            var card = new TableLayoutPanel
            {
                Name = name, AccessibleName = title, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill,
                ColumnCount = 1, RowCount = 0, GrowStyle = TableLayoutPanelGrowStyle.AddRows,
                Padding = new Padding(12), Margin = new Padding(0,0,0,12), BackColor = surface
            };
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            card.Paint += (_,e) =>
            {
                if (card.Width < 8 || card.Height < 8) return;
                using var pen = new Pen(MotionDesk.UI.UiTheme.Border);
                using var outline = MotionDesk.UI.UiTheme.RoundedPath(new Rectangle(1,1,card.Width-3,card.Height-3),8);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen,outline);
            };
            var row = RowCount++;
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(card,0,row);
            section = card;
            Add(new Label { Text = title, Font = MotionDesk.UI.UiTheme.FontSubheading, AutoSize = true,
                Margin = new Padding(3,0,3,10) });
        }

        void Add(Control control)
        {
            var target = section ?? this;
            var row = target.RowCount++;
            target.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (control is Label) control.MaximumSize = new Size(460,0);
            target.Controls.Add(control,0,row);
        }

        ChoiceBox Picker() => new()
        {
            Width = 300,
            Font = MotionDesk.UI.UiTheme.FontBody,
            Margin = new Padding(3, 3, 3, 16)
        };

        Button Button(string title, bool emphasized = false)
        {
            var button = MotionDesk.UI.MainWindow.StudioButton(title, () => { }, 180, emphasized);
            button.AccessibleName = title;
            button.Margin = new Padding(3, 3, 6, 3);
            return button;
        }
    }

    private void RefreshAnchors(double x, double y, bool available)
    {
        bool wasLoading = loading;
        loading = true;
        try
        {
            for (int i = 0; i < anchors.Length; i++)
            {
                anchors[i].Enabled = available;
                anchors[i].Checked = available && Math.Abs(x - i % 3 * .5) < .001 && Math.Abs(y - i / 3 * .5) < .001;
            }
        }
        finally { loading = wasLoading; }
    }

    internal sealed record DisplayChoice(string? Id, string Name)
    { public override string ToString() => Name; }

    internal static DisplayChoice[] BuildDisplayChoices(IEnumerable<string> connected, string? saved,
        string primaryLabel, string disconnectedLabel)
    {
        var ids = connected.Distinct(StringComparer.Ordinal).ToList();
        var choices = ids.Select(id => new DisplayChoice(id, id)).ToList();
        choices.Insert(0, new DisplayChoice(null, primaryLabel));
        if (saved != null && !ids.Contains(saved, StringComparer.Ordinal))
            choices.Add(new DisplayChoice(saved, saved + " (" + disconnectedLabel + ")"));
        return choices.ToArray();
    }

    internal static (double X, double Y) PositionForEdit(MusicOverlaySettings current, double? x, double? y)
        => (x ?? current.X, y ?? current.Y);

    internal sealed record InputDeviceItem(string? Id, string Name, bool Available = true)
    { public override string ToString() => Name; }

    internal static InputDeviceItem[] BuildInputChoices(IEnumerable<(string Id, string Name)> connected,
        string? saved, string outputLabel, string unavailableLabel)
    {
        var items = connected.Where(item => !string.IsNullOrEmpty(item.Id))
            .GroupBy(item => item.Id, StringComparer.Ordinal)
            .Select(group => new InputDeviceItem(group.Key, group.First().Name)).ToList();
        items.Insert(0, new InputDeviceItem(null, outputLabel));
        if (saved != null && !items.Any(item => item.Id == saved))
            items.Add(new InputDeviceItem(saved, unavailableLabel, false));
        return items.ToArray();
    }

    private void ShowPresetGallery()
    {
        var controller = getController();
        if (controller == null) return;
        using var dialog = new Form { Text=L("Συλλογή Audio Visualizer","Audio Visualizer gallery"),
            StartPosition=FormStartPosition.CenterParent, ClientSize=new Size(760,590), MinimumSize=new Size(490,450),
            BackColor=BackColor, ForeColor=ForeColor };
        var grid=new FlowLayoutPanel { Dock=DockStyle.Fill, AutoScroll=true, WrapContents=true, Padding=new Padding(8) };
        var bottom=new Panel { Dock=DockStyle.Bottom,Height=188,BackColor=paletteSurface };
        var summary=new Label { Dock=DockStyle.Top,Height=62,Padding=new Padding(8),AutoEllipsis=true,
            AccessibleName=L("Επιλεγμένο εφέ","Selected effect") };
        var colors=new FlowLayoutPanel { Dock=DockStyle.Top,Height=34,Padding=new Padding(8,0,0,0) };
        var actions=new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=88,WrapContents=true,Padding=new Padding(5,2,5,2) };
        Button GalleryButton(string text)
        {
            var button = MotionDesk.UI.MainWindow.StudioButton(text, () => { }, 160, false);
            button.AccessibleName = text;
            button.Margin = new Padding(3);
            button.MinimumSize = new Size(0, 36);
            button.TabStop = true;
            return button;
        }
        var trial=GalleryButton(L("Δοκιμή 15 δευτ. στο wallpaper","Preview 15 sec on wallpaper"));
        var stop=GalleryButton(L("Διακοπή","Stop"));
        var apply=GalleryButton(L("Εφαρμογή εφέ","Apply effect"));apply.DialogResult=DialogResult.OK;
        var cancel=GalleryButton(L("Ακύρωση","Cancel"));cancel.DialogResult=DialogResult.Cancel;
        actions.Controls.AddRange(new Control[]{trial,stop,apply,cancel});
        VisualPreset chosen=controller.Settings.Preset;
        bool started=false;
        void Select(VisualPreset value)
        {
            if(started){controller.StopPresetPreview();started=false;}
            chosen=value;
            var model=DesktopMusicController.PresetPreviewSettings(controller.Settings,chosen);
            var entry=VisualPresets.All.Single(x=>x.Preset==chosen);
            summary.Text=entry.Title+" · "+entry.Mode+Environment.NewLine+
                L("Προεπισκόπηση με συνθετικά δεδομένα, χωρίς αποθήκευση ή στοιχεία τραγουδιού.",
                  "Preview uses synthetic data without saving or song metadata.");
            foreach(Control old in colors.Controls.Cast<Control>().ToArray())old.Dispose();
            foreach(var color in model.Palette)
                colors.Controls.Add(new Panel { Size=new Size(48,22),BackColor=ColorTranslator.FromHtml(color),
                    AccessibleName=color,Margin=new Padding(3) });
            foreach(Button tile in grid.Controls.OfType<Button>())
            {
                bool selected = Equals(tile.Tag, chosen);
                tile.FlatAppearance.BorderSize = selected ? 3 : 1;
                tile.FlatAppearance.BorderColor = selected ? ForeColor : MotionDesk.UI.UiTheme.Surface;
                var tileEntry = VisualPresets.All.Single(x => Equals(x.Preset, tile.Tag));
                tile.Text = selected ? "✓ " + tileEntry.Title + Environment.NewLine + tileEntry.Mode : tileEntry.Title + Environment.NewLine + tileEntry.Mode;
                tile.AccessibleName = tileEntry.Title + " · " + tileEntry.Mode + (selected ? " · " + L("Επιλεγμένο","Selected") : "");
            }
            trial.Enabled=controller.SessionPermitted;stop.Enabled=false;
        }
        foreach(var entry in VisualPresets.All)
        {
            var tile=new Button { Width=166,Height=72,Margin=new Padding(5),FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
                Text=entry.Title,Tag=entry.Preset,AccessibleName=entry.Title,BackColor=paletteSurface,ForeColor=ForeColor };
            tile.Click+=(_,_)=>Select(entry.Preset);grid.Controls.Add(tile);
        }
        trial.Click+=(_,_)=>{
            started=controller.PreviewPreset(chosen);stop.Enabled=started;
            if(!started)MessageBox.Show(dialog,L("Η συνεδρία δεν επιτρέπει προεπισκόπηση.","Session does not permit preview."));
        };
        stop.Click+=(_,_)=>{controller.StopPresetPreview();started=false;stop.Enabled=false;};
        bottom.Controls.Add(colors);bottom.Controls.Add(summary);bottom.Controls.Add(actions);
        dialog.Controls.Add(grid);dialog.Controls.Add(bottom);dialog.CancelButton=cancel;dialog.AcceptButton=apply;
        Select(chosen);
        DialogResult result;
        try { result=dialog.ShowDialog(FindForm()); }
        finally { if(started)controller.StopPresetPreview(); }
        if(result==DialogResult.OK){controller.SetPreset(chosen);UpdateFromSettings();}
    }

    private void UpdateFromSettings()
    {
        var controller = getController();
        var settings = controller?.Settings;
        bool permitted = controller?.SessionPermitted == true;
        loading = true;
        try
        {
            enabled.Enabled = settings != null;
            enabled.Checked = settings?.Enabled == true;
            enabled.Text = settings != null && !permitted
                ? L("Ενεργοποίηση μουσικού visualizer (αναστολή συνεδρίας)", "Enable music visualizer (session suspended)")
                : L("Ενεργοποίηση μουσικού visualizer", "Enable music visualizer");
            hideTrackMetadata.Enabled = settings != null;
            hideTrackMetadata.Checked = settings?.HideTrackMetadata == true;
            presets.SelectedIndex = Math.Max(0, Array.FindIndex(VisualPresets.All, preset => preset.Preset == (settings?.Preset ?? VisualPreset.Radial)));
            typefaces.SelectedIndex = settings?.Typeface is { } font ? Array.IndexOf(fonts, font) + 1 : 0;
            presets.Enabled = settings != null;
            typefaces.Enabled = settings != null && fonts.Length > 0;
            var displays = BuildDisplayChoices(Screen.AllScreens.Select(s => s.DeviceName), settings?.Display,
                defaultDisplay, L("αποσυνδεδεμένη", "disconnected"));
            if (!display.Values.SequenceEqual(displays))
            {
                display.SetValues(displays);
            }
            display.SelectedIndex = Array.FindIndex(displays, choice => choice.Id == settings?.Display);
            horizontal.Value = (decimal)Math.Round(Math.Clamp(settings?.X ?? MusicOverlaySettings.DefaultX, 0, 1) * 100);
            vertical.Value = (decimal)Math.Round(Math.Clamp(settings?.Y ?? MusicOverlaySettings.DefaultY, 0, 1) * 100);
            display.Enabled = horizontal.Enabled = vertical.Enabled = settings != null;
            RefreshAnchors(settings?.X ?? MusicOverlaySettings.DefaultX, settings?.Y ?? MusicOverlaySettings.DefaultY, settings != null);
            if (Environment.TickCount64 >= nextDeviceRefresh)
            {
                nextDeviceRefresh = Environment.TickCount64 + 5000;
                var sources = settings == null ? Array.Empty<(string Id, string Name)>() :
                    SharedLoopbackCapture.AvailableInputs().Select(item => (item.Id, item.Name)).ToArray();
                var items = BuildInputChoices(sources, settings?.InputDeviceId,
                    L("Έξοδος συστήματος", "System output"), L("Αποθηκευμένη είσοδος (μη διαθέσιμη)", "Saved input (unavailable)"));
                if (!audioInput.Values.SequenceEqual(items))
                {
                    audioInput.SetValues(items);
                }
            }
            audioInput.SelectedIndex = audioInput.Values.Cast<InputDeviceItem>().ToList().FindIndex(item =>
                item.Id == settings?.InputDeviceId);
            audioInput.Enabled = settings != null;
            width.Value = settings?.WidthPercent ?? 100;
            height.Value = settings?.HeightPercent ?? 100;
            width.Enabled = height.Enabled = resetPalette.Enabled = customColor.Enabled = hueBar.Enabled = settings != null;
            if (settings != null) hueBar.SetColor(settings.PaletteColor(activeSwatch));
            for (var i = 0; i < swatches.Length; i++)
            {
                var color = settings?.PaletteColor(i) ?? SystemColors.Control;
                swatches[i].BackColor = color;
                swatches[i].ForeColor = color.GetBrightness() > 0.5 ? Color.Black : Color.White;
                swatches[i].Enabled = settings != null;
                swatches[i].FlatAppearance.BorderSize = i == activeSwatch ? 2 : 1;
                swatches[i].FlatAppearance.BorderColor = swatches[i].ForeColor;
            }
            preview.Enabled = settings != null && permitted;
            reset.Enabled = settings != null;
        }
        finally { loading = false; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            stateRefresh.Stop();
            stateRefresh.Dispose();
        }
        base.Dispose(disposing);
    }
}
