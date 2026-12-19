using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using State=MotionDesk.UI.EraClassicControlArt.State;

namespace MotionDesk.UI;

// Paint only the existing scroll bar rectangles reported by the OS.
// No replacement scroll model, no hooks, no swallowing native messages.
// Native hit testing, drag, mouse wheel, keyboard and MSAA remain authoritative.
internal static class EraScrollBarArt
{
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect
    {
        public int Left,Top,Right,Bottom;
        public Rectangle Bounds=>Rectangle.FromLTRB(Left,Top,Right,Bottom);
    }
    [StructLayout(LayoutKind.Sequential)] private struct ScrollInfo
    {
        public int Size;
        public NativeRect Bar;
        public int Arrow,ThumbTop,ThumbBottom,Reserved;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public uint[] States;
    }
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetScrollBarInfo(IntPtr hwnd,int objectId,ref ScrollInfo info);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd,out NativeRect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool RedrawWindow(IntPtr hwnd,IntPtr rect,IntPtr region,uint flags);

    internal static bool PaintMessage(int message)=>message is 0x000F or 0x0085 or 0x0114 or 0x0115 or 0x020A or 0x020E or 0x0100 or 0x00A0 or 0x00A1 or 0x00A2 or 0x02A2 or 0x0215;
    internal static void RestoreNative(Control owner)
    {
        if(owner.IsHandleCreated&&!owner.IsDisposed)
            RedrawWindow(owner.Handle,IntPtr.Zero,IntPtr.Zero,0x0001|0x0400);
    }
    internal static bool ValidGeometry(int length,int arrow,int top,int bottom)
        =>length>0&&arrow>0&&arrow*2<length&&top>=arrow&&bottom>top&&bottom<=length-arrow;
    private static State Decode(uint value)=> (value&1)!=0?State.Disabled:(value&8)!=0?State.Pressed:State.Normal;
    internal static void Paint(Control owner,string era)
    {
        if(!EraModernControlArt.Any(era)||SystemInformation.HighContrast||!owner.IsHandleCreated||owner.IsDisposed||!owner.Visible)return;
        var hwnd=owner.Handle;
        if(hwnd==IntPtr.Zero||!GetWindowRect(hwnd,out var rect))return;
        IntPtr dc=IntPtr.Zero;
        try
        {
            foreach(bool vertical in new[]{true,false})
            {
                var info=new ScrollInfo{Size=Marshal.SizeOf<ScrollInfo>(),States=new uint[6]};
                if(!GetScrollBarInfo(hwnd,vertical?-5:-6,ref info)||info.States==null||
                    (info.States[0]&0x18000)!=0||(info.States[3]&0x18000)!=0)continue;
                var r=info.Bar.Bounds;
                int length=vertical?r.Height:r.Width;
                // Refuse ambiguous geometry, rather than paint an invented thumb.
                if(!ValidGeometry(length,info.Arrow,info.ThumbTop,info.ThumbBottom)||
                    !rect.Bounds.Contains(r))continue;
                var screenPointer=Cursor.Position;
                r.Offset(-rect.Left,-rect.Top);
                screenPointer.Offset(-rect.Left,-rect.Top);
                if(dc==IntPtr.Zero)dc=GetWindowDC(hwnd);
                if(dc==IntPtr.Zero)return;
                using var g=Graphics.FromHdc(dc);
                Draw(g,r,vertical,era,info.Arrow,info.ThumbTop,info.ThumbBottom,
                    Decode(info.States[1]),Decode(info.States[3]),Decode(info.States[5]),screenPointer);
            }
        }
        catch(ExternalException){}catch(ArgumentException){}
        finally{if(dc!=IntPtr.Zero)ReleaseDC(hwnd,dc);}
    }
    internal static void Draw(Graphics g,Rectangle bounds,bool vertical,string era,int arrow,int top,int bottom,
        State first,State thumb,State last,Point pointer)
    {
        int length=vertical?bounds.Height:bounds.Width;
        if(!ValidGeometry(length,arrow,top,bottom))return;
        Rectangle Part(int offset,int size)=>vertical?new(bounds.X,bounds.Y+offset,bounds.Width,size):new(bounds.X+offset,bounds.Y,size,bounds.Height);
        State Hot(State value,Rectangle part)=>value==State.Normal&&part.Contains(pointer)?State.Hover:value;
        var saved=g.Save();
        try
        {
            g.SetClip(bounds,CombineMode.Intersect);
            using var shaft=new SolidBrush(era=="XP"?Color.FromArgb(239,235,223):Color.FromArgb(240,240,240));
            g.FillRectangle(shaft,bounds);
            var start=Part(0,arrow);var finish=Part(length-arrow,arrow);var handle=Part(top,bottom-top);
            bool modern=EraModernControlArt.Supports(era);
            void Piece(Rectangle part,State state,bool isThumb)
            {
                if(part.Width<4||part.Height<4)return;
                state=Hot(state,part);
                if(era=="11"&&isThumb)
                {
                    int inset=Math.Min(3,Math.Max(0,(vertical?part.Width:part.Height)/4));
                    if(vertical)part.Inflate(-inset,0);else part.Inflate(0,-inset);
                    using var fill=new SolidBrush(state==State.Disabled?Color.FromArgb(190,190,190):state==State.Hover||state==State.Pressed?Color.FromArgb(90,90,90):Color.FromArgb(133,133,133));
                    g.FillRectangle(fill,part);
                }
                else if(modern)
                {
                    using var face=new SolidBrush(state==State.Disabled?Color.FromArgb(232,232,232):state==State.Pressed?Color.FromArgb(125,125,125):state==State.Hover?Color.FromArgb(166,166,166):isThumb?Color.FromArgb(194,194,194):Color.FromArgb(232,232,232));
                    g.FillRectangle(face,part);
                }
                else
                {
                    EraClassicControlArt.DrawButton(g,part,era,state,false,1f);
                    if(isThumb&&era=="XP"&&part.Width>=10&&part.Height>=10)
                    {
                        using var grip=new Pen(Color.FromArgb(111,148,193));
                        int cx=part.X+part.Width/2,cy=part.Y+part.Height/2;
                        for(int i=-2;i<=2;i+=2)
                            if(vertical)g.DrawLine(grip,cx-3,cy+i,cx+3,cy+i);
                            else g.DrawLine(grip,cx+i,cy-3,cx+i,cy+3);
                    }
                }
            }
            void Arrow(Rectangle part,State state,bool forward)
            {
                Piece(part,state,false);
                float x=part.X+part.Width/2f,y=part.Y+part.Height/2f;
                float d=Math.Max(1f,Math.Min(part.Width,part.Height)*.19f);
                using var fill=new SolidBrush(state==State.Disabled?Color.Gray:era=="XP"?Color.FromArgb(33,70,121):Color.FromArgb(74,74,74));
                float sign=forward?1f:-1f;
                var points=vertical?new PointF[]{new(x-d,y-sign*d*.6f),new(x+d,y-sign*d*.6f),new(x,y+sign*d)}:
                    new PointF[]{new(x-sign*d*.6f,y-d),new(x-sign*d*.6f,y+d),new(x+sign*d,y)};
                g.FillPolygon(fill,points);
            }
            Arrow(start,first,false);Piece(handle,thumb,true);Arrow(finish,last,true);
        }
        finally{g.Restore(saved);}
    }
}
internal sealed class EraExplorerListView : ListView
{
    private string _era="Opsis";
    internal void SetProfile(string era,bool high){_era=high?"Native":era;EraScrollBarArt.RestoreNative(this);}
    protected override void WndProc(ref Message m)
    {
        int message=m.Msg;
        base.WndProc(ref m);
        if(EraScrollBarArt.PaintMessage(message))EraScrollBarArt.Paint(this,_era);
    }
}
internal sealed class EraExplorerListBox : ListBox
{
    private string _era="Opsis";
    internal void SetProfile(string era,bool high){_era=high?"Native":era;EraScrollBarArt.RestoreNative(this);}
    protected override void WndProc(ref Message m)
    {
        int message=m.Msg;
        base.WndProc(ref m);
        if(EraScrollBarArt.PaintMessage(message))EraScrollBarArt.Paint(this,_era);
    }
}
