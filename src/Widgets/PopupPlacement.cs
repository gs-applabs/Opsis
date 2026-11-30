using System.Drawing;

namespace MotionDesk.Widgets;

/// <summary>Shared placement for on-demand Opsis taskbar companion popups.</summary>
internal static class PopupPlacement
{
    internal static Point NearBar(Rectangle anchor, Rectangle work, Size size)
    {
        bool vertical = anchor.Height > anchor.Width;
        int x, y;
        if (vertical)
        {
            bool left = anchor.Left + anchor.Width / 2 < work.Left + work.Width / 2;
            x = left ? anchor.Right + 6 : anchor.Left - size.Width - 6;
            y = anchor.Top;
        }
        else
        {
            bool top = anchor.Top + anchor.Height / 2 < work.Top + work.Height / 2;
            x = anchor.Right - size.Width;
            y = top ? anchor.Bottom + 6 : anchor.Top - size.Height - 6;
        }
        return new Point(Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - size.Width)),
            Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - size.Height)));
    }
}
