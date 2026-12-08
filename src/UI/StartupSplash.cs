using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

// Runtime startup only. This is the existing tray-owned splash, separated
// into a disposable view; it does not start modules or run a second message loop.
internal sealed class StartupSplash : Form
{
    internal enum Stage { Starting, Compatibility, Plugins, Desktop, Workspace, Ready }
    internal Stage CurrentStage { get; private set; }
    internal static bool ShouldShow(bool safe, bool reduced, bool nativeOnly, bool desktopAction, IEnumerable<string> args)
        => !safe && !reduced && !nativeOnly && !desktopAction &&
           !args.Any(a => a.Equals("--background", StringComparison.OrdinalIgnoreCase) ||
                          a.Equals("--page", StringComparison.OrdinalIgnoreCase));

    internal StartupSplash()
    {
        Text = "Opsis - Desktop Customization " + AppVersion.Label;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96,96);
        ClientSize = new Size(560,300);
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = UiTheme.Surface;
        Icon = AppWindowIcon.Value;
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

    // Only real lifecycle checkpoints may advance the display. No waits, timer,
    // percent-of-time estimate, DoEvents or persistent renderer.
    internal void Advance(Stage stage)
    {
        if (IsDisposed || stage <= CurrentStage) return;
        CurrentStage = stage;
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
            bool contrast=SystemInformation.HighContrast;
            var surface=contrast?SystemColors.Window:UiTheme.Surface;
            var primary=contrast?SystemColors.WindowText:UiTheme.TextPrimary;
            var secondary=contrast?SystemColors.WindowText:UiTheme.TextSecondary;
            var accent=contrast?SystemColors.Highlight:Color.FromArgb(34,146,224);
            using(var background=new LinearGradientBrush(new Rectangle(0,0,560,300),surface,
                contrast?surface:Color.FromArgb((surface.R*9+22)/10,(surface.G*9+103)/10,(surface.B*9+168)/10),45f))
                g.FillRectangle(background,0,0,560,300);
            using(var border=new Pen(contrast?SystemColors.WindowText:UiTheme.Border))g.DrawRectangle(border,.5f,.5f,559,299);
            OpsisBrandMark.Draw(g,new RectangleF(36,54,184,184));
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
            g.DrawString(StageText(CurrentStage),detail,main,new RectangleF(254,182,274,24),fit);
            using var track=new SolidBrush(contrast?SystemColors.GrayText:UiTheme.Border);
            for(int i=0;i<5;i++)
            {
                var rect=new RectangleF(254+i*50,215,44,4);
                g.FillRectangle(i<(int)CurrentStage?strong:track,rect);
            }
            g.DrawString("GS-APPLABS",detail,muted,254,251);
        }
        finally {g.Restore(state);}
    }
}
