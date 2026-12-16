using System.Drawing.Drawing2D;

namespace MotionDesk.UI;

// Deterministic illustration, not a screenshot or claim of native blur.
// The same tint/shine formula as the custom caption. No background capture.
internal sealed class AeroWindowPreview : Panel
{
    private Color _tint=Color.FromArgb(124,181,222);
    private int _strength=35,_shine=55;
    private bool _enabled;
    internal AeroWindowPreview() => SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    internal void Configure(Color tint,int strength,int shine,bool enabled)
    { _tint=tint;_strength=Math.Clamp(strength,0,100);_shine=Math.Clamp(shine,0,100);_enabled=enabled;Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if(Width<100||Height<100)return;
        var g=e.Graphics;var state=g.Save();
        try
        {
            g.ScaleTransform(Width/480f,Height/232f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using var sky=new LinearGradientBrush(new Rectangle(0,0,480,232),Color.FromArgb(14,42,75),Color.FromArgb(84,163,198),35f);
            g.FillRectangle(sky,0,0,480,232);
            using var wave=new Pen(Color.FromArgb(50,Color.White),18);
            g.DrawBezier(wave,-40,220,150,-30,280,-35,520,160);
            g.DrawBezier(wave,-40,250,150,0,280,0,520,190);
            DrawWindow(g,new Rectangle(24,18,286,154),false);
            DrawWindow(g,new Rectangle(110,56,340,155),true);
        }
        finally {g.Restore(state);}
    }
    private void DrawWindow(Graphics g,Rectangle bounds,bool active)
    {
        bool high=SystemInformation.HighContrast;
        var baseTop=high?SystemColors.Control:active?Color.FromArgb(222,239,250):Color.FromArgb(199,210,220);
        var baseBottom=high?SystemColors.Control:active?Color.FromArgb(115,159,195):Color.FromArgb(130,145,160);
        var top=_enabled&&!high?WindowsAeroEffects.Blend(baseTop,_tint,_strength/2):baseTop;
        var bottom=_enabled&&!high?WindowsAeroEffects.Blend(baseBottom,_tint,_strength):baseBottom;
        var shadow=Rectangle.Offset(bounds,4,5);
        using var shadowBrush=new SolidBrush(Color.FromArgb(70,Color.Black));g.FillRectangle(shadowBrush,shadow);
        using var frame=new LinearGradientBrush(bounds,top,bottom,90f);g.FillRectangle(frame,bounds);
        using var border=new Pen(high?SystemColors.WindowText:Color.FromArgb(170,Color.White));g.DrawRectangle(border,bounds);
        if(_enabled&&!high&&_shine>0)
        {
            var band=new Rectangle(bounds.X+1,bounds.Y+1,bounds.Width-2,14);
            using var reflection=new LinearGradientBrush(band,Color.FromArgb(_shine*2,Color.White),Color.FromArgb(0,Color.White),90f);
            g.FillRectangle(reflection,band);
        }
        var content=new Rectangle(bounds.X+6,bounds.Y+30,bounds.Width-12,bounds.Height-36);
        using var white=new SolidBrush(high?SystemColors.Window:Color.FromArgb(250,252,254));g.FillRectangle(white,content);
        using var side=new SolidBrush(high?SystemColors.Control:Color.FromArgb(229,239,247));g.FillRectangle(side,content.X,content.Y,70,content.Height);
        using var line=new Pen(high?SystemColors.WindowText:Color.FromArgb(174,194,209));g.DrawRectangle(line,content);
        var ink=Services.TextContrast.Readable(Color.FromArgb(28,43,60),bottom);
        using var titleBrush=new SolidBrush(ink);
        using var font=new Font("Segoe UI",10f,FontStyle.Regular,GraphicsUnit.Pixel);
        g.DrawString(active?"Windows Aero — Explorer":"Inactive window",font,titleBrush,bounds.X+9,bounds.Y+8);
        for(int i=0;i<3;i++)
        {
            var b=new Rectangle(bounds.Right-75+i*23,bounds.Y+2,23,20);
            using var face=new SolidBrush(i==2?Color.FromArgb(185,61,51):bottom);g.FillRectangle(face,b);
            using var p=new Pen(i==2?Color.White:ink,1.3f);
            if(i==0)g.DrawLine(p,b.X+7,b.Y+13,b.X+16,b.Y+13);
            else if(i==1)g.DrawRectangle(p,b.X+7,b.Y+6,9,8);
            else {g.DrawLine(p,b.X+7,b.Y+6,b.X+16,b.Y+14);g.DrawLine(p,b.X+16,b.Y+6,b.X+7,b.Y+14);}
        }
        using var muted=new SolidBrush(high?SystemColors.WindowText:Color.FromArgb(120,151,174));
        for(int i=0;i<4;i++)g.FillRectangle(muted,content.X+10,content.Y+12+i*19,35+i*4,4);
        for(int i=0;i<3;i++)
        {
            int x=content.X+87+i*48,y=content.Y+20;
            using var folder=new SolidBrush(high?SystemColors.WindowText:Color.FromArgb(226,185,91));
            g.FillRectangle(folder,x,y,18,6);g.FillRectangle(folder,x,y+5,35,23);g.FillRectangle(muted,x,y+34,30,4);
        }
    }
}
