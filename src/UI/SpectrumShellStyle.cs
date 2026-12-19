using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

// Palette and accent geometry shared by the existing Spectrum owners and schematic.
// These are opaque, deterministic surfaces, not a second composition engine.
internal static class SpectrumShellStyle
{
    internal sealed record Palette(Color Base,Color Surface,Color Hover,Color Selected,Color Ink,Color Edge,Color Cyan,Color Violet);
    internal static Palette For(bool dark) => dark
        ? new(Color.FromArgb(21,29,48),Color.FromArgb(32,44,68),Color.FromArgb(43,57,84),Color.FromArgb(46,66,100),
            Color.FromArgb(239,246,255),Color.FromArgb(116,139,176),Color.FromArgb(99,224,235),Color.FromArgb(181,162,255))
        : new(Color.FromArgb(229,236,249),Color.FromArgb(249,251,255),Color.FromArgb(220,232,248),Color.FromArgb(205,222,247),
            Color.FromArgb(25,36,64),Color.FromArgb(88,109,153),Color.FromArgb(0,104,121),Color.FromArgb(91,59,160));
    internal static Palette Current => For(UiTheme.PageBackground.GetBrightness()<.5f);
    internal static void Ribbon(Graphics g,Rectangle bounds,Palette p)
    {
        if(bounds.Width<2||bounds.Height<2)return;
        using var fill=new LinearGradientBrush(bounds,p.Cyan,p.Violet,0f);
        g.FillRectangle(fill,bounds);
    }
    internal static void ActiveMark(Graphics g,Rectangle bounds,Palette p,bool vertical)
    {
        if(bounds.Width<8||bounds.Height<8)return;
        int length=Math.Max(4,(vertical?bounds.Height:bounds.Width)/2);
        var mark=vertical?new Rectangle(bounds.Left+2,bounds.Top+(bounds.Height-length)/2,3,length):
            new Rectangle(bounds.Left+(bounds.Width-length)/2,bounds.Bottom-4,length,3);
        using var fill=new SolidBrush(p.Cyan);g.FillRectangle(fill,mark);
    }
    internal static void ApplyButton(Button button,Palette p,bool selected)
    {
        button.FlatStyle=FlatStyle.Flat;button.UseVisualStyleBackColor=false;
        button.BackColor=selected?p.Selected:p.Surface;
        button.ForeColor=p.Ink;
        button.FlatAppearance.BorderSize=1;
        button.FlatAppearance.BorderColor=selected?p.Cyan:p.Edge;
        button.FlatAppearance.MouseOverBackColor=p.Hover;
        button.FlatAppearance.MouseDownBackColor=p.Selected;
    }
    internal static int RailWidth(int width,int dpi)
    {
        int scale=Math.Clamp(dpi,48,384);
        int upper=Math.Max(110,220*scale/96);
        // Keep the primary results usable even in a narrow work area.
        int lower=Math.Min(Math.Max(80,110*scale/96),Math.Max(80,width/3));
        return Math.Clamp(width/3,lower,upper);
    }
}
