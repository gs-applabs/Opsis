namespace MotionDesk.UI;

public partial class MainWindow
{
    // The logo of whichever chrome is active, in screen pixels (the studio brand panel or the classic sidebar mark).
    private Rectangle SplashLogoOnScreen()
    {
        if (_studioBrand is { IsDisposed: false, Visible: true } brand)
        {
            var bounds = brand.ClientRectangle;
            int size = Math.Min(brand.LogicalToDeviceUnits(32), Math.Max(1, bounds.Height - 8));
            int x = _iconRail ? Math.Max(0, (bounds.Width - size) / 2) : brand.LogicalToDeviceUnits(12);
            return brand.RectangleToScreen(new Rectangle(x, Math.Max(0, (bounds.Height - size) / 2), size, size));
        }
        if (_brandDot is { IsDisposed: false, Visible: true } dot) return dot.RectangleToScreen(dot.ClientRectangle);
        return RectangleToScreen(new Rectangle(LogicalToDeviceUnits(12), LogicalToDeviceUnits(12), LogicalToDeviceUnits(32), LogicalToDeviceUnits(32)));
    }

    internal StartupSplash CreateStartupSplash()
    {
        PerformLayout();
        var colors = CurrentSkinColors;
        return new StartupSplash(this, new SplashTarget(SplashLogoOnScreen,
            (g, bounds) => AppWindowIcon.DrawSeasonal(g, bounds, _displayedSeason),
            UiTheme.PageBackground, colors.Accent, colors.Text, colors.Secondary));
    }
}

public partial class MainWindow
{
    // Diagnostic (`--shot-splash <folder>`): shows the shell with its start screen and saves the frames, to check size and landing position.
    internal static int SaveSplashPreview(string folder)
    {
        Directory.CreateDirectory(folder);
        using var shell = new MainWindow(hostedByTray: true);
        shell.Show();
        Application.DoEvents();
        using var splash = shell.CreateStartupSplash();
        splash.Show(shell);
        Application.DoEvents();
        var report = new System.Text.StringBuilder();
        report.AppendLine("covers client area: " + (splash.Bounds == shell.RectangleToScreen(shell.ClientRectangle)));
        foreach (int at in new[] { 0, StartupSplash.HoldMs + StartupSplash.FlightMs / 2, StartupSplash.HoldMs + StartupSplash.FlightMs })
        {
            splash.Seek(at);
            using var frame = new Bitmap(splash.Width, splash.Height);
            splash.DrawToBitmap(frame, new Rectangle(Point.Empty, splash.Size));
            frame.Save(Path.Combine(folder, $"splash-{at}.png"));
            report.AppendLine($"{at} ms logo: {splash.LogoRectangle()}");
        }
        report.AppendLine("window logo: " + splash.RectangleToClient(shell.SplashLogoOnScreen()));
        using (var whole = new Bitmap(shell.Width, shell.Height))
        {
            shell.DrawToBitmap(whole, new Rectangle(Point.Empty, shell.Size));
            whole.Save(Path.Combine(folder, "main-window.png"));
        }
        // and the real timing: the splash must close by itself
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var live = shell.CreateStartupSplash();
        live.Show(shell);
        while (!live.IsDisposed && clock.ElapsedMilliseconds < 6000) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
        report.AppendLine($"closed by itself: {live.IsDisposed} after {clock.ElapsedMilliseconds} ms");
        File.WriteAllText(Path.Combine(folder, "report.txt"), report.ToString());
        return 0;
    }
}
