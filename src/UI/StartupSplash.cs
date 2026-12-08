using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

// Runtime startup only. Program owns the temporary presentation lifetime;
// the same view paints the glass artwork and reports real startup milestones.
internal sealed class StartupSplash : Form
{
    internal enum Stage { Starting, Compatibility, Plugins, Desktop, Workspace, Ready }
    internal Stage CurrentStage { get; private set; }
    internal sealed record Palette(Color Surface, Color Primary, Color Secondary, Color Border, Color Accent,
        bool Contrast, bool Animate, string[] Labels)
    {
        internal static Palette Capture(bool animate) => new(UiTheme.Surface, UiTheme.TextPrimary,
            UiTheme.TextSecondary, UiTheme.Border, UiTheme.AccentBlue, SystemInformation.HighContrast,
            animate && !SystemInformation.HighContrast, Enum.GetValues<Stage>().Select(StageText).ToArray());
    }
    private readonly Palette _palette;
    private readonly Bitmap _artwork;
    private readonly System.Diagnostics.Stopwatch _elapsed = System.Diagnostics.Stopwatch.StartNew();
    private double _renderedProgress;
    private int _paintCount;
    internal int PaintCount => Volatile.Read(ref _paintCount);
    internal int PaintedStage => Volatile.Read(ref _paintedStage);
    private int _paintedStage;
    internal void AnimateFrame()
    {
        if (!_palette.Animate || IsDisposed) return;
        _renderedProgress += ((int)CurrentStage - _renderedProgress) * .23;
        if (Math.Abs(_renderedProgress - (int)CurrentStage) < .02) _renderedProgress = (int)CurrentStage;
        Invalidate();
    }
    internal static bool ShouldShow(bool safe, bool reduced, bool nativeOnly, bool desktopAction, IEnumerable<string> args)
        => !safe && !reduced && !nativeOnly && !desktopAction &&
           !args.Any(a => a.Equals("--background", StringComparison.OrdinalIgnoreCase) ||
                          a.Equals("--page", StringComparison.OrdinalIgnoreCase));

    internal StartupSplash() : this(Palette.Capture(false)) { }
    internal StartupSplash(Palette palette)
    {
        _palette = palette;
        _artwork = AppWindowIcon.LoadSpectrumArtwork();
        Text = "Opsis - Desktop Customization " + AppVersion.Label;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96,96);
        ClientSize = new Size(560,300);
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = palette.Contrast ? SystemColors.Window : palette.Surface;
        Icon = AppWindowIcon.Value;
        ControlBox = false;
        ShowIcon = false;
        AccessibleName = "OPSIS startup";
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }
    protected override bool ShowWithoutActivation => true;

    internal static StartupSplash? TryShow()
    {
        StartupSplash? view = null;
        try
        {
            view = new StartupSplash();
            view.Show();
            view.Refresh();
            return view;
        }
        catch (Exception ex)
        {
            try { view?.Dispose(); } catch { }
            try { RotatingLogger.Write("Optional startup splash unavailable: " + ex.GetType().Name); } catch { }
            return null;
        }
    }

    // Only real lifecycle checkpoints advance the display. Animation interpolates
    // completed milestones; it never invents elapsed-time progress.
    internal void Advance(Stage stage)
    {
        if (IsDisposed || stage <= CurrentStage) return;
        CurrentStage = stage;
        if (!_palette.Animate || stage == Stage.Ready) _renderedProgress = (int)stage;
        try { Refresh(); }
        catch (Exception ex)
        {
            try { RotatingLogger.Write("Optional startup splash paint: " + ex.GetType().Name); } catch { }
            try { Hide(); } catch { }
        }
    }
    private static string StageText(Stage stage) => stage switch
    {
        Stage.Compatibility => MainWindow.StudioText("Compatibility checked", "Έλεγχος συμβατότητας"),
        Stage.Plugins => MainWindow.StudioText("Components prepared", "Προετοιμασία στοιχείων"),
        Stage.Desktop => MainWindow.StudioText("Desktop services prepared", "Υπηρεσίες επιφάνειας εργασίας"),
        Stage.Workspace => MainWindow.StudioText("Workspace prepared", "Προετοιμασία χώρου εργασίας"),
        Stage.Ready => MainWindow.StudioText("Ready", "Έτοιμο"),
        _ => LocalizationManager.T("Splash.Opening")
    };
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g=e.Graphics;
        if(ClientSize.Width<=0 || ClientSize.Height<=0) return;
        var state=g.Save();
        try
        {
            g.ScaleTransform(ClientSize.Width/560f,ClientSize.Height/300f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            bool contrast=_palette.Contrast;
            var surface=contrast?SystemColors.Window:_palette.Surface;
            var primary=contrast?SystemColors.WindowText:_palette.Primary;
            var secondary=contrast?SystemColors.WindowText:_palette.Secondary;
            var accent=contrast?SystemColors.Highlight:_palette.Accent;
            using(var background=new LinearGradientBrush(new Rectangle(0,0,560,300),surface,
                contrast?surface:Color.FromArgb((surface.R*9+22)/10,(surface.G*9+103)/10,(surface.B*9+168)/10),45f))
                g.FillRectangle(background,0,0,560,300);
            using(var border=new Pen(contrast?SystemColors.WindowText:_palette.Border))g.DrawRectangle(border,.5f,.5f,559,299);
            if (!contrast)
            {
                using var halo = new GraphicsPath();
                halo.AddEllipse(18,36,220,220);
                using var glow = new PathGradientBrush(halo) {
                    CenterColor=Color.FromArgb(28,accent), SurroundColors=[Color.FromArgb(0,accent)]
                };
                g.FillPath(glow,halo);
            }
            OpsisBrandMark.DrawArtwork(g,new RectangleF(36,54,184,184),_artwork,_elapsed.Elapsed.TotalSeconds*3,_palette.Animate);
            using var heading=new Font("Segoe UI",30,FontStyle.Bold,GraphicsUnit.Pixel);
            using var subtitle=new Font("Segoe UI",15,FontStyle.Regular,GraphicsUnit.Pixel);
            using var detail=new Font("Segoe UI",13,FontStyle.Regular,GraphicsUnit.Pixel);
            using var main=new SolidBrush(primary);
            using var muted=new SolidBrush(secondary);
            using var strong=new SolidBrush(accent);
            g.DrawString("OPSIS",heading,main,252,67);
            g.DrawString("Desktop Customization",subtitle,main,254,111);
            g.DrawString(AppVersion.Label,detail,muted,254,139);
            using var fit = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
            g.DrawString(_palette.Labels[(int)CurrentStage],detail,main,new RectangleF(254,182,274,24),fit);
            using var track=new SolidBrush(contrast?SystemColors.GrayText:_palette.Border);
            for(int i=0;i<5;i++)
            {
                var rect=new RectangleF(254+i*50,215,44,4);
                g.FillRectangle(track,rect);
                float done=(float)Math.Clamp(_renderedProgress-i,0,1);
                if(done>0)g.FillRectangle(strong,rect.X,rect.Y,rect.Width*done,rect.Height);
            }
            g.DrawString("GS-APPLABS",detail,muted,254,251);
        }
        finally {g.Restore(state);}
        Volatile.Write(ref _paintedStage,(int)CurrentStage);
        Interlocked.Increment(ref _paintCount);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _artwork?.Dispose();
        base.Dispose(disposing);
    }
}
