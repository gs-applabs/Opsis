using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;
using MotionDesk.Services;

namespace MotionDesk.UI;

// Temporary presentation only. The existing startup transaction is still the
// sole owner. An independent STA dispatcher lets the *same* WinForms view
// animate while the startup UI thread is busy. No Application.Run/DoEvents on
// this thread (which would interfere with global WinForms ApplicationExit).
internal sealed class StartupSplashPresentation : IDisposable
{
    private readonly Thread _thread;
    private readonly StartupSplash.Palette _palette;
    private readonly CancellationToken _startupToken;
    private readonly Action<StartupSplash>? _capture;
    private int _requestedStage, _stop, _paintCount, _paintedStage;
    private int _finished;
    private readonly Stopwatch _lifetime = Stopwatch.StartNew();

    private StartupSplashPresentation(StartupSplash.Palette palette, CancellationToken startupToken, Action<StartupSplash>? capture)
    {
        _palette = palette;
        _startupToken = startupToken;
        _capture = capture;
        _thread = new Thread(Run) { IsBackground = true, Name = "OPSIS startup presentation" };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    internal static StartupSplashPresentation? TryStart(bool animate, CancellationToken token, Action<StartupSplash>? capture = null)
    {
        try
        {
            if (token.IsCancellationRequested) return null;
            if (capture != null && (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
                Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted"))
                throw new InvalidOperationException("Presentation recording is restricted to hosted test VMs.");
            var owner = new StartupSplashPresentation(StartupSplash.Palette.Capture(animate), token, capture);
            owner._thread.Start();
            return owner;
        }
        catch (Exception ex) { Report(ex); return null; }
    }

    internal void Advance(StartupSplash.Stage stage)
    {
        if ((uint)stage > (uint)StartupSplash.Stage.Ready) return;
        int old;
        do
        {
            old = Volatile.Read(ref _requestedStage);
            if ((int)stage <= old || Volatile.Read(ref _stop) != 0) return;
        } while (Interlocked.CompareExchange(ref _requestedStage, (int)stage, old) != old);
    }

    internal int PaintCount => Volatile.Read(ref _paintCount);
    internal int PaintedStage => Volatile.Read(ref _paintedStage);
    internal bool IsFinished => Volatile.Read(ref _finished) != 0 && !_thread.IsAlive;
    private bool MustStop => Volatile.Read(ref _stop) != 0 || _startupToken.IsCancellationRequested ||
                             _lifetime.Elapsed >= TimeSpan.FromSeconds(75);
    private void Run()
    {
        try
        {
            if (MustStop) return;
            var dispatcher = Dispatcher.CurrentDispatcher;
            using var view = new StartupSplash(_palette);
            var timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) {
                Interval = TimeSpan.FromMilliseconds(_palette.Animate ? 50 : 100)
            };
            void Finish()
            {
                timer.Stop();
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
            }
            void Tick(object? sender, EventArgs e)
            {
                try
                {
                    if (MustStop || view.IsDisposed || !view.Visible) { Finish(); return; }
                    view.Advance((StartupSplash.Stage)Volatile.Read(ref _requestedStage));
                    if (_palette.Animate) view.AnimateFrame();
                    _capture?.Invoke(view);
                    Volatile.Write(ref _paintCount,view.PaintCount);
                    Volatile.Write(ref _paintedStage,view.PaintedStage);
                }
                catch (Exception ex) { Report(ex); Finish(); }
            }
            timer.Tick += Tick;
            try
            {
                if (MustStop) return;
                view.Show();
                view.Refresh();
                timer.Start();
                Dispatcher.Run();
            }
            finally
            {
                timer.Stop();
                timer.Tick -= Tick;
                if (!dispatcher.HasShutdownStarted) dispatcher.InvokeShutdown();
            }
        }
        catch (Exception ex) { Report(ex); }
        finally { Volatile.Write(ref _finished,1); }
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _stop,1);
        // Wait only for real disposal, not to prolong the splash. A blocked OS
        // call cannot be killed safely; report the bounded join failure.
        if (Thread.CurrentThread != _thread && !_thread.Join(TimeSpan.FromSeconds(2)))
            Report(new TimeoutException("Startup presentation did not release within two seconds."));
    }

    private static void Report(Exception ex)
    {
        try { RotatingLogger.Write("Optional startup presentation: " + ex.GetType().Name + ": " + ex.Message); }
        catch { }
    }
}
