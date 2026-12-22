using System.Drawing;

namespace MotionDesk.Widgets;

public enum DockPosition { Bottom, Top, Left, Right }

internal static class DeskStripEdge
{
    internal static Rectangle RevealArea(Rectangle workArea, Rectangle dock, DockPosition position)
    {
        if (workArea.Width<=0 || workArea.Height<=0 || dock.Width<=0 || dock.Height<=0 || !Enum.IsDefined(position))
            return Rectangle.Empty;
        int depth = Math.Min(4, position is DockPosition.Bottom or DockPosition.Top ? workArea.Height : workArea.Width);
        var edge = position switch
        {
            DockPosition.Bottom => new Rectangle(dock.X, workArea.Bottom - depth, dock.Width, depth),
            DockPosition.Top => new Rectangle(dock.X, workArea.Top, dock.Width, depth),
            DockPosition.Left => new Rectangle(workArea.Left, dock.Y, depth, dock.Height),
            _ => new Rectangle(workArea.Right - depth, dock.Y, depth, dock.Height)
        };
        return Rectangle.Intersect(workArea, edge);
    }

    // Only the four-pixel strip reveals a hidden dock. While visible, keep
    // the narrow corridor between the strip and the dock alive so a slow
    // pointer crossing the intentional layout margin cannot hide it.
    internal static Rectangle KeepAliveArea(Rectangle workArea,Rectangle dock,DockPosition position)
    {
        var reveal=RevealArea(workArea,dock,position);
        var visible=Rectangle.Intersect(workArea,dock);
        if(reveal.Width<=0||reveal.Height<=0||visible.Width<=0||visible.Height<=0)return Rectangle.Empty;
        return Rectangle.Intersect(workArea,Rectangle.Union(reveal,visible));
    }

    internal const long HideDelayMs=650;
    internal static bool ShouldHide(bool inCorridor,bool popup,bool context,bool dragging,long now,long lastInside) =>
        !inCorridor&&!popup&&!context&&!dragging&&now>=lastInside&&now-lastInside>=HideDelayMs;

    // A mirror is attached to one exact display, never to the primary
    // fallback while its requested display is unplugged.
    internal static bool MirrorPresent(string? mirror,IEnumerable<string> connected) =>
        mirror==null||connected.Any(id=>string.Equals(id,mirror,StringComparison.OrdinalIgnoreCase));
}
