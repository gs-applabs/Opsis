using System;

namespace MotionDesk.Services;

// Own-window DWM backdrop lease. No HWND or WinForms dependencies: the
// caller resets the lease on destruction, even if a numeric handle is reused.
internal sealed class AeroBackdropLease
{
    internal const int Acrylic = 3;
    private int? _before;
    private bool _yielded;
    internal bool OwnsRequest => _before.HasValue && !_yielded;
    internal bool Yielded => _yielded;

    internal void Reset()
    {
        _before = null;
        _yielded = false;
    }

    internal void Refresh(bool enabled, int? current, Func<int,bool> write, Func<int?> read)
    {
        if (!enabled && _yielded) { Reset(); return; }
        // No readback means no new write or blind restoration.
        if (current is not int observed || observed is < 0 or > 4) return;
        if (enabled)
        {
            if (_yielded) return;
            if (_before.HasValue)
            {
                if (observed != Acrylic) _yielded = true;
                return;
            }
            // Respect explicit Mica, Acrylic and tabbed materials.
            if (observed is not (0 or 1) || !write(Acrylic)) return;
            _before = observed;
            if (read() is int actual && actual != Acrylic) _yielded = true;
            return;
        }
        if (_before is not int before) return;
        if (observed != Acrylic) { Reset(); return; }
        if (write(before) && read() == before) Reset();
        // Keep the lease if readback was lost or restoration failed. A later
        // successful read can retire it or retry without guessing.
    }
}
