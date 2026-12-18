using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MotionDesk.UI;

// Replaces only the native trackbar's thumb and channel paint. Native sizing,
// hit testing, range, keyboard, mouse capture and accessibility are preserved.
// See NM_CUSTOMDRAW (trackbar) and the XP/7 visual reference ledger.
internal sealed class EraVolumeTrackBar : TrackBar
{
    private string _era="Opsis";
    internal void SetProfile(string era){_era=era;Invalidate();}
    [StructLayout(LayoutKind.Sequential)] private struct Header
    {
        public IntPtr From,Id;
        public int Code;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect
    {
        public int Left,Top,Right,Bottom;
        public Rectangle Bounds=>Rectangle.FromLTRB(Left,Top,Right,Bottom);
    }
    [StructLayout(LayoutKind.Sequential)] private struct CustomDraw
    {
        public Header Header;
        public uint Stage;
        public IntPtr Hdc;
        public Rect Rect;
        public UIntPtr Item;
        public uint State;
        public IntPtr Param;
    }
    protected override void WndProc(ref Message m)
    {
        // WinForms reflects WM_NOTIFY from the immediate parent to the child.
        if(m.Msg==0x204e&&m.LParam!=IntPtr.Zero&&Orientation==Orientation.Horizontal&&
            EraClassicControlArt.Supports(_era)&&!SystemInformation.HighContrast)
        {
            var h=Marshal.PtrToStructure<Header>(m.LParam);
            if(h.Code==-12&&h.From==Handle)
            {
                var d=Marshal.PtrToStructure<CustomDraw>(m.LParam);
                if(d.Stage==1){m.Result=(IntPtr)0x20;return;} // notify item draw
                ulong item=d.Item.ToUInt64();
                if(d.Stage==0x10001&&d.Hdc!=IntPtr.Zero&&(item==2||item==3))
                {
                    try
                    {
                        using var g=Graphics.FromHdc(d.Hdc);
                        var bounds=d.Rect.Bounds;
                        if(bounds.Width>2&&bounds.Height>2)
                        {
                            if(item==3)DrawChannel(g,bounds,_era);
                            else DrawThumb(g,bounds,_era,!Enabled,(d.State&1)!=0,(d.State&0x40)!=0);
                            m.Result=(IntPtr)4;return; // skip only this native item
                        }
                    }
                    catch(ArgumentException){}catch(ExternalException){}
                }
            }
        }
        base.WndProc(ref m);
    }
    internal static void DrawChannel(Graphics g,Rectangle bounds,string era)
    {
        if(bounds.Width<3||bounds.Height<3)return;
        using var fill=new SolidBrush(era=="XP"?Color.FromArgb(224,222,213):Color.FromArgb(230,232,235));
        using var dark=new Pen(Color.FromArgb(145,150,155));
        using var light=new Pen(Color.White);
        g.FillRectangle(fill,bounds);
        g.DrawLine(dark,bounds.Left,bounds.Top,bounds.Right-1,bounds.Top);
        g.DrawLine(dark,bounds.Left,bounds.Top,bounds.Left,bounds.Bottom-1);
        g.DrawLine(light,bounds.Left,bounds.Bottom-1,bounds.Right-1,bounds.Bottom-1);
    }
    internal static void DrawThumb(Graphics g,Rectangle bounds,string era,bool disabled,bool pressed,bool hot)
    {
        if(bounds.Width<4||bounds.Height<5)return;
        bool xp=era=="XP";
        var saved=g.Save();
        try
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var r=new RectangleF(bounds.X+.5f,bounds.Y+.5f,bounds.Width-1,bounds.Height-1);
            float shoulder=r.Bottom-r.Height*.27f;
            using var shape=new GraphicsPath();
            shape.AddPolygon(new PointF[]{new(r.Left+1,r.Top),new(r.Right-1,r.Top),new(r.Right,shoulder),new(r.Left+r.Width/2,r.Bottom),new(r.Left,shoulder)});
            Color top=disabled?Color.FromArgb(240,239,231):pressed?Color.FromArgb(168,195,222):Color.White;
            Color bottom=disabled?Color.FromArgb(216,216,208):xp?Color.FromArgb(180,198,219):Color.FromArgb(168,196,217);
            using(var face=new LinearGradientBrush(r,top,bottom,0f))g.FillPath(face,shape);
            Color edge=disabled?Color.FromArgb(168,170,170):xp?Color.FromArgb(0,60,116):Color.FromArgb(96,128,154);
            using(var pen=new Pen(edge))g.DrawPath(pen,shape);
            if(hot&&!disabled)
            {
                using var ring=new Pen(xp?Color.FromArgb(255,176,48):Color.FromArgb(50,149,208),1f);
                g.DrawLine(ring,r.Left+2,r.Top+2,r.Right-2,r.Top+2);
                g.DrawLine(ring,r.Left+2,r.Top+2,r.Left+2,shoulder-1);
                g.DrawLine(ring,r.Right-2,r.Top+2,r.Right-2,shoulder-1);
            }
        }
        finally{g.Restore(saved);}
    }
}
