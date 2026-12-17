using System.Runtime.InteropServices;
using System.Windows.Automation;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

/// <summary>
/// While a classic menu style is chosen, a click on the taskbar's Start button opens
/// Opsis' menu. All keyboard shortcuts stay with Windows in compatibility mode. The hooks end with the
/// process, so a closed or crashed Opsis leaves Windows Start as it was.
/// </summary>
internal static class StartMenuKey
{
    internal static readonly string[] Styles = { "Off", "XP", "Vista", "7", "8", "10" };

    private static readonly object Gate = new();
    private const uint Tapped = 0x8000;   // WM_APP
    private static readonly IntPtr Own = 0x4F50;   // marks the keys Opsis itself sends
    private static readonly HookProc Keyboard = OnKey, Mouse = OnMouse;   // kept alive for the native hooks
    private static Thread? _thread;
    private static uint _threadId;
    private static Control? _ui;                    // a handle on the UI thread, where the menu must be built
    private static System.Threading.Timer? _locate;
    private static int _locating;
    private static RECT _button;                    // the taskbar's Start button, in screen pixels
    private static bool _winDown, _alone, _swallowUp;

    /// <summary>"Opsis" keeps the Opsis launcher on the Opsis bar and leaves Windows Start alone.</summary>
    internal static string Style
    {
        get
        {
            try { var style = StartStudioPreferences.Read().MenuStyle; return style == "Off" ? "Opsis" : style; }
            catch (Exception ex) { RotatingLogger.Write("Start menu style: " + ex.Message); return "Opsis"; }
        }
    }

    internal static void Apply(string style)
    {
        if (style != "Off") ShellAuthorityManager.RequireNativeSurfaceAdmission("Start");
        StartStudioPreferences.SetMenuStyle(style);
        ClassicStartMenu.CloseOpen();
        if (style == "Off") Stop(); else Start();
    }

    internal static void Resume()
    {
        if (Style == "Opsis" || SafeModeService.IsSafeMode) return;
        try { ShellAuthorityManager.RequireNativeSurfaceAdmission("Start"); Start(); }
        catch (Exception ex) { RotatingLogger.Write("Start menu key: not resumed: " + ex.Message); }
    }

    internal static void Stop()
    {
        lock (Gate)
        {
            _locate?.Dispose(); _locate = null;
            if (_thread is { IsAlive: true }) { PostThreadMessage(_threadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero); _thread.Join(2000); }
            _thread = null;
        }
    }

    private static void Start()
    {
        lock (Gate)
        {
            if (_ui is null) { _ui = new Control(); _ = _ui.Handle; }   // called from the UI thread
            if (_thread is { IsAlive: true }) return;
            _winDown = _swallowUp = false;
            var ready = new ManualResetEventSlim();
            // Their own thread: a busy Opsis window must never delay the mouse or keyboard of the whole system.
            _thread = new Thread(() =>
            {
                _threadId = GetCurrentThreadId();
                // Preserve mouse-only classic Start customization, never capture the Windows key in compatibility mode.
                var keyboard = HotkeyManager.GlobalKeyboardEnabled ? SetWindowsHookEx(13, Keyboard, GetModuleHandle(null), 0) : IntPtr.Zero;
                var mouse = SetWindowsHookEx(14, Mouse, GetModuleHandle(null), 0);
                if ((HotkeyManager.GlobalKeyboardEnabled && keyboard == IntPtr.Zero) || mouse == IntPtr.Zero) RotatingLogger.Write("Start menu key: hooks not installed.");
                PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
                ready.Set();
                // Keys are sent from here, not from inside a hook: there they would be queued behind the swallowed key.
                while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
                    if (message.Message == Tapped) Toggle((ushort)message.W);
                if (keyboard != IntPtr.Zero) UnhookWindowsHookEx(keyboard);
                if (mouse != IntPtr.Zero) UnhookWindowsHookEx(mouse);
            }) { IsBackground = true, Name = "Opsis Start key" };
            _thread.Start();
            ready.Wait(2000);
            _locate = new System.Threading.Timer(_ => Locate(), null, 0, 2000);
        }
    }

    internal static Rectangle StartButton => Rectangle.FromLTRB(_button.Left, _button.Top, _button.Right, _button.Bottom);

    // The button has no window of its own on Windows 11: UI Automation gives its rectangle.
    private static void Locate()
    {
        if (Interlocked.Exchange(ref _locating, 1) != 0) return;
        try
        {
            var tray = FindWindow("Shell_TrayWnd", null);
            var button = tray == IntPtr.Zero ? null : AutomationElement.FromHandle(tray).FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, "StartButton"));
            var r = button?.Current.BoundingRectangle ?? System.Windows.Rect.Empty;
            _button = r.IsEmpty ? default : new RECT { Left = (int)r.Left, Top = (int)r.Top, Right = (int)r.Right, Bottom = (int)r.Bottom };
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException) { _button = default; }
        finally { Volatile.Write(ref _locating, 0); }
    }

    // winKey: the Windows key whose release was held back, or 0 for a click on the Start button.
    private static void Toggle(ushort winKey)
    {
        // An unused key before the Windows key goes up, so that Windows does not open its own menu. The key events
        // also let the menu take the foreground.
        if (winKey != 0 && !HotkeyManager.GlobalKeyboardEnabled) return;
        if (winKey == 0) { /* Mouse action needs no synthetic keystroke. */ }
        else if (!Send(Key(0xE8, false), Key(0xE8, true), Key(winKey, true, extended: true)))
        {
            RotatingLogger.Write("Start menu key: SendInput failed, error " + Marshal.GetLastWin32Error());
            keybd_event((byte)winKey, 0, 3 /* extended, up */, Own);   // the Windows key must never stay held
        }
        var r = _button;
        _ui?.BeginInvoke(() =>
        {
            var anchor = r.Right > r.Left ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)
                : new Rectangle(Screen.PrimaryScreen!.Bounds.Left, Screen.PrimaryScreen.Bounds.Bottom - 48, 48, 48);
            var style = Style;
            if (style != "Opsis") ClassicStartMenu.Toggle(style, anchor);
        });
    }

    private static IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        if (!HotkeyManager.GlobalKeyboardEnabled) return CallNextHookEx(IntPtr.Zero, code, message, data);
        if (code == 0)
        {
            var key = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(data);
            if (key.Extra != Own)   // on-screen keyboards and remote desktop inject keys too: those count
            {
                bool down = message == 0x100 || message == 0x104, win = key.Code is 0x5B or 0x5C;
                if (down && win) { if (!_winDown) { _winDown = true; _alone = !OtherKeyHeld(); } }
                else if (down) _alone = false;
                else if (win && _winDown)
                {
                    _winDown = false;
                    if (_alone && PostThreadMessage(_threadId, Tapped, (IntPtr)key.Code, IntPtr.Zero)) return 1;
                }
            }
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private static bool OtherKeyHeld() => new[] { 0x10, 0x11, 0x12 }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0);

    private static IntPtr OnMouse(int code, IntPtr message, IntPtr data)
    {
        if (code == 0 && message != 0x200 /* move */)
        {
            _alone = false;   // Win+click is not a tap
            if (message == 0x201)
            {
                var point = Marshal.PtrToStructure<POINT>(data);
                var r = _button;
                // The button must really be under the pointer: a full-screen window may cover the taskbar.
                if (point.X >= r.Left && point.X < r.Right && point.Y >= r.Top && point.Y < r.Bottom && OverTaskbar(point))
                {
                    _swallowUp = true;
                    PostThreadMessage(_threadId, Tapped, IntPtr.Zero, IntPtr.Zero);
                    return 1;
                }
            }
            else if (message == 0x202 && _swallowUp) { _swallowUp = false; return 1; }
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private static bool OverTaskbar(POINT point) => GetAncestor(WindowFromPoint(point), 2) == FindWindow("Shell_TrayWnd", null);

    internal static INPUT Key(ushort code, bool up, bool extended = false) =>
        new() { Type = 1, Data = new() { Keyboard = new() { Code = code, Extra = Own, Flags = (up ? 2u : 0u) | (extended ? 1u : 0u) } } };

    internal static bool Send(params INPUT[] input) => SendInput((uint)input.Length, input, Marshal.SizeOf<INPUT>()) == input.Length;

    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct KBDLLHOOKSTRUCT { public uint Code, Scan, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr Window; public uint Message; public IntPtr W, L; public uint Time; public POINT Point; }
    // The union must start where Windows expects it, and be as large as its largest member (the mouse one).
    [StructLayout(LayoutKind.Sequential)] internal struct INPUT { public uint Type; public INPUTDATA Data; }
    [StructLayout(LayoutKind.Explicit)] internal struct INPUTDATA
    {
        [FieldOffset(0)] public KEYBDINPUT Keyboard;
        [FieldOffset(0)] public MOUSEINPUT Mouse;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct KEYBDINPUT { public ushort Code, Scan; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] internal struct MOUSEINPUT { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] input, int size);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG message, IntPtr window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG message, IntPtr window, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint message, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
