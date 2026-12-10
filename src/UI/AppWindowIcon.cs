namespace MotionDesk.UI;

internal static class AppWindowIcon
{
    internal static Icon Value { get; } = Load();


    internal enum Season { Original, Christmas, Carnival, Easter, National }
    internal static DateTime OrthodoxEaster(int year)
    {
        int a = year % 4, b = year % 7, c = year % 19;
        int d = (19 * c + 15) % 30, e = (2 * a + 4 * b - d + 34) % 7;
        int month = (d + e + 114) / 31, day = (d + e + 114) % 31 + 1;
        return new System.Globalization.JulianCalendar().ToDateTime(year, month, day, 0, 0, 0, 0);
    }
    internal static Season SelectSeason(DateTime date, bool enabled)
    {
        if (!enabled) return Season.Original;
        date = date.Date;
        if ((date.Month == 3 && date.Day == 25) || (date.Month == 10 && date.Day == 28)) return Season.National;
        if (date.Month == 12 || (date.Month == 1 && date.Day <= 6)) return Season.Christmas;
        if (date.Year is < 1900 or > 2099) return Season.Original;
        var easter = OrthodoxEaster(date.Year);
        if (date >= easter.AddDays(-7) && date <= easter.AddDays(6)) return Season.Easter;
        if (date >= easter.AddDays(-70) && date <= easter.AddDays(-49)) return Season.Carnival;
        return Season.Original;
    }

    // Christmas replaces the canonical ICO with the existing blue Spectrum
    // sphere; other seasons retain the canonical icon. No additional timer.
    internal static void DrawSeasonal(Graphics g, Rectangle bounds, Season season)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        if (season == Season.Christmas) { DrawChristmasSpectrum(g, bounds); return; }
        DrawCanonical(g, bounds);
        if (season == Season.Original) return;
        var saved = g.Save();
        try
        {
            g.TranslateTransform(bounds.X, bounds.Y);
            g.ScaleTransform(bounds.Width / 100f, bounds.Height / 100f);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var white = new SolidBrush(Color.White);
            using var blue = new SolidBrush(Color.FromArgb(22, 111, 209));
            using var red = new SolidBrush(Color.FromArgb(211, 38, 63));
            using var gold = new SolidBrush(Color.FromArgb(255, 201, 77));
            using var violet = new SolidBrush(Color.FromArgb(140, 62, 187));
            using var dark = new SolidBrush(Color.FromArgb(20, 32, 58));
            switch (season)
            {
                case Season.Carnival:
                    g.FillEllipse(dark, 41, 63, 58, 34);
                    g.FillPolygon(violet, new PointF[] { new(44, 67), new(69, 73), new(95, 66), new(90, 89), new(70, 96), new(49, 88) });
                    g.FillEllipse(gold, 51, 76, 15, 8);
                    g.FillEllipse(gold, 75, 76, 15, 8);
                    break;
                case Season.Easter:
                    g.FillEllipse(dark, 52, 65, 46, 34);
                    g.FillEllipse(red, 54, 60, 23, 35);
                    g.FillEllipse(gold, 74, 65, 23, 30);
                    using (var stripe = new Pen(Color.White, 2.5f))
                    { g.DrawLine(stripe, 57, 78, 74, 78); g.DrawLine(stripe, 77, 80, 94, 80); }
                    break;
                case Season.National:
                    g.FillRectangle(white, 53, 65, 46, 32);
                    for (int i = 0; i < 9; i += 2) g.FillRectangle(blue, 54, 66 + i * 3.3f, 44, 3.3f);
                    g.FillRectangle(blue, 54, 66, 18, 18);
                    g.FillRectangle(white, 61, 66, 4, 18);
                    g.FillRectangle(white, 54, 73, 18, 4);
                    break;
            }
        }
        finally { g.Restore(saved); }
    }

    // Large logos (start screen, welcome guide) come from the full-size artwork of the same icon: stretching an ICO frame
    // shows its pixels. Small ones keep the ICO, whose frames are tuned for those sizes.
    private static readonly Lazy<Bitmap> Artwork = new(() => Embedded("opsis-spectrum-artwork.png"));

    private static void DrawCanonical(Graphics g, Rectangle bounds)
    {
        if (Math.Max(bounds.Width, bounds.Height) <= 48) { g.DrawIcon(Value, bounds); return; }
        var state = g.Save();
        try
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.DrawImage(Artwork.Value, bounds);
        }
        finally { g.Restore(state); }
    }

    private static Bitmap Embedded(string name)
    {
        using var stream = typeof(AppWindowIcon).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException("Embedded branding artwork is missing: " + name);
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    // The existing intro artwork is embedded once, not copied into another
    // asset directory. Lazy decode happens only when Christmas is displayed.
    private static readonly Lazy<Bitmap> ChristmasSpectrum = new(() =>
    {
        using var stream = typeof(AppWindowIcon).Assembly.GetManifestResourceStream("opsis-spectrum-blue.png")
            ?? throw new InvalidDataException("Embedded Spectrum branding artwork is missing.");
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    });

    internal static Size ChristmasSpectrumSourceSize => ChristmasSpectrum.Value.Size;

    private static void DrawChristmasSpectrum(Graphics g, Rectangle bounds)
    {
        var state = g.Save();
        try
        {
            float side = Math.Min(bounds.Width, bounds.Height);
            g.TranslateTransform(bounds.X + (bounds.Width - side) / 2f, bounds.Y + (bounds.Height - side) / 2f);
            g.ScaleTransform(side / 100f, side / 100f);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            // Keep the sphere round; omit the original square blue backdrop.
            var sphere = new RectangleF(9, 16, 82, 82);
            using (var circle = new System.Drawing.Drawing2D.GraphicsPath())
            {
                circle.AddEllipse(sphere);
                var clip = g.Save();
                g.SetClip(circle, System.Drawing.Drawing2D.CombineMode.Intersect);
                g.DrawImage(ChristmasSpectrum.Value, sphere);
                g.Restore(clip);
                using var rim = new Pen(Color.FromArgb(180, 218, 237, 255), .9f);
                g.DrawPath(rim, circle);
            }

            // Curved velvet Santa hat, fitted over the glass sphere.
            using var hat = new System.Drawing.Drawing2D.GraphicsPath();
            hat.AddBezier(19, 28, 25, 16, 36, 1, 53, 2);
            hat.AddBezier(53, 2, 67, 1, 76, 11, 86, 7);
            hat.AddBezier(86, 7, 91, 6, 94, 10, 91, 15);
            hat.AddBezier(91, 15, 83, 21, 76, 21, 72, 30);
            hat.AddBezier(72, 30, 55, 24, 37, 25, 19, 28);
            hat.CloseFigure();
            using var velvet = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(16, 0, 80, 34),
                Color.FromArgb(255, 91, 104), Color.FromArgb(125, 6, 35), 65f);
            g.FillPath(velvet, hat);
            using var seam = new Pen(Color.FromArgb(160, 255, 190, 185), .8f);
            g.DrawBezier(seam, 29, 21, 40, 6, 51, 4, 63, 9);
            using var cuff = new System.Drawing.Drawing2D.GraphicsPath();
            cuff.AddBezier(15, 26, 29, 18, 54, 18, 74, 25);
            cuff.AddBezier(74, 25, 80, 27, 79, 35, 73, 36);
            cuff.AddBezier(73, 36, 54, 29, 32, 29, 19, 36);
            cuff.AddBezier(19, 36, 12, 38, 9, 30, 15, 26);
            cuff.CloseFigure();
            using var fur = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(9, 18, 72, 21),
                Color.White, Color.FromArgb(192, 215, 235), 90f);
            g.FillPath(fur, cuff);
            using var pom = new System.Drawing.Drawing2D.GraphicsPath();
            pom.AddEllipse(82, 5, 16, 16);
            using var pomBrush = new System.Drawing.Drawing2D.PathGradientBrush(pom)
            {
                CenterPoint = new PointF(87, 9),
                CenterColor = Color.White,
                SurroundColors = [Color.FromArgb(198, 219, 239)]
            };
            g.FillPath(pomBrush, pom);
        }
        finally { g.Restore(state); }
    }

    private static Icon Load()
    {
        try { return new Icon(Path.Combine(AppContext.BaseDirectory, "assets", "Opsis.ico")); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return SystemIcons.Application;
        }
    }
}

internal class AppDialog : Form
{
    public AppDialog() => Icon = AppWindowIcon.Value;
}
