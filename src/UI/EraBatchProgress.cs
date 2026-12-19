using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MotionDesk.UI;

// Determinate item-count progress, not an estimate of bytes or time.
// XP segmented Luna and Vista/7 Aero are independent authored visual profiles.
// Other shells retain the host theme until their own references are complete.
internal sealed class EraBatchProgress : Control
{
    private string _era="Opsis";
    private int _completed,_total=1;
    internal EraBatchProgress()
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        AccessibleRole=AccessibleRole.ProgressBar;
        TabStop=false;
        SetCounts(0,1);
    }
    internal void SetProfile(string era,bool high){_era=high?"Native":era;Invalidate();}
    internal void SetCounts(int completed,int total)
    {
        _total=Math.Max(1,total);_completed=Math.Clamp(completed,0,_total);
        AccessibleName=$"Completed items / Ολοκληρωμένα στοιχεία: {_completed}/{_total}";
        Invalidate();
        if(IsHandleCreated)AccessibilityNotifyClients(AccessibleEvents.NameChange,-1);
    }
    internal static float Fraction(int completed,int total)=>total<=0?0f:Math.Clamp(completed,0,total)/(float)total;
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Draw(e.Graphics,ClientRectangle,_era,_completed,_total,DeviceDpi/96f,SystemInformation.HighContrast);
    }
    internal static void Draw(Graphics g,Rectangle bounds,string era,int completed,int total,float scale,bool high)
    {
        if(bounds.Width<5||bounds.Height<5)return;
        float fraction=Fraction(completed,total);
        if(!high&&EraModernControlArt.Supports(era)){EraModernControlArt.Progress(g,bounds,era,fraction,scale);return;}
        bool classic=!high&&EraClassicControlArt.Supports(era);
        int inset=Math.Max(2,(int)Math.Round(2*scale));
        var track=Rectangle.Inflate(bounds,-1,-1);
        var inner=Rectangle.Inflate(track,-inset,-inset);
        if(inner.Width<=0||inner.Height<=0)return;
        int filled=(int)Math.Floor(inner.Width*fraction);
        if(!classic)
        {
            using var back=new SolidBrush(SystemColors.ControlLight);
            using var edge=new Pen(SystemColors.ControlDark);
            using var fill=new SolidBrush(SystemColors.Highlight);
            if(!high&&ProgressBarRenderer.IsSupported)
            {
                ProgressBarRenderer.DrawHorizontalBar(g,track);
                if(filled>0)ProgressBarRenderer.DrawHorizontalChunks(g,new Rectangle(inner.X,inner.Y,filled,inner.Height));
            }
            else
            {
                g.FillRectangle(back,track);g.DrawRectangle(edge,track.X,track.Y,track.Width-1,track.Height-1);
                if(filled>0)g.FillRectangle(fill,inner.X,inner.Y,filled,inner.Height);
            }
            return;
        }
        bool xp=era=="XP";
        using(var well=new LinearGradientBrush(track,xp?Color.FromArgb(222,221,214):Color.FromArgb(201,205,208),
            xp?Color.White:Color.FromArgb(248,249,250),90f))g.FillRectangle(well,track);
        using(var rim=new Pen(xp?Color.FromArgb(104,104,104):Color.FromArgb(145,150,155)))
            g.DrawRectangle(rim,track.X,track.Y,track.Width-1,track.Height-1);
        if(filled<=0)return;
        using var green=new LinearGradientBrush(inner,xp?Color.FromArgb(176,243,120):Color.FromArgb(178,242,161),
            xp?Color.FromArgb(40,161,29):Color.FromArgb(37,156,53),90f);
        green.InterpolationColors=new ColorBlend{Colors=xp?new[]{Color.FromArgb(185,247,139),Color.FromArgb(102,218,58),Color.FromArgb(36,168,17),Color.FromArgb(94,205,47)}:
            new[]{Color.FromArgb(199,248,184),Color.FromArgb(118,219,94),Color.FromArgb(34,159,46),Color.FromArgb(99,206,102)},Positions=new[]{0f,.45f,.52f,1f}};
        if(xp)
        {
            int block=Math.Max(3,(int)Math.Round(8*scale)),gap=Math.Max(1,(int)Math.Round(2*scale));
            for(int offset=0;offset<filled;offset+=block+gap)
                g.FillRectangle(green,inner.X+offset,inner.Y,Math.Min(block,filled-offset),inner.Height);
        }
        else g.FillRectangle(green,inner.X,inner.Y,filled,inner.Height);
    }
}
