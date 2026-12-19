using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MotionDesk.UI;

// Authored Win11-style command glyphs, separate from file-type icons.
// No Windows resource binaries or font files; accessible text remains on buttons.
internal static class EraModernCommandArt
{
    internal static Bitmap Render(string role,int size)
    {
        if(size is <8 or >256)throw new ArgumentOutOfRangeException(nameof(size));
        var b=new Bitmap(size,size,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            using var g=Graphics.FromImage(b);
            g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(size/24f,size/24f);
            using var pen=new Pen(Color.FromArgb(55,65,75),1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            using var accent=new Pen(Color.FromArgb(0,103,184),1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            void Lines(params PointF[] points)=>g.DrawLines(pen,points);
            switch(role)
            {
                case "new-folder":
                    Lines(new(3,8),new(3,5),new(10,5),new(13,8),new(21,8),new(21,19),new(3,19),new(3,8));
                    g.DrawLine(accent,12,10,12,17);g.DrawLine(accent,8.5f,13.5f,15.5f,13.5f);break;
                case "cut":
                    g.DrawEllipse(pen,3,14,6,6);g.DrawEllipse(pen,15,14,6,6);
                    Lines(new(8,15),new(18,3));Lines(new(16,15),new(6,3));break;
                case "copy":
                    Lines(new(8,4),new(19,4),new(19,16),new(16,16));g.DrawRectangle(pen,4,8,12,12);break;
                case "paste":
                    g.DrawRectangle(pen,5,5,14,16);g.FillRectangle(Brushes.White,8,3,8,5);g.DrawRectangle(pen,8,3,8,5);
                    g.DrawLine(pen,9,13,15,13);g.DrawLine(pen,9,17,15,17);break;
                case "rename":
                    g.DrawRectangle(pen,3,6,18,12);g.DrawLine(accent,12,3,12,21);g.DrawLine(accent,9,3,15,3);g.DrawLine(accent,9,21,15,21);break;
                case "delete":
                    Lines(new(6,7),new(7,21),new(17,21),new(18,7));g.DrawLine(pen,4,7,20,7);
                    Lines(new(9,7),new(9,4),new(15,4),new(15,7));g.DrawLine(pen,10,10,10,18);g.DrawLine(pen,14,10,14,18);break;
                case "sort":
                    Lines(new(6,19),new(6,5),new(3,8));Lines(new(6,5),new(9,8));
                    Lines(new(18,5),new(18,19),new(15,16));Lines(new(18,19),new(21,16));break;
                case "view":
                    for(int i=0;i<3;i++){float y=5+7*i;g.DrawRectangle(pen,3,y,3,3);g.DrawLine(pen,10,y+1.5f,21,y+1.5f);}break;
                case "more":
                    using(var dot=new SolidBrush(pen.Color))for(int i=0;i<3;i++)g.FillEllipse(dot,4+7*i,10.5f,3,3);break;
                default:throw new ArgumentOutOfRangeException(nameof(role));
            }
            return b;
        }
        catch{b.Dispose();throw;}
    }
}
