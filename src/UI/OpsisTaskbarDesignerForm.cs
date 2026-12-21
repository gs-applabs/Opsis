using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.Widgets;

namespace MotionDesk.UI;

/// <summary>Visual preview and editor of Opsis' OWN replacement taskbar, not Explorer injection.</summary>
public sealed class OpsisTaskbarDesignerForm : Form
{
    private OpsisTaskbarDesigner.Profile _profile = OpsisTaskbarDesigner.Read();
    private readonly ComboBox _monitor = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly ComboBox _middle = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 145 };
    private readonly ComboBox _double = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 145 };
    private readonly ComboBox _volume = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 145 };
    private readonly System.Collections.Generic.List<string?> _monitorKeys = new() { null };
    private bool _loading;
    private readonly ComboBox _style = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 145 };
    private readonly CheckBox _hoverPreview = new() { Text = "Hover preview / Προεπισκόπηση με δείκτη", AutoSize = true };
    private readonly ComboBox _thumbnail = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ComboBox _edge = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly CheckBox _floating = new() { Text = "Floating", AutoSize = true };
    private readonly CheckBox _segmented = new() { Text = "Segmented", AutoSize = true };
    private readonly CheckBox _dynamic = new() { Text = "Dynamic length", AutoSize = true };
    private readonly NumericUpDown _margin = new() { Minimum = 0, Maximum = 32, Width = 74 };
    private readonly NumericUpDown _length = new() { Minimum = 40, Maximum = 100, Width = 74 };
    private readonly NumericUpDown _thickness = new() { Minimum = 36, Maximum = 112, Width = 74 };
    private readonly ComboBox _alignment = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly NumericUpDown _width = new() { Minimum = 72, Maximum = 240, Width = 74 };
    private readonly NumericUpDown _gap = new() { Minimum = 0, Maximum = 20, Width = 74 };
    private readonly NumericUpDown _opacity = new() { Minimum = 60, Maximum = 100, Width = 74 };
    private readonly CheckBox _taskView = new() { Text = "Task View", AutoSize = true };
    private readonly CheckBox _clock = new() { Text = "Clock", AutoSize = true };
    private readonly CheckBox _animate = new() { Text = "Pulse active app / Εφέ ενεργής εφαρμογής", AutoSize = true };
    private readonly NumericUpDown _speed = new() { Minimum = 180, Maximum = 800, Increment = 60, Width = 78 };
    private readonly TaskbarPlacementPreview _preview = new() { Height = 178, Dock = DockStyle.Bottom };
    private readonly NumericUpDown _sampleCount = new() { Minimum=0, Maximum=30, Value=3, Width=74 };
    private TaskbarPlacementPreview.Context? _placementContext;
    private OpsisTaskbarDesigner.EditReview? _review;
    private int _loadedMonitorIndex;
    private string? _placementError;
    private readonly Label _heading = new() { Dock = DockStyle.Top, AutoSize = false, Height = 62 };

    public OpsisTaskbarDesignerForm()
    {
        Text = "Opsis Taskbar Designer";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(710, 490);
        ClientSize = new Size(900, 660);
        AutoScaleMode=AutoScaleMode.Dpi;
        Font = UiTheme.FontBody;
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        // A single table owns the four regions. With overlapping docked
        // siblings, DrawToBitmap (and some layouts) painted the grid over
        // the header, diagram and footer even though Visible was true.
        var body=new TableLayoutPanel {Name="taskbar-designer-layout",Dock=DockStyle.Fill,ColumnCount=1,RowCount=4};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute,190));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _heading.Name="taskbar-designer-heading";_heading.Dock=DockStyle.Fill;_heading.AutoSize=true;
        _heading.Text = "Opsis Taskbar Designer";
        _heading.Padding = new Padding(12, 10, 10, 5);
        _heading.MaximumSize=new Size(850,0);
        var grid = new FlowLayoutPanel
        {
            Name="taskbar-designer-settings",Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true,
            Padding = new Padding(12, 10, 8, 8)
        };
        _style.Items.AddRange(new object[] { "Classic", "Compact", "Glass" });
        _alignment.Items.AddRange(new object[] { "Left", "Center" });
        _edge.Items.AddRange(new object[] { "Native", "Top", "Bottom", "Left", "Right" });
        _monitor.Items.Add("All monitors / Default");
        var displays = MonitorTopologyService.Current();
        foreach (var display in displays)
        {
            _monitorKeys.Add(OpsisTaskbarDesigner.MonitorKey(display, displays));
            _monitor.Items.Add(display.DeviceName + (display.Primary ? " (primary)" : ""));
        }
        _monitor.SelectedIndex = 0;
        _middle.Items.AddRange(OpsisTaskbarDesigner.Gestures.Cast<object>().ToArray());
        _double.Items.AddRange(OpsisTaskbarDesigner.Gestures.Cast<object>().ToArray());
        _volume.Items.AddRange(new object[] { "Windows", "Compact", "Large" });
        _middle.SelectedItem = _profile.EmptyMiddleClick; _double.SelectedItem = _profile.EmptyDoubleClick;
        _volume.SelectedItem = _profile.VolumeStyle;
        _thumbnail.Items.AddRange(new object[] { "Off", "Compact", "Large" });
        _thumbnail.SelectedItem = _profile.ThumbnailStyle;
        _hoverPreview.Checked = _profile.HoverPreview; _hoverPreview.Enabled = _profile.ThumbnailStyle != "Off";
        LoadGeometry(_profile);
        _style.SelectedItem = _profile.Style;
        _alignment.SelectedItem = _profile.Alignment;
        _width.Value = _profile.ButtonWidth;
        _gap.Value = _profile.ButtonGap;
        _opacity.Value = _profile.OpacityPercent;
        _taskView.Checked = _profile.ShowTaskView;
        _clock.Checked = _profile.ShowClock;
        _animate.Checked = _profile.ActiveButtonAnimation;
        _speed.Value = _profile.AnimationIntervalMs;

        grid.Controls.Add(Labeled("Monitor / Οθόνη", _monitor));
        var preset = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
        preset.Items.AddRange(OpsisTaskbarDesigner.BuiltInPresets.Cast<object>().ToArray());
        var loadPreset = new Button { Text = "Preview preset / Προεπισκόπηση", AutoSize = true, Height = 34 };
        preset.SelectedIndex = 0;
        loadPreset.Click += (_, _) =>
        {
            if (preset.SelectedItem is string name) LoadDraft(OpsisTaskbarDesigner.CreatePreset(name));
        };
        grid.Controls.Add(Labeled("Built-in style / Ενσωματωμένο στυλ", preset));
        grid.Controls.Add(loadPreset);
        grid.Controls.Add(Labeled("Empty area middle click", _middle));
        grid.Controls.Add(Labeled("Empty area double click", _double));
        grid.Controls.Add(Labeled("Volume flyout (Opsis)", _volume));
        var inherit = new Button { Text = "Inherit global / Κοινό προφίλ", AutoSize = true, Height = 34 };
        grid.Controls.Add(inherit);
        grid.Controls.Add(Labeled("Style", _style));
        grid.Controls.Add(Labeled("Alignment", _alignment));
        grid.Controls.Add(Labeled("Button width", _width));
        grid.Controls.Add(Labeled("Button gap", _gap));
        grid.Controls.Add(Labeled("Glass opacity %", _opacity));
        grid.Controls.Add(_taskView);
        grid.Controls.Add(_clock);
        grid.Controls.Add(_animate);
        grid.Controls.Add(Labeled("Pulse ms", _speed));
        grid.Controls.Add(Labeled("Window preview", _thumbnail));
        grid.Controls.Add(_hoverPreview);
        grid.Controls.Add(Labeled("Edge / Πλευρά", _edge));
        grid.Controls.Add(Labeled("Margin", _margin));
        grid.Controls.Add(Labeled("Length %", _length));
        grid.Controls.Add(Labeled("Thickness", _thickness));
        grid.Controls.Add(_floating); grid.Controls.Add(_segmented); grid.Controls.Add(_dynamic);
        grid.Controls.Add(Labeled(MainWindow.StudioText("Preview item count","Πλήθος στοιχείων προεπισκόπησης"),_sampleCount));
        var refreshPlacement=new Button {Text=MainWindow.StudioText("Refresh monitor geometry","Ανανέωση οθόνης"),AutoSize=true};
        refreshPlacement.Click+=(_,_)=>{CapturePlacementContext();DrawPreview();};
        grid.Controls.Add(refreshPlacement);
        _sampleCount.ValueChanged+=(_,_)=>DrawPreview();

        var actions = new FlowLayoutPanel {Name="taskbar-designer-actions", Dock=DockStyle.Fill, AutoSize=true, AutoSizeMode=AutoSizeMode.GrowAndShrink, WrapContents=true, Padding = new Padding(12, 7, 5, 5) };
        var apply = new Button {Name="taskbar-designer-apply",Text = "Apply / Εφαρμογή", Width = 145, Height = 34 };
        var restore = new Button { Text = "Default / Προεπιλογή", Width = 155, Height = 34 };
        var system = new Button { Text = "Windows taskbar settings", Width = 195, Height = 34 };
        var shellPicker = new Button { Text="Shell Picker / Επιλογή Shell", AutoSize=true };
        shellPicker.Click += (_,_) => { try { if(ShellPickerForm.Open(this)) Close(); } catch(Exception ex) { MessageBox.Show(this,ex.Message,"Shell Picker"); } };
        var reload=new Button {Text=MainWindow.StudioText("Reload saved","Επαναφόρτωση"),AutoSize=true};
        reload.Click+=(_,_)=>LoadMonitor(discardDraft:true);
        actions.Controls.Add(apply); actions.Controls.Add(restore); actions.Controls.Add(reload); actions.Controls.Add(system); actions.Controls.Add(shellPicker);
        _preview.Dock=DockStyle.Fill;
        body.Controls.Add(_heading,0,0);body.Controls.Add(grid,0,1);
        body.Controls.Add(_preview,0,2);body.Controls.Add(actions,0,3);
        body.ClientSizeChanged+=(_,_)=>{int width=Math.Max(180,body.ClientSize.Width-10);
            if(_heading.MaximumSize.Width!=width)_heading.MaximumSize=new Size(width,0);};
        Controls.Add(body);

        void Redraw() { if (_loading) return; FillProfile(); DrawPreview(); }
        _middle.SelectedIndexChanged += (_, _) => Redraw();
        _double.SelectedIndexChanged += (_, _) => Redraw();
        _volume.SelectedIndexChanged += (_, _) => Redraw();
        _monitor.SelectedIndexChanged += (_, _) => { if(!_loading)LoadMonitor(); };
        inherit.Click += (_, _) =>
        {
            if (_monitor.SelectedIndex <= 0) return;
            if (MessageBox.Show(this, "Remove this monitor override and inherit the global profile?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                if (WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold || SafeModeService.IsSafeMode) throw new InvalidOperationException("Compatibility review required.");
                if(_review==null)throw new InvalidOperationException("Reload the saved monitor profile.");
                OpsisTaskbarDesigner.SaveReviewed(_review,null);
                LoadMonitor(discardDraft:true); ReplacementTaskbar.RefreshSettings();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
        };
        _style.SelectedIndexChanged += (_, _) => Redraw();
        _alignment.SelectedIndexChanged += (_, _) => Redraw();
        _width.ValueChanged += (_, _) => Redraw();
        _gap.ValueChanged += (_, _) => Redraw();
        _opacity.ValueChanged += (_, _) => Redraw();
        _taskView.CheckedChanged += (_, _) => Redraw();
        _clock.CheckedChanged += (_, _) => Redraw();
        _animate.CheckedChanged += (_, _) => Redraw();
        _speed.ValueChanged += (_, _) => Redraw();
        _thumbnail.SelectedIndexChanged += (_, _) => { _hoverPreview.Enabled = _thumbnail.SelectedItem?.ToString() != "Off"; Redraw(); };
        _hoverPreview.CheckedChanged += (_, _) => Redraw();
        _edge.SelectedIndexChanged += (_, _) => Redraw();
        _margin.ValueChanged += (_, _) => Redraw();
        _length.ValueChanged += (_, _) => Redraw();
        _thickness.ValueChanged += (_, _) => Redraw();
        _floating.CheckedChanged += (_, _) => Redraw();
        _segmented.CheckedChanged += (_, _) => Redraw();
        _dynamic.CheckedChanged += (_, _) => Redraw();
        _preview.Resize += (_, _) => DrawPreview();
        apply.Click += (_, _) =>
        {
            try
            {
                if (WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold || SafeModeService.IsSafeMode)
                    throw new InvalidOperationException("Windows compatibility review is required.");
                FillProfile();
                if(_review==null)throw new InvalidOperationException("Reload the saved profile.");
                OpsisTaskbarDesigner.SaveReviewed(_review,_profile);
                LoadMonitor(discardDraft:true);
                ReplacementTaskbar.RefreshSettings();
                MessageBox.Show(this, "Opsis Taskbar profile saved.", "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        restore.Click += (_, _) => LoadDraft(OpsisTaskbarDesigner.Default);
        system.Click += (_, _) => TaskbarViewProfiles.OpenWindowsTaskbarSettings();
        LoadMonitor(discardDraft:true);
    }

    private static Control Labeled(string caption, Control input)
    {
        var column = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Width = Math.Max(125, input.Width + 12), Height = 65
        };
        column.Controls.Add(new Label { Text = caption, AutoSize = true, ForeColor = UiTheme.TextSecondary });
        column.Controls.Add(input);
        return column;
    }

    private void LoadMonitor(bool discardDraft=false)
    {
        int next=_monitor.SelectedIndex;
        if(next<0||next>=_monitorKeys.Count)return;
        if(!discardDraft && _review!=null && !OpsisTaskbarDesigner.Equivalent(_profile,_review.Effective))
        {
            if(MessageBox.Show(this,MainWindow.StudioText("Discard the unsaved draft before switching monitors?",
                "Απόρριψη των μη αποθηκευμένων αλλαγών πριν την αλλαγή οθόνης;"),Text,
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
            {
                _loading=true;try{_monitor.SelectedIndex=_loadedMonitorIndex;}finally{_loading=false;}
                return;
            }
        }
        try
        {
            var review=OpsisTaskbarDesigner.ReadEditReview(_monitorKeys[next]);
            _review=review;_loadedMonitorIndex=next;
            CapturePlacementContext();
            LoadDraft(OpsisTaskbarDesigner.Copy(review.Effective));
        }
        catch(Exception ex)
        {
            _loading=true;try{_monitor.SelectedIndex=_loadedMonitorIndex;}finally{_loading=false;}
            MessageBox.Show(this,ex.Message,Text);
        }
        DrawPreview();
    }

    private void CapturePlacementContext()
    {
        _placementContext=null;_placementError=null;
        try
        {
            var displays=MonitorTopologyService.Current();
            var key=_monitorKeys[_loadedMonitorIndex];
            var matches=key==null?displays.Where(d=>d.Primary).ToArray():
                displays.Where(d=>StringComparer.OrdinalIgnoreCase.Equals(OpsisTaskbarDesigner.MonitorKey(d,displays),key)).ToArray();
            if(matches.Length!=1)
            {
                _placementError=MainWindow.StudioText("Selected monitor no longer uniquely connected.","Η επιλεγμένη οθόνη δεν είναι πλέον μοναδικά συνδεδεμένη.");
                return;
            }
            var display=matches[0];
            var native=ReplacementTaskbar.ReadNativeTaskbarBounds().FirstOrDefault(r=>Screen.FromRectangle(r).DeviceName==display.DeviceName);
            var reserved=DeskStripHostEngine.TaskbarReservations().Where(r=>r.IntersectsWith(display.Bounds)).ToArray();
            string caption=(key==null?MainWindow.StudioText("Global draft • primary example","Κοινό προφίλ • κύρια οθόνη") :display.DeviceName)+
                $" · {display.Bounds.Width}×{display.Bounds.Height} · {display.Dpi} DPI";
            _placementContext=new(caption,display.Bounds,display.WorkingArea,native,display.Primary,reserved);
        }
        catch(Exception ex){_placementError=ex.Message;}
    }

    private void LoadDraft(OpsisTaskbarDesigner.Profile p)
    {
        _loading = true;
        try
        {
            _profile = p;
            _style.SelectedItem = p.Style; _alignment.SelectedItem = p.Alignment;
            _width.Value = p.ButtonWidth; _gap.Value = p.ButtonGap; _opacity.Value = p.OpacityPercent;
            _taskView.Checked = p.ShowTaskView; _clock.Checked = p.ShowClock;
            _animate.Checked = p.ActiveButtonAnimation; _speed.Value = p.AnimationIntervalMs;
            _thumbnail.SelectedItem = p.ThumbnailStyle; _middle.SelectedItem = p.EmptyMiddleClick;
            _hoverPreview.Checked = p.HoverPreview; _hoverPreview.Enabled = p.ThumbnailStyle != "Off";
            _double.SelectedItem = p.EmptyDoubleClick; _volume.SelectedItem = p.VolumeStyle;
            LoadGeometry(p);
        }
        finally { _loading = false; }
        DrawPreview();
    }

    private void LoadGeometry(OpsisTaskbarDesigner.Profile p)
    {
        _edge.SelectedItem = p.Edge; _floating.Checked = p.Floating; _segmented.Checked = p.Segmented;
        _dynamic.Checked = p.DynamicSize; _margin.Value = p.EdgeMargin; _length.Value = p.LengthPercent;
        _thickness.Value = p.Thickness;
    }

    private void FillProfile()
    {
        _profile.Style = _style.SelectedItem?.ToString() ?? "Classic";
        _profile.Alignment = _alignment.SelectedItem?.ToString() ?? "Left";
        _profile.ButtonWidth = (int)_width.Value;
        _profile.ButtonGap = (int)_gap.Value;
        _profile.OpacityPercent = (int)_opacity.Value;
        _profile.ShowTaskView = _taskView.Checked;
        _profile.ShowClock = _clock.Checked;
        _profile.ActiveButtonAnimation = _animate.Checked;
        _profile.AnimationIntervalMs = (int)_speed.Value;
        _profile.EmptyMiddleClick = _middle.SelectedItem?.ToString() ?? "None";
        _profile.EmptyDoubleClick = _double.SelectedItem?.ToString() ?? "None";
        _profile.VolumeStyle = _volume.SelectedItem?.ToString() ?? "Windows";
        _profile.ThumbnailStyle = _thumbnail.SelectedItem?.ToString() ?? "Off";
        _profile.HoverPreview = _hoverPreview.Checked && _profile.ThumbnailStyle != "Off";
        _profile.Edge = _edge.SelectedItem?.ToString() ?? "Native";
        _profile.Floating = _floating.Checked; _profile.Segmented = _segmented.Checked; _profile.DynamicSize = _dynamic.Checked;
        _profile.EdgeMargin = (int)_margin.Value; _profile.LengthPercent = (int)_length.Value;
        _profile.Thickness = (int)_thickness.Value;
        OpsisTaskbarDesigner.Validate(_profile);
    }

    private void DrawPreview()
    {
        if(_preview.IsDisposed)return;
        bool dirty=_review!=null&&!OpsisTaskbarDesigner.Equivalent(_profile,_review.Effective);
        string state=_review?.Key==null?MainWindow.StudioText("Global profile","Κοινό προφίλ"):
            _review.HasOverride?MainWindow.StudioText("Monitor override","Προφίλ οθόνης"):MainWindow.StudioText("Inherits global","Κληρονομεί κοινό προφίλ");
        _heading.Text=state+" · "+(dirty?MainWindow.StudioText("Unsaved draft","Μη αποθηκευμένες αλλαγές"):MainWindow.StudioText("Saved values","Αποθηκευμένες τιμές"))+
            Environment.NewLine+MainWindow.StudioText("Placement diagram from monitor snapshot and sample item count. DeskStrip retains priority; live compatibility and fullscreen guards still apply.",
                "Διάγραμμα από στιγμιότυπο οθόνης και ενδεικτικό πλήθος στοιχείων. Το DeskStrip έχει προτεραιότητα· ισχύουν οι έλεγχοι συμβατότητας και πλήρους οθόνης.")+
            (_placementError==null?"":Environment.NewLine+_placementError);
        _preview.SetPlacement(_placementContext==null?null:TaskbarPlacementPreview.Calculate(_profile,_placementContext,(int)_sampleCount.Value));
    }
}
