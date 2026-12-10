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
        foreach (var (language, page) in new[] { ("el", 0), ("el", WelcomeGuide.PageCount - 1), ("ar", WelcomeGuide.PageCount - 1), ("de", 1) })
        {
            MotionDesk.Services.LocalizationManager.SetLanguage(language);
            shell.ShowWelcomeGuide();
            var shown = shell._welcomeGuide!;
            shown.GoTo(page);
            Application.DoEvents();
            using var picture = new Bitmap(shown.Width, shown.Height);
            shown.DrawToBitmap(picture, new Rectangle(Point.Empty, shown.Size));
            picture.Save(Path.Combine(folder, $"guide-{language}-{page + 1}.png"));
            report.AppendLine($"guide {language} page {page + 1}: covers client area: {shown.Bounds == shell.RectangleToScreen(shell.ClientRectangle)}");
        }
        { var settings = MotionDesk.Services.AppSettings.Load(); settings.FamilySuggested = true; settings.Save(); }
        shell.PreviewSeasonalDate(new DateTime(2026, 6, 15));   // a date without a season
        {
            var plain = shell._welcomeGuide!;
            plain.GoTo(0);
            Application.DoEvents();
            using var picture = new Bitmap(plain.Width, plain.Height);
            plain.DrawToBitmap(picture, new Rectangle(Point.Empty, plain.Size));
            picture.Save(Path.Combine(folder, "guide-no-season.png"));
            using var start = shell.CreateStartupSplash();
            start.Show(shell);
            Application.DoEvents();
            using var frame = new Bitmap(start.Width, start.Height);
            start.DrawToBitmap(frame, new Rectangle(Point.Empty, start.Size));
            frame.Save(Path.Combine(folder, "splash-no-season.png"));
        }
        var closing = shell._welcomeGuide!;
        var shrink = System.Diagnostics.Stopwatch.StartNew();
        closing.Finish();
        while (!closing.IsDisposed && shrink.ElapsedMilliseconds < 5000) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
        report.AppendLine($"guide closed: {closing.IsDisposed} after {shrink.ElapsedMilliseconds} ms; recorded version: {MotionDesk.Services.AppSettings.Load().WelcomeGuideShownFor}");
        File.WriteAllText(Path.Combine(folder, "report.txt"), report.ToString());
        return 0;
    }
}

public partial class MainWindow
{
    private WelcomeGuide? _welcomeGuide;

    // Over the content of this window, modeless; after it closes the family presentation is offered once.
    internal void ShowWelcomeGuide()
    {
        if (IsDisposed || !Visible) return;
        if (_welcomeGuide is { IsDisposed: false }) { _welcomeGuide.Activate(); return; }
        var guide = _welcomeGuide = new WelcomeGuide(this);
        guide.FormClosed += (_, _) =>
        {
            _welcomeGuide = null;
            if (IsDisposed || Disposing || !Visible) return;
            var settings = MotionDesk.Services.AppSettings.Load();
            if (!guide.OpenFamilyAfterClose && settings.FamilySuggested) return;
            settings.FamilySuggested = true;
            settings.Save();
            BeginInvoke(new Action(MotionDesk.Widgets.FamilyWindows.ShowFamily));
        };
        guide.Show(this);
    }

    internal Rectangle WindowLogoOnScreen() => SplashLogoOnScreen();
    internal void DrawWindowLogo(Graphics g, Rectangle bounds) => AppWindowIcon.DrawSeasonal(g, bounds, _displayedSeason);

    internal void SetThemeFromGuide(bool dark)
    {
        if (MotionDesk.UI.ThemeManager.Current.IsDark != dark)
            QueueThemeSelection(OpsisThemeCatalog.Toggle(MotionDesk.Services.AppSettings.Peek().ThemeMode, MotionDesk.UI.ThemeManager.Current.IsDark));
    }
}

public partial class MainWindow
{
    internal (Color Text, Color Secondary, Color Accent, Color Border) GuidePalette
    {
        get { var c = CurrentSkinColors; return (c.Text, c.Secondary, c.Accent, c.Border); }
    }
}
