using System;
using System.Collections.Generic;
namespace MotionDesk.Services;
// Synchronous batch, no new service instances, timers or configuration.
internal sealed class CoreReconcileBatch
{
    private readonly int _changedMask;
    private readonly List<string> _failures = new();
    internal CoreReconcileBatch(int changedMask) => _changedMask = changedMask;
    internal int FailedMask { get; private set; }
    internal IReadOnlyList<string> Failures => _failures;
    internal void Apply(int groupMask, string name, Action reconcile, Action<Exception> report)
    {
        if ((_changedMask & groupMask) == 0) return;
        try { reconcile(); }
        catch (Exception ex)
        {
            FailedMask |= groupMask;
            _failures.Add(name);
            try { report(ex); } catch { /* Diagnostics cannot block independent owners. */ }
        }
    }
}
