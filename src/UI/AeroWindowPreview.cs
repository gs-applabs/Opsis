using System.Drawing.Drawing2D;

namespace MotionDesk.UI;

// Deterministic illustration, not a screenshot or claim of native blur.
// The same tint/shine formula as the custom caption. No background capture.
internal sealed class AeroWindowPreview : Panel
{
    private Color _tint=Color.FromArgb(124,181,222);
    private int _strength=35,_shine=55;
    private bool _enabled, _rearActive;
    private int _optics=55;
    internal event Action<bool>? RearActivated;
    private static readonly Rectangle BackWindow=new(24,18,286,154),FrontWindow=new(110,56,340,155);
    internal void SetPreviewOptics(int amount,bool rearActive) { _optics=Math.Clamp(amount,0,100);_rearActive=rearActive;Invalidate(); }
    internal AeroWindowPreview()
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
        TabStop=true;Cursor=Cursors.Hand;
    }
    private void ActivateRear(bool rear)
    {
        if(_rearActive==rear)return;_rearActive=rear;Invalidate();RearActivated?.Invoke(rear);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);if(e.Button!=MouseButtons.Left||Width<=0||Height<=0)return;
        Focus();var p=new Point((int)(480f*e.X/Width),(int)(232f*e.Y/Height));
        if(_rearActive){if(!BackWindow.Contains(p)&&FrontWindow.Contains(p))ActivateRear(false);}
        else if(!FrontWindow.Contains(p)&&BackWindow.Contains(p))ActivateRear(true);
    }
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if(keyData is Keys.Left or Keys.Right){ActivateRear(keyData==Keys.Left);return true;}
        return base.ProcessDialogKey(keyData);
    }
    internal void Configure(Color tint,int strength,int shine,bool enabled)
    { _tint=tint;_strength=Math.Clamp(strength,0,100);_shine=Math.Clamp(shine,0,100);_enabled=enabled;Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if(Width<100||Height<100)return;
        var g=e.Graphics;var state=g.Save();
        try
        {
            // Render only an authored synthetic desktop. No screen/window capture.
            using var scene=new Bitmap(480,232,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using(var desktop=Graphics.FromImage(scene))
            {
                desktop.SmoothingMode=SmoothingMode.AntiAlias;
                using var sky=new LinearGradientBrush(new Rectangle(0,0,480,232),Color.FromArgb(14,42,75),Color.FromArgb(84,163,198),35f);
                desktop.FillRectangle(sky,0,0,480,232);
                using var wave=new Pen(Color.FromArgb(85,Color.White),18);
                desktop.DrawBezier(wave,-40,220,150,-30,280,-35,520,160);
                desktop.DrawBezier(wave,-40,250,150,0,280,0,520,190);
            }
            var back=BackWindow;var front=FrontWindow;
            void Layer(Rectangle bounds,bool active)
            {
                using var underlay=(Bitmap)scene.Clone();
                using var layer=Graphics.FromImage(scene);
                layer.SmoothingMode=SmoothingMode.AntiAlias;
                DrawWindow(layer,bounds,active,underlay);
            }
            if(_rearActive){Layer(front,false);Layer(back,true);}else{Layer(back,false);Layer(front,true);}
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(scene,ClientRectangle);
        }
        finally {g.Restore(state);}
    }
    private void DrawWindow(Graphics g,Rectangle bounds,bool active,Bitmap underlay)
    {
        bool high=SystemInformation.HighContrast;
        var baseTop=high?SystemColors.Control:active?Color.FromArgb(222,239,250):Color.FromArgb(199,210,220);
        var baseBottom=high?SystemColors.Control:active?Color.FromArgb(115,159,195):Color.FromArgb(130,145,160);
        var top=_enabled&&!high?WindowsAeroEffects.Blend(baseTop,_tint,_strength/2):baseTop;
        var bottom=_enabled&&!high?WindowsAeroEffects.Blend(baseBottom,_tint,_strength):baseBottom;
        var shadow=bounds;shadow.Offset(4,5);
        using var shadowBrush=new SolidBrush(Color.FromArgb(70,Color.Black));g.FillRectangle(shadowBrush,shadow);
        if(_enabled&&!high&&_optics>0)
        {
            // Downsample then interpolate an offset sample of the synthetic
            // underlay for a low-cost frosted/refracted preview. The opaque
            // client is painted afterwards so only the frame remains glass.
            int factor=1+_optics/12;
            using var reduced=new Bitmap(Math.Max(1,underlay.Width/factor),Math.Max(1,underlay.Height/factor));
            using(var small=Graphics.FromImage(reduced))
            {small.InterpolationMode=InterpolationMode.HighQualityBilinear;small.DrawImage(underlay,new Rectangle(0,0,reduced.Width,reduced.Height));}
            using var blurred=new Bitmap(underlay.Width,underlay.Height);
            using(var large=Graphics.FromImage(blurred))
            {large.InterpolationMode=InterpolationMode.HighQualityBicubic;large.DrawImage(reduced,new Rectangle(0,0,blurred.Width,blurred.Height));}
            int shift=1+_optics/15;
            var src=new Rectangle(Math.Clamp(bounds.X+shift,0,blurred.Width-bounds.Width),
                Math.Clamp(bounds.Y-shift,0,blurred.Height-bounds.Height),bounds.Width,bounds.Height);
            g.DrawImage(blurred,bounds,src,GraphicsUnit.Pixel);
            int alpha=Math.Clamp(210-_optics+(active?0:25),90,235);
            using var glaze=new LinearGradientBrush(bounds,Color.FromArgb(alpha,top),Color.FromArgb(alpha,bottom),90f);
            g.FillRectangle(glaze,bounds);
        }
        else {using var frame=new LinearGradientBrush(bounds,top,bottom,90f);g.FillRectangle(frame,bounds);}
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
