using System;
using System.Drawing;

namespace MotionDesk.Containers;

[Flags]
internal enum ContainerResizeEdge { None=0, Left=1, Right=2, Top=4, Bottom=8 }
internal enum ContainerRevealEdge { Auto, Top, Bottom, Left, Right }

/// <summary>Pixel geometry only; no HWND, global hook, timer or persisted schema dependency.</summary>
internal static class ContainerEdgeGeometry
{
    internal static ContainerRevealEdge ParseReveal(string? value) => value switch
    {
        "top" => ContainerRevealEdge.Top, "bottom" => ContainerRevealEdge.Bottom,
        "left" => ContainerRevealEdge.Left, "right" => ContainerRevealEdge.Right, _ => ContainerRevealEdge.Auto
    };
    internal static string RevealKey(ContainerRevealEdge value) => value switch
    {
        ContainerRevealEdge.Top => "top", ContainerRevealEdge.Bottom => "bottom",
        ContainerRevealEdge.Left => "left", ContainerRevealEdge.Right => "right", _ => "auto"
    };
    internal static ContainerRevealEdge ResolveReveal(ContainerRevealEdge requested, Rectangle bounds, Rectangle area)
    {
        if (requested != ContainerRevealEdge.Auto) return requested;
        // Portrait containers favor a vertical reveal strip; landscape/square containers
        // retain the horizontal behavior. Compare the center in the current monitor work area.
        if (bounds.Height > bounds.Width)
            return (long)bounds.Left + bounds.Right <= (long)area.Left + area.Right
                ? ContainerRevealEdge.Left : ContainerRevealEdge.Right;
        return (long)bounds.Top + bounds.Bottom <= (long)area.Top + area.Bottom
            ? ContainerRevealEdge.Top : ContainerRevealEdge.Bottom;
    }
    internal static bool IsSide(ContainerRevealEdge edge) => edge is ContainerRevealEdge.Left or ContainerRevealEdge.Right;
    internal static Rectangle TitleBounds(Rectangle expanded, int titleHeight, ContainerRevealEdge edge)
    {
        if (IsSide(edge))
        {
            int width = Math.Clamp(titleHeight + 2, 1, Math.Max(1, expanded.Width));
            return new Rectangle(edge == ContainerRevealEdge.Right ? expanded.Right - width : expanded.Left, expanded.Y, width, expanded.Height);
        }
        int height = Math.Clamp(titleHeight + 2, 1, Math.Max(1, expanded.Height));
        return new Rectangle(expanded.X, edge == ContainerRevealEdge.Bottom ? expanded.Bottom - height : expanded.Top, expanded.Width, height);
    }
    internal static Rectangle ExpandFromTitle(Rectangle title, Size expandedSize, ContainerRevealEdge edge)
    {
        if (IsSide(edge))
        {
            int width = Math.Max(title.Width, expandedSize.Width);
            return new Rectangle(edge == ContainerRevealEdge.Right ? title.Right - width : title.Left, title.Y, width, title.Height);
        }
        int height = Math.Max(title.Height, expandedSize.Height);
        return new Rectangle(title.X, edge == ContainerRevealEdge.Bottom ? title.Bottom - height : title.Top, title.Width, height);
    }
    internal static ContainerResizeEdge Hit(Size size, Point point, int band, int corner)
    {
        if (size.Width <= 0 || size.Height <= 0 || !new Rectangle(Point.Empty,size).Contains(point)) return ContainerResizeEdge.None;
        int x = Math.Clamp(band,1,Math.Max(1,size.Width/2)), y = Math.Clamp(band,1,Math.Max(1,size.Height/2));
        int cx = Math.Clamp(corner,x,Math.Max(x,size.Width/2)), cy = Math.Clamp(corner,y,Math.Max(y,size.Height/2));
        var h = point.X < x ? ContainerResizeEdge.Left : point.X >= size.Width-x ? ContainerResizeEdge.Right : ContainerResizeEdge.None;
        var v = point.Y < y ? ContainerResizeEdge.Top : point.Y >= size.Height-y ? ContainerResizeEdge.Bottom : ContainerResizeEdge.None;
        if (h != ContainerResizeEdge.None && v == ContainerResizeEdge.None)
            v = point.Y < cy ? ContainerResizeEdge.Top : point.Y >= size.Height-cy ? ContainerResizeEdge.Bottom : ContainerResizeEdge.None;
        if (v != ContainerResizeEdge.None && h == ContainerResizeEdge.None)
            h = point.X < cx ? ContainerResizeEdge.Left : point.X >= size.Width-cx ? ContainerResizeEdge.Right : ContainerResizeEdge.None;
        return h|v;
    }
    // Drag scrolling is confined to the actual content viewport. The centre
    // stays stationary, even when title bars or tabs are under the pointer.
    internal static int DragScrollDelta(Rectangle viewport, Point point, int edgeBand, int maxStep, int offset, int maximum)
    {
        if (viewport.Width <= 0 || viewport.Height < 3 || !viewport.Contains(point) || maximum <= 0 || maxStep <= 0) return 0;
        int band = Math.Clamp(edgeBand, 1, (viewport.Height - 1) / 2);
        int y = point.Y - viewport.Top;
        int distance = y < band ? band - y : y >= viewport.Height - band ? y - (viewport.Height - band) + 1 : 0;
        if (distance == 0) return 0;
        int step = (int)Math.Max(1L, ((long)maxStep * distance + band - 1) / band);
        int current = Math.Clamp(offset, 0, maximum);
        return y < band ? -Math.Min(step, current) : Math.Min(step, maximum - current);
    }
    internal static Rectangle Resize(Rectangle start, Size delta, ContainerResizeEdge edge, Rectangle area, Size minimum)
    {
        if (area.Width <= 0 || area.Height <= 0 || edge == ContainerResizeEdge.None) return start;
        int mw=Math.Clamp(minimum.Width,1,area.Width), mh=Math.Clamp(minimum.Height,1,area.Height);
        int l=start.Left,r=start.Right,t=start.Top,b=start.Bottom;
        if (edge.HasFlag(ContainerResizeEdge.Left)) { r=Math.Clamp(r,area.Left+mw,area.Right); l=(int)Math.Clamp((long)l+delta.Width,area.Left,r-mw); }
        else if (edge.HasFlag(ContainerResizeEdge.Right)) { l=Math.Clamp(l,area.Left,area.Right-mw); r=(int)Math.Clamp((long)r+delta.Width,l+mw,area.Right); }
        if (edge.HasFlag(ContainerResizeEdge.Top)) { b=Math.Clamp(b,area.Top+mh,area.Bottom); t=(int)Math.Clamp((long)t+delta.Height,area.Top,b-mh); }
        else if (edge.HasFlag(ContainerResizeEdge.Bottom)) { t=Math.Clamp(t,area.Top,area.Bottom-mh); b=(int)Math.Clamp((long)b+delta.Height,t+mh,area.Bottom); }
        // When display/work-area changes leave a window partly outside its
        // monitor, even a one-axis resize must keep the untouched axis reachable.
        // Leave an already valid perpendicular axis exactly where it was.
        if ((edge & (ContainerResizeEdge.Left | ContainerResizeEdge.Right)) == 0)
        {
            int width = Math.Clamp(start.Width, mw, area.Width);
            l = Math.Clamp(start.Left, area.Left, area.Right - width);
            r = l + width;
        }
        if ((edge & (ContainerResizeEdge.Top | ContainerResizeEdge.Bottom)) == 0)
        {
            int height = Math.Clamp(start.Height, mh, area.Height);
            t = Math.Clamp(start.Top, area.Top, area.Bottom - height);
            b = t + height;
        }
        return Rectangle.FromLTRB(l,t,r,b);
    }
}
