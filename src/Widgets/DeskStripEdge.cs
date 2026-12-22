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

    // Existing dock content stays in its original order. Only its axis is
    // scrolled; two reserved gutters are never item/drop hit targets.
    internal readonly record struct AxisViewport(int Length,double Extent,int Gutter,double Offset)
    {
        internal bool Overflow => Gutter>0;
        internal int Start=>Gutter;
        internal int End=>Length-Gutter;
        internal double MaxOffset=>Math.Max(0,Extent-(End-Start));
        internal bool Contains(double axis)=>axis>=Start&&axis<End;
        internal double Position(double content)=>Start+content-Offset;
        internal int Direction(double axis)=>!Overflow||axis<0||axis>=Length?0:axis<Start?-1:axis>=End?1:0;
        internal Rectangle Clip(Size size,bool vertical)=>vertical
            ?new Rectangle(0,Start,size.Width,End-Start)
            :new Rectangle(Start,0,End-Start,size.Height);
    }

    internal static AxisViewport Viewport(double content,int length,double offset)
    {
        length=Math.Max(1,length);
        content=double.IsFinite(content)?Math.Max(0,Math.Ceiling(content)):0;
        int gutter=content>length?Math.Min(24,Math.Max(0,(length-1)/2)):0;
        double max=gutter>0?Math.Max(0,content-(length-2*gutter)):0;
        return new(length,content,gutter,Math.Clamp(double.IsFinite(offset)?offset:0,0,max));
    }

    internal static Rectangle FitDock(Rectangle work,DockPosition position,int requestedLength,int requestedThickness)
    {
        if(work.Width<=0||work.Height<=0||!Enum.IsDefined(position))return Rectangle.Empty;
        const int margin=8;
        bool vertical=position is DockPosition.Left or DockPosition.Right;
        int axis=vertical?work.Height:work.Width,cross=vertical?work.Width:work.Height;
        int length=Math.Clamp(requestedLength,1,Math.Max(1,axis-2*margin));
        int gap=Math.Min(margin,Math.Max(0,(cross-1)/2));
        int thickness=Math.Clamp(requestedThickness,1,Math.Max(1,cross-2*gap));
        return position switch
        {
            DockPosition.Top=>new(work.X+(work.Width-length)/2,work.Top+gap,length,thickness),
            DockPosition.Left=>new(work.Left+gap,work.Y+(work.Height-length)/2,thickness,length),
            DockPosition.Right=>new(work.Right-gap-thickness,work.Y+(work.Height-length)/2,thickness,length),
            _=>new(work.X+(work.Width-length)/2,work.Bottom-gap-thickness,length,thickness)
        };
    }

    internal const long DragScrollDelayMs=250;
    internal static bool MayDragScroll(int direction,long now,long? last) =>
        direction!=0 && (!last.HasValue || (now>=last.Value && now-last.Value>=DragScrollDelayMs));

    internal const long HideDelayMs=650;
    internal static bool ShouldHide(bool inCorridor,bool popup,bool context,bool dragging,long now,long lastInside) =>
        !inCorridor&&!popup&&!context&&!dragging&&now>=lastInside&&now-lastInside>=HideDelayMs;

    // A mirror is attached to one exact display, never to the primary
    // fallback while its requested display is unplugged.
    internal static bool MirrorPresent(string? mirror,IEnumerable<string> connected) =>
        mirror==null||connected.Any(id=>string.Equals(id,mirror,StringComparison.OrdinalIgnoreCase));
}
