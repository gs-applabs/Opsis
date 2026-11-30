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
        if (_profile.Mode != "Clock")
        {
            OpsisScreensaverStudio.RequireLocalImage(_profile.ImagePath);
            using var input = Image.FromFile(_profile.ImagePath);
            if ((long)input.Width * input.Height > 45_000_000)
                throw new InvalidDataException("Screensaver image exceeds the safe pixel budget.");
            _image = new Bitmap(input);
        }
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

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_image != null)
        {
            var bounds = ClientRectangle;
            g.DrawImage(_image, ImageBounds(bounds, _image.Size, _profile.ImageFit));
        }
        using var shade = new SolidBrush(Color.FromArgb((int)(255 * _profile.DimPercent / 100.0),
            Color.Black));
        g.FillRectangle(shade, ClientRectangle);
        if (_profile.Mode == "StaticImage") return;
        var text = _lastClockText = ClockText(DateTime.Now, _profile.ShowSeconds);
        using var font = new Font("Segoe UI Variable Display", Math.Clamp(Width / 20f, _embedded ? 8f : 32f, 90f),
            FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(Color.White);
        using var center = new StringFormat { Alignment = _profile.ClockPosition.EndsWith("Left") ? StringAlignment.Near :
            _profile.ClockPosition.EndsWith("Right") ? StringAlignment.Far : StringAlignment.Center,
            LineAlignment = _profile.ClockPosition.StartsWith("Top") ? StringAlignment.Near :
            _profile.ClockPosition.StartsWith("Bottom") ? StringAlignment.Far : StringAlignment.Center };
        var area = ClientRectangle;
        int inset = Math.Min(24, Math.Min(area.Width, area.Height) / 8);
        area.Inflate(-inset, -inset);
        g.DrawString(text, font, brush, area, center);
    }
}
