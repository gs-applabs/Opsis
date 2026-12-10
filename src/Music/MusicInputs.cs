using System.Drawing.Drawing2D;
using Opsis.UI;

namespace OpsisMusicOverlay;

// The OpsisUI drop-down shows texts; this keeps the objects behind them (display, audio device, preset).
internal sealed class ChoiceBox : FlatComboBox
{
    private object[] values = [];

    internal IReadOnlyList<object> Values => values;
    internal object? SelectedValue => SelectedIndex >= 0 && SelectedIndex < values.Length ? values[SelectedIndex] : null;

    // Replaces the list without raising SelectedIndexChanged.
    internal void SetValues(IEnumerable<object> items)
    {
        values = items.ToArray();
        SetItems(values.Select(item => item.ToString() ?? ""), -1);
    }
}

// One cell of the 3x3 position grid: still a radio button for keyboard and screen readers, drawn as an OpsisUI pill.
internal sealed class AnchorPill : RadioButton
{
    private bool hot;

    internal AnchorPill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Appearance = System.Windows.Forms.Appearance.Button;
        AutoSize = false;
        Cursor = Cursors.Hand;
        MouseEnter += (_, _) => { hot = true; Invalidate(); };
        MouseLeave += (_, _) => { hot = false; Invalidate(); };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var theme = OpsisTheme.Current;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? theme.Background);
        var bounds = new Rectangle(1, 1, Width - 3, Height - 3);
        using var path = MotionDesk.UI.UiTheme.RoundedPath(bounds, bounds.Height / 2);
        bool on = Checked && Enabled;
        using (var fill = new SolidBrush(on ? theme.Accent : hot && Enabled ? MotionDesk.UI.UiTheme.SurfaceHover : theme.Surface))
            g.FillPath(fill, path);
        using (var pen = new Pen(on ? theme.Accent : theme.Border))
            g.DrawPath(pen, path);
        TextRenderer.DrawText(g, Text, Font, bounds, on ? theme.OnAccent : Enabled ? theme.Text : theme.TextMuted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(bounds, -6, -4));
    }
}
