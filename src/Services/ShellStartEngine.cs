using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace MotionDesk.Services;

/// <summary>
/// The Start menu half of the shell engine. StartMenuExperienceHost is an app container, so the settings travel as
/// properties of its window, with a heartbeat: when Opsis stops beating, the module puts the Windows look back.
/// </summary>
public static class ShellStartEngine
{
    private static readonly object Gate = new();
    private static Thread? _thread;
    private static volatile bool _stop;

    public static ShellEngine.Look Current =>
        Enum.IsDefined((ShellEngine.Look)AppSettings.Peek().StartEngineLook) ? (ShellEngine.Look)AppSettings.Peek().StartEngineLook : ShellEngine.Look.Windows;

    /// <summary>0 Windows, 1 square, 2 large.</summary>
    public static int Corner => AppSettings.Peek().StartEngineCorner is var c and >= 0 and <= 2 ? c : 0;

    /// <summary>Hidden sections: 1 recommended, 2 all apps, 4 pinned.</summary>
    public static int Hidden => AppSettings.Peek().StartEngineHide is var h and >= 0 and <= 7 ? h : 0;

    private static bool Active => Current != ShellEngine.Look.Windows || Corner != 0 || Hidden != 0;
    internal static bool StartConfigured => Active;

    public static void SetCorner(int value)
    {
        if (value is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(value));
        if (value != 0) ShellAuthorityManager.RequireNativeSurfaceAdmission("Start");
        var settings = AppSettings.Load(); settings.StartEngineCorner = value; settings.Save();
        Apply(Current);
    }

    public static void SetHidden(int value)
    {
        if (value is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(value));
        if (value != 0) ShellAuthorityManager.RequireNativeSurfaceAdmission("Start");
        var settings = AppSettings.Load(); settings.StartEngineHide = value; settings.Save();
        Apply(Current);
    }

    public static void Apply(ShellEngine.Look look)
    {
        if (!Enum.IsDefined(look)) throw new ArgumentOutOfRangeException(nameof(look));
        if (look != ShellEngine.Look.Windows || Corner != 0 || Hidden != 0)
        {
            if (!ShellEngine.IsAvailable) throw new PlatformNotSupportedException("The Opsis shell engine needs Windows 11 x64 and OpsisShell.dll.");
            ShellAuthorityManager.RequireNativeSurfaceAdmission("Start");
        }
        var settings = AppSettings.Load(); settings.StartEngineLook = (int)look; settings.Save();
        lock (Gate)
        {
            if (!Active || _thread is { IsAlive: true }) return;   // the running thread picks the change up
            _stop = false;
            _thread = new Thread(Follow) { IsBackground = true, Name = "Opsis Start engine" };
            _thread.Start();
        }
    }

    public static void Resume()
    {
        if (!Active || !ShellEngine.IsAvailable || SafeModeService.IsSafeMode) return;
        try { Apply(Current); }
        catch (Exception ex) { RotatingLogger.Write("Start engine: not resumed: " + ex.Message); }
    }

    public static void Suspend()
    {
        lock (Gate)
        {
            _stop = true;
            _thread?.Join(TimeSpan.FromSeconds(3));
            _thread = null;
        }
    }

    /// <summary>Number of Start surfaces the module found, or -1 when it has not answered.</summary>
    public static int Painted()
    {
        var window = StartWindow(out _);
        return window == IntPtr.Zero ? -1 : (int)GetProp(window, "OpsisShell.Painted") - 0;
    }

    // One long-lived thread: a message hook disappears with the thread that set it.
    private static void Follow()
    {
        IntPtr hook = IntPtr.Zero;
        int loadedInto = 0, beat = 0, exits = 0;
        var since = Stopwatch.StartNew();
        try
        {
            while (!_stop && Active)
            {
                var window = StartWindow(out uint thread);
                if (window != IntPtr.Zero)
                {
                    _ = GetWindowThreadProcessId(window, out int process);
                    if (process != loadedInto)
                    {
                        // Dying right after the load, twice: switched off.
                        if (loadedInto != 0 && since.Elapsed < TimeSpan.FromSeconds(20) && ++exits >= 2)
                        {
                            RotatingLogger.Write("Start engine: the Start menu keeps stopping after the load; switched off.");
                            var settings = AppSettings.Load(); settings.StartEngineLook = settings.StartEngineCorner = settings.StartEngineHide = 0; settings.Save();
                            break;
                        }
                        loadedInto = process; since.Restart();
                        if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
                        Write(window, ++beat);   // the module reads the settings as soon as it starts
                        if (!ShellEngine.IsLoaded(process))
                        {
                            AllowAppContainers(ShellEngine.DllPath);
                            var module = NativeLibrary.Load(ShellEngine.DllPath);
                            hook = SetWindowsHookEx(3 /* WH_GETMESSAGE */, NativeLibrary.GetExport(module, "OpsisShellHook"), module, thread);
                            if (hook == IntPtr.Zero) RotatingLogger.Write("Start engine: hook failed, error " + Marshal.GetLastWin32Error());
                        }
                    }
                    Write(window, ++beat);
                    if (hook != IntPtr.Zero)
                    {
                        // The Start process sleeps while the menu is closed: the hook waits until it runs.
                        int connected = (int)GetProp(window, "OpsisShell.Connected");
                        if (connected == 0) PostThreadMessage(thread, 0 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero);
                        else
                        {
                            UnhookWindowsHookEx(hook); hook = IntPtr.Zero;
                            RotatingLogger.Write("Start engine: " + (connected == 1 ? "loaded into the Start menu." : "the Start menu refused the connection."));
                        }
                    }
                }
                Thread.Sleep(250);
            }
        }
        catch (Exception ex) { RotatingLogger.Write("Start engine: " + ex.Message); }
        finally
        {
            var window = StartWindow(out _);
            if (window != IntPtr.Zero)
                foreach (var name in new[] { "Mode", "Text", "Corner", "Hide" }) SetProp(window, "OpsisShell." + name, IntPtr.Zero);
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        }
    }

    // The Start menu can load the module only if app containers may read it. Program Files already allows that;
    // a per-user or portable folder does not.
    private static void AllowAppContainers(string path)
    {
        try
        {
            var everyPackage = new SecurityIdentifier("S-1-15-2-1");
            var file = new FileInfo(path);
            var security = file.GetAccessControl();
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                if (rule.AccessControlType == AccessControlType.Allow && everyPackage.Equals(rule.IdentityReference) &&
                    (rule.FileSystemRights & FileSystemRights.ReadAndExecute) == FileSystemRights.ReadAndExecute) return;
            security.AddAccessRule(new FileSystemAccessRule(everyPackage, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            file.SetAccessControl(security);
        }
        catch (Exception ex) { RotatingLogger.Write("Start engine: the Start menu may not be able to read the module: " + ex.Message); }
    }

    private static void Write(IntPtr window, int beat)
    {
        var look = Current;
        var (mode, argb) = ShellEngine.Paint(look);
        int text = look switch { ShellEngine.Look.Windows => 0, ShellEngine.Look.LightBlur => 2, ShellEngine.Look.Custom when ShellEngine.IsLight(argb) => 2, _ => 1 };
        SetProp(window, "OpsisShell.Mode", mode);
        SetProp(window, "OpsisShell.Color", unchecked((IntPtr)(long)argb));
        SetProp(window, "OpsisShell.Text", text);
        SetProp(window, "OpsisShell.Corner", Corner);
        SetProp(window, "OpsisShell.Hide", Hidden);
        SetProp(window, "OpsisShell.Beat", beat);
    }

    private static IntPtr StartWindow(out uint thread)
    {
        thread = 0;
        for (var window = IntPtr.Zero; (window = FindWindowEx(IntPtr.Zero, window, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero;)
        {
            uint owner = GetWindowThreadProcessId(window, out int process);
            try
            {
                using var p = Process.GetProcessById(process);
                if (p.ProcessName.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase)) { thread = owner; return window; }
            }
            catch (ArgumentException) { }
        }
        return IntPtr.Zero;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(IntPtr window, string name, IntPtr value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr window, string name);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int hook, IntPtr procedure, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint message, IntPtr wParam, IntPtr lParam);
}
