using System;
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
            Deliver(() => handler(value), report);
    }

    private static void Deliver(Action handler, Action<Exception> report)
    {
        try { handler(); }
        catch (Exception ex) { try { report(ex); } catch { } }
    }
}
