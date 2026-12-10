using System;
using System.Collections.Generic;
using System.Threading;
using System.Linq;
namespace MotionDesk.Services;

// UI-thread transaction for startup steps with explicitly owned compensations.
// Cancellation is cooperative between synchronous steps; no Task.Run, no forced abort.
internal sealed class CoreStartupScope : IDisposable
{
    private readonly CancellationToken _token;
    private readonly Action<string, Exception> _report;
    private readonly Stack<(string Name, Action Undo)> _undo = new();
    private bool _closed;
    private readonly HashSet<string> _owners = new(StringComparer.OrdinalIgnoreCase);
    private void Register(string name, Action undo)
    {
        if (!_owners.Add(name)) throw new InvalidOperationException("Startup owner already registered: " + name);
        _undo.Push((name, undo));
    }
    private readonly TimeProvider _clock;
    private readonly long _began;
    private readonly TimeSpan? _budget;
    private readonly Action? _onRecoveryFailure;
    internal bool RecoveryFailed { get; private set; }
    internal CoreStartupScope(CancellationToken token, Action<string, Exception> report,
        TimeSpan? budget = null, TimeProvider? clock = null, Action? onRecoveryFailure = null)
    {
        if (budget is { } limit && limit <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(budget));
        _token = token; _report = report;
        _clock = clock ?? TimeProvider.System;
        _began = _clock.GetTimestamp(); _budget = budget; _onRecoveryFailure = onRecoveryFailure;
    }

    private void Checkpoint()
    {
        _token.ThrowIfCancellationRequested();
        if (_budget is { } limit && _clock.GetElapsedTime(_began) >= limit)
            throw new TimeoutException("Startup deadline expired; compensating existing owners.");
    }

    internal sealed record Step(string Name, string[] Requires, Action Start, Action Undo);

    // Reuse canonical graph validation; no new runtime service registry.
    // Validate the entire group before any side effects. Existing owners stay on UI thread.
    internal void StartOrdered(params Step[] steps)
    {
        if (_closed) throw new InvalidOperationException("Startup scope closed.");
        try
        {
            foreach (var step in steps)
            {
                ArgumentNullException.ThrowIfNull(step.Start);
                ArgumentNullException.ThrowIfNull(step.Undo);
            }
            var order = ModuleDependencyGraph.Order(steps.Select(s => (s.Name, s.Requires)));
            var map = steps.ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var name in order)
            {
                var step = map[name];
                Start(step.Name, step.Start, step.Undo);
            }
        }
        catch { Dispose(); throw; }
    }

    internal bool IsClosed => _closed;

    internal void Start(string name, Action start, Action undo)
    {
        if (_closed) throw new InvalidOperationException("Startup scope closed.");
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(undo);
        try
        {
            Checkpoint();
            // Register before invoking: a partially started owner still needs cleanup.
            Register(name, undo);
            start();
            Checkpoint();
        }
        catch { Dispose(); throw; }
    }

    // Adopt a resource allocated by the existing owner before the transaction.
    // Register even if already cancelled; the next checkpoint disposes it.
    internal void Own(string name, Action undo)
    {
        if (_closed) throw new InvalidOperationException("Startup scope closed.");
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(undo);
        try { Register(name, undo); }
        catch { Dispose(); throw; }
    }

    // Optional services keep the existing degraded-startup behavior, but a
    // partial start is compensated before continuing. Cancellation or failed
    // compensation aborts the transaction rather than leaving an unknown owner.
    internal bool StartOptional(string name, Action start, Action undo)
    {
        if (_closed) throw new InvalidOperationException("Startup scope closed.");
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(undo);
        try { Checkpoint(); Register(name, undo); }
        catch { Dispose(); throw; }
        try
        {
            start();
        }
        catch (OperationCanceledException) { Dispose(); throw; }
        catch (Exception ex)
        {
            _undo.Pop();
            _owners.Remove(name);
            bool restored = TryCleanup(name, undo, _report);
            try { _report(name, ex); } catch { }
            if (!restored) { MarkRecoveryFailure(); Dispose(); throw; }
            try { Checkpoint(); }
            catch { Dispose(); throw; }
            return false;
        }
        // A global deadline is never treated as an optional service failure.
        try { Checkpoint(); }
        catch { Dispose(); throw; }
        return true;
    }

    internal void Commit()
    {
        if (_closed) throw new InvalidOperationException("Startup scope closed.");
        try { Checkpoint(); }
        catch { Dispose(); throw; }
        _closed = true;
        _undo.Clear();
        _owners.Clear();
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        while (_undo.TryPop(out var item))
            if (!TryCleanup(item.Name, item.Undo, _report)) MarkRecoveryFailure();
        _owners.Clear();
    }

    private void MarkRecoveryFailure()
    {
        if (RecoveryFailed) return;
        RecoveryFailed = true;
        try { _onRecoveryFailure?.Invoke(); }
        catch (Exception ex) { try { _report("recovery hold", ex); } catch { } }
    }

    // Stop existing owners in reverse dependency order; validate the entire
    // group before invoking callbacks. A failed stop never skips independent cleanup.
    internal sealed record StopStep(string Name, string[] Requires, Action Stop);
    internal static bool StopOrdered(Action<string, Action> execute, params StopStep[] steps)
    {
        ArgumentNullException.ThrowIfNull(execute);
        foreach (var step in steps) ArgumentNullException.ThrowIfNull(step.Stop);
        var order = ModuleDependencyGraph.Order(steps.Select(s => (s.Name, s.Requires)));
        var map = steps.ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);
        bool success = true;
        foreach (var name in order.Reverse())
        {
            var step = map[name];
            try { execute(step.Name, step.Stop); }
            catch { success = false; }
        }
        return success;
    }

    internal static bool TryCleanup(string name, Action action, Action<string, Exception> report)
    {
        try { action(); return true; }
        catch (Exception ex)
        {
            try { report(name, ex); } catch { }
            return false;
        }
    }
}
