using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MotionDesk.UI;

// Independent compact geometry, not a resampled premium icon.
internal static class SpectrumCompactIconArt
{
    internal static void Draw(Graphics g,string role,int size)
    {
        var state=g.Save();
        try
        {
            g.ScaleTransform(size/16f,size/16f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Color cyan=Color.FromArgb(89,219,234),violet=Color.FromArgb(177,154,255),blue=Color.FromArgb(121,170,255),
                mint=Color.FromArgb(115,228,182),gold=Color.FromArgb(255,199,112),rose=Color.FromArgb(248,145,185),
                ink=Color.FromArgb(26,38,64),paper=Color.FromArgb(246,250,255);
            void Poly(Color fill,params PointF[] points)
            {
                using var brush=new SolidBrush(fill);using var rim=new Pen(ink,.85f){LineJoin=LineJoin.Round};
                g.FillPolygon(brush,points);g.DrawPolygon(rim,points);
            }
            void Rect(float x,float y,float w,float h,Color fill)
                =>Poly(fill,new(x,y),new(x+w,y),new(x+w,y+h),new(x,y+h));
            void Dot(float x,float y,float w,Color fill)
            {
                using var brush=new SolidBrush(fill);using var rim=new Pen(ink,.75f);
                g.FillEllipse(brush,x,y,w,w);g.DrawEllipse(rim,x,y,w,w);
            }
            void Line(Color color,params PointF[] points)
            {
                using var pen=new Pen(color,1.35f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                g.DrawLines(pen,points);
            }
            void Command(Color color,params PointF[] points)
            {
                using var rim=new Pen(ink,2.4f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                g.DrawLines(rim,points);Line(color,points);
            }
            void Folder(Color color,bool open=false)
            {
                Poly(violet,new(2,4),new(6,4),new(8,6),new(13,6),new(13,13),new(2,13));
                if(open)Rect(5,2,6,7,paper);
                Poly(color,new(2,7),new(14,open?6:7),new(12,13),new(3,13));
            }
            void Page(Color color)
            {
                Poly(color,new(4,2),new(10,2),new(13,5),new(13,14),new(4,14));
                Line(ink,new(10,3),new(10,5),new(12,5));
            }
            void Arrow(float x,float y,float dx,float dy,Color color)
            {
                Command(color,new(x-dx*5,y-dy*5),new(x+dx*5,y+dy*5));
                Command(color,new(x+dx-dy*3,y+dy+dx*3),new(x+dx*5,y+dy*5),new(x+dx+dy*3,y+dy-dx*3));
            }
            void Note(float x,float y)
            {
                Line(ink,new(x,y+4),new(x,y),new(x+3,y-1),new(x+3,y+3));
                Dot(x-1.6f,y+2.7f,2.1f,ink);Dot(x+1.4f,y+1.7f,2.1f,ink);
            }
            void Mountain(float x,float y)
                =>Poly(paper,new(x,y+4),new(x+2.5f,y),new(x+4,y+2),new(x+5.5f,y),new(x+8,y+4));
            switch(role)
            {
                case "folder": Folder(cyan);break;
                case "folder-open": Folder(cyan,true);break;
                case "new-folder": Folder(mint);Line(ink,new(8,8),new(8,12));Line(ink,new(6,10),new(10,10));break;
                case "documents": Folder(blue);Rect(6,2,5,8,paper);Line(ink,new(7,5),new(10,5));Line(ink,new(7,7),new(10,7));break;
                case "pictures": Folder(mint);Mountain(4,8);break;
                case "music": Folder(violet);Note(7,8);break;
                case "downloads": Folder(gold);Line(ink,new(8,7),new(8,11));Line(ink,new(6,9),new(8,11),new(10,9));break;
                case "recent": Dot(2,2,12,blue);Line(ink,new(8,4),new(8,8),new(11,10));break;
                case "computer": Rect(2,3,12,9,blue);Rect(4,5,8,5,ink);Command(cyan,new(8,12),new(8,13));Line(ink,new(5,14),new(11,14));break;
                case "desktop": Rect(2,3,12,10,violet);Poly(cyan,new(3,12),new(8,5),new(11,9),new(13,6),new(13,12));break;
                case "network": Command(blue,new(4,4),new(12,4),new(8,12),new(4,4));Dot(2,2,4,cyan);Dot(10,2,4,violet);Dot(6,10,4,mint);break;
                case "control": Rect(2,3,12,10,blue);Line(ink,new(4,6),new(12,6));Line(ink,new(4,10),new(12,10));Dot(5,4.7f,2.6f,paper);Dot(9,8.7f,2.6f,paper);break;
                case "devices": Rect(2,3,9,8,blue);Rect(9,5,5,9,violet);Line(paper,new(10.5f,12),new(12.5f,12));break;
                case "defaults": Rect(2,2,12,12,violet);Line(ink,new(5,8),new(7,10),new(11,5));break;
                case "settings":
                    Poly(violet,new(6,2),new(10,2),new(10,4),new(13,4),new(14,7),new(12,8),new(14,10),new(12,13),new(10,12),new(10,14),new(6,14),new(6,12),new(4,13),new(2,10),new(4,8),new(2,7),new(3,4),new(6,4));
                    Dot(5.5f,5.5f,5,ink);break;
                case "search": Dot(2,2,9,cyan);Dot(4,4,5,ink);Command(cyan,new(10,10),new(13,13));break;
                case "run": Rect(2,3,12,10,ink);Line(cyan,new(4,6),new(7,8),new(4,10));Line(mint,new(8,11),new(12,11));break;
                case "drive": Rect(2,5,12,8,blue);Line(ink,new(4,9),new(12,9));Dot(10,10,2,mint);break;
                case "recycle-empty":
                case "recycle-full":
                    Poly(mint,new(4,5),new(12,5),new(11,14),new(5,14));Command(cyan,new(3,4),new(13,4));Line(ink,new(6,2),new(10,2));
                    if(role=="recycle-full"){Line(ink,new(6,8),new(10,7),new(10,11),new(6,12),new(6,8));}break;
                case "back": Arrow(8,8,-1,0,cyan);break;
                case "forward": Arrow(8,8,1,0,cyan);break;
                case "up": Arrow(8,8,0,-1,mint);break;
                case "refresh": Command(cyan,new(12,5),new(9,3),new(5,3),new(3,7),new(4,11),new(8,13),new(12,11));Command(cyan,new(9,6),new(13,6),new(13,3));break;
                case "rename": Rect(2,4,12,8,blue);Line(ink,new(4,7),new(7,7));Command(paper,new(9,3),new(9,13));break;
                case "copy": Rect(2,2,8,10,blue);Rect(6,5,8,9,paper);break;
                case "paste": Rect(3,4,10,10,gold);Rect(5,2,6,3,violet);Line(ink,new(5,8),new(11,8));Line(ink,new(5,11),new(10,11));break;
                case "move": Arrow(8.5f,8,1,0,mint);Command(violet,new(2.5f,3),new(2.5f,13));break;
                case "file": Page(paper);break;
                case "file-image": Page(mint);Mountain(4.5f,8);break;
                case "file-audio": Page(violet);Note(7,8);break;
                case "file-video": Page(rose);Poly(ink,new(7,7),new(11,10),new(7,13));break;
                case "file-archive": Page(gold);Line(ink,new(8,7),new(10,7));Line(ink,new(7,9),new(9,9));Line(ink,new(8,11),new(10,11));break;
                case "file-app": Page(blue);Rect(6,7,5,5,ink);Line(cyan,new(7,9),new(10,9));break;
                case "file-text": Page(paper);Line(ink,new(6,8),new(11,8));Line(ink,new(6,10),new(11,10));Line(ink,new(6,12),new(9,12));break;
                case "file-link": Page(blue);Line(ink,new(6,12),new(11,7));Line(ink,new(8,7),new(11,7),new(11,10));break;
                default: throw new ArgumentOutOfRangeException(nameof(role));
            }
        }
        finally {g.Restore(state);}
    }
}
