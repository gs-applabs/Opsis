using System;
using System.Threading;
namespace MotionDesk.Services;

// Shared delivery policy over existing typed events, not a second event registry.
// Delivery remains synchronous on the publisher thread; UI consumers marshal as before.
internal static class CoreEventDispatch
{
    internal static void Publish(Action? handlers, Action<Exception> report)
    {
        if (handlers == null) return;
        foreach (Action handler in handlers.GetInvocationList())
            Deliver(handler, report);
    }

    internal static void Publish<T>(Action<T>? handlers, T value, Action<Exception> report)
    {
        if (handlers == null) return;
        foreach (Action<T> handler in handlers.GetInvocationList())
        {
            try { handler(value); }
            catch (Exception ex) { try { report(ex); } catch { } }
        }
    }

    private static void Deliver(Action handler, Action<Exception> report)
    {
        try { handler(); }
        catch (Exception ex) { try { report(ex); } catch { } }
    }
}

// Existing settings-to-tray notification, coalesced on its owning context.
// At most one outstanding callback; a request during delivery schedules one more.
// No worker, timer, unbounded queue or payload loss for state-refresh signals.
internal sealed class CoreRefreshSignal
{
    // 0 idle, 1 queued, 2 permanently closed. Never reset a closed signal.
    private int _queued;
    internal void Close() => Interlocked.Exchange(ref _queued, 2);
    internal void Request(SynchronizationContext context, Func<bool> enabled, Action refresh, Action<Exception> report)
    {
        if (!enabled() || Interlocked.CompareExchange(ref _queued, 1, 0) != 0) return;
        try
        {
            context.Post(_ =>
            {
                if (Interlocked.CompareExchange(ref _queued, 0, 1) == 1 &&
                    Volatile.Read(ref _queued) != 2 && enabled()) CoreEventDispatch.Publish(refresh, report);
            }, null);
        }
        catch (Exception ex)
        {
            Interlocked.CompareExchange(ref _queued, 0, 1);
            try { report(ex); } catch { }
        }
    }
}
