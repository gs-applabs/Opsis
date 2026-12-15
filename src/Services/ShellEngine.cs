using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MotionDesk.Services;

/// <summary>
/// Opsis core shell engine: the taskbar look is changed inside Explorer by OpsisShell.dll (native/OpsisShell),
/// loaded through the XAML Diagnostics API of Windows. Nothing is loaded until the user picks a look, the look
/// lasts only while Opsis runs, and an Explorer crash right after loading switches the engine off.
/// </summary>
public static class ShellEngine
{
    public enum Look { Windows = 0, Clear = 1, DarkBlur = 2, LightBlur = 3, Accent = 4, Custom = 5 }

    /// <summary>Taskbar changes beside the background look; 0 always means "as Windows has it".</summary>
    public enum Part { Shape, Hide, IconSize, Clock, Button }

    private const string Key = @"Software\Opsis\ShellEngine";
    private const string ChangedEvent = @"Local\Opsis.ShellEngine.Changed";
    private static readonly Guid Tap = new("6B1E6F0E-9C1A-4B8E-A7B4-2F5C0D3E91A7");   // same as in OpsisShell.cpp
    private static readonly TimeSpan CrashWindow = TimeSpan.FromSeconds(20);
    private static readonly object Gate = new();
    private static int _injectedInto;
    private static System.Threading.Timer? _watch;
    private static System.Threading.Timer? _states;
    private static Look _shown;
    private static readonly List<DateTime> Exits = new();

    public static string DllPath => Path.Combine(AppContext.BaseDirectory, "OpsisShell.dll");

    /// <summary>Windows 11, x64 Explorer and the native module present.</summary>
    public static bool IsAvailable =>
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, WindowsPlatformCapabilities.MinimumProductBuild) &&
        RuntimeInformation.OSArchitecture == Architecture.X64 && File.Exists(DllPath);

    public static Look Current => Enum.IsDefined((Look)AppSettings.Peek().TaskbarEngineLook) ? (Look)AppSettings.Peek().TaskbarEngineLook : Look.Windows;

    public static int Value(Part part)
    {
        var settings = AppSettings.Peek();
        int value = part switch
        {
            Part.Shape => settings.TaskbarEngineShape,
            Part.Hide => settings.TaskbarEngineHide,
            Part.IconSize => settings.TaskbarEngineIconSize,
            Part.Button => settings.TaskbarEngineButton,
            _ => settings.TaskbarEngineClock
        };
        return Allowed(part, value) ? value : 0;
    }

    private static bool Allowed(Part part, int value) => part switch
    {
        Part.Shape => value is >= 0 and <= 2,
        Part.Hide => value is >= 0 and <= 7,
        Part.IconSize => value is 0 or 16 or 20 or 32,
        Part.Button => value is >= 0 and <= 5,
        _ => value is >= 0 and <= 3
    };

    public static void Set(Part part, int value)
    {
        if (!Allowed(part, value)) throw new ArgumentOutOfRangeException(nameof(value));
        int previous = Value(part);
        Store(part, value);
        try { Apply(Current); }
        catch { Store(part, previous); throw; }
    }

    private static void Store(Part part, int value)
    {
        var settings = AppSettings.Load();
        switch (part)
        {
            case Part.Shape: settings.TaskbarEngineShape = value; break;
            case Part.Hide: settings.TaskbarEngineHide = value; break;
            case Part.IconSize: settings.TaskbarEngineIconSize = value; break;
            case Part.Button: settings.TaskbarEngineButton = value; break;
            default: settings.TaskbarEngineClock = value; break;
        }
        settings.Save();
    }

    // The engine has work to do: a look of its own, or at least one other change.
    private static bool Active(Look look) => look != Look.Windows || Enum.GetValues<Part>().Any(p => Value(p) != 0);

    public static void Apply(Look look)
    {
        if (!Enum.IsDefined(look)) throw new ArgumentOutOfRangeException(nameof(look));
        bool active = Active(look);
        if (active)
        {
            if (!IsAvailable) throw new PlatformNotSupportedException("The Opsis shell engine needs Windows 11 x64 and OpsisShell.dll.");
            WindowsUpdateGuard.RequireNativeWrite();
            if (AppSettings.Peek().ReplaceWindowsTaskbar) throw new InvalidOperationException("Turn off Opsis taskbar replacement first.");
            var rivals = OpsisModCompatibility.ScanCached().Where(OpsisModCompatibility.BlocksNativeTaskbarMaterial).Select(x => x.Product).ToArray();
            if (rivals.Length > 0)
                throw new InvalidOperationException("Another program already restyles the taskbar: " + string.Join(", ", rivals) + ". Close it (or disable its taskbar mod) and try again.");
        }
        lock (Gate)
        {
            var settings = AppSettings.Load();
            if (!active)
            {
                _watch?.Dispose(); _watch = null;   // nothing to protect or put back
                _states?.Dispose(); _states = null;
                Publish(Look.Windows, off: true);
                settings.TaskbarEngineLook = 0; settings.TaskbarEngineLoading = false; settings.TaskbarEnginePlainPaint = false;
                settings.Save();
                return;
            }
            settings.TaskbarEngineLoading = true; settings.Save();
            try
            {
                Forget();
                Publish(Effective(look));
                Load();
                // Just after a theme change or an Explorer restart the taskbar may still be rebuilding: ask once more.
                if (!Painted(TimeSpan.FromSeconds(5))) Publish(Effective(look));
                if (!Painted(TimeSpan.FromSeconds(8)))
                    throw new InvalidOperationException("The taskbar of this Windows version was not recognised; nothing was changed.");
            }
            catch
            {
                Publish(Look.Windows, off: true);
                settings = AppSettings.Load(); settings.TaskbarEngineLoading = false; settings.Save();
                throw;
            }
            settings = AppSettings.Load(); settings.TaskbarEngineLook = (int)look; settings.Save();
            FollowWindows();
        }
    }

    /// <summary>The look used while a window is maximized; null = the same as always.</summary>
    public static Look? MaximizedLook
    {
        get { int v = AppSettings.Peek().TaskbarEngineMaximizedLook; return v >= 0 && Enum.IsDefined((Look)v) ? (Look)v : null; }
        set
        {
            lock (Gate)
            {
                var settings = AppSettings.Load(); settings.TaskbarEngineMaximizedLook = value is { } look ? (int)look : -1; settings.Save();
                if (_injectedInto != 0 && Active(Current)) { Publish(Effective(Current)); FollowWindows(); }
            }
        }
    }

    /// <summary>Own colour (RGB) of <see cref="Look.Custom"/>.</summary>
    public static void SetCustomColour(int rgb)
    {
        lock (Gate)
        {
            var settings = AppSettings.Load(); settings.TaskbarEngineColor = rgb & 0xFFFFFF; settings.Save();
            if (_injectedInto != 0 && Active(Current)) Publish(Effective(Current));
        }
    }

    private static Look Effective(Look look) => MaximizedLook is { } other && ForegroundIsMaximized() ? other : look;

    private static bool ForegroundIsMaximized()
    {
        var window = GetForegroundWindow();
        return window != IntPtr.Zero && IsZoomed(window) && IsWindowVisible(window);
    }

    private static void FollowWindows()
    {
        _states?.Dispose(); _states = null;
        if (MaximizedLook == null) return;
        _states = new System.Threading.Timer(_ =>
        {
            if (!Monitor.TryEnter(Gate)) return;
            try
            {
                if (_states == null || _injectedInto == 0 || !Active(Current)) return;
                var wanted = Effective(Current);
                if (wanted != _shown) Publish(wanted);
            }
            catch (Exception ex) { RotatingLogger.Write("Shell engine: window state: " + ex.Message); }
            finally { Monitor.Exit(Gate); }
        }, null, 400, 400);
    }

    private static void Forget()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key, true);
        key?.DeleteValue("Painted", false);
    }

    private static bool Painted(TimeSpan timeout)
    {
        var wait = Stopwatch.StartNew();
        do
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Key))
                if (key?.GetValue("Painted") is int count && count > 0) return true;
            Thread.Sleep(100);
        } while (wait.Elapsed < timeout);
        return false;
    }

    /// <summary>At start-up: re-apply the saved look (also after Explorer was restarted).</summary>
    public static void Resume()
    {
        StartMenuKey.Resume();
        TaskbarMouse.Resume();
        ShellStartEngine.Resume();
        var look = Current;
        if (!Active(look) || !IsAvailable || SafeModeService.IsSafeMode || AppSettings.Peek().ReplaceWindowsTaskbar) return;
        if (AppSettings.Peek().TaskbarEngineLoading && !Downgrade("the last load did not finish")) return;
        Task.Run(() =>
        {
            try { Apply(look); }
            catch (Exception ex) { RotatingLogger.Write("Shell engine: not resumed: " + ex.Message); }
        });
    }

    // After a failure: first the same look without blur (the part that depends on the graphics stack), then off.
    private static bool Downgrade(string reason)
    {
        var settings = AppSettings.Load();
        bool again = !settings.TaskbarEnginePlainPaint;
        settings.TaskbarEnginePlainPaint = again;
        settings.TaskbarEngineLoading = false;
        if (!again)
        {
            settings.TaskbarEngineLook = 0;
            settings.TaskbarEngineShape = settings.TaskbarEngineHide = settings.TaskbarEngineIconSize = settings.TaskbarEngineClock = 0;
        }
        settings.Save();
        RotatingLogger.Write("Shell engine: " + reason + (again ? "; retrying without blur." : "; switched off."));
        return again;
    }

    /// <summary>Restores the Windows look; the saved choice stays for the next start.</summary>
    public static void Suspend()
    {
        ShellStartEngine.Suspend();
        StartMenuKey.Stop();
        TaskbarMouse.Stop();
        lock (Gate)
        {
            _watch?.Dispose(); _watch = null;
            _states?.Dispose(); _states = null;
            if (_injectedInto != 0) Publish(Look.Windows, off: true);
            if (AppSettings.Peek().TaskbarEngineLoading) { var settings = AppSettings.Load(); settings.TaskbarEngineLoading = false; settings.Save(); }
        }
    }

    internal static (int Mode, uint Argb) Paint(Look look) => look switch
    {
        Look.Clear => (1, 0x00000000u),
        Look.DarkBlur => (3, 0x99101418u),
        Look.LightBlur => (3, 0x99F2F4F8u),
        Look.Accent => (2, 0xE0000000u | AccentRgb()),
        Look.Custom => (2, 0xD0000000u | ((uint)AppSettings.Peek().TaskbarEngineColor & 0xFFFFFFu)),
        _ => (0, 0u)
    };

    private static uint AccentRgb()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
        // DWM stores the accent as ABGR.
        uint abgr = key?.GetValue("AccentColor") is int value ? unchecked((uint)value) : 0xFFD77800u;
        return ((abgr & 0xFF) << 16) | (abgr & 0xFF00) | ((abgr >> 16) & 0xFF);
    }

    internal static bool IsLight(uint argb) => (((argb >> 16) & 0xFF) * 299 + ((argb >> 8) & 0xFF) * 587 + (argb & 0xFF) * 114) / 1000 > 140;

    // off: every part of the Windows taskbar as it was, whatever is saved.
    private static void Publish(Look look, bool off = false)
    {
        var (mode, argb) = Paint(look);
        _shown = look;
        if (mode == 3 && AppSettings.Peek().TaskbarEnginePlainPaint) mode = 2;
        using (var key = Registry.CurrentUser.CreateSubKey(Key))
        {
            key.SetValue("Mode", mode, RegistryValueKind.DWord);
            key.SetValue("Color", unchecked((int)argb), RegistryValueKind.DWord);
            key.SetValue("Owner", Environment.ProcessId, RegistryValueKind.DWord);
            foreach (var (name, part) in new[] { ("Shape", Part.Shape), ("Hide", Part.Hide), ("Icon", Part.IconSize), ("Clock", Part.Clock) })
                key.SetValue(name, off ? 0 : Value(part), RegistryValueKind.DWord);
            var (image, width) = StartButtonArt.File(off ? 0 : Value(Part.Button));
            key.SetValue("ButtonImage", image, RegistryValueKind.String);
            key.SetValue("ButtonWidth", width, RegistryValueKind.DWord);
            // Clock and icons must stay readable on the chosen background, whatever the Windows theme is.
            key.SetValue("Text", look switch { Look.Windows => 0, Look.LightBlur => 2, Look.Custom when IsLight(argb) => 2, _ => 1 }, RegistryValueKind.DWord);
        }
        if (EventWaitHandle.TryOpenExisting(ChangedEvent, out var changed))
            using (changed) changed.Set();
    }

    private static void Load()
    {
        int explorer = TaskbarProcess();
        if (explorer == 0) throw new InvalidOperationException("Native taskbar is not available (Explorer is not running).");
        if (explorer == _injectedInto && _watch != null) return;   // a suspended engine needs its watch again
        if (!IsLoaded(explorer)) Inject(explorer);
        _injectedInto = explorer;
        Watch(explorer);
    }

    // A message hook on the taskbar thread brings the module into Explorer; it connects from the inside.
    private static void Inject(int explorer)
    {
        var tray = FindWindow("Shell_TrayWnd", null);
        uint thread = GetWindowThreadProcessId(tray, out int owner);
        if (thread == 0 || owner != explorer) throw new InvalidOperationException("Native taskbar is not available (Explorer is not running).");
        var module = NativeLibrary.Load(DllPath);
        var hook = SetWindowsHookEx(3 /* WH_GETMESSAGE */, NativeLibrary.GetExport(module, "OpsisShellHook"), module, thread);
        if (hook == IntPtr.Zero) throw new InvalidOperationException($"The shell engine could not be loaded (error {Marshal.GetLastWin32Error()}).");
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Key)) key.DeleteValue("Connections", false);
            var wait = Stopwatch.StartNew();
            string? answer;
            do
            {
                PostThreadMessage(thread, 0 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero);
                Thread.Sleep(100);
                using var key = Registry.CurrentUser.OpenSubKey(Key);
                answer = key?.GetValue("Connections") as string;
            } while (answer == null && wait.Elapsed < TimeSpan.FromSeconds(10));
            if (answer == null || !answer.EndsWith("=00000000", StringComparison.Ordinal))
                throw new InvalidOperationException("The shell engine could not be loaded (" + (answer ?? "no answer from Explorer") + ").");
            RotatingLogger.Write($"Shell engine: loaded into Explorer {explorer}; connection {answer}.");
        }
        finally { UnhookWindowsHookEx(hook); }
    }

    // Explorer dying right after the load is treated as our fault: simpler paint first, then off.
    // Three exits in ten minutes are not a coincidence either, however late each one came.
    private static DateTime _expectedExit;

    /// <summary>Opsis is about to restart Explorer itself: that exit says nothing about the engine.</summary>
    internal static void ExpectExit() { lock (Gate) _expectedExit = DateTime.UtcNow; }

    private static void Watch(int explorer)
    {
        _watch?.Dispose();
        var loaded = Stopwatch.StartNew();
        int waited = 0, attempts = 0;
        _watch = new System.Threading.Timer(_ =>
        {
            lock (Gate)
            {
                int current = TaskbarProcess();
                if (explorer != 0)
                {
                    if (current == explorer)
                    {
                        if (loaded.Elapsed >= CrashWindow && AppSettings.Peek().TaskbarEngineLoading)
                        { var survived = AppSettings.Load(); survived.TaskbarEngineLoading = false; survived.Save(); }
                        return;
                    }
                    bool early = loaded.Elapsed < CrashWindow;
                    explorer = _injectedInto = 0;
                    var now = DateTime.UtcNow;
                    if (now - _expectedExit < TimeSpan.FromSeconds(30))
                    {
                        _expectedExit = default;
                        if (AppSettings.Peek().TaskbarEngineLoading) { var asked = AppSettings.Load(); asked.TaskbarEngineLoading = false; asked.Save(); }
                        return;
                    }
                    Exits.Add(now);
                    Exits.RemoveAll(t => now - t > TimeSpan.FromMinutes(10));
                    if (AppSettings.Peek().TaskbarEngineLoading) { var s = AppSettings.Load(); s.TaskbarEngineLoading = false; s.Save(); }
                    if ((early || Exits.Count >= 3) && !Downgrade("Explorer stopped while the engine was loaded"))
                    {
                        Exits.Clear();
                        Publish(Look.Windows, off: true);
                        _watch?.Dispose(); _watch = null;
                    }
                    return;
                }
                if (current == 0 || ++waited < 2) return;   // give the new taskbar time to build itself
                try { Apply(Current); }                     // loads into the new Explorer and replaces this timer
                catch (Exception ex)
                {
                    RotatingLogger.Write("Shell engine: not put back after the Explorer restart: " + ex.Message);
                    if (++attempts >= 3) { _watch?.Dispose(); _watch = null; }
                }
            }
        }, null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
    }

    internal static bool IsLoaded(int process)
    {
        using var explorer = Process.GetProcessById(process);
        foreach (ProcessModule module in explorer.Modules)
            if (string.Equals(module.ModuleName, "OpsisShell.dll", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static int TaskbarProcess()
    {
        var tray = FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) return 0;
        _ = GetWindowThreadProcessId(tray, out int process);
        return process;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int hook, IntPtr procedure, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? windowName);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
}
