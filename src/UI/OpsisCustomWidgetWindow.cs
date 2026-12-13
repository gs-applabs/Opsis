using System;
using System.Drawing;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>
/// Small, standalone user-designed widget, powered by the same WinForms
/// process/theme as Opsis. No WebView2, plugin DLLs, polling threads or scripts.
/// </summary>
public sealed class OpsisCustomWidgetWindow : Form
{
    private readonly OpsisWidgetDesigner.Layout _layout;
    private readonly Label _content;
    private readonly System.Collections.Generic.List<(Label Label, OpsisWidgetDesigner.Row Row)> _rows = new();
    private static readonly HashSet<OpsisCustomWidgetWindow> OpenWindows = new();
    private static System.Windows.Forms.Timer? _refresh;
    private static int _refreshCursor;
    private readonly bool _dynamic;
    private readonly bool _previewOnly;
    private bool _hiddenForSession;
    private string? _savedDesignName;
    private static bool _startupRestored;
    private bool _registered, _resourcesDisposed;
    private static bool Permitted => RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.Widgets) &&
        !WindowsUpdateGuard.RequiresReview && !WindowsUpdateGuard.RuntimeHold;
    private static bool NeedsRefresh => Permitted && OpenWindows.Any(w => !w.IsDisposed && w.Visible && w._dynamic);
    internal static void ReconcileSession()
    {
        foreach (var window in OpenWindows.ToArray())
        {
            if (window.IsDisposed) continue;
            if (!Permitted && window.Visible) { window._hiddenForSession = true; window.Hide(); }
            else if (Permitted && window._hiddenForSession) { window._hiddenForSession = false; window.Show(); window.UpdateText(); }
        }
        SyncRefresh();
    }
    internal static void CloseForHost()
    {
        // Hidden suspended windows still own controls, fonts and subscriptions.
        var timer = _refresh;
        _refresh = null; _refreshCursor = 0;
        var failures = new List<Exception>();
        try { timer?.Dispose(); } catch (Exception ex) { failures.Add(ex); }
        foreach (var window in OpenWindows.ToArray())
        {
            try { if (!window.IsDisposed) window.Close(); }
            catch (Exception ex) { failures.Add(ex); }
            try { if (!window.IsDisposed) window.Dispose(); }
            catch (Exception ex) { failures.Add(ex); }
        }
        if (OpenWindows.Count != 0 || _refresh != null)
            failures.Add(new InvalidOperationException("Custom widget resources remain after terminal cleanup."));
        if (failures.Count != 0) throw new AggregateException(failures);
    }
    private static void SyncRefresh()
    {
        if (!NeedsRefresh)
        {
            _refresh?.Dispose(); _refresh = null; _refreshCursor = 0; return;
        }
        if (_refresh != null) return;
        _refresh = new System.Windows.Forms.Timer { Interval = PerformanceProfile.ForFeature(PerfFeature.Widgets).CustomWidgetRefreshMs };
        _refresh.Tick += (_, _) =>
        {
            if (!Permitted) { ReconcileSession(); return; }
            var budget = PerformanceProfile.ForFeature(PerfFeature.Widgets);
            if (_refresh != null && _refresh.Interval != budget.CustomWidgetRefreshMs)
                _refresh.Interval = budget.CustomWidgetRefreshMs;
            var eligible = OpenWindows.Where(window => window.Visible && !window.IsDisposed && window._dynamic).ToArray();
            ResourceEvidence.RunBudgetedBatch(eligible, ref _refreshCursor, TimeSpan.FromMilliseconds(budget.CustomWidgetWorkMs),
                window =>
                {
                    if (window.IsDisposed || !window.Visible) return;
                    try { window.UpdateText(); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                });
        };
        _refresh.Start();
    }
    internal static void OpenSaved(string name)
    {
        if (!Permitted) throw new InvalidOperationException("Widgets are suspended or compatibility review is required.");
        var existing = OpenWindows.FirstOrDefault(w => !w.IsDisposed &&
            string.Equals(w._savedDesignName, name, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.Show();
            existing.Activate();
            return;
        }
        var layout = OpsisWidgetDesigner.Read(name);
        var window = new OpsisCustomWidgetWindow(layout) { _savedDesignName = layout.Name };
        try { window.Show(); } // independent of management-window lifetime
        catch { window.Dispose(); throw; }
    }

    internal static string[] VisibleSavedWidgetNames() => OpenWindows.Where(w => !w.IsDisposed && w.Visible && w.IsHandleCreated && w._savedDesignName != null)
        .Select(w => w._savedDesignName!).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();

    internal static void RestoreStartupWidgets()
    {
        if (_startupRestored || !Permitted) return;
        _startupRestored = true;
        foreach (var name in OpsisWidgetDesigner.NormalizeStartupNames(AppSettings.Peek().StartupCustomWidgets))
        {
            try { OpenSaved(name); }
            catch (Exception ex) { RotatingLogger.Write("Custom widget startup failed: " + ex.Message); }
        }
    }

    internal static Font WidgetFont(string? face, int size, string? style)
    {
        var fontStyle = style switch { "Bold" => FontStyle.Bold, "Italic" => FontStyle.Italic,
            "BoldItalic" => FontStyle.Bold | FontStyle.Italic, _ => FontStyle.Regular };
        try { return new Font(face ?? "Segoe UI Variable Display", size, fontStyle); }
        catch (ArgumentException) { return new Font(SystemFonts.MessageBoxFont!.FontFamily, size, FontStyle.Regular); }
    }

    internal static ContentAlignment WidgetAlignment(string? align) => align switch
    { "Left" => ContentAlignment.MiddleLeft, "Right" => ContentAlignment.MiddleRight, _ => ContentAlignment.MiddleCenter };

    internal static Rectangle BarFill(Rectangle bounds, double percent, string orientation, bool flip)
    {
        if (!double.IsFinite(percent)) percent = 0;
        percent = Math.Clamp(percent, 0, 100) / 100;
        if (orientation == "Vertical")
        {
            int height = (int)Math.Round(bounds.Height * percent);
            return new Rectangle(bounds.X, flip ? bounds.Y : bounds.Bottom - height, bounds.Width, height);
        }
        int width = (int)Math.Round(bounds.Width * percent);
        return new Rectangle(flip ? bounds.Right - width : bounds.X, bounds.Y, width, bounds.Height);
    }

    internal static Rectangle HistogramColumn(Rectangle area, int age, int capacity, double percent, bool right, bool flip)
    {
        if (capacity < 1 || age < 0 || age >= capacity || area.Width < 1 || area.Height < 1) return Rectangle.Empty;
        int slot = right ? capacity - 1 - age : age;
        int x = area.X + slot * area.Width / capacity;
        int end = area.X + (slot + 1) * area.Width / capacity;
        return BarFill(new Rectangle(x, area.Y, end - x, area.Height), percent, "Vertical", flip);
    }

    internal static void PaintShapes(Graphics graphics, Rectangle area, int width, int height, OpsisWidgetDesigner.ShapeSpec[] shapes)
    {
        if (area.Width <= 0 || area.Height <= 0) return;
        float scale = Math.Min((float)area.Width / width, (float)area.Height / height);
        float ox = area.X + (area.Width - width * scale) / 2, oy = area.Y + (area.Height - height * scale) / 2;
        var state = graphics.Save();
        try
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.SetClip(area, System.Drawing.Drawing2D.CombineMode.Intersect);
            foreach (var shape in shapes)
            {
                var bounds = new RectangleF(ox + shape.X * scale, oy + shape.Y * scale, shape.Width * scale, shape.Height * scale);
                using var brush = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Highlight :
                    Color.FromArgb(unchecked((int)Convert.ToUInt32(shape.Fill[1..],16))));
                using var pen = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText :
                    Color.FromArgb(unchecked((int)Convert.ToUInt32(shape.Stroke[1..],16))), Math.Max(.1f, shape.StrokeWidth * scale));
                if (shape.Kind == "Ellipse")
                { graphics.FillEllipse(brush,bounds); if (shape.StrokeWidth > 0) graphics.DrawEllipse(pen,bounds); }
                else
                { graphics.FillRectangle(brush,bounds); if (shape.StrokeWidth > 0) graphics.DrawRectangle(pen,bounds.X,bounds.Y,bounds.Width,bounds.Height); }
            }
        }
        finally { graphics.Restore(state); }
    }

    internal static void PaintWidgetImage(Graphics graphics, Rectangle area, Image image)
    {
        if (area.Width <= 0 || area.Height <= 0) return;
        float scale = Math.Min((float)area.Width / image.Width,(float)area.Height / image.Height);
        float w = image.Width * scale, h = image.Height * scale;
        graphics.DrawImage(image,new RectangleF(area.X+(area.Width-w)/2,area.Y+(area.Height-h)/2,w,h));
    }

    private sealed class MeterLabel : Label
    {
        internal string? Orientation;
        internal bool Flip;
        internal double Percent;
        internal string? HistogramStart;
        internal OpsisWidgetDesigner.ShapeSpec[]? Shapes;
        internal int ShapeWidth, ShapeHeight;
        internal Bitmap? SkinImage;
        protected override void Dispose(bool disposing) { if (disposing) { SkinImage?.Dispose(); SkinImage = null; } base.Dispose(disposing); }
        private readonly Queue<double> _history = new();
        private const int HistoryCapacity = 120;
        internal void Sample(double percent)
        {
            Percent = percent;
            if (HistogramStart != null)
            {
                if (_history.Count >= HistoryCapacity) _history.Dequeue();
                _history.Enqueue(percent);
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (SkinImage != null) { PaintWidgetImage(e.Graphics, ClientRectangle, SkinImage); return; }
            if (Shapes != null) { PaintShapes(e.Graphics, ClientRectangle, ShapeWidth, ShapeHeight, Shapes); return; }
            if (Orientation == null) { base.OnPaint(e); return; }
            var area = Rectangle.Inflate(ClientRectangle, -4, -4);
            if (area.Width <= 0 || area.Height <= 0) return;
            using var track = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Window : UiTheme.SurfaceHover);
            using var fill = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Highlight : ForeColor);
            e.Graphics.FillRectangle(track, area);
            if (HistogramStart == null) e.Graphics.FillRectangle(fill, BarFill(area, Percent, Orientation, Flip));
            else
            {
                int capacity = Math.Min(HistoryCapacity, area.Width);
                int age = 0;
                foreach (double value in _history.Reverse().Take(capacity))
                    e.Graphics.FillRectangle(fill, HistogramColumn(area, age++, capacity, value, HistogramStart == "Right", Flip));
            }
        }
    }

    public OpsisCustomWidgetWindow(OpsisWidgetDesigner.Layout layout) : this(layout, false) { }

    private OpsisCustomWidgetWindow(OpsisWidgetDesigner.Layout layout, bool previewOnly)
    {
        _previewOnly = previewOnly;
        if (!previewOnly && !Permitted) throw new InvalidOperationException("Widgets are suspended or compatibility review is required.");
        layout = OpsisWidgetDesigner.Copy(layout);
        _layout = layout;
        _dynamic = layout.Rows is { Length: > 0 } rowsData ? rowsData.Any(r => r.Binding != "Text") : layout.Binding != "Text";
        Text = "Opsis Widget — " + layout.Name;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(layout.Width, layout.Height);
        MinimumSize = new Size(190, 80);
        TopMost = !previewOnly && layout.AlwaysOnTop;
        Opacity = previewOnly ? 1 : layout.OpacityPercent / 100.0;
        FormBorderStyle = previewOnly ? FormBorderStyle.None : FormBorderStyle.SizableToolWindow;
        if (previewOnly) ClientSize = new Size(layout.Width, layout.Height);
        BackColor = UiTheme.Surface;
        var accent = ColorTranslator.FromHtml(layout.AccentHex);
        _content = new MeterLabel
        {
            Orientation = layout.BarOrientation, Flip = layout.BarFlip, HistogramStart = layout.HistogramStart,
            Shapes = layout.Shapes, ShapeWidth = layout.Width, ShapeHeight = layout.Height,
            SkinImage = layout.WebpBase64 == null ? null : OpsisWidgetDesigner.DecodeWidgetWebp(layout.WebpBase64),
            AutoSize = false,
            Size = new Size(Math.Min(330, Math.Max(160, layout.Width - 40)), Math.Min(115, Math.Max(60, layout.Height - 30))),
            TextAlign = WidgetAlignment(layout.StringAlign),
            ForeColor = accent,
            BackColor = UiTheme.Surface,
            Font = WidgetFont(layout.FontFace, layout.FontSize, layout.StringStyle),
            AutoEllipsis = true,
            BorderStyle = layout.ShowWidgetBorder ? BorderStyle.FixedSingle : BorderStyle.None
        };
        Controls.Add(_content);
        void PositionContent()
        {
            if (layout.Shapes != null || layout.WebpBase64 != null) { _content.Bounds = ClientRectangle; return; }
            var (x, y) = OpsisWidgetDesigner.Position(ClientSize.Width, ClientSize.Height,
                _content.Width, _content.Height, layout.ContentXPercent, layout.ContentYPercent);
            _content.Location = new Point(x, y);
        }
        Resize += (_, _) => PositionContent();
        PositionContent();
        if (layout.Rows is { Length: > 0 } rows)
        {
            _content.Visible = false;
            bool free = rows.All(r=>r.Bounds!=null);
            var canvas = free ? new Panel { Dock=DockStyle.Fill,BackColor=UiTheme.Surface } : null;
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length,
                Padding = new Padding(8), BackColor = UiTheme.Surface };
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var label = new MeterLabel { Orientation = row.BarOrientation, Flip = row.BarFlip, HistogramStart = row.HistogramStart, Dock = free?DockStyle.None:DockStyle.Fill, TextAlign = WidgetAlignment(row.StringAlign), AutoEllipsis = true,
                    ForeColor = ColorTranslator.FromHtml(row.AccentHex), Font = WidgetFont(row.FontFace, row.FontSize, row.StringStyle),
                    BackColor = UiTheme.Surface,
                    Shapes = row.Shapes, ShapeWidth = row.VisualWidth ?? layout.Width,
                    ShapeHeight = row.VisualHeight ?? layout.Height,
                    SkinImage = row.WebpBase64 == null ? null : OpsisWidgetDesigner.DecodeWidgetWebp(row.WebpBase64),
                    AccessibleName = row.Shapes != null ? "Shape meter" : row.WebpBase64 != null ? "Image meter" : row.Binding };
                float totalWeight = rows.Sum(r => r.VisualHeight ?? 100);
                table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f * (row.VisualHeight ?? 100) / totalWeight));
                if(free) { canvas!.Controls.Add(label); label.BringToFront(); }
                else table.Controls.Add(label, 0, i);
                _rows.Add((label, row));
            }
            if(free)
            {
                table.Dispose();
                void Arrange()
                {
                    foreach(var (label,row) in _rows)
                        label.Bounds=OpsisWidgetDesigner.ScaleBounds(row.Bounds!,layout.Width,layout.Height,canvas!.ClientRectangle);
                }
                canvas!.Resize+=(_,_)=>Arrange(); Controls.Add(canvas);canvas.BringToFront();Arrange();
            }
            else { Controls.Add(table); table.BringToFront(); }
        }
        if (previewOnly)
        {
            RefreshTheme();
            UpdateText();
            return; // No open-window registration, theme subscription or sampling timer.
        }
        Shown += (_, _) =>
        {
            if (!_registered) { OpenWindows.Add(this); _registered = true; ThemeManager.Changed += RefreshTheme; }
            RefreshTheme(); UpdateText(); ReconcileSession();
        };
        VisibleChanged += (_, _) => { if (_registered) SyncRefresh(); };
    }

    private void RefreshTheme()
    {
        if (IsDisposed || Disposing) return;
        var surface = SystemInformation.HighContrast ? SystemColors.Window : UiTheme.Surface;
        BackColor = surface;
        _content.BackColor = surface;
        _content.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : TextContrast.Readable(ColorTranslator.FromHtml(_layout.AccentHex), surface);
        foreach (var (label, row) in _rows)
        {
            label.BackColor = surface;
            if (label.Parent != null) label.Parent.BackColor = surface;
            label.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : TextContrast.Readable(ColorTranslator.FromHtml(row.AccentHex), surface);
        }
        Opacity = _previewOnly || SystemInformation.HighContrast ? 1 : _layout.OpacityPercent / 100.0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_resourcesDisposed)
        {
            _resourcesDisposed = true;
            if (_registered) { _registered = false; OpenWindows.Remove(this); ThemeManager.Changed -= RefreshTheme; SyncRefresh(); }
            _content?.Font.Dispose();
            foreach (var entry in _rows) entry.Label.Font.Dispose();
        }
        base.Dispose(disposing);
    }

    // Use the exact native controls and renderer, with deterministic sample data.
    // The returned image belongs to the caller. No widget is launched or registered.
    public static Bitmap RenderPreview(OpsisWidgetDesigner.Layout layout)
    {
        using var widget = new OpsisCustomWidgetWindow(layout, true);
        widget.PerformLayout();
        var bitmap = new Bitmap(widget.ClientSize.Width, widget.ClientSize.Height);
        try { widget.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); return bitmap; }
        catch { bitmap.Dispose(); throw; }
    }

    private void UpdateText()
    {
        if (_previewOnly)
        {
            void Sample(Label label, string binding, string text, string? format)
            {
                string value = binding switch
                {
                    "Clock" or "Date" => OpsisWidgetDesigner.FormatTemporal(binding, format, new DateTime(2026, 6, 15, 14, 30, 0)),
                    "CPU" => "42.0", "RAM" => "58.0", "Battery" => "76", _ => text
                };
                string fallback = binding is "CPU" or "RAM" or "Battery" ? binding + " " + value + "%" : value;
                label.Text = OpsisWidgetDesigner.FormatMeasureText(binding, text, value, fallback);
                if (label is MeterLabel { Orientation: not null } meter)
                {
                    double percent = binding == "CPU" ? 42 : 58;
                    if (meter.HistogramStart != null)
                        for (int i = 0; i < 80; i++) meter.Sample(Math.Clamp(percent + Math.Sin(i * .31) * 18, 0, 100));
                    else meter.Sample(percent);
                }
            }
            if (_rows.Count > 0) foreach (var entry in _rows) Sample(entry.Label, entry.Row.Binding, entry.Row.Text, entry.Row.DisplayFormat);
            else Sample(_content, _layout.Binding, _layout.Text, _layout.DisplayFormat);
            return;
        }
        try
        {
            var needsSystem = _rows.Count > 0 ? _rows.Any(x => x.Row.Binding is "CPU" or "RAM") : _layout.Binding is "CPU" or "RAM";
            var system = needsSystem ? SystemMonitorService.Instance.GetSnapshot() : default;
            var now = DateTime.Now;
            string Value(string binding, string text, string? format)
            {
                string value = binding switch
                {
                    "Clock" or "Date" => OpsisWidgetDesigner.FormatTemporal(binding, format, now),
                    "CPU" => $"{system.CpuPercent:0.0}",
                    "RAM" => system.TotalMemoryMb > 0
                        ? $"{(system.TotalMemoryMb - system.AvailableMemoryMb) / system.TotalMemoryMb * 100:0.0}" : "—",
                    "Battery" => SystemInformation.PowerStatus.BatteryLifePercent is >= 0 and <= 1
                        ? $"{SystemInformation.PowerStatus.BatteryLifePercent * 100:0}" : "—",
                    _ => text
                };
                string fallback = binding is "CPU" or "RAM" or "Battery"
                    ? binding + " " + value + (value == "—" ? "" : "%") : value;
                return OpsisWidgetDesigner.FormatMeasureText(binding, text, value, fallback);
            }
            void Update(Label label, string binding, string text, string? format)
            {
                label.Text = Value(binding, text, format);
                if (label is MeterLabel { Orientation: not null } meter)
                {
                    meter.Sample(binding == "CPU" ? system.CpuPercent :
                        system.TotalMemoryMb > 0 ? (system.TotalMemoryMb - system.AvailableMemoryMb) / system.TotalMemoryMb * 100 : 0);
                    meter.AccessibleName = label.Text;
                    meter.Invalidate();
                }
            }
            if (_rows.Count > 0)
                foreach (var entry in _rows) Update(entry.Label, entry.Row.Binding, entry.Row.Text, entry.Row.DisplayFormat);
            else Update(_content, _layout.Binding, _layout.Text, _layout.DisplayFormat);
        }
        catch (Exception)
        {
            if (_rows.Count > 0) foreach (var entry in _rows) entry.Label.Text = entry.Row.Binding + " —";
            else _content.Text = _layout.Binding + " —";
        }
    }
}
