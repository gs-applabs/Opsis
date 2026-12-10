using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MotionDesk.UI;

// Where the splash lands and what it is painted with: all read from the live main window.
internal sealed record SplashTarget(Func<Rectangle> LogoOnScreen, Action<Graphics, Rectangle> DrawLogo,
    Color Background, Color Accent, Color Text, Color SecondaryText);

// The start screen shared by the GS App Labs applications: it covers the client area of the already shown main window,
// stays 1400 ms, then in 650 ms flies its logo onto the window's own logo while the captions fade (350 ms), and closes.
internal sealed class StartupSplash : Form
{
    internal const int HoldMs = 1400, FlightMs = 650, FadeMs = 350;

    private readonly Form _main;
    private readonly SplashTarget _target;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private readonly Stopwatch _clock = new();
    private float _flight, _captions = 1f;

    internal StartupSplash(Form main, SplashTarget target)
    {
        _main = main;
        _target = target;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = target.Background;
        Text = "Opsis " + Services.AppVersion.Label;
        FitToMain();
        _main.LocationChanged += OnMainChanged;
        _main.SizeChanged += OnMainChanged;
        _main.DpiChanged += OnMainDpiChanged;
        _main.FormClosed += OnMainClosed;
        _main.VisibleChanged += OnMainVisibility;
        _timer.Tick += (_, _) => Step();
    }

    // The window never takes the focus from the application it covers.
    protected override bool ShowWithoutActivation => true;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Refresh();
        _timer.Start();
    }

    // The clock starts at the first tick, so start-up work still running on this thread does not shorten the splash.
    private void Step()
    {
        if (!_clock.IsRunning) { _clock.Start(); return; }
        Seek((int)_clock.ElapsedMilliseconds);
        if (_clock.ElapsedMilliseconds >= HoldMs + FlightMs) Close();
    }

    internal void Seek(int milliseconds)
    {
        float t = Math.Clamp((milliseconds - HoldMs) / (float)FlightMs, 0f, 1f);
        float flight = t < 0.5f ? 2 * t * t : 1 - MathF.Pow(-2 * t + 2, 2) / 2;   // quadratic ease-in-out
        float captions = 1f - Math.Clamp((milliseconds - HoldMs) / (float)FadeMs, 0f, 1f);
        if (flight == _flight && captions == _captions) return;
        _flight = flight;
        _captions = captions;
        Invalidate();
    }

    private void OnMainChanged(object? sender, EventArgs e)
    {
        if (_main.WindowState == FormWindowState.Minimized) Close();
        else FitToMain();
    }

    private void OnMainDpiChanged(object? sender, DpiChangedEventArgs e) => FitToMain();
    private void OnMainClosed(object? sender, FormClosedEventArgs e) => Close();
    private void OnMainVisibility(object? sender, EventArgs e) { if (!_main.Visible) Close(); }

    private void FitToMain()
    {
        Bounds = _main.RectangleToScreen(_main.ClientRectangle);
        Invalidate();
    }

    private float Px(float logical) => logical * _main.DeviceDpi / 96f;

    private static RectangleF Between(RectangleF a, RectangleF b, float t) => new(
        a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Width + (b.Width - a.Width) * t, a.Height + (b.Height - a.Height) * t);

    // Start rectangles of the 200x200 tile and its 120 icon, centred 70 above the middle (shrunk only on very small windows).
    internal (RectangleF Tile, RectangleF Icon) StartRectangles()
    {
        float side = Math.Min(Px(200), Math.Max(1, Math.Min(ClientSize.Width, ClientSize.Height) * 0.6f));
        float centerX = ClientSize.Width / 2f, centerY = ClientSize.Height / 2f - Px(70) * side / Px(200);
        float icon = side * 0.6f;
        return (new RectangleF(centerX - side / 2, centerY - side / 2, side, side), new RectangleF(centerX - icon / 2, centerY - icon / 2, icon, icon));
    }

    internal Rectangle LogoRectangle()
    {
        var landing = RectangleToClient(_target.LogoOnScreen());
        return Rectangle.Round(Between(StartRectangles().Icon, landing, _flight));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var (tile, _) = StartRectangles();
        RectangleF landing = RectangleToClient(_target.LogoOnScreen());

        if (_captions > 0)
        {
            using var center = new StringFormat { Alignment = StringAlignment.Center };
            float y = tile.Bottom + Px(20);
            void Line(string text, float size, FontStyle style, Color color)
            {
                using var font = new Font("Segoe UI", Px(size), style, GraphicsUnit.Pixel);
                using var brush = new SolidBrush(Color.FromArgb((int)(255 * _captions), color));
                var box = new RectangleF(0, y, ClientSize.Width, font.GetHeight(g) + Px(2));
                g.DrawString(text, font, brush, box, center);
                y = box.Bottom + Px(4);
            }
            Line("Opsis", 24, FontStyle.Bold, _target.Text);
            Line("Desktop Customization", 12, FontStyle.Regular, _target.SecondaryText);
            Line(Services.AppVersion.Label, 13, FontStyle.Regular, _target.SecondaryText);
        }

        // The accent tile travels with the logo and melts away, so the logo arrives exactly as the window draws it.
        var square = Between(tile, landing, _flight);
        int alpha = (int)(255 * (1 - _flight));
        if (alpha > 0)
        {
            float radius = square.Width * 45f / 200f * 2f;
            using var path = new GraphicsPath();
            path.AddArc(square.Left, square.Top, radius, radius, 180, 90);
            path.AddArc(square.Right - radius, square.Top, radius, radius, 270, 90);
            path.AddArc(square.Right - radius, square.Bottom - radius, radius, radius, 0, 90);
            path.AddArc(square.Left, square.Bottom - radius, radius, radius, 90, 90);
            path.CloseFigure();
            using var accent = new SolidBrush(Color.FromArgb(alpha, _target.Accent));
            g.FillPath(accent, path);
        }
        _target.DrawLogo(g, LogoRectangle());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _main.LocationChanged -= OnMainChanged;
            _main.SizeChanged -= OnMainChanged;
            _main.DpiChanged -= OnMainDpiChanged;
            _main.FormClosed -= OnMainClosed;
            _main.VisibleChanged -= OnMainVisibility;
        }
        base.Dispose(disposing);
    }
}
