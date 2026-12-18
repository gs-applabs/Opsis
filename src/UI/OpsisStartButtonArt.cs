using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace MotionDesk.UI;

/// <summary>Reusable, GDI+ rendered Opsis Start emblems. No shell hooks, DLL injection or bitmap assets.</summary>
public static class OpsisStartButtonArt
{
    public const string DefaultStyle = "Spectrum Original";
    public static readonly string[] Styles = { "Opsis Glass", "Crystal", "Aurora", "Obsidian", "Minimal", "Classic", "Win11 Fluent", "Win11 Glass", "Win11 Dark", "Win11 Sharp", "Opsis Square",
        "Era XP", "Era Vista", "Era 7", "Era 8", "Era 10", "Era 11",
        "Spectrum Original", "Spectrum Blue", "Spectrum Emerald", "Spectrum Violet", "Spectrum Ruby", "Spectrum Gold", "Spectrum Silver" };
    // Small cached color derivatives of the canonical transparent Spectrum artwork.
    private static readonly System.Collections.Generic.Dictionary<string, Bitmap> SpectrumVariants = new(StringComparer.Ordinal);
    private static readonly object SpectrumGate = new();
    private static Bitmap SpectrumVariant(string style)
    {
        lock (SpectrumGate)
        {
            if (SpectrumVariants.TryGetValue(style, out var cached)) return cached;
            var tint = style switch
            {
                "Spectrum Blue" => Color.FromArgb(70, 165, 255),
                "Spectrum Emerald" => Color.FromArgb(45, 220, 145),
                "Spectrum Violet" => Color.FromArgb(181, 100, 255),
                "Spectrum Ruby" => Color.FromArgb(250, 85, 105),
                "Spectrum Gold" => Color.FromArgb(255, 190, 65),
                "Spectrum Silver" => Color.FromArgb(205, 215, 230),
                _ => Color.White
            };
            var result = new Bitmap(128, 128, PixelFormat.Format32bppArgb);
            try
            {
                using (var graphics = Graphics.FromImage(result))
                {
                    graphics.CompositingMode = CompositingMode.SourceCopy;
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(AppWindowIcon.SpectrumArtwork, new Rectangle(0, 0, 128, 128));
                }
                if (style != "Spectrum Original")
                {
                    for (int y = 0; y < result.Height; y++)
                    for (int x = 0; x < result.Width; x++)
                    {
                        var source = result.GetPixel(x, y);
                        if (source.A == 0) continue;
                        float light = (.2126f * source.R + .7152f * source.G + .0722f * source.B) / 255f;
                        int Channel(int channel) => Math.Clamp((int)Math.Round(light < .5f
                            ? channel * light * 2 : channel + (255 - channel) * (light - .5f) * 2), 0, 255);
                        result.SetPixel(x, y, Color.FromArgb(source.A, Channel(tint.R), Channel(tint.G), Channel(tint.B)));
                    }
                }
                SpectrumVariants.Add(style, result);
                return result;
            }
            catch { result.Dispose(); throw; }
        }
    }
    public static bool IsValid(string? style) => Array.IndexOf(Styles, style) >= 0;

    public static void Draw(Graphics graphics, Rectangle bounds, string? style, Icon? applicationIcon = null)
    {
        if (bounds.Width < 8 || bounds.Height < 8) return;
        style = style != null && IsValid(style) ? style : DefaultStyle;
        var g = graphics;
        var state = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var side = Math.Min(bounds.Width - 4, bounds.Height - 4);
            var rect = new Rectangle(bounds.X + (bounds.Width - side) / 2, bounds.Y + (bounds.Height - side) / 2, side, side);
            if (style.StartsWith("Era ", StringComparison.Ordinal))
            {
                DrawEra(g, bounds, rect, style[4..]);
                return;
            }
            if (style.StartsWith("Spectrum ", StringComparison.Ordinal))
            {
                g.DrawImage(SpectrumVariant(style), rect);
                return;
            }
            if (style == "Opsis Glass" && applicationIcon != null)
            {
                g.DrawIcon(applicationIcon, rect);
                return;
            }
            if (style.StartsWith("Win11 ", StringComparison.Ordinal) || style == "Opsis Square")
            {
                var sharp = style == "Win11 Sharp";
                var useLogo = style == "Opsis Square";
                var inset = Math.Max(2, side / 12);
                var square = Rectangle.Inflate(rect, -inset, -inset);
                var radius = sharp ? Math.Max(2, side / 14f) : Math.Max(4, side / 5f);
                using var path = RoundedSquare(square, radius);
                var squareTop = style switch
                {
                    "Win11 Dark" => Color.FromArgb(246, 52, 62, 86),
                    "Win11 Fluent" => Color.FromArgb(250, 73, 165, 237),
                    "Win11 Glass" => Color.FromArgb(230, 191, 235, 255),
                    "Win11 Sharp" => Color.FromArgb(248, 58, 116, 201),
                    _ => Color.FromArgb(238, 135, 222, 255)
                };
                var squareBottom = style switch
                {
                    "Win11 Dark" => Color.FromArgb(252, 13, 17, 31),
                    "Win11 Glass" => Color.FromArgb(237, 31, 100, 181),
                    _ => Color.FromArgb(248, 20, 53, 138)
                };
                using var fill = new LinearGradientBrush(square, squareTop, squareBottom, 87f);
                using var border = new Pen(Color.FromArgb(195, 219, 244, 255), Math.Max(1f, side / 36f));
                g.FillPath(fill, path);
                g.DrawPath(border, path);
                // Flat Windows 11-style surface: no curved shine, ellipse or top highlight.
                // Keep the subtle linear gradient and border for depth.
                DrawMark(g, square, Color.White, useLogo, applicationIcon);
                return;
            }
            if (style == "Minimal")
            {
                using var pen = new Pen(Color.FromArgb(235, 211, 245, 255), Math.Max(1.4f, side / 18f));
                g.DrawEllipse(pen, Rectangle.Inflate(rect, -3, -3));
                DrawMark(g, rect, Color.White, false, applicationIcon);
                return;
            }
            Color top, bottom, edge;
            switch (style)
            {
                case "Crystal": top = Color.FromArgb(230, 220, 250, 255); bottom = Color.FromArgb(235, 33, 115, 183); edge = Color.LightCyan; break;
                case "Aurora": top = Color.FromArgb(238, 96, 225, 189); bottom = Color.FromArgb(240, 39, 66, 159); edge = Color.FromArgb(230, 137, 255, 222); break;
                case "Obsidian": top = Color.FromArgb(244, 66, 75, 106); bottom = Color.FromArgb(251, 9, 13, 32); edge = Color.FromArgb(220, 145, 155, 210); break;
                case "Classic": top = Color.FromArgb(245, 48, 141, 213); bottom = Color.FromArgb(250, 11, 54, 130); edge = Color.White; break;
                default: top = Color.FromArgb(222, 161, 232, 255); bottom = Color.FromArgb(231, 22, 94, 178); edge = Color.FromArgb(243, 225, 249, 255); break;
            }
            var sphere = Rectangle.Inflate(rect, -2, -2);
            using var background = new LinearGradientBrush(sphere, top, bottom, 72f);
            using var outline = new Pen(edge, Math.Max(1.1f, side / 24f));
            g.FillEllipse(background, sphere);
            g.DrawEllipse(outline, sphere);
            var highlight = new Rectangle(sphere.X + side / 7, sphere.Y + side / 10, sphere.Width - side / 3, Math.Max(4, side / 3));
            using var glass = new LinearGradientBrush(highlight, Color.FromArgb(155, Color.White), Color.FromArgb(8, Color.White), 90f);
            g.FillEllipse(glass, highlight);
            using var rim = new Pen(Color.FromArgb(75, 255, 255, 255), 1);
            g.DrawArc(rim, sphere.X + 4, sphere.Y + 4, sphere.Width - 8, sphere.Height - 8, 20, 140);
            DrawMark(g, rect, Color.White, style == "Opsis Glass", applicationIcon);
        }
        finally { g.Restore(state); }
    }

    // Independently drawn historic silhouettes and four-pane motifs.
    // No bundled Microsoft resource files; Spectrum remains the OPSIS identity.
    private static void DrawEra(Graphics g, Rectangle bounds, Rectangle rect, string era)
    {
        // Era 8 is the functional 8.1-inspired companion button (8 RTM
        // had no persistent desktop Start button). Never remove navigation.
        if (era is "8" or "10" or "11")
        {
            var face = Rectangle.Inflate(rect, -Math.Max(1, rect.Width / 7), -Math.Max(1, rect.Height / 7));
            if(era=="11")
            {
                // Equal square panes, no perspective and no enclosing orb.
                DrawEraPanes(g,face,Color.FromArgb(0,120,212),false,true);
            }
            else DrawEraPanes(g, face, era == "8" ? Color.FromArgb(15, 157, 213) : Color.White, false);
            return;
        }
        bool xp = era == "XP";
        bool wide = xp && bounds.Width >= bounds.Height * 1.55;
        var faceRect = wide ? Rectangle.Inflate(bounds, -2, -3) : Rectangle.Inflate(rect, -1, -1);
        Color eraTop = xp ? Color.FromArgb(125, 202, 91) : era == "Vista" ? Color.FromArgb(87, 148, 185) : Color.FromArgb(139, 217, 252);
        Color eraBottom = xp ? Color.FromArgb(32, 113, 37) : era == "Vista" ? Color.FromArgb(14, 30, 43) : Color.FromArgb(12, 51, 104);
        using var fill = new LinearGradientBrush(faceRect, eraTop, eraBottom, 90f);
        using var edge = new Pen(xp ? Color.FromArgb(29, 90, 37) : Color.FromArgb(190, 219, 241, 252));
        if (xp)
        {
            using var shape = RoundedSquare(faceRect, Math.Max(2, faceRect.Height / 4f));
            g.FillPath(fill, shape); g.DrawPath(edge, shape);
        }
        else
        {
            g.FillEllipse(fill, faceRect); g.DrawEllipse(edge, faceRect);
            if(era=="7"&&faceRect.Width>12)
            {
                var inner=Rectangle.Inflate(faceRect,-2,-2);
                using var ring=new Pen(Color.FromArgb(150,162,226,255));
                g.DrawEllipse(ring,inner);
            }
            if (faceRect.Width > 10 && faceRect.Height > 10)
            {
                var gloss = new Rectangle(faceRect.X + faceRect.Width / 6, faceRect.Y + 2, faceRect.Width * 2 / 3, Math.Max(2, faceRect.Height / 3));
                using var shine = new LinearGradientBrush(gloss, Color.FromArgb(era=="Vista"?185:125, Color.White), Color.FromArgb(0, Color.White), 90f);
                g.FillEllipse(shine, gloss);
            }
        }
        int markSize = Math.Max(3, (int)(faceRect.Height * .66));
        var mark = new Rectangle(wide ? faceRect.Left + 4 : faceRect.Left + (faceRect.Width - markSize) / 2,
            faceRect.Top + (faceRect.Height - markSize) / 2, markSize, markSize);
        DrawEraPanes(g, mark, Color.White, true);
        if (wide)
        {
            using var font = new Font("Tahoma", Math.Max(6, faceRect.Height * .32f), FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel);
            var label = new Rectangle(mark.Right + 3, faceRect.Top, Math.Max(1, faceRect.Right - mark.Right - 5), faceRect.Height);
            TextRenderer.DrawText(g, MainWindow.StudioText("start","έναρξη"), font, label, Color.White,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    private static void DrawEraPanes(Graphics g, Rectangle r, Color mono, bool historic,bool equalSquares=false)
    {
        if (r.Width < 3 || r.Height < 3) return;
        if(equalSquares)
        {
            float side=Math.Min(r.Width,r.Height),gap=Math.Max(1,side*.075f),pane=(side-gap)/2;
            float x=r.X+(r.Width-side)/2,y=r.Y+(r.Height-side)/2;
            using var brush=new SolidBrush(mono);
            foreach(int row in new[]{0,1})foreach(int col in new[]{0,1})
                g.FillRectangle(brush,x+col*(pane+gap),y+row*(pane+gap),pane,pane);
            return;
        }
        var colors = historic ? new[] { Color.FromArgb(245, 89, 49), Color.FromArgb(133, 194, 56),
            Color.FromArgb(45, 154, 231), Color.FromArgb(255, 201, 49) } : new[] { mono, mono, mono, mono };
        // A slight flowing flag for XP/Aero, perspective quadrilateral for later eras.
        float w = r.Width, h = r.Height;
        PointF P(float x, float y) => new(r.X + x * w, r.Y + y * h);
        PointF[][] panes = historic ? new[] {
            new[] { P(.04f,.18f),P(.47f,.08f),P(.47f,.46f),P(.04f,.56f) },
            new[] { P(.53f,.08f),P(.96f,.18f),P(.96f,.56f),P(.53f,.46f) },
            new[] { P(.04f,.62f),P(.47f,.52f),P(.47f,.90f),P(.04f,1f) },
            new[] { P(.53f,.52f),P(.96f,.62f),P(.96f,1f),P(.53f,.90f) }
        } : new[] {
            new[] { P(.03f,.20f),P(.46f,.13f),P(.46f,.48f),P(.03f,.48f) },
            new[] { P(.51f,.12f),P(.97f,.03f),P(.97f,.48f),P(.51f,.48f) },
            new[] { P(.03f,.53f),P(.46f,.53f),P(.46f,.87f),P(.03f,.80f) },
            new[] { P(.51f,.53f),P(.97f,.53f),P(.97f,.97f),P(.51f,.88f) }
        };
        for (int i = 0; i < panes.Length; i++)
        {
            using var brush = new SolidBrush(colors[i]);
            g.FillPolygon(brush, panes[i]);
        }
    }

    private static GraphicsPath RoundedSquare(Rectangle r, float radius)
    {
        var p = new GraphicsPath();
        var d = Math.Min(Math.Min(r.Width, r.Height), radius * 2);
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static void DrawMark(Graphics g, Rectangle r, Color color, bool useLogo, Icon? applicationIcon)
    {
        if (useLogo && applicationIcon != null)
        {
            var size = Math.Max(9, (int)(r.Width * .53));
            var box = new Rectangle(r.X + (r.Width - size) / 2, r.Y + (r.Height - size) / 2, size, size);
            g.DrawIcon(applicationIcon, box);
            return;
        }
        // Four bright panes forming an original, clean Opsis emblem.
        var middleX = r.X + r.Width / 2f;
        var middleY = r.Y + r.Height / 2f;
        var unit = r.Width * .19f;
        var gap = Math.Max(1f, r.Width * .045f);
        using var brush = new SolidBrush(color);
        foreach (var x in new[] { middleX - unit - gap / 2, middleX + gap / 2 })
            foreach (var y in new[] { middleY - unit - gap / 2, middleY + gap / 2 })
                g.FillRectangle(brush, x, y, unit, unit);
    }

    public static void PaintButton(object? sender, PaintEventArgs e, string style, Icon? icon = null)
    {
        if (sender is not Control control) return;
        e.Graphics.Clear(control.BackColor);
        var bounds = control.ClientRectangle;
        if (bounds.Width < 8 || bounds.Height < 8) return;
        if (SystemInformation.HighContrast)
        {
            bool hover=bounds.Contains(control.PointToClient(Control.MousePosition));
            e.Graphics.Clear(hover?SystemColors.Highlight:SystemColors.Control);
            TextRenderer.DrawText(e.Graphics, MainWindow.StudioText("Start","Έναρξη"), control.Font, bounds,
                hover?SystemColors.HighlightText:SystemColors.ControlText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        else
        {
            bool hover = bounds.Contains(control.PointToClient(Control.MousePosition));
            bool pressed = hover && control.Capture && (Control.MouseButtons & MouseButtons.Left) != 0;
            bool historic=style is "Era XP" or "Era Vista" or "Era 7";
            bool flat=style is "Era 8" or "Era 10" or "Era 11";
            if(hover&&!historic)
            {
                Color back=flat?WindowsAeroEffects.Blend(control.BackColor,control.ForeColor,pressed?18:9):
                    pressed?UiTheme.Surface:UiTheme.SurfaceHover;
                using var background=new SolidBrush(back);
                e.Graphics.FillRectangle(background,bounds);
            }
            // Flat taskbar emblems keep their geometry on press; classic
            // buttons get a face-local highlight rather than a modern tile.
            var art=pressed&&!flat?Rectangle.Inflate(bounds,-1,-1):bounds;
            Draw(e.Graphics,art,style,icon);
            if(hover&&historic)
            {
                int side=Math.Min(art.Width-4,art.Height-4);
                if(side>4)
                {
                    bool xp=style=="Era XP",wide=xp&&art.Width>=art.Height*1.55;
                    var face=wide?Rectangle.Inflate(art,-2,-3):
                        new Rectangle(art.X+(art.Width-side)/2+1,art.Y+(art.Height-side)/2+1,side-2,side-2);
                    if(face.Width>2&&face.Height>2)
                    {
                        using var tint=new SolidBrush(Color.FromArgb(pressed?52:42,pressed?Color.Black:Color.White));
                        if(xp){using var shape=RoundedSquare(face,Math.Max(2,face.Height/4f));e.Graphics.FillPath(tint,shape);}
                        else e.Graphics.FillEllipse(tint,face);
                    }
                }
            }
        }
        if (control.Focused)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(bounds, -2, -2), control.ForeColor, control.BackColor);
    }
}
