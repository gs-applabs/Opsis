using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.Widgets;

// Explicit, session-only remapping of four Task Switcher chords.
// No typing history, disk writes, input injection, or interception of other keys.
// Keep the hook callback bounded; UI work is dispatched via a private message.
internal sealed class DeskFlipReservedShortcuts : NativeWindow, IDisposable
{
    private const int DispatchMessage = 0x8000 + 0x164;
    private readonly HookProc _callback;
    private readonly Action<bool, int> _dispatch;
    private IntPtr _hook;
    // If native unhook unexpectedly fails, keep the pass-through delegate rooted
    // for the process lifetime and refuse a second installation.
    private static DeskFlipReservedShortcuts? _failedUnhook;
    private bool _tabConsumed, _queued, _disposed;
    internal bool AltEnabled { get; set; }
    internal bool WinEnabled { get; set; }
    internal bool Installed => _hook != IntPtr.Zero;

    internal DeskFlipReservedShortcuts(Action<bool, int> dispatch)
    {
        _dispatch = dispatch;
        _callback = Callback;
        if (!HotkeyManager.GlobalKeyboardEnabled)
            throw new NotSupportedException("Windows/Microsoft 365 keyboard compatibility prohibits reserved remaps.");
        if (_failedUnhook != null) throw new InvalidOperationException("Restart Opsis before retrying the optional remap.");
        try
        {
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) });
            _hook = SetWindowsHookEx(13, _callback, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        catch { Dispose(); throw; }
    }

    // 0 = pass through; +/-1 = Alt; +/-2 = Win.
    internal static int Classify(bool alt, bool win, bool ctrl, bool shift, bool altEnabled, bool winEnabled)
    {
        if (ctrl || alt == win) return 0; // includes AltGr, Ctrl+Win+Tab and mixed modifiers
        int family = alt && altEnabled ? 1 : win && winEnabled ? 2 : 0;
        return shift ? -family : family;
    }

    private static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    private IntPtr Callback(int code, IntPtr message, IntPtr data)
    {
        if (HotkeyManager.GlobalKeyboardEnabled && code >= 0 && !_disposed && data != IntPtr.Zero)
        {
            try
            {
                // Inspect only the virtual key discriminator. No other key is retained or logged.
                if (Marshal.ReadInt32(data) == 0x09 && (Marshal.ReadInt32(data, 8) & 0x12) == 0)
                {
                    int msg = message.ToInt32();
                    if (msg is 0x101 or 0x105)
                    {
                        if (_tabConsumed) { _tabConsumed = false; return new IntPtr(1); }
                    }
                    else if (msg is 0x100 or 0x104)
                    {
                        if (_tabConsumed) return new IntPtr(1); // no autorepeat
                        if (!RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.DesktopHotkeys) ||
                            WindowsUpdateGuard.RuntimeHold) return CallNextHookEx(_hook, code, message, data);
                        // Only the modifier state of this Tab chord is queried.
                        int chord = Classify(Down(0x12), Down(0x5B) || Down(0x5C), Down(0x11), Down(0x10), AltEnabled, WinEnabled);
                        if (chord != 0 && !_queued && PostMessage(Handle, DispatchMessage, new IntPtr(chord), IntPtr.Zero))
                        { _queued = true; _tabConsumed = true; return new IntPtr(1); }
                    }
                }
            }
            catch { /* Fail open; never obstruct unrelated input. */ }
        }
        return CallNextHookEx(_hook, code, message, data);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == DispatchMessage)
        {
            _queued = false;
            if (!_disposed)
            {
                int chord = m.WParam.ToInt32();
                bool win = Math.Abs(chord) == 2;
                if ((win ? WinEnabled : AltEnabled) && chord is -2 or -1 or 1 or 2)
                {
                    try { _dispatch(win, chord < 0 ? -1 : 1); }
                    catch { if (win) DeskFlipEngine.DisableWinTab(); else DeskFlipEngine.DisableAltTab(); }
                }
            }
            return;
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        AltEnabled = WinEnabled = false;
        var hook = _hook; _hook = IntPtr.Zero;
        if (hook != IntPtr.Zero && !UnhookWindowsHookEx(hook) && Marshal.GetLastWin32Error() != 1404)
            _failedUnhook = this; // disposed callback passes input through; no second hook
        if (Handle != IntPtr.Zero) DestroyHandle();
        GC.KeepAlive(_callback);
    }

    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int type, HookProc callback, IntPtr module, uint threadId);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
