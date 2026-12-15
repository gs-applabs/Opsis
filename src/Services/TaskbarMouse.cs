using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace MotionDesk.Services;

/// <summary>
/// Two taskbar habits Windows does not offer: the wheel over the taskbar changes the volume, and a middle click on an
/// app's button closes its window. Both are off until chosen, work from Opsis' own process (nothing is loaded into
/// Explorer) and end with it.
/// </summary>
internal static class TaskbarMouse
{
    private const uint Wheel = 0x8001, Middle = 0x8002;   // WM_APP + n
    private static readonly IntPtr Own = 0x4F51;          // marks the click Opsis itself sends
    private static readonly object Gate = new();
    private static readonly HookProc Mouse = OnMouse;     // kept alive for the native hook
    private static Thread? _thread;
    private static uint _threadId;
    private static System.Threading.Timer? _locate;
    private static int _locating, _turned;
    private static volatile Rectangle[] _buttons = Array.Empty<Rectangle>();   // app buttons, in screen pixels
    private static volatile bool _volume, _close;
    private static bool _swallowUp;

    internal static bool WheelVolume => AppSettings.Peek().TaskbarWheelVolume;
    internal static bool MiddleClickClose => AppSettings.Peek().TaskbarMiddleClickClose;

    internal static void Apply(bool wheelVolume, bool middleClickClose)
    {
        if (wheelVolume || middleClickClose) ShellAuthorityManager.RequireNativeSurfaceAdmission("Taskbar");
        var settings = AppSettings.Load();
        settings.TaskbarWheelVolume = wheelVolume; settings.TaskbarMiddleClickClose = middleClickClose;
        settings.Save();
        Stop();
        if (wheelVolume || middleClickClose) Start(wheelVolume, middleClickClose);
    }

    internal static void Resume()
    {
        if ((!WheelVolume && !MiddleClickClose) || SafeModeService.IsSafeMode) return;
        try { ShellAuthorityManager.RequireNativeSurfaceAdmission("Taskbar"); Stop(); Start(WheelVolume, MiddleClickClose); }
        catch (Exception ex) { RotatingLogger.Write("Taskbar mouse: not resumed: " + ex.Message); }
    }

    internal static void Stop()
    {
        lock (Gate)
        {
            _locate?.Dispose(); _locate = null;
            _buttons = Array.Empty<Rectangle>();
            if (_thread is { IsAlive: true }) { PostThreadMessage(_threadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero); _thread.Join(2000); }
            _thread = null;
        }
    }

    private static void Start(bool volume, bool close)
    {
        lock (Gate)
        {
            _volume = volume; _close = close; _swallowUp = false; _turned = 0;
            var ready = new ManualResetEventSlim();
            // Its own thread: a busy Opsis window must never delay the mouse of the whole system.
            _thread = new Thread(() =>
            {
                _threadId = GetCurrentThreadId();
                var hook = SetWindowsHookEx(14, Mouse, GetModuleHandle(null), 0);
                if (hook == IntPtr.Zero) RotatingLogger.Write("Taskbar mouse: hook not installed.");
                PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
                ready.Set();
                while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
                {
                    try
                    {
                        if (message.Message == Wheel) Volume((int)message.W);
                        else if (message.Message == Middle) CloseClicked();
                    }
                    catch (Exception ex) { RotatingLogger.Write("Taskbar mouse: " + ex.Message); }
                }
                if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
            }) { IsBackground = true, Name = "Opsis taskbar mouse" };
            _thread.Start();
            ready.Wait(2000);
            if (close) _locate = new System.Threading.Timer(_ => Locate(), null, 0, 1000);
        }
    }

    // UI Automation: the app buttons have no windows of their own. Their ids start with "Appid:".
    private static void Locate()
    {
        if (Interlocked.Exchange(ref _locating, 1) != 0) return;
        try
        {
            var found = new List<Rectangle>();
            var tray = FindWindow("Shell_TrayWnd", null);
            if (tray != IntPtr.Zero)
                foreach (AutomationElement button in AutomationElement.FromHandle(tray).FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
                {
                    if (!button.Current.AutomationId.StartsWith("Appid:", StringComparison.Ordinal)) continue;
                    var r = button.Current.BoundingRectangle;
                    if (!r.IsEmpty) found.Add(new Rectangle((int)r.Left, (int)r.Top, (int)r.Width, (int)r.Height));
                }
            _buttons = found.ToArray();
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException) { _buttons = Array.Empty<Rectangle>(); }
        finally { Volatile.Write(ref _locating, 0); }
    }

    private static IntPtr OnMouse(int code, IntPtr message, IntPtr data)
    {
        if (code == 0)
        {
            var mouse = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(data);
            if (mouse.Extra != Own)
            {
                if (message == 0x20A /* wheel */ && _volume && OverTaskbar(mouse.Point))
                {
                    if (PostThreadMessage(_threadId, Wheel, (IntPtr)(short)(mouse.Data >> 16), IntPtr.Zero)) return 1;
                }
                else if (message == 0x207 /* middle down */ && _close && OverTaskbar(mouse.Point) &&
                         _buttons.Any(b => b.Contains(mouse.Point.X, mouse.Point.Y)))
                {
                    _swallowUp = true;
                    if (PostThreadMessage(_threadId, Middle, IntPtr.Zero, IntPtr.Zero)) return 1;
                }
                else if (message == 0x208 && _swallowUp) { _swallowUp = false; return 1; }
            }
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private static bool OverTaskbar(POINT point)
    {
        var root = GetAncestor(WindowFromPoint(point), 2);
        return root != IntPtr.Zero && ClassOf(root) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    // One notch of the wheel = one press of the volume key; finer wheels add up.
    private static void Volume(int delta)
    {
        _turned += delta;
        while (Math.Abs(_turned) >= 120)
        {
            ushort key = _turned > 0 ? (ushort)0xAF : (ushort)0xAE;
            _turned -= Math.Sign(_turned) * 120;
            StartMenuKey.Send(StartMenuKey.Key(key, false, extended: true), StartMenuKey.Key(key, true, extended: true));
        }
    }

    // A left click where the pointer is makes Windows activate (or, if already active, minimise) the app's window;
    // that window is then asked to close, as its own close button would. Only a window that existed before counts, so
    // a pinned app that was not running is never closed, and grouped windows (a thumbnail list) are left alone.
    private static void CloseClicked()
    {
        var existing = new HashSet<IntPtr>();
        EnumWindows((window, _) => { if (IsAppWindow(window)) existing.Add(window); return true; }, IntPtr.Zero);
        var before = GetForegroundWindow();
        StartMenuKey.Send(Click(2), Click(4));
        Thread.Sleep(450);
        var after = GetForegroundWindow();
        var target = existing.Contains(before) && IsIconic(before) ? before
            : after != before && existing.Contains(after) ? after : IntPtr.Zero;
        if (target != IntPtr.Zero) PostMessage(target, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
    }

    private static StartMenuKey.INPUT Click(uint flags) => new() { Type = 0, Data = new() { Mouse = new() { Flags = flags, Extra = Own } } };

    // A visible program window: not the desktop, the taskbar or anything else the shell itself draws.
    private static bool IsAppWindow(IntPtr window)
    {
        if (!IsWindowVisible(window) || GetWindow(window, 4 /* owner */) != IntPtr.Zero) return false;
        var name = ClassOf(window);
        return name is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow"
            or "XamlExplorerHostIslandWindow" or "TopLevelWindowForOverflowXamlIsland");
    }

    private static string ClassOf(IntPtr window)
    {
        var name = new StringBuilder(128);
        return GetClassName(window, name, name.Capacity) > 0 ? name.ToString() : "";
    }

    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    private delegate bool EnumProc(IntPtr window, IntPtr data);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MSLLHOOKSTRUCT { public POINT Point; public uint Data, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr Window; public uint Message; public IntPtr W, L; public uint Time; public POINT Point; }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG message, IntPtr window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG message, IntPtr window, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint message, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
