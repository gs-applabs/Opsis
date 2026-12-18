using System.Drawing;
using System.Windows.Forms;

namespace MotionDesk.UI;

// Historical menu rendering stays within the OPSIS context menu; actual
// command handlers, cancellation and keyboard selection are unchanged.
internal sealed class EraExplorerMenuRenderer : ToolStripProfessionalRenderer
{
    private sealed class Palette : ProfessionalColorTable
    {
        private readonly bool _xp;
        internal Palette(string era){_xp=era=="XP";UseSystemColors=false;}
        public override Color MenuBorder=>_xp?Color.Gray:Color.FromArgb(151,151,151);
        public override Color ToolStripDropDownBackground=>Color.White;
        public override Color MenuItemSelected=>_xp?Color.FromArgb(49,106,197):Color.FromArgb(222,239,252);
        public override Color MenuItemBorder=>_xp?Color.FromArgb(49,106,197):Color.FromArgb(125,162,206);
        public override Color ImageMarginGradientBegin=>_xp?Color.FromArgb(241,241,233):Color.FromArgb(240,240,240);
        public override Color ImageMarginGradientMiddle=>ImageMarginGradientBegin;
        public override Color ImageMarginGradientEnd=>ImageMarginGradientBegin;
        public override Color SeparatorDark=>Color.Gray;
        public override Color SeparatorLight=>Color.White;
    }
    private readonly string _era;
    internal EraExplorerMenuRenderer(string era):base(new Palette(era)){_era=era;RoundedEdges=false;}
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor=!e.Item.Enabled?Color.Gray:e.Item.Selected&&_era=="XP"?Color.White:Color.Black;
        base.OnRenderItemText(e);
    }
}
