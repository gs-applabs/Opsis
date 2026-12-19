using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MotionDesk.UI;

// Original Spectrum artwork, separate from the six historical families.
// The established brand mark is still owned by OpsisStartButtonArt.
internal static class SpectrumShellIconArt
{
    internal static Bitmap Render(string role, int size, int detail)
    {
        var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            using var g = Graphics.FromImage(bitmap);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (role == "opsis")
            {
                OpsisStartButtonArt.Draw(g, new Rectangle(0,0,size,size), OpsisStartButtonArt.DefaultStyle);
                return bitmap;
            }
            if(detail<=24)
            {
                SpectrumCompactIconArt.Draw(g,role,size);
                return bitmap;
            }
            g.ScaleTransform(size/32f,size/32f);
            Color cyan=Color.FromArgb(86,220,232), violet=Color.FromArgb(164,139,250),
                blue=Color.FromArgb(111,157,248), amber=Color.FromArgb(255,199,112),
                mint=Color.FromArgb(108,225,182), rose=Color.FromArgb(247,141,179),
                dark=Color.FromArgb(25,36,64), pale=Color.FromArgb(242,249,255);
            bool material=detail>=32;
            float weight=detail<=16?2.5f:2f;
            Color Mix(Color a,Color b,float t)=>Color.FromArgb((int)Math.Round(a.R+(b.R-a.R)*t),(int)Math.Round(a.G+(b.G-a.G)*t),(int)Math.Round(a.B+(b.B-a.B)*t));
            // Bounded painted depth: no live desktop capture, blur or GPU dependency.
            void Material(GraphicsPath path,Color c)
            {
                var bounds=path.GetBounds();
                using(var shadow=(GraphicsPath)path.Clone())
                {
                    using var transform=new Matrix();transform.Translate(.45f,.85f);shadow.Transform(transform);
                    using var shade=new SolidBrush(Color.FromArgb(78,dark));g.FillPath(shade,shadow);
                }
                using(var fill=new LinearGradientBrush(bounds,c,c,115f))
                {
                    fill.InterpolationColors=new ColorBlend{Positions=new[]{0f,.26f,.50f,.77f,1f},Colors=new[]{Mix(c,Color.White,.77f),Mix(c,Color.White,.30f),c,Mix(c,dark,.16f),Mix(c,dark,.43f)}};
                    g.FillPath(fill,path);
                }
                using(var rim=new Pen(Mix(c,dark,.64f),.65f){LineJoin=LineJoin.Round})g.DrawPath(rim,path);
                var saved=g.Save();
                try
                {
                    g.SetClip(path,CombineMode.Intersect);
                    var top=new RectangleF(bounds.X,bounds.Y,bounds.Width,Math.Max(.5f,bounds.Height*.38f));
                    using var glint=new LinearGradientBrush(top,Color.FromArgb(142,Color.White),Color.FromArgb(0,Color.White),90f);
                    g.FillRectangle(glint,top);
                    using var inner=(GraphicsPath)path.Clone();
                    using var transform=new Matrix();
                    transform.Translate(bounds.X+bounds.Width/2,bounds.Y+bounds.Height/2);
                    transform.Scale(.94f,.94f);transform.Translate(-bounds.X-bounds.Width/2,-bounds.Y-bounds.Height/2);
                    inner.Transform(transform);
                    using var highlight=new Pen(Color.FromArgb(115,Color.White),.45f){LineJoin=LineJoin.Round};g.DrawPath(highlight,inner);
                }
                finally{g.Restore(saved);}
            }
            void Stroke(Color c, params PointF[] points)
            {
                using var rim=new Pen(dark,weight+(material?.85f:1.5f)){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                using var pen=new Pen(c,weight){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                g.DrawLines(rim,points);g.DrawLines(pen,points);
            }
            void Shape(Color c, params PointF[] points)
            {
                using var path=new GraphicsPath();path.AddPolygon(points);
                if(material){Material(path,c);return;}
                using var fill=new LinearGradientBrush(path.GetBounds(),detail<=16?c:Color.FromArgb(255,(c.R+255)/2,(c.G+255)/2,(c.B+255)/2),c,90f);
                using var pen=new Pen(dark,detail<=16?1.6f:1.15f){LineJoin=LineJoin.Round};
                g.FillPath(fill,path);g.DrawPath(pen,path);
            }
            void Disk(float x,float y,float w,float h,Color c)
            {
                if(material){using var shape=new GraphicsPath();shape.AddEllipse(x,y,w,h);Material(shape,c);return;}
                using var brush=new SolidBrush(c);using var pen=new Pen(dark,1.3f);
                g.FillEllipse(brush,x,y,w,h);g.DrawEllipse(pen,x,y,w,h);
            }
            void Box(float x,float y,float w,float h,Color c)
                =>Shape(c,new(x+2,y),new(x+w-2,y),new(x+w,y+2),new(x+w,y+h-2),new(x+w-2,y+h),new(x+2,y+h),new(x,y+h-2),new(x,y+2));
            void Folder(Color c,bool open=false)
            {
                Shape(violet,new(3,8),new(13,8),new(17,12),new(28,12),new(28,26),new(3,26));
                if(open)Box(8,5,16,15,pale);
                Shape(c,new(2,15),new(30,open?13:15),new(27,27),new(5,27));
                if(material)
                {
                    using var edge=new Pen(Color.FromArgb(150,Color.White),.7f){StartCap=LineCap.Round,EndCap=LineCap.Round};
                    g.DrawLine(edge,5,16.3f,26.5f,open?14.4f:16.3f);
                }
            }
            void Page(Color c)
            {
                Shape(c,new(7,3),new(20,3),new(26,9),new(26,29),new(7,29));
                Stroke(dark,new(20,4),new(20,10),new(25,10));
            }
            void Arrow(float x,float y,float dx,float dy,Color c)
            {
                Stroke(c,new(x-dx*8,y-dy*8),new(x+dx*8,y+dy*8));
                Stroke(c,new(x+dx*2-dy*6,y+dy*2+dx*6),new(x+dx*8,y+dy*8),new(x+dx*2+dy*6,y+dy*2-dx*6));
            }
            void Music(float x,float y)
            {
                Stroke(dark,new(x,y+9),new(x,y),new(x+8,y-2),new(x+8,y+7));
                Disk(x-4,y+6,5,4,dark);Disk(x+4,y+4,5,4,dark);
            }
            void Photo(float x,float y)
            {
                Disk(x+9,y,4,4,amber);
                Shape(mint,new(x,y+12),new(x+5,y+5),new(x+8,y+9),new(x+12,y+4),new(x+16,y+12));
            }
            void TextLines(float x,float y)
            {
                Stroke(dark,new(x,y),new(x+10,y));Stroke(dark,new(x,y+5),new(x+7,y+5));
            }
            switch(role)
            {
                case "folder": Folder(cyan);break;
                case "folder-open": Folder(cyan,true);break;
                case "new-folder": Folder(mint);Stroke(dark,new(16,16),new(16,24));Stroke(dark,new(12,20),new(20,20));break;
                case "documents": Folder(blue);Box(10,6,12,16,pale);TextLines(11,12);break;
                case "pictures": Folder(mint);Photo(8,12);break;
                case "music": Folder(violet);Music(12,13);break;
                case "downloads": Folder(amber);Arrow(16,18,0,1,dark);break;
                case "recent": Disk(4,4,24,24,blue);Stroke(dark,new(16,8),new(16,16),new(22,20));break;
                case "computer": Box(3,4,26,19,blue);Box(7,7,18,12,dark);Stroke(cyan,new(16,23),new(16,28));Stroke(cyan,new(10,28),new(22,28));break;
                case "desktop": Box(2,5,28,21,violet);Shape(cyan,new(5,23),new(15,9),new(20,14),new(27,8),new(27,23));break;
                case "network": Stroke(blue,new(7,9),new(25,9),new(16,25),new(7,9));Disk(3,5,8,8,cyan);Disk(21,5,8,8,violet);Disk(12,21,8,8,mint);break;
                case "control": Box(3,5,26,22,blue);for(int i=0;i<3;i++){float y=10+i*6;Stroke(dark,new(8,y),new(24,y));Disk(9+i*5,y-2,4,4,pale);}break;
                case "devices": Box(3,5,18,16,blue);Box(17,10,12,18,violet);Stroke(pale,new(21,24),new(25,24));break;
                case "defaults": Box(4,4,24,24,violet);Stroke(pale,new(9,16),new(14,22),new(24,10));break;
                case "settings":
                    for(int i=0;i<8;i++){double a=i*Math.PI/4;Stroke(violet,new(16+(float)Math.Cos(a)*9,16+(float)Math.Sin(a)*9),new(16+(float)Math.Cos(a)*13,16+(float)Math.Sin(a)*13));}
                    Disk(6,6,20,20,violet);Disk(12,12,8,8,dark);break;
                case "search": Disk(4,4,17,17,cyan);Disk(8,8,9,9,dark);Stroke(cyan,new(19,19),new(27,27));break;
                case "run": Box(3,6,26,20,dark);Stroke(cyan,new(8,11),new(14,16),new(8,21));Stroke(mint,new(18,21),new(24,21));break;
                case "drive": Box(3,9,26,17,blue);Stroke(dark,new(5,18),new(27,18));Disk(22,20,3,3,mint);break;
                case "recycle-empty":
                case "recycle-full":
                    Shape(mint,new(7,9),new(25,9),new(22,29),new(10,29));Stroke(cyan,new(5,8),new(27,8));Stroke(cyan,new(12,5),new(20,5));
                    if(role=="recycle-full"){Stroke(dark,new(12,14),new(19,13),new(21,18));Stroke(dark,new(20,22),new(13,23),new(11,18));}break;
                case "back": Arrow(16,16,-1,0,cyan);break;
                case "forward": Arrow(16,16,1,0,cyan);break;
                case "up": Arrow(16,16,0,-1,mint);break;
                case "refresh": Stroke(cyan,new(25,12),new(22,7),new(15,5),new(8,8),new(5,15),new(8,23),new(15,27),new(23,24));Stroke(cyan,new(19,13),new(25,13),new(27,7));break;
                case "rename": Box(3,8,26,16,blue);Stroke(dark,new(11,12),new(21,12));Stroke(pale,new(16,7),new(16,25));break;
                case "copy": Box(4,4,16,20,blue);Box(12,9,16,20,pale);break;
                case "paste": Box(5,7,22,22,amber);Box(10,4,12,6,violet);TextLines(10,15);break;
                case "move": Arrow(16,16,1,0,mint);Stroke(violet,new(7,6),new(7,26));break;
                case "file": Page(pale);break;
                case "file-image": Page(mint);Photo(8,13);break;
                case "file-audio": Page(violet);Music(12,15);break;
                case "file-video": Page(rose);Shape(dark,new(12,12),new(22,19),new(12,25));break;
                case "file-archive": Page(amber);for(int y=10;y<=22;y+=4)Stroke(dark,new(14,y),new(18,y));break;
                case "file-app": Page(blue);Box(10,14,12,11,dark);Stroke(cyan,new(13,17),new(19,17));break;
                case "file-text": Page(pale);TextLines(10,15);Stroke(dark,new(10,25),new(22,25));break;
                case "file-link": Page(blue);Stroke(dark,new(10,23),new(15,18),new(20,18),new(23,13));Stroke(dark,new(18,13),new(23,13),new(23,18));break;
                default: throw new ArgumentOutOfRangeException(nameof(role));
            }
            return bitmap;
        }
        catch {bitmap.Dispose();throw;}
    }
}
