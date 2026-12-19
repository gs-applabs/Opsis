using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MotionDesk.UI;

// Authored, static reflective highlights. Shared by the real OPSIS caption
// and the synthetic settings preview; not the historical compositor texture.
internal static class AeroReflectionArt
{
    internal static int Strength(int amount,bool active)=>Math.Clamp(amount,0,100)*(active?2:1);
    internal static void Draw(Graphics g,Rectangle bounds,string era,int amount,bool active,bool enabled,bool high)
    {
        if(high||bounds.Width<2||bounds.Height<2)return;
        int intensity=enabled?Strength(amount,active):active?115:70;
        if(intensity==0)return;
        var saved=g.Save();
        try
        {
            g.SetClip(bounds,CombineMode.Intersect);
            var band=new Rectangle(bounds.X,bounds.Y,bounds.Width,Math.Max(1,bounds.Height/2));
            using(var shine=new LinearGradientBrush(band,Color.FromArgb(intensity,Color.White),Color.FromArgb(intensity/12,Color.White),90f))
                g.FillRectangle(shine,band);
            // Luna has its own horizontal gloss. Modern Windows chrome
            // remains flat unless the independent EPIFANEIA effect is enabled.
            if(era is not ("Vista" or "7")||!enabled)return;
            float w=bounds.Width,h=bounds.Height;
            float slope=era=="Vista"?h*1.6f:h*1.2f;
            float left=bounds.Left,top=bounds.Top,bottom=bounds.Bottom;
            using var reflection=new SolidBrush(Color.FromArgb(intensity/8,Color.White));
            using var faint=new SolidBrush(Color.FromArgb(intensity/15,Color.White));
            foreach(float fraction in new[]{.22f,.66f})
            {
                float x=left+w*fraction;
                float stripe=Math.Max(2,h*(era=="Vista"?1.5f:.85f));
                g.FillPolygon(reflection,new PointF[]{new(x,top),new(x+stripe,top),new(x-slope+stripe,bottom),new(x-slope,bottom)});
                x+=stripe+h*.2f;
                g.FillPolygon(faint,new PointF[]{new(x,top),new(x+h*.3f,top),new(x-slope+h*.3f,bottom),new(x-slope,bottom)});
            }
        }
        finally{g.Restore(saved);}
    }
}
