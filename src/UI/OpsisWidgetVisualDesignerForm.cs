using System;
using System.Drawing;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>
/// Native drag-and-drop editor for a declarative Opsis widget. No embedded
/// scripts, injectors, third-party windows or separate background services.
/// Preview elements are inert controls and never execute the widget data source.
/// </summary>
public sealed class OpsisWidgetVisualDesignerForm : Form
{
    private readonly OpsisWidgetDesigner.Layout _layout;
    private readonly string _originalName;
    private OpsisWidgetDesigner.Layout _reviewed;
    private readonly Panel _canvas = new();
    private readonly Label _element = new();
    private readonly NumericUpDown _x = new() { Minimum = 0, Maximum = 100, Width = 65 };
    private readonly NumericUpDown _y = new() { Minimum = 0, Maximum = 100, Width = 65 };
    private readonly NumericUpDown _fontSize = new() { Minimum = 12, Maximum = 80, Width = 65 };
    private readonly NumericUpDown _opacity = new() { Minimum = 60, Maximum = 100, Width = 65 };
    private readonly NumericUpDown _widgetWidth = new() { Minimum = 190, Maximum = 1200, Width = 75 };
    private readonly NumericUpDown _widgetHeight = new() { Minimum = 80, Maximum = 700, Width = 75 };
    private readonly CheckBox _alwaysOnTop = new() { Text = "Always on top / Πάνω από παράθυρα", AutoSize = true };
    private readonly CheckBox _border = new() { Text = "Widget border / Περίγραμμα", AutoSize = true };
    private readonly TextBox _text = new() { Width = 175 };
    private readonly ComboBox _binding = new() { Width = 110, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _color = new() { Width = 85 };
    private readonly ComboBox _format = new() { Width = 165, DropDownStyle = ComboBoxStyle.DropDownList };
    private bool _dragging, _updating;
    private Point _startMouse;
    private Point _startElement;
    private Font? _previewFont;
    private DataGridView? _composite;
    private NumericUpDown? _compositeWidth, _compositeHeight;

    public OpsisWidgetVisualDesignerForm(OpsisWidgetDesigner.Layout layout)
    {
        OpsisWidgetDesigner.Validate(layout);
        _layout = OpsisWidgetDesigner.Copy(layout);
        _originalName = layout.Name;
        _reviewed=OpsisWidgetDesigner.Copy(layout);
        Text = "Opsis Visual Widget Designer — " + layout.Name;
        BackColor = UiTheme.Background;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.FontBody;
        MinimumSize = new Size(620, 510);
        ClientSize = new Size(780, 575);
        StartPosition = FormStartPosition.CenterParent;
        if (_layout.Rows is { Length: > 0 }) { BuildComposite(); return; }

        _canvas.Location = new Point(18, 16);
        _canvas.Size = new Size(740, 340);
        _canvas.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _canvas.BackColor = UiTheme.Surface;
        _canvas.BorderStyle = BorderStyle.FixedSingle;

        _element.TextAlign = OpsisCustomWidgetWindow.WidgetAlignment(_layout.StringAlign);
        _element.BackColor = UiTheme.SurfaceHover;
        _element.ForeColor = ColorTranslator.FromHtml(layout.AccentHex);
        _element.Cursor = Cursors.SizeAll;
        _element.AutoSize = false;
        _element.Size = new Size(205, 75);
        _element.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            _startMouse = _element.PointToScreen(e.Location);
            _startElement = _element.Location;
            _element.Capture = true;
        };
        _element.MouseMove += (_, e) =>
        {
            if (!_dragging) return;
            var pointer = _element.PointToScreen(e.Location);
            var maxX = Math.Max(0, _canvas.ClientSize.Width - _element.Width);
            var maxY = Math.Max(0, _canvas.ClientSize.Height - _element.Height);
            var px = Math.Clamp(_startElement.X + pointer.X - _startMouse.X, 0, maxX);
            var py = Math.Clamp(_startElement.Y + pointer.Y - _startMouse.Y, 0, maxY);
            _updating = true;
            _x.Value = maxX == 0 ? 0 : Math.Clamp((int)Math.Round(100.0 * px / maxX), 0, 100);
            _y.Value = maxY == 0 ? 0 : Math.Clamp((int)Math.Round(100.0 * py / maxY), 0, 100);
            _updating = false;
            _element.Location = new Point(px, py);
        };
        _element.MouseUp += (_, _) => { _dragging = false; _element.Capture = false; };
        _element.MouseCaptureChanged += (_, _) => _dragging = false;
        _canvas.Controls.Add(_element);
        if (_layout.WebpBase64 != null)
        {
            _element.Visible = false;
            var image = OpsisWidgetDesigner.DecodeWidgetWebp(_layout.WebpBase64);
            _canvas.Paint += (_,e) => OpsisCustomWidgetWindow.PaintWidgetImage(e.Graphics,_canvas.ClientRectangle,image);
            Disposed += (_,_) => image.Dispose();
        }
        if (_layout.Shapes != null)
        {
            _element.Visible = false;
            _canvas.Paint += (_, e) => OpsisCustomWidgetWindow.PaintShapes(e.Graphics, _canvas.ClientRectangle, _layout.Width, _layout.Height, _layout.Shapes!);
        }
        Controls.Add(_canvas);

        var row = new FlowLayoutPanel
        {
            Location = new Point(18, 365), Width = 745, Height = 128, AutoScroll = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            WrapContents = true, FlowDirection = FlowDirection.LeftToRight
        };
        _binding.Items.AddRange(new object[] { "Clock", "Date", "Text", "CPU", "RAM", "Battery" });
        _binding.SelectedItem = layout.Binding;
        RefreshFormats(layout.DisplayFormat);
        _x.Value = layout.ContentXPercent;
        _y.Value = layout.ContentYPercent;
        _fontSize.Value = layout.FontSize;
        _opacity.Value = layout.OpacityPercent;
        _widgetWidth.Value = layout.Width;
        _widgetHeight.Value = layout.Height;
        _alwaysOnTop.Checked = layout.AlwaysOnTop;
        _border.Checked = layout.ShowWidgetBorder;
        _color.Text = layout.AccentHex;
        _text.Text = layout.Text;
        foreach (var control in new Control[]
        {
            Caption("Binding"), _binding, Caption("X %"), _x, Caption("Y %"), _y,
            Caption("Font"), _fontSize, Caption("Opacity"), _opacity,
            _border, Caption("Accent"), _color, _text, Caption("Format"), _format,
            Caption("Width"), _widgetWidth, Caption("Height"), _widgetHeight, _alwaysOnTop
        })
            row.Controls.Add(control);
        if (_layout.Shapes != null || _layout.WebpBase64 != null)
        {
            foreach (Control control in row.Controls) control.Enabled = false;
            _opacity.Enabled = true;
            _alwaysOnTop.Enabled = true;
            row.Controls.Add(Caption("Imported visual — preview and opacity only / Εισαγόμενο γραφικό — προβολή και διαφάνεια"));
        }
        Controls.Add(row);

        var actions = new FlowLayoutPanel
        {
            Location = new Point(18, 498), Width = 745, Height = 68, AutoScroll = true, WrapContents = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        var save = new Button { Text = "Save / Αποθήκευση", Width = 155, Height = 34 };
        var saveAs = new Button { Text = "Save as / Νέο όνομα", Width = 180, Height = 34 };
        var preview = new Button { Text = "Open widget / Προβολή", Width = 180, Height = 34 };
        actions.Controls.Add(save);
        actions.Controls.Add(saveAs);
        actions.Controls.Add(preview);
        var center = new Button { Text = "Center / Κέντρο", AutoSize = true, Height = 34,
            Enabled = _layout.Shapes == null && _layout.WebpBase64 == null };
        center.Click += (_, _) => { _x.Value = 50; _y.Value = 50; };
        actions.Controls.Add(center);
        var revert = new Button { Text = "Revert / Επαναφορά", AutoSize = true, Height = 34 };
        revert.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Discard unsaved edits?", Text, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                var saved = OpsisWidgetDesigner.Read(_originalName);
                if (saved.Rows != null) throw new InvalidOperationException("The saved layout changed type. Reopen the designer.");
                _reviewed=OpsisWidgetDesigner.Copy(saved);
                _layout.FontFace=saved.FontFace;_layout.StringStyle=saved.StringStyle;_layout.StringAlign=saved.StringAlign;
                _layout.BarOrientation=saved.BarOrientation;_layout.BarFlip=saved.BarFlip;_layout.HistogramStart=saved.HistogramStart;
                _layout.Shapes=saved.Shapes;_layout.WebpBase64=saved.WebpBase64;
                _binding.SelectedItem = saved.Binding; RefreshFormats(saved.DisplayFormat);
                _x.Value = saved.ContentXPercent; _y.Value = saved.ContentYPercent; _fontSize.Value = saved.FontSize;
                _opacity.Value = saved.OpacityPercent; _border.Checked = saved.ShowWidgetBorder;
                _widgetWidth.Value = saved.Width; _widgetHeight.Value = saved.Height; _alwaysOnTop.Checked = saved.AlwaysOnTop;
                _color.Text = saved.AccentHex; _text.Text = saved.Text;
                RefreshPreview();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
        };
        actions.Controls.Add(revert);
        Controls.Add(actions);

        save.Click += (_, _) => Save(false);
        saveAs.Click += (_, _) => Save(true);
        preview.Click += (_, _) =>
        {
            try
            {
                Collect();
                using var widget = new OpsisCustomWidgetWindow(OpsisWidgetDesigner.Copy(_layout));
                widget.ShowDialog(this);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Opsis Widget Designer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };

        _binding.SelectedIndexChanged += (_, _) => RefreshFormats(_format.SelectedItem?.ToString());
        foreach (var control in new Control[] { _binding, _format, _color, _text, _border, _fontSize, _opacity })
        {
            switch (control)
            {
                case ComboBox combo: combo.SelectedIndexChanged += (_, _) => RefreshPreview(); break;
                case TextBox edit: edit.TextChanged += (_, _) => RefreshPreview(); break;
                case CheckBox check: check.CheckedChanged += (_, _) => RefreshPreview(); break;
                case NumericUpDown num: num.ValueChanged += (_, _) => RefreshPreview(); break;
            }
        }
        _x.ValueChanged += (_, _) => RefreshPosition();
        _y.ValueChanged += (_, _) => RefreshPosition();
        _canvas.Resize += (_, _) => RefreshPosition();
        FormClosed += (_, _) => _previewFont?.Dispose();
        RefreshPreview();
    }

    private void BuildComposite()
    {
        var grid = _composite = new DataGridView
        {
            Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            BackgroundColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary
        };
        grid.DefaultCellStyle.BackColor = UiTheme.Surface;
        grid.DefaultCellStyle.ForeColor = UiTheme.TextPrimary;
        grid.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "Binding", DataSource = new[] { "Clock", "Date", "Text", "CPU", "RAM", "Battery" } });
        grid.Columns.Add("Text", "Text / %1 template"); grid.Columns.Add("Accent", "Accent #RRGGBB"); grid.Columns.Add("Size", "Font");
        grid.Columns.Add("DisplayFormat", "Time/date format (blank = default)");
        grid.Columns.Add("FontFace", "Font family"); grid.Columns.Add("StringStyle", "Style"); grid.Columns.Add("StringAlign", "Alignment");
        grid.Columns.Add("BarOrientation", "Bar orientation"); grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "BarFlip", HeaderText = "Flip bar" });
        grid.Columns.Add("HistogramStart", "Histogram start");
        foreach(var name in new[]{"X","Y","W","H"})grid.Columns.Add(name,name+" px");
        void AddExisting(OpsisWidgetDesigner.Row row)
        {
            int index = grid.Rows.Add(row.Binding, row.Text, row.AccentHex, row.FontSize, row.DisplayFormat, row.FontFace, row.StringStyle, row.StringAlign, row.BarOrientation, row.BarFlip, row.HistogramStart,row.Bounds?.X,row.Bounds?.Y,row.Bounds?.Width,row.Bounds?.Height);
            if (row.Shapes != null || row.WebpBase64 != null)
            {
                grid.Rows[index].Tag = row;
                foreach(DataGridViewCell cell in grid.Rows[index].Cells)cell.ReadOnly=cell.ColumnIndex<11;
                grid.Rows[index].Cells[1].Value = row.Shapes != null ? "[Shape meter]" : "[Image meter]";
            }
        }
        foreach (var row in _layout.Rows!) AddExisting(row);
        var tools = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 108, WrapContents = true, Padding = new Padding(6), AutoScroll = true };
        _compositeWidth = new NumericUpDown { Minimum = 190, Maximum = 1200, Value = _layout.Width, Width = 75 };
        _compositeHeight = new NumericUpDown { Minimum = 80, Maximum = 700, Value = _layout.Height, Width = 75 };
        _opacity.Value = _layout.OpacityPercent;
        tools.Controls.Add(Caption("Width")); tools.Controls.Add(_compositeWidth);
        tools.Controls.Add(Caption("Height")); tools.Controls.Add(_compositeHeight);
        tools.Controls.Add(Caption("Opacity")); tools.Controls.Add(_opacity);
        void Button(string caption, Action action)
        {
            var b = new Button { Text = caption, AutoSize = true };
            b.Click += (_, _) => { try { action(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); } };
            tools.Controls.Add(b);
        }
        void Move(int direction)
        {
            grid.EndEdit();
            if (grid.SelectedRows.Count != 1) return;
            int index = grid.SelectedRows[0].Index, next = index + direction;
            if (next < 0 || next >= grid.Rows.Count) return;
            var values = grid.Rows[index].Cells.Cast<DataGridViewCell>().Select(c => c.Value!).ToArray();
            var tag = grid.Rows[index].Tag;
            bool readOnly = grid.Rows[index].ReadOnly;
            grid.Rows.RemoveAt(index); grid.Rows.Insert(next, values);
            grid.Rows[next].Tag = tag; grid.Rows[next].ReadOnly = readOnly;
            if(tag!=null)foreach(DataGridViewCell cell in grid.Rows[next].Cells)cell.ReadOnly=cell.ColumnIndex<11;
            grid.ClearSelection(); grid.Rows[next].Selected = true;
        }
        Button("+ Row", () => { if (grid.Rows.Count < 8) grid.Rows.Add("Text", "New row", "#00D2FF", 24); });
        Button("- Row", () => { if (grid.Rows.Count > 2 && grid.SelectedRows.Count == 1) grid.Rows.RemoveAt(grid.SelectedRows[0].Index); });
        Button("↑", () => Move(-1)); Button("↓", () => Move(1));
        Button("Free canvas / Ελεύθερη διάταξη",()=>
        {
            int y=0, height=(int)_compositeHeight!.Value, width=(int)_compositeWidth!.Value;
            for(int i=0;i<grid.Rows.Count;i++)
            {
                int bottom=(i+1)*height/grid.Rows.Count;
                var row=grid.Rows[i];row.Cells[11].Value=0;row.Cells[12].Value=y;row.Cells[13].Value=width;row.Cells[14].Value=bottom-y;y=bottom;
            }
        });
        Button("Stack / Στοίβαξη",()=>{foreach(DataGridViewRow row in grid.Rows)for(int i=11;i<=14;i++)row.Cells[i].Value=null;});
        Button("Save / Αποθήκευση", () => Save(false));
        Button("Save as / Αντίγραφο", () => Save(true));
        Button("Drag elements / Μετακίνηση στοιχείων",()=>
        {
            Collect();
            if(_layout.Rows!.Any(r=>r.Bounds==null))throw new InvalidOperationException("Enable Free canvas first / Ενεργοποιήστε πρώτα την ελεύθερη διάταξη.");
            var edited=OpsisWidgetDesigner.Copy(_layout);
            using var dialog=new Form { Text="Free canvas / Ελεύθερη διάταξη",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(780,520),MinimumSize=new Size(480,330) };
            using var picture=new PictureBox { Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.StretchImage,AccessibleName="Drag widget elements" };
            var buttons=new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=42,FlowDirection=FlowDirection.RightToLeft };
            buttons.Controls.Add(new Button { Text="Apply positions / Εφαρμογή",AutoSize=true,DialogResult=DialogResult.OK });
            buttons.Controls.Add(new Button { Text="Cancel / Ακύρωση",AutoSize=true,DialogResult=DialogResult.Cancel });
            dialog.Controls.Add(picture);dialog.Controls.Add(buttons);
            void DrawPreview(){var previous=picture.Image;picture.Image=OpsisCustomWidgetWindow.RenderPreview(edited);previous?.Dispose();picture.Invalidate();}
            int selected=-1; Point down=Point.Empty; OpsisWidgetDesigner.ElementBounds? origin=null;
            Rectangle Box(int i)=>OpsisWidgetDesigner.ScaleBounds(edited.Rows![i].Bounds!,edited.Width,edited.Height,picture.ClientRectangle);
            picture.Paint+=(_,e)=>{using var pen=new Pen(Color.DeepSkyBlue,2);for(int i=0;i<edited.Rows!.Length;i++){var rect=Box(i);e.Graphics.DrawRectangle(pen,rect);e.Graphics.DrawString((i+1).ToString(),SystemFonts.DefaultFont,Brushes.White,rect.Location);}};
            picture.MouseDown+=(_,e)=>{if(e.Button!=MouseButtons.Left)return;selected=Enumerable.Range(0,edited.Rows!.Length).Reverse().FirstOrDefault(i=>Box(i).Contains(e.Location),-1);if(selected<0)return;down=e.Location;origin=edited.Rows[selected].Bounds;picture.Capture=true;};
            picture.MouseMove+=(_,e)=>{if(selected<0 || origin==null || !picture.Capture || picture.Width==0 || picture.Height==0)return;var moved=OpsisWidgetDesigner.MoveBounds(origin,origin.X+(e.X-down.X)*edited.Width/picture.Width,origin.Y+(e.Y-down.Y)*edited.Height/picture.Height,edited.Width,edited.Height);edited.Rows![selected]=edited.Rows[selected] with { Bounds=moved };picture.Invalidate();};
            picture.MouseUp+=(_,_)=>{if(selected<0)return;selected=-1;origin=null;picture.Capture=false;DrawPreview();};
            try
            {
                DrawPreview();if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                for(int i=0;i<edited.Rows!.Length;i++){var b=edited.Rows[i].Bounds!;grid.Rows[i].Cells[11].Value=b.X;grid.Rows[i].Cells[12].Value=b.Y;grid.Rows[i].Cells[13].Value=b.Width;grid.Rows[i].Cells[14].Value=b.Height;}
            }
            finally {picture.Image?.Dispose();picture.Image=null;}
        });
        Button("Preview / Προβολή", () => { Collect(); using var image=OpsisCustomWidgetWindow.RenderPreview(_layout);using var preview=new Form{Text="Widget preview / Προεπισκόπηση",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(Math.Max(300,_layout.Width),Math.Max(160,_layout.Height))};preview.Controls.Add(new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Image=image});preview.ShowDialog(this); });
        Button("Revert / Επαναφορά", () =>
        {
            if (MessageBox.Show(this, "Discard unsaved edits?", Text, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            var saved = OpsisWidgetDesigner.Read(_originalName);
            if (saved.Rows == null) throw new InvalidOperationException("The saved layout changed type. Reopen the designer.");
            _reviewed=OpsisWidgetDesigner.Copy(saved);
            grid.CancelEdit(); grid.Rows.Clear();
            foreach (var row in saved.Rows) AddExisting(row);
            _compositeWidth.Value = saved.Width; _compositeHeight.Value = saved.Height; _opacity.Value = saved.OpacityPercent;
        });
        Controls.Add(grid); Controls.Add(tools);
    }

    private static Label Caption(string text) => new()
    {
        Text = text, AutoSize = true, TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(5, 9, 1, 0)
    };

    private void RefreshPosition()
    {
        if (_updating || _dragging) return;
        var (x, y) = OpsisWidgetDesigner.Position(_canvas.ClientSize.Width,
            _canvas.ClientSize.Height, _element.Width, _element.Height,
            (int)_x.Value, (int)_y.Value);
        _element.Location = new Point(x, y);
    }

    private void RefreshFormats(string? previous)
    {
        var binding = _binding.SelectedItem?.ToString() ?? "Text";
        _format.Items.Clear(); _format.Items.Add("Default");
        _format.Items.AddRange(OpsisWidgetDesigner.TemporalFormats(binding));
        _format.SelectedItem = previous != null && _format.Items.Contains(previous) ? previous : "Default";
        _format.Enabled = binding is "Clock" or "Date";
    }

    private string? SelectedFormat => _format.SelectedItem is string value && value != "Default" ? value : null;

    private void RefreshPreview()
    {
        if (_layout.Shapes != null || _layout.WebpBase64 != null) { _canvas.Invalidate(); return; }
        string binding = _binding.SelectedItem?.ToString() ?? "Text";
        string value = binding switch
        {
            "Clock" or "Date" => OpsisWidgetDesigner.FormatTemporal(binding, SelectedFormat, new DateTime(2026, 11, 24, 12, 34, 56)),
            "CPU" => "37.0", "RAM" => "62.0", "Battery" => "85", _ => _text.Text
        };
        string fallback = binding is "CPU" or "RAM" or "Battery" ? binding + " " + value + "%" : value;
        _element.Text = OpsisWidgetDesigner.FormatMeasureText(binding, _text.Text, value, fallback);
        try { _element.ForeColor = TextContrast.Readable(ColorTranslator.FromHtml(_color.Text), _element.BackColor); }
        catch (ArgumentException) { _element.ForeColor = UiTheme.TextSecondary; }
        if (_previewFont == null || Math.Abs(_previewFont.Size - (float)_fontSize.Value) > 0.05f)
        {
            var oldFont = _previewFont;
            _previewFont = OpsisCustomWidgetWindow.WidgetFont(_layout.FontFace, (int)_fontSize.Value, _layout.StringStyle);
            _element.Font = _previewFont;
            oldFont?.Dispose();
        }
        _element.BorderStyle = _border.Checked ? BorderStyle.FixedSingle : BorderStyle.None;
        _element.Width = Math.Min(290, Math.Max(190, _canvas.Width / 3));
        RefreshPosition();
    }

    private void Collect()
    {
        if (_composite != null)
        {
            _composite.EndEdit();
            _layout.Rows = _composite.Rows.Cast<DataGridViewRow>().Select(r =>
            {
                OpsisWidgetDesigner.ElementBounds? bounds=null;
                var values=Enumerable.Range(11,4).Select(i=>Convert.ToString(r.Cells[i].Value)).ToArray();
                if(values.Any(v=>!string.IsNullOrWhiteSpace(v)))
                {
                    if(values.Any(v=>!int.TryParse(v,out _)))throw new InvalidDataException("Enter all four integer coordinates.");
                    bounds=new(int.Parse(values[0]!),int.Parse(values[1]!),int.Parse(values[2]!),int.Parse(values[3]!));
                }
                if (r.Tag is OpsisWidgetDesigner.Row visual) return visual with { Bounds=bounds };
                if (!int.TryParse(Convert.ToString(r.Cells[3].Value), out int size)) throw new InvalidDataException("Invalid row font size.");
                return new OpsisWidgetDesigner.Row(Convert.ToString(r.Cells[0].Value) ?? "", Convert.ToString(r.Cells[1].Value) ?? "",
                    Convert.ToString(r.Cells[2].Value) ?? "", size,
                    OptionalCell(4), OptionalCell(5), OptionalCell(6), OptionalCell(7), OptionalCell(8), r.Cells[9].Value is true, OptionalCell(10), Bounds:bounds);
                string? OptionalCell(int index) => string.IsNullOrWhiteSpace(Convert.ToString(r.Cells[index].Value)) ? null : Convert.ToString(r.Cells[index].Value)!.Trim();
            }).ToArray();
            _layout.Width = (int)_compositeWidth!.Value; _layout.Height = (int)_compositeHeight!.Value;
            _layout.OpacityPercent = (int)_opacity.Value;
            OpsisWidgetDesigner.Validate(_layout); return;
        }
        _layout.Width = (int)_widgetWidth.Value;
        _layout.Height = (int)_widgetHeight.Value;
        _layout.AlwaysOnTop = _alwaysOnTop.Checked;
        _layout.ContentXPercent = (int)_x.Value;
        _layout.ContentYPercent = (int)_y.Value;
        _layout.FontSize = (int)_fontSize.Value;
        _layout.OpacityPercent = (int)_opacity.Value;
        _layout.Binding = _binding.SelectedItem?.ToString() ?? "Clock";
        if (_layout.Binding != "Text") { _layout.Shapes = null; _layout.WebpBase64 = null; }
        _layout.DisplayFormat = SelectedFormat;
        if (_layout.Binding is not ("CPU" or "RAM")) { _layout.BarOrientation = null; _layout.BarFlip = false; _layout.HistogramStart = null; }
        _layout.AccentHex = _color.Text.Trim();
        _layout.Text = _text.Text;
        _layout.ShowWidgetBorder = _border.Checked;
        OpsisWidgetDesigner.Validate(_layout);
    }

    private void Save(bool newName)
    {
        try
        {
            Collect();
            if (newName)
            {
                using var dialog = new Form
                {
                    Text = "Save widget as", Size = new Size(365, 145),
                    FormBorderStyle = FormBorderStyle.FixedDialog,
                    StartPosition = FormStartPosition.CenterParent,
                    MinimizeBox = false, MaximizeBox = false
                };
                var field = new TextBox { Left = 16, Top = 18, Width = 315, Text = _layout.Name + " Copy" };
                var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, Left = 225, Top = 54, Width = 105 };
                dialog.Controls.Add(field); dialog.Controls.Add(ok); dialog.AcceptButton = ok;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var copy = OpsisWidgetDesigner.Copy(_layout);
                copy.Name = field.Text.Trim();
                OpsisWidgetDesigner.Save(copy);
            }
            else { OpsisWidgetDesigner.UpdateReviewed(_originalName,_layout,_reviewed);_reviewed=OpsisWidgetDesigner.Copy(_layout); }
            MessageBox.Show(this, "Saved.", "Opsis Widget Designer", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Opsis Widget Designer", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
