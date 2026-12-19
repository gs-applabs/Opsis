using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using State=MotionDesk.UI.EraClassicControlArt.State;

namespace MotionDesk.UI;

// Authored companion controls: desktop flat 8/10 (not Metro/UWP),
// and Windows 11 Fluent-inspired modern surfaces (not legacy Win32 replicas).
// Historical/source limits recorded in design-reference-register.json.
internal static class EraModernControlArt
{
    internal static bool Supports(string era)=>era is "8" or "10" or "11";
    internal static bool Any(string era)=>Supports(era)||EraClassicControlArt.Supports(era);
    private static Color C(int rgb)=>Color.FromArgb((rgb>>16)&255,(rgb>>8)&255,rgb&255);
    internal static float Radius(string era,float scale)=>era=="11"?4f*scale:0;
    private static GraphicsPath Outline(RectangleF r,float radius)
    {
        var path=new GraphicsPath();
        float d=Math.Min(Math.Min(r.Width,r.Height),radius*2);
        if(d<=1){path.AddRectangle(r);return path;}
        path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    private sealed record Tone(int Face,int Edge,int Hot,int Pressed,int Accent,int Disabled);
    private static Tone For(string era)=>era switch
    {
        "8"=>new(0xE5E5E5,0xACACAC,0xE5F1FB,0xCCE4F7,0x0078D7,0xC8C8C8),
        "10"=>new(0xE1E1E1,0xADADAD,0xE5F1FB,0xCCE4F7,0x0078D7,0xCCCCCC),
        _=>new(0xFFFFFF,0xB9B9B9,0xF5F5F5,0xE9E9E9,0x0067C0,0xCCCCCC)
    };
    internal static void Button(Graphics g,Rectangle bounds,string era,State state,bool toolbar,float scale)
    {
        if(bounds.Width<4||bounds.Height<4||toolbar&&state is State.Normal or State.Disabled)return;
        var tone=For(era);
        int face=state switch{State.Hover=>tone.Hot,State.Pressed=>tone.Pressed,State.Disabled=>0xF0F0F0,_=>tone.Face};
        int edge=state switch{State.Default or State.Hover or State.Pressed when era!="11"=>tone.Accent,State.Default=>tone.Accent,State.Disabled=>tone.Disabled,_=>tone.Edge};
        var saved=g.Save();
        try
        {
            g.SmoothingMode=era=="11"?SmoothingMode.AntiAlias:SmoothingMode.None;
            var r=new RectangleF(bounds.X+.5f,bounds.Y+.5f,bounds.Width-1,bounds.Height-1);
            using var path=Outline(r,Radius(era,scale));
            using var brush=new SolidBrush(C(face));using var pen=new Pen(C(edge),Math.Max(1f,scale));
            g.FillPath(brush,path);g.DrawPath(pen,path);
        }
        finally{g.Restore(saved);}
    }
    internal static void Check(Graphics g,Rectangle bounds,string era,State state,CheckState check)
    {
        if(bounds.Width<6||bounds.Height<6)return;
        var tone=For(era);bool selected=check!=CheckState.Unchecked,disabled=state==State.Disabled,modern=era=="11";
        var saved=g.Save();
        try
        {
            g.SmoothingMode=modern?SmoothingMode.AntiAlias:SmoothingMode.None;
            var r=new RectangleF(bounds.X+.5f,bounds.Y+.5f,bounds.Width-1,bounds.Height-1);
            using var path=Outline(r,modern?Math.Max(2f,bounds.Width*.2f):0);
            using var face=new SolidBrush(C(disabled?0xEEEEEE:modern&&selected?tone.Accent:state==State.Pressed?tone.Pressed:state==State.Hover?tone.Hot:0xFFFFFF));
            using var edge=new Pen(C(disabled?tone.Disabled:selected&&modern?tone.Accent:state==State.Hover?tone.Accent:0x707070));
            g.FillPath(face,path);g.DrawPath(edge,path);
            Color mark=C(disabled?0xA0A0A0:modern&&selected?0xFFFFFF:0x222222);
            if(check==CheckState.Checked)
            {
                using var pen=new Pen(mark,Math.Max(1.5f,bounds.Width*.115f)){LineJoin=LineJoin.Round};
                g.DrawLines(pen,new PointF[]{new(r.X+r.Width*.20f,r.Y+r.Height*.50f),new(r.X+r.Width*.43f,r.Y+r.Height*.73f),new(r.X+r.Width*.81f,r.Y+r.Height*.26f)});
            }
            else if(check==CheckState.Indeterminate)
            {
                using var pen=new Pen(mark,Math.Max(2f,bounds.Height*.15f));g.DrawLine(pen,r.X+r.Width*.23f,r.Y+r.Height*.5f,r.Right-r.Width*.23f,r.Y+r.Height*.5f);
            }
        }
        finally{g.Restore(saved);}
    }
    internal static void Radio(Graphics g,Rectangle bounds,string era,bool selected,State state)
    {
        if(bounds.Width<7||bounds.Height<7)return;
        var tone=For(era);bool disabled=state==State.Disabled;
        var saved=g.Save();
        try
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var r=new RectangleF(bounds.X+.5f,bounds.Y+.5f,bounds.Width-1,bounds.Height-1);
            using var face=new SolidBrush(C(disabled?0xEEEEEE:state==State.Pressed?tone.Pressed:0xFFFFFF));
            using var edge=new Pen(C(disabled?tone.Disabled:selected||state==State.Hover?tone.Accent:0x707070),era=="11"&&selected?Math.Max(2f,bounds.Width*.15f):1f);
            g.FillEllipse(face,r);g.DrawEllipse(edge,r);
            if(selected){r.Inflate(-r.Width*.28f,-r.Height*.28f);using var mark=new SolidBrush(C(disabled?0xA0A0A0:era=="11"?tone.Accent:0x222222));g.FillEllipse(mark,r);}
        }
        finally{g.Restore(saved);}
    }
    internal static void Progress(Graphics g,Rectangle bounds,string era,float fraction,float scale)
    {
        if(bounds.Width<5||bounds.Height<5)return;
        fraction=Math.Clamp(fraction,0f,1f);
        var saved=g.Save();
        try
        {
            var r=Rectangle.Inflate(bounds,-1,-1);
            if(era=="11")
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                float height=Math.Min(r.Height,Math.Max(3f,3*scale));
                var track=new RectangleF(r.X,r.Y+(r.Height-height)/2,r.Width,height);
                using var back=Outline(track,height/2);using var well=new SolidBrush(C(0xD6D6D6));g.FillPath(well,back);
                if(fraction>0){track.Width*=fraction;using var front=Outline(track,height/2);using var fill=new SolidBrush(C(0x0067C0));g.FillPath(fill,front);}
            }
            else
            {
                using var well=new SolidBrush(C(0xE6E6E6));using var edge=new Pen(C(0xBCBCBC));using var fill=new SolidBrush(C(era=="8"?0x06B025:0x06B025));
                g.FillRectangle(well,r);g.DrawRectangle(edge,r.X,r.Y,r.Width-1,r.Height-1);
                var inner=Rectangle.Inflate(r,-1,-1);int width=(int)Math.Floor(inner.Width*fraction);
                if(width>0&&inner.Height>0)g.FillRectangle(fill,inner.X,inner.Y,width,inner.Height);
            }
        }
        finally{g.Restore(saved);}
    }
    internal static void ComboArrow(Graphics g,Rectangle bounds,string era,State state)
    {
        if(bounds.Width<6||bounds.Height<6)return;
        Button(g,bounds,era,state,false,1f);
        float x=bounds.X+bounds.Width/2f,y=bounds.Y+bounds.Height/2f;
        using var pen=new Pen(C(state==State.Disabled?0x999999:0x333333),1.25f){LineJoin=LineJoin.Round};
        g.DrawLines(pen,new PointF[]{new(x-3,y-1),new(x,y+2),new(x+3,y-1)});
    }
}
