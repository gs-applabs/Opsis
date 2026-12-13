using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>A non-interactive graphical mockup of a preset. Never changes the Windows desktop.</summary>
public sealed class AppearancePreviewForm : Form
{
    private readonly AppearancePresets.Preset _preset;
    public AppearancePreviewForm(AppearancePresets.Preset preset)
    {
        _preset = preset;
        Text = "Opsis — Appearance Preview / Προεπισκόπηση";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(870, 570);
        MinimumSize = new Size(570, 420);
        Controls.Add(new DesktopCanvas(preset) { Dock = DockStyle.Fill, AccessibleName = "Appearance preview canvas" });
        Controls.Add(new Label
        {
            Text = "Visual simulation only — your Windows settings are unchanged. / Ενδεικτική απεικόνιση — καμία αλλαγή συστήματος.",
            Dock = DockStyle.Bottom, Height = 38, TextAlign = ContentAlignment.MiddleCenter
        });
    }

    // Inline Gallery review uses the existing appearance canvas rather than a second renderer.
    public static Bitmap RenderPreview(AppearancePresets.Preset preset)
    {
        AppearancePresets.Validate(preset);
        using var canvas = new DesktopCanvas(preset) { Size = new Size(840, 480) };
        var bitmap = new Bitmap(canvas.Width, canvas.Height);
        try { canvas.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); return bitmap; }
        catch { bitmap.Dispose(); throw; }
    }

    private sealed class DesktopCanvas : Control
    {
        private readonly AppearancePresets.Preset _p;
        public DesktopCanvas(AppearancePresets.Preset p)
        {
            _p = p;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var b = ClientRectangle;
            if (b.Width < 200 || b.Height < 180) return;
            using var bg = new LinearGradientBrush(b, Color.FromArgb(25, 51, 88), Color.FromArgb(12, 15, 36), 65f);
            g.FillRectangle(bg, b);

            using var heading = new Font("Segoe UI", 18, FontStyle.Bold);
            using var small = new Font("Segoe UI", 10);
            using var text = new SolidBrush(Color.White);
            using var secondary = new SolidBrush(Color.FromArgb(211, 220, 241));
            g.DrawString(_p.Name, heading, text, 30, 24);
            g.DrawString("Windows 11 / Start Studio — indicative layout", small, secondary, 32, 63);

            // Draw a Start-like launcher mockup, intentionally separate from the actual shell.
            var menu = new Rectangle(30, 110, Math.Min(400, b.Width - 80), Math.Max(160, b.Height - 208));
            using (var panel = new SolidBrush(Color.FromArgb(226, 234, 247))) g.FillRoundedRectangle(panel, menu, 18);
            using var dark = new SolidBrush(Color.FromArgb(38, 48, 72));
            g.DrawString("OPSIS START STUDIO", small, dark, menu.Left + 22, menu.Top + 18);
            using (var searchBrush = new SolidBrush(Color.White))
                g.FillRoundedRectangle(searchBrush, new Rectangle(menu.Left + 20, menu.Top + 53, menu.Width - 40, 34), 7);
            g.DrawString("Search applications…", small, dark, menu.Left + 32, menu.Top + 61);
            for (var i = 0; i < 8 && menu.Top + 117 + i * 39 < menu.Bottom - 22; i++)
            {
                using var iconBrush = new SolidBrush(Color.FromArgb(70 + i * 15, 112 + i * 9, 189));
                g.FillRoundedRectangle(iconBrush, new Rectangle(menu.Left + 26, menu.Top + 112 + i * 39, 24, 24), 5);
                g.DrawString(i % 2 == 0 ? "Application" : "Folder group", small, dark,
                    menu.Left + 62, menu.Top + 113 + i * 39);
            }

            // Taskbar placement and search/Widgets/Task View visibility reflect selected P2 values.
            var task = new Rectangle(0, b.Bottom - 64, b.Width, 64);
            using (var bar = new SolidBrush(Color.FromArgb(238, 243, 250)))
                g.FillRectangle(bar, task);
            int count = 3 + (_p.TaskbarWidgets != 0 ? 1 : 0) +
                (_p.TaskbarTaskView != 0 ? 1 : 0) + (_p.TaskbarSearch != 0 ? 1 : 0);
            int startX = _p.TaskbarAlignment == 0 ? 26 : Math.Max(26, (b.Width - count * 45) / 2);
            for (var i = 0; i < count; i++)
            {
                using var tile = new SolidBrush(i == 0 ? Color.FromArgb(28, 107, 195) : Color.FromArgb(96, 127, 175));
                g.FillRoundedRectangle(tile, new Rectangle(startX + 45 * i, task.Top + 18, 27, 27), 6);
            }
            g.DrawString("Explorer: " + (_p.CompactMode == 1 ? "compact" : "regular") +
                " · Extensions: " + (_p.HideFileExt == 0 ? "shown" : "hidden"), small,
                secondary, Math.Min(b.Width - 290, 460), 115);
            if (_p.OpsisTaskbar is { } visual)
            {
                // Render the same detached geometry as the live Opsis bar, on a scaled
                // separate monitor diagram so it cannot obscure the native shell preview.
                var sample = new Rectangle(Math.Max(10, b.Right - 245), Math.Max(190, b.Bottom - 205), 220, 120);
                using var screenBrush = new SolidBrush(Color.FromArgb(22, 29, 46));
                g.FillRectangle(screenBrush, sample);
                var modelScreen = new Rectangle(0, 0, 1920, 1080);
                var modelWork = new Rectangle(0, 0, 1920, 1032);
                var native = new Rectangle(0, 1032, 1920, 48);
                var box = OpsisTaskbarDesigner.CalculateBounds(visual, modelScreen, modelWork, native, 5);
                var scaled = new Rectangle(sample.Left + box.X * sample.Width / 1920,
                    sample.Top + box.Y * sample.Height / 1080,
                    Math.Max(2, box.Width * sample.Width / 1920), Math.Max(2, box.Height * sample.Height / 1080));
                using var accent = new SolidBrush(Color.FromArgb(102, 190, 238));
                if (visual.Segmented)
                {
                    bool vertical = box.Height > box.Width;
                    int segmentCount = 4;
                    int segment = Math.Max(1, (vertical ? scaled.Height : scaled.Width) / segmentCount);
                    for (int i = 0; i < segmentCount; i++)
                        g.FillRectangle(accent, vertical ?
                            new Rectangle(scaled.Left, scaled.Top + i * segment, scaled.Width, Math.Max(1, segment - 1)) :
                            new Rectangle(scaled.Left + i * segment, scaled.Top, Math.Max(1, segment - 1), scaled.Height));
                }
                else g.FillRectangle(accent, scaled);
                g.DrawString("Opsis • " + visual.Edge, small, secondary, sample.Left, sample.Top - 18);
            }
            if (_p.OpsisStartButtonStyle is { } style)
                OpsisStartButtonArt.Draw(g,new Rectangle(startX,task.Top+14,35,35),style);
            if (_p.Materials is { } materials && b.Width >= 650)
            {
                var swatches = new[] { ("Containers",materials.Containers),("DeskStrip",materials.DeskStrip),("Widgets",materials.Widgets) };
                for(int i=0;i<swatches.Length;i++)
                {
                    var (label,material)=swatches[i];
                    var rect=new Rectangle(b.Right-290,176+i*42,260,36);
                    using var tint=new SolidBrush(Color.FromArgb(Math.Clamp(material.Opacity*255/100,32,255),material.Color));
                    g.FillRoundedRectangle(tint,rect,Math.Clamp(material.Radius,2,16));
                    g.DrawString(label+" · "+material.Mode,small,text,rect.Left+10,rect.Top+8);
                }
            }
            g.DrawString("Hot Corners: " + (_p.HotCornersEnabled ? "on" : "off"), small,
                secondary, Math.Min(b.Width - 290, 460), 143);
        }
    }
}

internal static class RoundedCanvas
{
    internal static void FillRoundedRectangle(this Graphics graphics, Brush brush, Rectangle rect, int radius)
    {
        using var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        graphics.FillPath(brush, path);
    }
}
