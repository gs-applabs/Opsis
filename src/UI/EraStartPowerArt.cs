using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MotionDesk.UI;

// Original signs, not MDL2 glyphs retrofitted into historical Start menus.
// XP documented action severity: red shutdown, yellow log off.
internal static class EraStartPowerArt
{
    internal static Bitmap Render(string era,string role,int size,bool high=false)
    {
        if(size<8||size>256)throw new ArgumentOutOfRangeException(nameof(size));
        var image=new Bitmap(size,size);
        try
        {
            using var g=Graphics.FromImage(image);g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(size/24f,size/24f);
            bool xp=era=="XP";
            if(!high)
            {
                Color top=role=="shutdown"?(xp?Color.FromArgb(251,127,99):Color.FromArgb(244,181,96)):
                    role=="signout"?Color.FromArgb(255,221,105):Color.FromArgb(170,194,214);
                Color bottom=role=="shutdown"?(xp?Color.FromArgb(185,38,19):Color.FromArgb(165,82,16)):
                    role=="signout"?Color.FromArgb(220,133,13):Color.FromArgb(61,83,104);
                var r=new RectangleF(1,1,22,22);
                using var path=new GraphicsPath();
                path.AddArc(r.X,r.Y,4,4,180,90);path.AddArc(r.Right-4,r.Y,4,4,270,90);
                path.AddArc(r.Right-4,r.Bottom-4,4,4,0,90);path.AddArc(r.X,r.Bottom-4,4,4,90,90);path.CloseFigure();
                using var face=new LinearGradientBrush(r,top,bottom,90f);g.FillPath(face,path);
                using var rim=new Pen(Color.FromArgb(220,Color.White),.9f);g.DrawPath(rim,path);
            }
            Color ink=high?SystemColors.ControlText:Color.White;
            using var pen=new Pen(ink,2f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            if(role=="shutdown")
            {
                g.DrawArc(pen,6,6,12,12,-55,290);g.DrawLine(pen,12,4,12,11);
            }
            else if(role=="signout")
            {
                // XP-era high-impact yellow action; door/arrow sign authored.
                g.DrawLines(pen,new PointF[]{new(11,5),new(5,5),new(5,19),new(11,19)});
                g.DrawLine(pen,10,12,19,12);g.DrawLines(pen,new PointF[]{new(15,8),new(19,12),new(15,16)});
            }
            else if(role=="lock")
            {
                g.DrawArc(pen,8,5,8,10,180,180);g.DrawRectangle(pen,6,11,12,8);
            }
            else
            {
                g.DrawLines(pen,new PointF[]{new(10,6),new(16,12),new(10,18)});
            }
            return image;
        }
        catch{image.Dispose();throw;}
    }
}
