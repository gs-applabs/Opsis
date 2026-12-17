using System;
using System.Drawing;

namespace MotionDesk.Containers;

[Flags]
internal enum ContainerResizeEdge { None=0, Left=1, Right=2, Top=4, Bottom=8 }
internal enum ContainerRevealEdge { Auto, Top, Bottom }

/// <summary>Pixel geometry only; no HWND, global hook, timer or persisted schema dependency.</summary>
internal static class ContainerEdgeGeometry
{
    internal static ContainerRevealEdge ParseReveal(string? value) => value switch
    {
        "top" => ContainerRevealEdge.Top, "bottom" => ContainerRevealEdge.Bottom, _ => ContainerRevealEdge.Auto
    };
    internal static string RevealKey(ContainerRevealEdge value) => value switch
    {
        ContainerRevealEdge.Top => "top", ContainerRevealEdge.Bottom => "bottom", _ => "auto"
    };
    internal static ContainerRevealEdge ResolveReveal(ContainerRevealEdge requested, Rectangle bounds, Rectangle area)
    {
        if (requested != ContainerRevealEdge.Auto) return requested;
        return (long)bounds.Top + bounds.Bottom <= (long)area.Top + area.Bottom
            ? ContainerRevealEdge.Top : ContainerRevealEdge.Bottom;
    }
    internal static Rectangle TitleBounds(Rectangle expanded, int titleHeight, ContainerRevealEdge edge)
    {
        int height = Math.Clamp(titleHeight + 2, 1, Math.Max(1, expanded.Height));
        return new Rectangle(expanded.X, edge == ContainerRevealEdge.Bottom ? expanded.Bottom - height : expanded.Top, expanded.Width, height);
    }
    internal static Rectangle ExpandFromTitle(Rectangle title, int height, ContainerRevealEdge edge)
    {
        height = Math.Max(title.Height, height);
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
    internal static Rectangle Resize(Rectangle start, Size delta, ContainerResizeEdge edge, Rectangle area, Size minimum)
    {
        if (area.Width <= 0 || area.Height <= 0 || edge == ContainerResizeEdge.None) return start;
        int mw=Math.Clamp(minimum.Width,1,area.Width), mh=Math.Clamp(minimum.Height,1,area.Height);
        int l=start.Left,r=start.Right,t=start.Top,b=start.Bottom;
        if (edge.HasFlag(ContainerResizeEdge.Left)) { r=Math.Clamp(r,area.Left+mw,area.Right); l=(int)Math.Clamp((long)l+delta.Width,area.Left,r-mw); }
        else if (edge.HasFlag(ContainerResizeEdge.Right)) { l=Math.Clamp(l,area.Left,area.Right-mw); r=(int)Math.Clamp((long)r+delta.Width,l+mw,area.Right); }
        if (edge.HasFlag(ContainerResizeEdge.Top)) { b=Math.Clamp(b,area.Top+mh,area.Bottom); t=(int)Math.Clamp((long)t+delta.Height,area.Top,b-mh); }
        else if (edge.HasFlag(ContainerResizeEdge.Bottom)) { t=Math.Clamp(t,area.Top,area.Bottom-mh); b=(int)Math.Clamp((long)b+delta.Height,t+mh,area.Bottom); }
        return Rectangle.FromLTRB(l,t,r,b);
    }
}
