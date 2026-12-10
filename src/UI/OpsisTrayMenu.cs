using System.Drawing;
using System.Windows.Forms;

namespace MotionDesk.UI;

// Reuse the live shared Opsis.UI palette; keep native keyboard, DPI and menu behaviour.
internal static class OpsisTrayMenu
{
    private static readonly OpsisUiTokens Tokens = new();
    private static Color Surface => SystemInformation.HighContrast ? SystemColors.Menu : Tokens.Surface;
    private static Color Hover => SystemInformation.HighContrast ? SystemColors.Highlight : Tokens.SurfaceHover;
    private static Color Border => SystemInformation.HighContrast ? SystemColors.WindowText : Tokens.Border;
    private static Color TextColor(bool enabled, bool selected) => !enabled
        ? (SystemInformation.HighContrast ? SystemColors.GrayText : Tokens.TextMuted)
        : (SystemInformation.HighContrast ? (selected ? SystemColors.HighlightText : SystemColors.MenuText) : Tokens.Text);

    private sealed class Palette : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Surface;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Hover;
        public override Color MenuItemPressedGradientMiddle => Hover;
        public override Color MenuItemPressedGradientEnd => Hover;
        public override Color MenuItemBorder => Border;
        public override Color MenuBorder => Border;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Border;
        public override Color CheckBackground => Surface;
        public override Color CheckSelectedBackground => Hover;
        public override Color CheckPressedBackground => Hover;
    }

    private sealed class RendererImpl : ToolStripProfessionalRenderer
    {
        internal RendererImpl() : base(new Palette()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = TextColor(e.Item.Enabled, e.Item.Selected);
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = TextColor(e.Item?.Enabled ?? true, e.Item?.Selected ?? false);
            base.OnRenderArrow(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            if (r.Width < 4 || r.Height < 4) return;
            using var brush = new SolidBrush(e.Item.Selected ? Hover : Surface);
            e.Graphics.FillRectangle(brush, r);
            var color = e.Item.Enabled && !SystemInformation.HighContrast ? Tokens.Accent : TextColor(e.Item.Enabled, e.Item.Selected);
            using var pen = new Pen(color, Math.Max(1f, r.Height / 9f));
            if (e.Item is ToolStripMenuItem { CheckState: CheckState.Indeterminate })
                e.Graphics.DrawLine(pen, r.Left + r.Width / 4f, r.Top + r.Height / 2f, r.Right - r.Width / 4f, r.Top + r.Height / 2f);
            else
                e.Graphics.DrawLines(pen, new[] {
                    new PointF(r.Left + r.Width * .20f, r.Top + r.Height * .50f),
                    new PointF(r.Left + r.Width * .42f, r.Top + r.Height * .72f),
                    new PointF(r.Left + r.Width * .82f, r.Top + r.Height * .25f) });
        }
    }

    private static readonly ToolStripRenderer Renderer = new RendererImpl();

    internal static void Attach(ToolStrip menu)
    {
        if (ReferenceEquals(menu.Renderer, Renderer)) return;
        menu.Renderer = Renderer;
        menu.ItemAdded += (_, e) => AttachSubmenu(e.Item);
        foreach (ToolStripItem item in menu.Items) AttachSubmenu(item);
    }

    private static void AttachSubmenu(ToolStripItem item)
    {
        if (item is not ToolStripDropDownItem submenu) return;
        // Dynamic submenus can be empty until their first opening.
        submenu.DropDownOpening -= OnSubmenuOpening;
        submenu.DropDownOpening += OnSubmenuOpening;
        if (submenu.HasDropDownItems) Attach(submenu.DropDown);
    }

    private static void OnSubmenuOpening(object? sender, EventArgs e)
    {
        if (sender is ToolStripDropDownItem submenu && submenu.HasDropDownItems)
            Attach(submenu.DropDown);
    }
}
