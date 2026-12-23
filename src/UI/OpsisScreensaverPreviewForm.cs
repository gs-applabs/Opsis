using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>
/// Shared native screensaver scene, fullscreen or embedded in the Windows
/// settings preview HWND. No global input hook or core/tray initialization.
/// </summary>
public sealed class OpsisScreensaverPreviewForm : Form
{
    private readonly OpsisScreensaverStudio.Profile _profile;
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 1000 };
    private Image? _image;
    private readonly DateTime _opened = DateTime.UtcNow;
    private Point? _lastMouse;
    private string? _lastClockText;
    private bool _resourcesReleased;
    private readonly IntPtr _parent;
    private readonly bool _embedded;
    protected override bool ShowWithoutActivation => _embedded;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            if (_embedded) { cp.Parent = _parent; cp.Style = (cp.Style & unchecked((int)~0x80000000u)) | 0x40000000; cp.ExStyle |= 0x08000000; }
            return cp;
        }
    }

    public OpsisScreensaverPreviewForm(OpsisScreensaverStudio.Profile profile, IntPtr parent = default, bool allScreens = false)
    {
        _parent = parent; _embedded = parent != IntPtr.Zero;
        OpsisScreensaverStudio.Validate(profile);
        _profile = profile;
        Text = "Opsis — Screensaver Preview";
        FormBorderStyle = FormBorderStyle.None;
        TopMost = !_embedded;
        if (_embedded)
        {
            StartPosition = FormStartPosition.Manual;
            if (!OpsisScreensaverHost.TryPreviewSize(parent, out var size)) throw new InvalidOperationException("Preview window is no longer available.");
            Bounds = new Rectangle(Point.Empty, size);
        }
        else if (allScreens)
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
        }
        else WindowState = FormWindowState.Maximized;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = Color.FromArgb(7, 13, 22);
        DoubleBuffered = true;
        _image = LoadSceneImage(_profile);
        _clock.Tick += (_, _) =>
        {
            if (_embedded)
            {
                if (!OpsisScreensaverHost.TryPreviewSize(_parent, out var size)) { Close(); return; }
                if (Size != size) Size = size;
            }
            if (_profile.Mode != "StaticImage")
            {
                string text = ClockText(DateTime.Now, _profile.ShowSeconds);
                if (text != _lastClockText) Invalidate();
            }
        };
        Shown += (_, _) =>
        {
            if (!_embedded) Activate();
            if (_embedded || _profile.Mode != "StaticImage") _clock.Start();
        };
        if (!_embedded)
        {
            KeyDown += (_, _) => Close();
            MouseDown += (_, _) => Close();
            MouseMove += (_, e) =>
            {
                if ((DateTime.UtcNow - _opened).TotalSeconds < 1.5) return;
                _lastMouse ??= e.Location;
                if (Math.Abs(_lastMouse.Value.X - e.X) > 8 || Math.Abs(_lastMouse.Value.Y - e.Y) > 8) Close();
            };
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_resourcesReleased)
        { _resourcesReleased = true; _clock.Stop(); _clock.Dispose(); _image?.Dispose(); _image = null; }
        base.Dispose(disposing);
    }

    internal static string ClockText(DateTime time, bool seconds) => time.ToString(seconds ? "HH:mm:ss" : "HH:mm");
    internal static Rectangle ImageBounds(Rectangle bounds, Size image, string fit)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0 || image.Width <= 0 || image.Height <= 0) return Rectangle.Empty;
        double x = (double)bounds.Width / image.Width, y = (double)bounds.Height / image.Height;
        double scale = fit == "Fit" ? Math.Min(x, y) : Math.Max(x, y);
        int width = Math.Max(1, (int)Math.Ceiling(image.Width * scale)), height = Math.Max(1, (int)Math.Ceiling(image.Height * scale));
        return new Rectangle(bounds.Left + (bounds.Width-width)/2, bounds.Top + (bounds.Height-height)/2, width, height);
    }

    private static Bitmap? LoadSceneImage(OpsisScreensaverStudio.Profile profile)
    {
        if (profile.Mode == "Clock") return null;
        OpsisScreensaverStudio.RequireLocalImage(profile.ImagePath);
        using var input = Image.FromFile(profile.ImagePath);
        if ((long)input.Width * input.Height > 45_000_000)
            throw new InvalidDataException("Screensaver image exceeds the safe pixel budget.");
        return new Bitmap(input);
    }

    // The catalog and the actual SCR host use the same scene renderer.
    // This method never creates a window or applies the profile.
    internal static Bitmap RenderCatalogPreview(OpsisScreensaverStudio.Profile profile, Size size, DateTime time)
    {
        OpsisScreensaverStudio.Validate(profile);
        if (size.Width is < 32 or > 1920 || size.Height is < 32 or > 1080)
            throw new ArgumentOutOfRangeException(nameof(size));
        using var image = LoadSceneImage(profile);
        var result = new Bitmap(size.Width, size.Height);
        try
        {
            using var graphics = Graphics.FromImage(result);
            DrawScene(graphics, new Rectangle(Point.Empty, size), profile, image, time, true);
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    private static void DrawScene(Graphics g, Rectangle bounds, OpsisScreensaverStudio.Profile profile, Image? image, DateTime time, bool compact)
    {
        if (bounds.Width < 1 || bounds.Height < 1) return;
        var state = g.Save();
        try
        {
            g.SetClip(bounds, CombineMode.Intersect);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var background = new SolidBrush(Color.FromArgb(7, 13, 22));
            g.FillRectangle(background, bounds);
            if (image != null) g.DrawImage(image, ImageBounds(bounds, image.Size, profile.ImageFit));
            using var shade = new SolidBrush(Color.FromArgb((int)(255 * profile.DimPercent / 100.0), Color.Black));
            g.FillRectangle(shade, bounds);
            if (profile.Mode == "StaticImage") return;
            using var font = new Font("Segoe UI Variable Display", Math.Clamp(bounds.Width / 20f, compact ? 8f : 32f, 90f),
                FontStyle.Regular, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(Color.White);
            using var format = new StringFormat { Alignment = profile.ClockPosition.EndsWith("Left") ? StringAlignment.Near :
                profile.ClockPosition.EndsWith("Right") ? StringAlignment.Far : StringAlignment.Center,
                LineAlignment = profile.ClockPosition.StartsWith("Top") ? StringAlignment.Near :
                profile.ClockPosition.StartsWith("Bottom") ? StringAlignment.Far : StringAlignment.Center };
            var area = bounds;
            int inset = Math.Min(24, Math.Min(area.Width, area.Height) / 8);
            area.Inflate(-inset, -inset);
            if (area.Width > 0 && area.Height > 0) g.DrawString(ClockText(time, profile.ShowSeconds), font, brush, area, format);
        }
        finally { g.Restore(state); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var now = DateTime.Now;
        DrawScene(e.Graphics, ClientRectangle, _profile, _image, now, _embedded);
        if (_profile.Mode != "StaticImage") _lastClockText = ClockText(now, _profile.ShowSeconds);
    }
}
