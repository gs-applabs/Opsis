using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Linq;
using System.Text.Json;
using MotionDesk.Services;

namespace MotionDesk.UI
{
    // Unified theme page and header picker. Each family has a dark/light preview.
    public sealed partial class MainWindow
    {
        // Same split dark/light thumbnail and accent dot as GearWin's picker.
        private sealed class ThemeChoice : Control
        {
            private readonly OpsisThemeCatalog.Theme _theme;
            private readonly bool _selected;
            private Color _lastText, _lastBackground, _readableText;
            public ThemeChoice(OpsisThemeCatalog.Theme theme, bool selected, Action onClick)
            {
                _theme = theme; _selected = selected;
                Size = new Size(280, 38); Cursor = Cursors.Hand; Margin = new Padding(3);
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
                Name = "theme-family-choice";
                TabStop = true; AccessibleName = theme.Name; AccessibleRole = AccessibleRole.PushButton;
                AccessibleDescription = selected ? StudioText("Selected theme", "Επιλεγμένο θέμα") : StudioText("Select theme", "Επιλογή θέματος");
                Click += (_, _) => onClick();
                KeyDown += (_, e) => { if (e.KeyCode is Keys.Enter or Keys.Space) { e.SuppressKeyPress = true; onClick(); } };
                GotFocus += (_, _) => Invalidate(); LostFocus += (_, _) => Invalidate();
                MouseEnter += (_, _) => Invalidate(); MouseLeave += (_, _) => Invalidate();
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var r = new Rectangle(1,1,Width-3,Height-3);
                using var path = UiTheme.RoundedPath(r,7);
                Color background = ClientRectangle.Contains(PointToClient(MousePosition)) ? UiTheme.SurfaceHover : UiTheme.Surface;
                using var bg = new SolidBrush(background);
                g.FillPath(bg,path);
                Color preferred = UiTheme.TextPrimary;
                if (_lastText != preferred || _lastBackground != background)
                {
                    _lastText = preferred; _lastBackground = background;
                    _readableText = TextContrast.Readable(preferred, background);
                }
                bool emphasized = _selected || Focused;
                Color outlineColor = emphasized ? TextContrast.Readable(UiTheme.AccentCyan, background, 3.0) : UiTheme.Border;
                using var outline = new Pen(outlineColor, emphasized ? 2 : 1);
                g.DrawPath(outline,path);
                var swatch = new Rectangle(12,(Height-18)/2,32,18);
                using var swatchPath = UiTheme.RoundedPath(swatch,4);
                var state = g.Save(); g.SetClip(swatchPath);
                using var dark = new SolidBrush(_theme.Dark().Background);
                using var light = new SolidBrush(_theme.Light().Background);
                g.FillRectangle(dark,swatch.X,swatch.Y,16,18);
                g.FillRectangle(light,swatch.X+16,swatch.Y,16,18);
                g.Restore(state); g.DrawPath(outline,swatchPath);
                using var dot = new SolidBrush(_theme.Dark().AccentCyan);
                g.FillEllipse(dot,swatch.X+12,swatch.Y+5,8,8);
                TextRenderer.DrawText(g,_theme.Name,UiTheme.FontBody,new Rectangle(54,0,Math.Max(1,Width-65),Height),
                    _readableText,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            }
        }

        // Read-only actual palette tokens; no competing theme selector or simulated
        // live shell. Family variants are the exact catalog base colors.
        private sealed class ThemePaletteStrip : Panel
        {
            private readonly Func<UiPalette> _getPalette;
            internal ThemePaletteStrip(string name,string caption,Func<UiPalette> getPalette)
            {
                Name=name;
                AccessibleName=caption;
                AccessibleRole=AccessibleRole.Graphic;
                _getPalette=getPalette;
                Size=new Size(680,100);
                Margin=new Padding(0,2,0,10);
                DoubleBuffered=true;
                SetStyle(ControlStyles.ResizeRedraw,true);
                RefreshDescription();
            }

            internal void RefreshDescription()
            {
                var p=_getPalette();
                AccessibleDescription=StudioText("Background","Φόντο")+" "+Hex(p.Background)+" · "+
                    StudioText("Surface","Επιφάνεια")+" "+Hex(p.Surface)+" · "+
                    StudioText("Accent","Έμφαση")+" "+Hex(p.AccentCyan)+" · "+
                    StudioText("Text","Κείμενο")+" "+Hex(p.TextPrimary);
            }

            internal static string Hex(Color color)=>$"#{color.R:X2}{color.G:X2}{color.B:X2}";

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if(Width<60||Height<70)return;
                var p=_getPalette();
                var g=e.Graphics;
                g.Clear(UiTheme.Surface);
                int pad=LogicalToDeviceUnits(8),titleHeight=LogicalToDeviceUnits(25);
                TextRenderer.DrawText(g,AccessibleName,UiTheme.FontBody,new Rectangle(pad,0,Width-2*pad,titleHeight),
                    UiTheme.TextPrimary,TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
                var swatches=new[]{
                    (StudioText("Background","Φόντο"),p.Background),
                    (StudioText("Sidebar","Πλευρική"),p.Sidebar),
                    (StudioText("Surface","Επιφάνεια"),p.Surface),
                    (StudioText("Hover","Hover"),p.SurfaceHover),
                    (StudioText("Accent","Έμφαση"),p.AccentCyan),
                    (StudioText("Text","Κείμενο"),p.TextPrimary)};
                int cols=Width>=LogicalToDeviceUnits(480)?6:3;
                int rows=(swatches.Length+cols-1)/cols;
                int bottom=Math.Max(1,Height-titleHeight-pad);
                int span=Math.Max(1,(Width-2*pad)/cols);
                for(int i=0;i<swatches.Length;i++)
                {
                    var (label,color)=swatches[i];
                    var rect=new Rectangle(pad+(i%cols)*span,titleHeight+(i/cols)*bottom/rows,
                        Math.Max(1,span-4),Math.Max(1,bottom/rows-3));
                    using var fill=new SolidBrush(color);
                    using var edge=new Pen(TextContrast.Readable(p.Border,color,3.0));
                    g.FillRectangle(fill,rect);g.DrawRectangle(edge,rect);
                    Color ink=TextContrast.Readable(p.TextPrimary,color);
                    int half=Math.Max(1,rect.Height/2);
                    var flags=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
                    TextRenderer.DrawText(g,label,UiTheme.FontBody,new Rectangle(rect.X+1,rect.Y,Math.Max(1,rect.Width-2),half),ink,flags);
                    TextRenderer.DrawText(g,Hex(color),UiTheme.FontBody,new Rectangle(rect.X+1,rect.Y+half,Math.Max(1,rect.Width-2),Math.Max(1,rect.Height-half)),ink,flags);
                }
            }
        }

        private void BuildThemePaletteReadout(Control card)
        {
            AddSection(card,StudioText("Actual palette","Πραγματική παλέτα"));
            AddText(card,StudioText("Read-only colours from the active theme and the selected family's base variants.",
                "Χρώματα μόνο για ανάγνωση από το ενεργό θέμα και τις βασικές παραλλαγές της επιλεγμένης οικογένειας."));
            var strips=new List<ThemePaletteStrip>{
                new("theme-palette-effective",StudioText("Active palette","Ενεργή παλέτα"),()=>ThemeManager.Current)
            };
            var family=OpsisThemeCatalog.Find(AppSettings.Peek().ThemeMode);
            if(family!=null)
            {
                strips.Add(new("theme-palette-dark",StudioText("Family base · Dark","Βασική οικογένεια · Dark"),()=>family.Dark()));
                strips.Add(new("theme-palette-light",StudioText("Family base · Light","Βασική οικογένεια · Light"),()=>family.Light()));
            }
            bool fitting=false;
            void Fit()
            {
                if(fitting||card.IsDisposed)return;
                fitting=true;
                try
                {
                    foreach(var strip in strips)
                    {
                        if(strip.IsDisposed)continue;
                        strip.Width=Math.Max(1,card.ClientSize.Width-card.Padding.Horizontal-strip.Margin.Horizontal);
                        strip.Height=strip.LogicalToDeviceUnits(strip.Width>=strip.LogicalToDeviceUnits(480)?102:158);
                        strip.RefreshDescription();strip.Invalidate();
                    }
                }
                finally{fitting=false;}
            }
            card.ClientSizeChanged+=(_,_)=>Fit();
            foreach(var strip in strips)card.Controls.Add(strip);
            Fit();
        }

        private string? _queuedThemeSelection;
        private bool _themeSelectionQueued;

        private void QueueThemeSelection(string mode)
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            _queuedThemeSelection = mode;
            if (_themeSelectionQueued) return;
            _themeSelectionQueued = true;
            try { BeginInvoke(new Action(() =>
            {
                _themeSelectionQueued = false;
                string? selected = _queuedThemeSelection;
                _queuedThemeSelection = null;
                if (IsDisposed || Disposing || selected == null || AppSettings.Peek().ThemeMode == selected) return;
                try { ThemeManager.SetMode(selected); }
                catch (Exception ex)
                {
                    RotatingLogger.Write("Theme selection: " + ex);
                    MessageBox.Show(this, StudioText("The theme could not be fully applied. Restart Opsis if the appearance is inconsistent.",
                        "Δεν ολοκληρώθηκε η εφαρμογή του θέματος. Επανεκκινήστε το Opsis αν η εμφάνιση δεν είναι συνεπής."),
                        "OPSIS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            })); }
            catch (InvalidOperationException) when (IsDisposed || Disposing || !IsHandleCreated)
            {
                _themeSelectionQueued = false;
                _queuedThemeSelection = null;
            }
        }

        private void BuildUnifiedThemeChoices(Control card)
        {
            var current = AppSettings.Peek().ThemeMode;
            var themes = OpsisThemeCatalog.All.ToArray();
            var labels = new[] { LocalizationManager.T("Settings.ThemeFollow") }.Concat(themes.Select(theme => theme.Name)).ToArray();
            int selected = Array.FindIndex(themes, theme => theme.Matches(current)) + 1;
            var picker = new FlatComboBox { Name = "theme-family-selector", Width = 340, Margin = new Padding(0, 4, 0, 10),
                AccessibleName = StudioText("Theme selector", "Επιλογέας θέματος") };
            // Reuse the shared OpsisUI icon-capable dropdown, including the
            // GearWin-style dark/light swatches. The selector owns these bitmaps.
            var icons = new List<Image?> { null };
            foreach (var theme in themes)
            {
                var image = new Bitmap(28, 16);
                using (var graphics = Graphics.FromImage(image))
                {
                    using var dark = new SolidBrush(theme.Dark().Background);
                    using var light = new SolidBrush(theme.Light().Background);
                    using var accent = new SolidBrush(theme.Dark().AccentCyan);
                    graphics.FillRectangle(dark, 0, 0, 14, 16);
                    graphics.FillRectangle(light, 14, 0, 14, 16);
                    graphics.FillEllipse(accent, 10, 4, 8, 8);
                }
                icons.Add(image);
            }
            picker.SetItems(labels, icons, labels[selected]);
            picker.Disposed += (_, _) => { foreach (var image in icons) image?.Dispose(); };
            picker.SelectedIndexChanged += (_, _) =>
            {
                int index = picker.SelectedIndex;
                if (index == 0) QueueThemeSelection("Follow");
                else if (index > 0 && index <= themes.Length)
                    QueueThemeSelection(themes[index - 1].Mode(ThemeManager.Current.IsDark));
            };
            card.Controls.Add(picker);
        }

        private void BuildWindowLayoutSelector(Control card)
        {
            AddSection(card, StudioText("Window layout", "Διάταξη παραθύρου"));
            // Split is intentionally not selectable; older stored values map to Atlas.
            var layouts = new[] { WindowSkin.Classic, WindowSkin.Studio, WindowSkin.Atlas, WindowSkin.Inspector, WindowSkin.Index };
            var labels = layouts.Select(x => x.ToString()).ToArray();
            var picker = new FlatComboBox { Name = "window-layout-selector", Width = 340, Margin = new Padding(0, 4, 0, 10),
                AccessibleName = StudioText("Window layout selector", "Επιλογέας διάταξης παραθύρου") };
            picker.SetItems(labels, labels[Math.Max(0, Array.IndexOf(layouts, _windowSkin))]);
            picker.SelectedIndexChanged += (_, _) =>
            {
                int index = picker.SelectedIndex;
                if (index >= 0 && index < layouts.Length) SetWindowSkin(layouts[index]);
            };
            card.Controls.Add(picker);
        }

        private void ShowHeaderThemePicker(Control anchor)
        {
            var menu = new ContextMenuStrip { ShowImageMargin = true, Font = UiTheme.FontBody,
                BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary };
            var current = AppSettings.Peek().ThemeMode;
            var follow = new ToolStripMenuItem(LocalizationManager.T("Settings.ThemeFollow")) { Checked = current == "Follow" };
            follow.Click += (_,_) => QueueThemeSelection("Follow");
            menu.Items.Add(follow); menu.Items.Add(new ToolStripSeparator());
            foreach (var t in OpsisThemeCatalog.All)
            {
                var choice = t;
                var icon = new Bitmap(28,16);
                using (var graphics = Graphics.FromImage(icon))
                {
                    using var dark = new SolidBrush(choice.Dark().Background);
                    using var light = new SolidBrush(choice.Light().Background);
                    using var accent = new SolidBrush(choice.Dark().AccentCyan);
                    graphics.FillRectangle(dark,0,0,14,16); graphics.FillRectangle(light,14,0,14,16);
                    graphics.FillEllipse(accent,10,4,8,8);
                }
                var item = new ToolStripMenuItem(choice.Name, icon) { Checked = choice.Matches(current) };
                item.Click += (_,_) => QueueThemeSelection(choice.Mode(ThemeManager.Current.IsDark));
                menu.Items.Add(item);
                menu.Disposed += (_,_) => icon.Dispose();
            }
            menu.Closed += (_,_) => { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(menu.Dispose)); else menu.Dispose(); };
            menu.Show(anchor,new Point(0,anchor.Height));
        }

        // Roadmap #81/#82: visual inspection without changing the real palette.
        // The longer labels come from the actual packaged locale files (not fake
        // example translations), so text overflow can be reviewed before release.
        private void ShowThemeReadabilityPreview()
        {
            using var dialog = new Form
            {
                Text = StudioText("Theme accessibility preview", "Προεπισκόπηση προσβασιμότητας θέματος"),
                Size = new Size(900, 560), MinimumSize = new Size(710, 450),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = UiTheme.Background, ForeColor = UiTheme.TextPrimary,
                Font = UiTheme.FontBody
            };
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(20), RowCount = 4, ColumnCount = 1
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.Controls.Add(new Label
            {
                Text = StudioText("Buttons: normal / hover / pressed / keyboard focus / disabled",
                    "Κουμπιά: κανονικό / hover / πάτημα / εστίαση / ανενεργό"),
                AutoSize = true, Font = UiTheme.FontSubheading, ForeColor = UiTheme.TextPrimary
            }, 0, 0);
            var states = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true };
            var names = new[]
            {
                StudioText("Normal", "Κανονικό"), StudioText("Hover", "Hover"),
                StudioText("Pressed", "Πατημένο"), StudioText("Focused", "Εστίαση"),
                StudioText("Disabled", "Ανενεργό")
            };
            var backs = new[] { UiTheme.Surface, UiTheme.SurfaceHover, UiTheme.AccentCyan, UiTheme.Surface, UiTheme.Surface };
            for (int i = 0; i < names.Length; i++)
            {
                Color initialBackground = backs[i];
                var sample = new Button
                {
                    Text = names[i], Width = 140, Height = 36, Margin = new Padding(4, 3, 9, 0),
                    BackColor = initialBackground, ForeColor = TextContrast.Readable(UiTheme.TextPrimary, initialBackground),
                    FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
                    AccessibleName = names[i], Enabled = i != 4
                };
                sample.FlatAppearance.BorderSize = i == 3 ? 2 : 1;
                sample.FlatAppearance.BorderColor = i == 3 ? UiTheme.AccentCyan : UiTheme.Border;
                // These are REAL WinForms states, not five static colour chips.
                // Hover and pressed colours are wired to mouse events. Keyboard
                // focus is shown with a border and can be reached with Tab.
                sample.FlatAppearance.MouseOverBackColor = UiTheme.SurfaceHover;
                sample.FlatAppearance.MouseDownBackColor = UiTheme.AccentCyan;
                sample.TabStop = i != 4;
                sample.GotFocus += (_, _) => { sample.FlatAppearance.BorderColor = UiTheme.AccentCyan; sample.FlatAppearance.BorderSize = 2; };
                sample.LostFocus += (_, _) => { sample.FlatAppearance.BorderColor = UiTheme.Border; sample.FlatAppearance.BorderSize = 1; };
                void SetSampleBackground(Color color)
                {
                    if (!sample.Enabled) return;
                    sample.BackColor = color;
                    sample.ForeColor = TextContrast.Readable(UiTheme.TextPrimary, color);
                }
                sample.MouseEnter += (_, _) => SetSampleBackground(UiTheme.SurfaceHover);
                sample.MouseLeave += (_, _) => SetSampleBackground(initialBackground);
                sample.MouseDown += (_, _) => SetSampleBackground(UiTheme.AccentCyan);
                sample.MouseUp += (_, _) => SetSampleBackground(UiTheme.SurfaceHover);
                sample.AccessibleDescription = StudioText("Use Tab to focus and mouse to hover/press this sample.",
                    "Εστιάστε με Tab και δοκιμάστε hover/πάτημα με ποντίκι.");
                states.Controls.Add(sample);
            }
            root.Controls.Add(states, 0, 1);
            root.Controls.Add(new Label
            {
                Text = StudioText("Longest available button/setting translations (actual installed locales):",
                    "Μεγαλύτερες μεταφράσεις κουμπιών/ρυθμίσεων από τα εγκατεστημένα αρχεία:"),
                AutoSize = true, Font = UiTheme.FontSubheading, ForeColor = UiTheme.TextPrimary
            }, 0, 2);
            var list = new ListBox
            {
                Dock = DockStyle.Fill, IntegralHeight = false,
                Font = UiTheme.FontCard, BackColor = UiTheme.Surface,
                ForeColor = UiTheme.TextPrimary, HorizontalScrollbar = true
            };
            var samples = new List<(string Lang, string Key, string Value)>();
            foreach (var lang in LocalizationManager.Supported)
            {
                string filename = Path.Combine(AppContext.BaseDirectory, "locales", lang.File);
                if (!File.Exists(filename)) continue;
                try
                {
                    var values = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(filename));
                    if (values == null) continue;
                    foreach (var (key, value) in values)
                        if ((key.StartsWith("Settings.", StringComparison.Ordinal) ||
                             key.StartsWith("Command.", StringComparison.Ordinal) ||
                             key.StartsWith("Nav.", StringComparison.Ordinal)) &&
                            !string.IsNullOrWhiteSpace(value) && !value.Contains('\n'))
                            samples.Add((lang.Native, key, value));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                { MotionDesk.Services.RotatingLogger.Write("Theme locale preview: " + ex.GetType().Name); }
            }
            var longest = samples.OrderByDescending(x => x.Value.Length).Take(80).ToArray();
            foreach (var sample in longest)
                list.Items.Add($"{sample.Lang}  ·  {sample.Key}  ·  {sample.Value}");
            if (list.Items.Count == 0)
                list.Items.Add(StudioText("No localised labels found", "Δεν βρέθηκαν μεταφράσεις"));
            // #82: display long real translations IN preview cards, not merely
            // as a text list. Width is deliberately limited to surface overflow.
            var side = new SplitContainer { Dock = DockStyle.Fill, Width = 840, Height = 390,
                SplitterDistance = 430, Panel1MinSize = 230, Panel2MinSize = 180,
                BorderStyle = BorderStyle.None };
            var cards = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, AutoScroll = true, Padding = new Padding(3) };
            var localeTip = new ToolTip { ShowAlways = true };
            dialog.Disposed += (_, _) => localeTip.Dispose();
            foreach (var sample in longest.Take(35))
            {
                var card = new Panel { Width = 380, Height = 85, Margin = new Padding(3, 3, 3, 8),
                    Padding = new Padding(8), BackColor = UiTheme.Surface };
                var heading = new Label { Text = sample.Lang + "  ·  " + sample.Key, Width = 356,
                    Height = 18, Top = 5, Left = 10, ForeColor = UiTheme.TextSecondary, AutoEllipsis = true };
                var action = new Button { Text = sample.Value, Width = 356, Height = 48, Top = 29, Left = 10,
                    AutoEllipsis = true, FlatStyle = FlatStyle.Flat, BackColor = UiTheme.SurfaceHover,
                    ForeColor = TextContrast.Readable(UiTheme.TextPrimary, UiTheme.SurfaceHover) };
                action.FlatAppearance.BorderColor = UiTheme.Border;
                action.AccessibleName = sample.Value;
                localeTip.SetToolTip(action, sample.Value);
                card.Controls.Add(heading);
                card.Controls.Add(action);
                cards.Controls.Add(card);
            }
            side.Panel1.Controls.Add(cards);
            side.Panel2.Controls.Add(list);
            root.Controls.Add(side, 0, 3);
            dialog.Controls.Add(root);
            dialog.ShowDialog(this);
        }

        private void BuildThemeDiagnostics(Control panel)
        {
            var card = AddCardSection(panel, StudioText("Theme tools and previews", "Εργαλεία και προεπισκοπήσεις θεμάτων"));
            var rtlPreview = new Button
            {
                Name = "theme-rtl-preview",
                Text = StudioText("Preview Arabic right-to-left layout…", "Προεπισκόπηση αραβικών (δεξιά προς αριστερά)…"),
                Width = 350, Height = 42, Font = UiTheme.FontBody, Margin = new Padding(0, 3, 8, 3)
            };
            rtlPreview.Click += (_, _) =>
            {
                using var preview = new Form
                {
                    Text = "OPSIS · العربية · RTL", StartPosition = FormStartPosition.CenterParent,
                    Width = 510, Height = 250, MinimumSize = new Size(430, 220),
                    RightToLeft = RightToLeft.Yes, RightToLeftLayout = true,
                    BackColor = UiTheme.Background, ForeColor = UiTheme.TextPrimary
                };
                var sample = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                    WrapContents = false, Padding = new Padding(20), RightToLeft = RightToLeft.Yes
                };
                sample.Controls.Add(new Label { Text = "الإعدادات · تخصيص سطح المكتب", AutoSize = true, Font = UiTheme.FontBody });
                sample.Controls.Add(new CheckBox { Text = "تفعيل الخلفية المتحركة", AutoSize = true, Checked = true });
                sample.Controls.Add(new TextBox { Width = 310, Text = "البحث في الإعدادات", RightToLeft = RightToLeft.Yes });
                sample.Controls.Add(new Button { Text = "حفظ التغييرات", AutoSize = true });
                preview.Controls.Add(sample);
                preview.ShowDialog(FindForm());
            };
            var previews = ActionGrid();
            previews.Controls.Add(rtlPreview);
            var statesPreview = new Button
            {
                Name = "theme-readability-preview",
                Text = StudioText("Preview button states and longest translations…",
                    "Προεπισκόπηση καταστάσεων και μεγάλων μεταφράσεων…"),
                Width = 350, Height = 42, Font = UiTheme.FontBody, Margin = new Padding(0, 3, 8, 3)
            };
            statesPreview.Click += (_, _) => ShowThemeReadabilityPreview();
            previews.Controls.Add(statesPreview);
            card.Controls.Add(previews);
            FitActionGrid(card, previews, 350, 32, 42);
#if SIGNATURE_COMPOSITION_PREVIEW
            var materialEditor = new Opsis.UI.FlatButton
            {
                Text = StudioText("Signature Glass material editor…", "Επεξεργασία υλικού Signature Glass…"),
                AutoSize = false, Width = 380, Height = 38
            };
            materialEditor.Click += (_, _) =>
            {
                var staged = AppSettings.Peek().Glass.Clone();
                using var dialog = new Form
                {
                    Text = "Signature Glass", StartPosition = FormStartPosition.CenterParent,
                    Size = new Size(780, 700), MinimumSize = new Size(580, 480),
                    BackColor = UiTheme.Background, ForeColor = UiTheme.TextPrimary,
                    Font = UiTheme.FontBody
                };
                using var editor = new Opsis.UI.GlassSettingsPage(staged, false) { Dock = DockStyle.Fill };
                var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 55, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
                var save = new Opsis.UI.FlatButton { Text = StudioText("Apply", "Εφαρμογή"), Width = 130, Height = 34, DialogResult = DialogResult.OK };
                var cancel = new Opsis.UI.FlatButton { Text = StudioText("Cancel", "Ακύρωση"), Width = 130, Height = 34, DialogResult = DialogResult.Cancel };
                actions.Controls.Add(save); actions.Controls.Add(cancel);
                var applyDesktop = new CheckBox { AutoSize = true, Text = StudioText("Apply to desktop surfaces", "Εφαρμογή στις επιφάνειες desktop"), ForeColor = UiTheme.TextPrimary, Checked = false };
                actions.Controls.Add(applyDesktop);
                dialog.Controls.Add(editor); dialog.Controls.Add(actions);
                dialog.AcceptButton = save; dialog.CancelButton = cancel;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var app = AppSettings.Load();
                Opsis.UI.GlassMaterialProfiles.ApplyTo(app.Glass, staged);
                app.WallpaperAccentEnabled = staged.AdaptiveAccent;
                if (applyDesktop.Checked)
                {
                    // Explicit opt-in. Reuse the existing three material slots; preserve typography.
                    DesktopMaterial Convert(DesktopMaterial? old) => ((old ?? new DesktopMaterial()) with
                    {
                        Mode = staged.ModeValue == Opsis.UI.GlassMode.Solid ? "Solid" : "Custom",
                        Tint = staged.TintColor, Opacity = staged.ModeValue == Opsis.UI.GlassMode.Solid ? 100 : Math.Clamp(staged.Intensity, 0, 100),
                        Blur = staged.Blur, Radius = staged.CornerRadius, Refraction = Math.Clamp(staged.Glossy, 0, 100) * 2,
                        Rim = staged.RimLight
                    }).Normalized();
                    app.ContainerMaterial = Convert(app.ContainerMaterial);
                    app.DeskStripMaterial = Convert(app.DeskStripMaterial);
                    app.WidgetMaterial = Convert(app.WidgetMaterial);
                    app.WidgetsThemeMode = "Transparent";
                    app.WidgetsTintPercent = staged.ModeValue == Opsis.UI.GlassMode.Solid ? 100 : 0;
                    app.WidgetsTintColor = "Material";
                }
                // Do not switch shell replacement modes or override reduced-effects preferences.
                app.Save();
                ThemeManager.RefreshOpsisAccent();
                GlassService.Refresh();
            };
            card.Controls.Add(materialEditor);
#endif

        }
    }
}
