using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using MotionDesk.UI;

namespace MotionDesk.Services;

/// <summary>
/// Pictures for the taskbar's Start button in the manner of each older Windows. Opsis draws them itself, with its
/// own emblem: the Windows logo is not copied.
/// </summary>
internal static class StartButtonArt
{
    private const int Scale = 3;   // sharp up to 300% display scaling
    private const int Version = 2; // part of the file name, so that a new drawing is written

    /// <returns>The picture file and the button width in layout units; ("", 0) for the Windows button.</returns>
    internal static (string Path, int Width) File(int button)
    {
        if (button is < 1 or > 5) return ("", 0);
        try
        {
            var greek = MainWindow.StudioText("en", "el");
            var folder = System.IO.Path.Combine(AppPaths.AppDataFolder, "start-buttons");
            var path = System.IO.Path.Combine(folder, $"button-{button}-{greek}-{Version}.png");
            if (!System.IO.File.Exists(path))
            {
                Directory.CreateDirectory(folder);
                using var picture = Draw(button);
                picture.Save(path, ImageFormat.Png);
            }
            return (path, button == 1 ? 104 : 0);
        }
        catch (Exception ex) { RotatingLogger.Write("Start button picture: " + ex.Message); return ("", 0); }
    }

    internal static Bitmap Draw(int button)
    {
        int width = (button == 1 ? 104 : 44) * Scale, height = 48 * Scale;
        var picture = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(picture);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(Scale, Scale);
        switch (button)
        {
            case 1: Green(g); break;
            case 2: Orb(g, Color.FromArgb(70, 88, 104), Color.FromArgb(8, 14, 22), Color.FromArgb(120, 190, 220)); break;
            case 3: Orb(g, Color.FromArgb(96, 170, 236), Color.FromArgb(12, 48, 104), Color.FromArgb(200, 232, 255)); break;
            case 4: Emblem(g, new RectangleF(11, 13, 22, 22), Color.White, Color.White, Color.White, Color.White); break;
            default: Emblem(g, new RectangleF(13, 15, 18, 18), Color.White, Color.White, Color.White, Color.White); break;
        }
        return picture;
    }

    // Opsis' emblem: a ring in four quarters with a dot in the middle.
    internal static void Emblem(Graphics g, RectangleF box, Color top, Color right, Color bottom, Color left)
    {
        float thickness = box.Width * .22f;
        var ring = RectangleF.Inflate(box, -thickness / 2, -thickness / 2);
        var colours = new[] { right, bottom, left, top };
        for (int quarter = 0; quarter < 4; quarter++)
        {
            using var pen = new Pen(colours[quarter], thickness);
            g.DrawArc(pen, ring, -45 + quarter * 90 + 5, 80);
        }
        using var dot = new SolidBrush(top);
        float size = box.Width * .24f;
        g.FillEllipse(dot, box.X + (box.Width - size) / 2, box.Y + (box.Height - size) / 2, size, size);
    }

    private static void Colours(Graphics g, RectangleF box) => Emblem(g, box, Color.FromArgb(255, 138, 48),
        Color.FromArgb(150, 214, 60), Color.FromArgb(255, 204, 40), Color.FromArgb(70, 172, 255));

    // The wide green button: square on the left, round on the right.
    private static void Green(Graphics g)
    {
        using var shape = new GraphicsPath();
        shape.AddLine(0, 0, 90, 0);
        shape.AddBezier(90, 0, 108, 11, 108, 37, 90, 48);      // the whole height of the taskbar, as on XP
        shape.AddLine(90, 48, 0, 48);
        shape.CloseFigure();
        using (var fill = new LinearGradientBrush(new RectangleF(0, 0, 108, 48), Color.White, Color.White, LinearGradientMode.Vertical))
        {
            fill.InterpolationColors = new ColorBlend
            {
                Colors = new[] { Color.FromArgb(134, 204, 110), Color.FromArgb(58, 156, 48), Color.FromArgb(48, 138, 40), Color.FromArgb(36, 110, 30) },
                Positions = new[] { 0f, .18f, .82f, 1f }
            };
            g.FillPath(fill, shape);
        }
        using (var edge = new Pen(Color.FromArgb(110, 0, 40, 0), 1.2f)) g.DrawPath(edge, shape);
        Colours(g, new RectangleF(10, 14, 20, 20));
        using var font = new Font("Trebuchet MS", 17f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel);
        using var shadow = new SolidBrush(Color.FromArgb(140, 0, 30, 0));
        var text = MainWindow.StudioText("start", "έναρξη");
        var box = new RectangleF(34, 12, 68, 24);
        using var format = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(text, font, shadow, new RectangleF(box.X + 1, box.Y + 1, box.Width, box.Height), format);
        g.DrawString(text, font, Brushes.White, box, format);
    }

    // The round glass button.
    private static void Orb(Graphics g, Color light, Color dark, Color rim)
    {
        var ball = new RectangleF(2, 4, 40, 40);
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(ball);
            using var fill = new PathGradientBrush(path) { CenterPoint = new PointF(22, 34), CenterColor = light, SurroundColors = new[] { dark } };
            g.FillPath(fill, path);
        }
        using (var edge = new Pen(Color.FromArgb(200, rim), 1.3f)) g.DrawEllipse(edge, ball);
        Colours(g, new RectangleF(12, 14, 20, 20));
        using var sheen = new LinearGradientBrush(new RectangleF(7, 6, 30, 18), Color.FromArgb(170, Color.White), Color.FromArgb(10, Color.White), LinearGradientMode.Vertical);
        g.FillEllipse(sheen, 7, 6, 30, 17);
    }
}
