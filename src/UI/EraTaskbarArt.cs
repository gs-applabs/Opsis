using System;
using System.Drawing;
using System.Globalization;

namespace MotionDesk.UI;

/// <summary>Original approximations of retail default taskbar palettes.
/// Shared by the actual companion bar and profile preview; no native hooks.</summary>
internal static class EraTaskbarArt
{
    internal sealed record Palette(Color Bar,Color Button,Color Active,Color Hover,Color Ink,Color Edge,bool Raised);
    private static Color C(int rgb)=>Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);
    internal static Palette? For(string era)=>era switch
    {
        "XP"=>new(C(0x245EDB),C(0x3C81E5),C(0x1944A3),C(0x5395F4),Color.White,C(0x1644AD),true),
        "Vista"=>new(C(0x25363C),C(0x41565D),C(0x527581),C(0x68858C),Color.White,C(0x7695A1),true),
        "7"=>new(C(0x436980),C(0x577C94),C(0x759EB7),C(0x6E98B0),Color.White,C(0xA6C6DA),true),
        "8"=>new(C(0x185D78),C(0x236D88),C(0x368BAA),C(0x448CA4),Color.White,C(0x9CC8D8),false),
        "10"=>new(C(0x202020),C(0x282828),C(0x454545),C(0x3B3B3B),Color.White,C(0x69B6E9),false),
        "11"=>new(C(0xE4ECF5),C(0xE4ECF5),C(0xC9DDED),C(0xD5E3F0),C(0x202020),C(0x0067C0),false),
        _=>null
    };
    internal static bool IconOnly(string era)=>era is "7" or "8" or "10" or "11";
    internal static int IconSize(string era)=>era is "XP" or "Vista"?16:24;
    internal static void DrawActiveIndicator(Graphics g,Rectangle bounds,string era)
    {
        if(bounds.Width<8||bounds.Height<4||For(era)==null)return;
        // 7/8 use a highlighted task-button face, not the later underline.
        if(era is "7" or "8")
        {
            using var rim=new Pen(era=="7"?C(0xBCE7FF):C(0x9CC8D8));
            var frame=Rectangle.Inflate(bounds,-1,-1);
            g.DrawRectangle(rim,frame.X,frame.Y,frame.Width-1,frame.Height-1);
            if(era=="7"&&frame.Width>5&&frame.Height>5)
            {
                using var glint=new Pen(Color.FromArgb(150,Color.White));g.DrawLine(glint,frame.Left+2,frame.Top+1,frame.Right-3,frame.Top+1);
            }
            return;
        }
        if(era is not ("10" or "11"))return;
        using var fill=new SolidBrush(era=="11"?C(0x0067C0):C(0x69B6E9));
        int width=era=="11"?Math.Min(16,bounds.Width-4):bounds.Width-4;
        g.FillRectangle(fill,bounds.X+(bounds.Width-width)/2,bounds.Bottom-3,width,era=="11"?3:2);
    }
    // A compact companion count indicator; not native thumbnail stacking.
    internal static void DrawGroupMark(Graphics g,Rectangle bounds,string era,int count,Color ink)
    {
        if(count<2||bounds.Width<16||bounds.Height<16)return;
        string text=count>9?"9+":count.ToString(CultureInfo.InvariantCulture);
        var area=new Rectangle(bounds.Right-15,bounds.Top+1,14,12);
        using var back=new SolidBrush(For(era)?.Active??SystemColors.Control);
        g.FillRectangle(back,area);
        using var font=new Font("Segoe UI",7f,FontStyle.Bold);
        System.Windows.Forms.TextRenderer.DrawText(g,text,font,area,ink,
            System.Windows.Forms.TextFormatFlags.HorizontalCenter|System.Windows.Forms.TextFormatFlags.VerticalCenter|System.Windows.Forms.TextFormatFlags.NoPadding);
    }
    internal static bool UnifiedQuickSettings(string era)=>era=="11";
    internal static Color TrayBackground(string era)=>era=="XP"?C(0x1697E9):For(era)?.Bar??SystemColors.Control;
    // Endpoint level/mute are observed, not peak audio or signal strength.
    // Unknown state is rendered without an invented level.
    internal static void DrawTraySymbol(Graphics g,Rectangle bounds,string era,string role,Color ink,bool high,
        int? volume=null,bool? muted=null,HistoricalTrayStatus.LinkKind link=HistoricalTrayStatus.LinkKind.Unknown)
    {
        if(bounds.Width<8||bounds.Height<8)return;
        var state=g.Save();
        try
        {
            float side=Math.Min(era is "XP" or "Vista"?18f:20f,Math.Min(bounds.Width-4,bounds.Height-4));
            g.TranslateTransform(bounds.X+(bounds.Width-side)/2,bounds.Y+(bounds.Height-side)/2);
            g.ScaleTransform(side/20f,side/20f);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            bool old=era is "XP" or "Vista" or "7";
            using var pen=new Pen(ink,era=="11"?1.5f:1.6f){StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round};
            using var brush=new SolidBrush(!high&&old?C(0xDCEAF3):ink);
            if(role=="sound")
            {
                var shape=new PointF[]{new(2,7),new(6,7),new(11,3),new(11,17),new(6,13),new(2,13)};
                if(old&&!high)g.FillPolygon(brush,shape);else g.DrawPolygon(pen,shape);
                if(muted==true)
                {
                    g.DrawLine(pen,14,7,19,13);g.DrawLine(pen,19,7,14,13);
                }
                else if(volume is int level&&level>0)
                {
                    g.DrawArc(pen,8,6,9,8,-55,110);
                    if(level>33)g.DrawArc(pen,7,2,13,16,-55,110);
                }
            }
            else if(role=="network")
            {
                if(old||era=="8"||link!=HistoricalTrayStatus.LinkKind.Wireless)
                {
                    g.DrawRectangle(pen,2,3,14,10);g.DrawLine(pen,9,13,9,16);g.DrawLine(pen,5,16,13,16);
                    if(old&&!high){using var blue=new SolidBrush(C(0x75C7F0));g.FillRectangle(blue,4,5,10,6);}
                }
                else
                {
                    g.DrawArc(pen,1,2,18,16,225,90);g.DrawArc(pen,5,6,10,10,225,90);
                    g.FillEllipse(brush,8.5f,14,3,3);
                }
            }
            else if(role=="notifications")
            {
                if(era=="11")
                {
                    g.DrawLines(pen,new PointF[]{new(4,14),new(6,11),new(6,7),new(8,4),new(12,4),new(14,7),new(14,11),new(16,14),new(4,14)});
                    g.DrawArc(pen,8,13,4,4,0,180);
                }
                else
                {
                    g.DrawPolygon(pen,new PointF[]{new(2,3),new(18,3),new(18,14),new(12,14),new(8,18),new(8,14),new(2,14)});
                    g.DrawLine(pen,5,7,15,7);g.DrawLine(pen,5,10,12,10);
                }
            }
        }
        finally{g.Restore(state);}
    }
    internal static void DrawUnavailable(Graphics g,Rectangle bounds,Color ink)
    {
        if(bounds.Width<12||bounds.Height<12)return;
        using var pen=new Pen(ink,2f);
        int x=bounds.Right-8,y=bounds.Bottom-8;
        g.DrawLine(pen,x,y,x+5,y+5);g.DrawLine(pen,x+5,y,x,y+5);
    }
    // XP-style upright power meter; later desktop shells use a horizontal cell.
    // Shapes are authored interpretations. Charge comes from the actual OS reading.
    internal static void DrawBattery(Graphics g,Rectangle bounds,string era,Color ink,int? percent,bool charging,bool high)
    {
        if(bounds.Width<12||bounds.Height<12||percent is not int level)return;
        var state=g.Save();
        try
        {
            float side=Math.Min(20,Math.Min(bounds.Width-4,bounds.Height-4));
            g.TranslateTransform(bounds.X+(bounds.Width-side)/2,bounds.Y+(bounds.Height-side)/2);
            g.ScaleTransform(side/20f,side/20f);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            bool upright=era=="XP";
            using var outline=new Pen(ink,1.3f);
            using var terminal=new SolidBrush(ink);
            Color fillColor=high?ink:era=="XP"||era=="Vista"?C(0x71B94F):era=="11"&&charging?C(0x228B38):ink;
            using var fill=new SolidBrush(fillColor);
            var cell=upright?new RectangleF(6,4,8,14):new RectangleF(1,6,16,9);
            g.DrawRectangle(outline,cell.X,cell.Y,cell.Width,cell.Height);
            if(upright)g.FillRectangle(terminal,8,2,4,2);else g.FillRectangle(terminal,18,8,1.5f,5);
            var inside=cell;inside.Inflate(-1.6f,-1.6f);
            float fraction=Math.Clamp(level,0,100)/100f;
            if(fraction>0)
            {
                if(upright)g.FillRectangle(fill,inside.X,inside.Bottom-inside.Height*fraction,inside.Width,inside.Height*fraction);
                else g.FillRectangle(fill,inside.X,inside.Y,inside.Width*fraction,inside.Height);
            }
            if(charging)
            {
                using var bolt=new SolidBrush(high?ink:era=="11"?C(0x228B38):C(0xF9D55E));
                g.FillPolygon(bolt,new PointF[]{new(11,1),new(6,10),new(10,10),new(8,19),new(15,8),new(11,8)});
                using var edge=new Pen(ink,.55f);
                g.DrawPolygon(edge,new PointF[]{new(11,1),new(6,10),new(10,10),new(8,19),new(15,8),new(11,8)});
            }
        }
        finally{g.Restore(state);}
    }
    internal static string TrayGlyph(string era)=>era is "XP" or "Vista"?"‹":"⌃";
    internal static string ClockText(string era,DateTime time,bool vertical)
    {
        if(vertical||era is "XP" or "Vista")return time.ToString("t",CultureInfo.CurrentCulture);
        if(For(era)!=null)return time.ToString("t",CultureInfo.CurrentCulture)+"\n"+time.ToString("d",CultureInfo.CurrentCulture);
        return time.ToString("ddd  HH:mm",CultureInfo.CurrentCulture);
    }
}
