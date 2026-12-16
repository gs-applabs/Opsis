using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MotionDesk.UI;

/// <summary>Original era-inspired shell role drawings, for OPSIS-owned controls only.
/// The IconAtlas/ShellAssetPack remains the owner of actual desktop icon changes.</summary>
internal static class EraShellIconArt
{
    internal static readonly string[] Roles = { "documents", "pictures", "music", "downloads", "recent",
        "computer", "network", "control", "devices", "defaults", "settings", "search", "run", "opsis" };

    internal static Bitmap? Render(string era, string role, int size)
    {
        if (size < 8 || size > 256 || Array.IndexOf(Roles, role) < 0 ||
            era is not ("XP" or "Vista" or "7" or "8" or "10")) return null;
        var image = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            using var g = Graphics.FromImage(image);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (role == "opsis")
            {
                OpsisStartButtonArt.Draw(g, new Rectangle(0,0,size,size), OpsisStartButtonArt.DefaultStyle);
                return image;
            }
            g.ScaleTransform(size / 32f, size / 32f);
            bool xp = era == "XP";
            bool flat = era is "8" or "10";
            Color edge = flat ? Color.FromArgb(34, 86, 128) : xp ? Color.FromArgb(83, 91, 94) : Color.FromArgb(62, 95, 119);
            Color blue = xp ? Color.FromArgb(42, 127, 220) : flat ? Color.FromArgb(38, 139, 202) : Color.FromArgb(51, 142, 194);
            Color light = flat ? blue : Color.FromArgb(200, 237, 253);
            Color gold = xp ? Color.FromArgb(255, 201, 77) : Color.FromArgb(238, 191, 86);
            using var outline = new Pen(edge, 1.15f) { LineJoin = LineJoin.Round };
            using var ink = new SolidBrush(edge);
            void Panel(RectangleF r, Color top, Color bottom)
            {
                using var fill = new LinearGradientBrush(r, flat ? bottom : top, bottom, 90f);
                g.FillRectangle(fill, r); g.DrawRectangle(outline,r.X,r.Y,r.Width,r.Height);
            }
            void Poly(PointF[] points, Color top, Color bottom)
            {
                using var path = new GraphicsPath(); path.AddPolygon(points);
                using var fill = new LinearGradientBrush(path.GetBounds(), flat ? bottom : top, bottom, 90f);
                g.FillPath(fill,path); g.DrawPath(outline,path);
            }
            void Line(float x,float y,float a,float b) => g.DrawLine(outline,x,y,a,b);
            void Folder()
            {
                Poly(new PointF[] { new(3,8),new(13,8),new(16,12),new(29,12),new(29,27),new(3,27) },
                    Color.FromArgb(255,239,154),gold);
                Poly(new PointF[] { new(2,15),new(29,15),new(26,28),new(4,28) },
                    Color.FromArgb(255,244,183),gold);
            }
            void Document()
            {
                Poly(new PointF[] { new(8,3),new(21,3),new(27,9),new(27,28),new(8,28) },Color.White,Color.FromArgb(221,235,246));
                Poly(new PointF[] { new(21,3),new(21,9),new(27,9) },Color.White,Color.FromArgb(170,199,220));
                Line(12,14,23,14); Line(12,18,23,18); Line(12,22,20,22);
            }
            void Monitor(RectangleF r)
            {
                Panel(r,Color.FromArgb(222,229,234),Color.FromArgb(127,149,164));
                Panel(RectangleF.Inflate(r,-2,-2),light,blue);
                Line(r.X+r.Width/2,r.Bottom,r.X+r.Width/2,r.Bottom+3);
                Line(r.X+r.Width/4,r.Bottom+3,r.X+r.Width*3/4,r.Bottom+3);
            }
            switch(role)
            {
                case "documents": Folder(); Document(); break;
                case "pictures":
                    Folder(); Panel(new RectangleF(11,5,18,16),Color.White,Color.FromArgb(195,225,246));
                    Poly(new PointF[] { new(13,19),new(19,10),new(23,16),new(26,13),new(28,19) },Color.FromArgb(150,205,98),Color.FromArgb(59,136,68)); break;
                case "music":
                    Folder(); using(var note=new SolidBrush(blue)) { g.FillEllipse(note,12,19,7,5);g.FillEllipse(note,23,16,6,5);g.FillRectangle(note,18,7,2,14);g.FillRectangle(note,27,5,2,13);g.FillPolygon(note,new PointF[]{new(18,7),new(29,4),new(29,8),new(18,11)}); } break;
                case "downloads":
                    Folder(); Poly(new PointF[]{new(14,3),new(20,3),new(20,15),new(25,15),new(17,24),new(9,15),new(14,15)},light,blue);break;
                case "recent": Document(); using(var face=new SolidBrush(Color.White))g.FillEllipse(face,15,16,14,14);g.DrawEllipse(outline,15,16,14,14);Line(22,18,22,23);Line(22,23,26,23);break;
                case "computer": Monitor(new RectangleF(3,4,26,20));break;
                case "network": Monitor(new RectangleF(2,3,17,13));Monitor(new RectangleF(13,15,17,13));Line(8,19,8,25);Line(8,25,13,25);break;
                case "devices": Panel(new RectangleF(9,2,15,14),Color.White,Color.Gainsboro);Panel(new RectangleF(3,12,26,11),Color.White,Color.FromArgb(139,153,163));Panel(new RectangleF(8,20,16,9),Color.White,Color.Gainsboro);Line(12,24,20,24);break;
                case "control": case "settings": case "defaults":
                    Panel(new RectangleF(3,4,26,24),Color.White,Color.FromArgb(192,219,238));
                    for(int i=0;i<3;i++){float y=10+6*i;Line(7,y,25,y);using var knob=new SolidBrush(blue);g.FillEllipse(knob,9+5*(i%3),y-2,5,4);}break;
                case "search":
                    using(var glass=new LinearGradientBrush(new RectangleF(3,3,19,19),light,Color.FromArgb(170,213,241),90f))g.FillEllipse(glass,3,3,19,19);
                    using(var rim=new Pen(edge,2))g.DrawEllipse(rim,3,3,19,19);
                    using(var handle=new Pen(edge,5){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(handle,20,20,28,28);break;
                case "run": Panel(new RectangleF(3,6,26,21),Color.White,Color.FromArgb(207,227,243));Poly(new PointF[]{new(11,11),new(23,16),new(11,23)},light,blue);break;
            }
            return image;
        }
        catch { image.Dispose(); throw; }
    }
}
