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
        if ((date.Month == 12 && date.Day >= 15) || (date.Month == 1 && date.Day <= 6)) return Season.Christmas;
        if (date.Year is < 1900 or > 2099) return Season.Original;
        var easter = OrthodoxEaster(date.Year);
        if (date >= easter.AddDays(-7) && date <= easter.AddDays(6)) return Season.Easter;
        if (date >= easter.AddDays(-70) && date <= easter.AddDays(-49)) return Season.Carnival;
        return Season.Original;
    }

    // Render the actual canonical ICO unchanged underneath a small seasonal
    // illustration. No bitmap cache, file decoding per paint or added timer.
    // These are vector candidate graphics, not replacements of the EXE icon.
    internal static void DrawSeasonal(Graphics g, Rectangle bounds, Season season)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        g.DrawIcon(Value, bounds);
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
                case Season.Christmas:
                    g.FillPolygon(red, new PointF[] { new(48, 23), new(65, 2), new(91, 4), new(95, 29) });
                    g.FillRectangle(white, 45, 23, 49, 9);
                    g.FillEllipse(white, 85, 1, 13, 13);
                    using (var snow = new Pen(Color.White, 2.5f))
                        foreach (var p in new[] { new PointF(10, 12), new PointF(87, 72) })
                            for (int i = 0; i < 3; i++)
                            {
                                double angle = i * Math.PI / 3;
                                float dx = (float)Math.Cos(angle) * 7, dy = (float)Math.Sin(angle) * 7;
                                g.DrawLine(snow, p.X - dx, p.Y - dy, p.X + dx, p.Y + dy);
                            }
                    break;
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
