using System;
using System.Drawing;

namespace MotionDesk.Widgets;

/// <summary>Existing desktop host placement, with explicit failure propagation and native readback.</summary>
internal static class WallpaperPlacementPolicy
{
    // Pending initial attach and in-flight settle already have a retry owner.
    // Only a disposed renderer or a previously attached renderer losing its
    // own parent requires a host rebuild.
    internal static bool NeedsHostRebuild(bool disposed, bool attached, bool inFlight, bool parentMatches) =>
        disposed || (attached && !inFlight && !parentMatches);

    internal static bool TryPlace(Rectangle target, Func<Point?> parentOrigin, Func<Rectangle?> readBounds,
        Func<int, int, bool> move, Func<bool> order, Func<bool> parentMatches)
    {
        if (target.Width <= 0 || target.Height <= 0 || !parentMatches()) return false;
        if (parentOrigin() is not Point origin) return false;
        long x = (long)target.X - origin.X, y = (long)target.Y - origin.Y;
        if (x < int.MinValue || x > int.MaxValue || y < int.MinValue || y > int.MaxValue) return false;
        if (readBounds() != target && !move((int)x, (int)y)) return false;
        if (!order()) return false;
        return parentMatches() && parentOrigin() == origin && readBounds() == target;
    }
}
