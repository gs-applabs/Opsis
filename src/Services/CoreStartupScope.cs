using System;
using System.Collections.Generic;
using System.Threading;
namespace MotionDesk.Services;

// UI-thread transaction for startup steps with explicitly owned compensations.
// Cancellation is cooperative between synchronous steps; no Task.Run, no forced abort.
internal sealed class CoreStartupScope : IDisposable
{
    private readonly CancellationToken _token;
    private readonly Action<string, Exception> _report;
    private readonly Stack<(string Name, Action Undo)> _undo = new();
    private bool _closed;
    internal CoreStartupScope(CancellationToken token, Action<string, Exception> report)
    { _token = token; _report = report; }

    internal bool IsClosed => _closed;

    internal void Start(string name, Action start, Action undo)
    {
        if (_closed) throw new InvalidOperationException("Startup scope closed.");
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(undo);
        try
        {
            _token.ThrowIfCancellationRequested();
            // Register before invoking: a partially started owner still needs cleanup.
            _undo.Push((name, undo));
            start();
            _token.ThrowIfCancellationRequested();
        }
        catch { Dispose(); throw; }
    }

    internal void Commit()
    {
        if (_closed) throw new InvalidOperationException("Startup scope closed.");
        try { _token.ThrowIfCancellationRequested(); }
        catch { Dispose(); throw; }
        _closed = true;
        _undo.Clear();
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        while (_undo.TryPop(out var item))
            TryCleanup(item.Name, item.Undo, _report);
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
