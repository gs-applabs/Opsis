using System.Drawing;
using System.Drawing.Drawing2D;

namespace MotionDesk.UI;

// The single painted branding mark uses the same glass Spectrum master as
// the executable/installer ICO. No approximate ribbon geometry or new timer.
internal static class OpsisBrandMark
{
    internal static void Draw(Graphics g, RectangleF bounds, double seconds = 0, bool animate = false)
        => DrawArtwork(g, bounds, AppWindowIcon.SpectrumArtwork, seconds, animate);

    internal static void DrawArtwork(Graphics g, RectangleF bounds, Bitmap artwork, double seconds = 0, bool animate = false)
    {
        float size = Math.Min(bounds.Width, bounds.Height);
        if (size <= 0) return;
        var state = g.Save();
        try
        {
            var square = new RectangleF(bounds.X + (bounds.Width-size)/2, bounds.Y + (bounds.Height-size)/2, size, size);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(artwork, square);
            // Existing callers may request their existing highlight animation.
            // Keep the source artwork fixed; do not animate or redraw geometry.
            if (animate && double.IsFinite(seconds) && size >= 36)
            {
                float y = square.Y + (float)(0.5-0.5*Math.Cos(seconds*.9))*size;
                using var clip = new GraphicsPath();
                clip.AddEllipse(square.X+size*.04f, square.Y+size*.04f, size*.92f, size*.92f);
                g.SetClip(clip, CombineMode.Intersect);
                var band = new RectangleF(square.X, y-size*.09f, size, size*.18f);
                using var shine = new LinearGradientBrush(band, Color.Transparent, Color.Transparent, 90f);
                shine.InterpolationColors = new ColorBlend {
                    Colors = [Color.Transparent, Color.FromArgb(36, 210, 242, 255), Color.Transparent],
                    Positions = [0f,.5f,1f]
                };
                g.FillRectangle(shine, band);
            }
        }
        finally { g.Restore(state); }
    }
}
