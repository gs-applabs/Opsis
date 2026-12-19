using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MotionDesk.UI;

// Spectrum command/status vocabulary: authored facets, no Windows 11 alias.
// File roles reuse the canonical compact Spectrum renderer.
internal static class SpectrumCommandArt
{
    internal static Bitmap Render(string role,int size,SpectrumShellStyle.Palette p)
    {
        if(size is <8 or >256)throw new ArgumentOutOfRangeException(nameof(size));
        if(role is "new-folder" or "copy" or "paste" or "rename")
            return EraShellIconArt.Render("Opsis",role,size,20)!;
        var image=new Bitmap(size,size,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            using var g=Graphics.FromImage(image);g.ScaleTransform(size/24f,size/24f);g.SmoothingMode=SmoothingMode.AntiAlias;
            using var ink=new Pen(p.Ink,1.8f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
            using var cyan=new SolidBrush(p.Cyan);using var violet=new SolidBrush(p.Violet);
            void Poly(Brush b,params PointF[] points){g.FillPolygon(b,points);}
            switch(role)
            {
                case "cut":
                    Poly(cyan,new(3,3),new(13,11),new(10,14));Poly(violet,new(21,3),new(14,14),new(11,11));
                    g.DrawEllipse(ink,3,14,7,7);g.DrawEllipse(ink,14,14,7,7);g.DrawLine(ink,8,15,12,10);g.DrawLine(ink,16,15,12,10);break;
                case "delete":
                    Poly(violet,new(5,8),new(19,8),new(17,21),new(7,21));Poly(cyan,new(8,9),new(12,9),new(11,20),new(8,20));
                    g.DrawLine(ink,3,6,21,6);g.DrawLines(ink,new PointF[]{new(9,6),new(10,3),new(14,3),new(15,6)});break;
                case "sort":
                    Poly(cyan,new(4,4),new(10,4),new(7,1));g.FillRectangle(cyan,6,4,2,13);
                    Poly(violet,new(14,20),new(20,20),new(17,23));g.FillRectangle(violet,16,7,2,13);
                    g.DrawLine(ink,11,8,15,8);g.DrawLine(ink,9,16,13,16);break;
                case "view":
                    Poly(cyan,new(2,4),new(10,4),new(10,10),new(2,10));Poly(violet,new(13,4),new(22,4),new(22,10),new(13,10));
                    Poly(violet,new(2,13),new(10,13),new(10,20),new(2,20));Poly(cyan,new(13,13),new(22,13),new(22,20),new(13,20));break;
                case "more":
                    for(int i=0;i<3;i++){float x=5+i*7;Poly(i==1?violet:cyan,new(x,8),new(x+3,12),new(x,16),new(x-3,12));}break;
                default:throw new ArgumentOutOfRangeException(nameof(role));
            }
            return image;
        }
        catch{image.Dispose();throw;}
    }

    internal static void DrawStatus(Graphics g,Rectangle bounds,string role,SpectrumShellStyle.Palette p,
        int? volume=null,bool? muted=null,HistoricalTrayStatus.LinkKind link=HistoricalTrayStatus.LinkKind.Unknown,
        bool? network=null,int? battery=null,bool charging=false)
    {
        if(bounds.Width<12||bounds.Height<12)return;
        var state=g.Save();
        try
        {
            float side=Math.Min(22,Math.Min(bounds.Width-4,bounds.Height-4));
            g.TranslateTransform(bounds.X+(bounds.Width-side)/2,bounds.Y+(bounds.Height-side)/2);
            g.ScaleTransform(side/24f,side/24f);g.SmoothingMode=SmoothingMode.AntiAlias;
            using var rim=new Pen(p.Ink,1.5f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
            using var accent=new Pen(p.Cyan,1.7f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
            using var cyan=new SolidBrush(p.Cyan);using var violet=new SolidBrush(p.Violet);
            void Unknown(){g.DrawArc(rim,15,2,6,6,180,270);g.DrawLine(rim,18,8,18,10);g.FillEllipse(violet,17,12,2,2);}
            void Cross(){g.DrawLine(rim,16,15,22,21);g.DrawLine(rim,22,15,16,21);}
            switch(role)
            {
                case "sound":
                    g.FillPolygon(violet,new PointF[]{new(2,8),new(7,8),new(12,3),new(12,21),new(7,16),new(2,16)});
                    if(muted==true)Cross();
                    else if(volume is int v&&muted==false){if(v>0)g.DrawArc(accent,8,7,11,10,-55,110);if(v>33)g.DrawArc(accent,5,3,18,18,-55,110);}
                    else Unknown();break;
                case "network":
                    if(link==HistoricalTrayStatus.LinkKind.Wireless&&network==true)
                    {
                        // Only the interface kind is observed; no fake signal meter.
                        g.DrawArc(accent,2,3,20,19,225,90);g.DrawArc(rim,6,7,12,12,225,90);g.FillEllipse(cyan,10,16,4,4);
                    }
                    else
                    {
                        g.DrawPolygon(rim,new PointF[]{new(3,5),new(17,5),new(20,8),new(20,15),new(3,15)});
                        g.DrawLine(rim,11,15,11,19);g.DrawLine(rim,7,19,15,19);
                        if(network==true)g.FillRectangle(cyan,6,8,10,4);
                        else if(network==false)Cross();else Unknown();
                    }
                    break;
                case "notifications":
                    g.DrawPolygon(rim,new PointF[]{new(12,2),new(21,7),new(21,15),new(12,21),new(3,15),new(3,7)});
                    g.DrawLine(accent,7,9,17,9);g.DrawLine(accent,7,13,15,13);break;
                case "battery":
                    if(battery is not int level)break;
                    g.DrawPolygon(rim,new PointF[]{new(2,7),new(19,7),new(20,9),new(20,17),new(2,17)});
                    g.FillRectangle(violet,21,10,2,5);
                    float width=14*Math.Clamp(level,0,100)/100f;if(width>0)g.FillRectangle(cyan,4,9,width,6);
                    if(charging){using var bolt=new SolidBrush(p.Ink);g.FillPolygon(bolt,new PointF[]{new(12,2),new(7,12),new(11,12),new(9,22),new(17,10),new(12,10)});}
                    break;
            }
        }
        finally{g.Restore(state);}
    }
}
