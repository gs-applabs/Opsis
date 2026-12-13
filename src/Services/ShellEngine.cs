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
    public enum Look { Windows = 0, Clear = 1, DarkBlur = 2, LightBlur = 3, Accent = 4 }

    private const string Key = @"Software\Opsis\ShellEngine";
    private const string ChangedEvent = @"Local\Opsis.ShellEngine.Changed";
    private static readonly Guid Tap = new("6B1E6F0E-9C1A-4B8E-A7B4-2F5C0D3E91A7");   // same as in OpsisShell.cpp
    private static readonly TimeSpan CrashWindow = TimeSpan.FromSeconds(20);
    private static readonly object Gate = new();
    private static int _injectedInto;
    private static System.Threading.Timer? _watch;
    private static readonly List<DateTime> Exits = new();

    public static string DllPath => Path.Combine(AppContext.BaseDirectory, "OpsisShell.dll");

    /// <summary>Windows 11, x64 Explorer and the native module present.</summary>
    public static bool IsAvailable =>
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) &&
        RuntimeInformation.OSArchitecture == Architecture.X64 && File.Exists(DllPath);

    public static Look Current => Enum.IsDefined((Look)AppSettings.Peek().TaskbarEngineLook) ? (Look)AppSettings.Peek().TaskbarEngineLook : Look.Windows;

    public static void Apply(Look look)
    {
        if (!Enum.IsDefined(look)) throw new ArgumentOutOfRangeException(nameof(look));
        if (look != Look.Windows)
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
            if (look == Look.Windows)
            {
                Publish(look);
                settings.TaskbarEngineLook = 0; settings.TaskbarEngineLoading = false; settings.TaskbarEnginePlainPaint = false;
                settings.Save();
                return;
            }
            settings.TaskbarEngineLoading = true; settings.Save();
            try
            {
                Forget();
                Publish(look);
                Load();
                if (!Painted(TimeSpan.FromSeconds(5)))
                    throw new InvalidOperationException("The taskbar of this Windows version was not recognised; nothing was changed.");
            }
            catch
            {
                Publish(Look.Windows);
                settings = AppSettings.Load(); settings.TaskbarEngineLoading = false; settings.Save();
                throw;
            }
            settings = AppSettings.Load(); settings.TaskbarEngineLook = (int)look; settings.Save();
        }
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
        var look = Current;
        if (look == Look.Windows || !IsAvailable || SafeModeService.IsSafeMode || AppSettings.Peek().ReplaceWindowsTaskbar) return;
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
        if (!again) settings.TaskbarEngineLook = 0;
        settings.Save();
        RotatingLogger.Write("Shell engine: " + reason + (again ? "; retrying without blur." : "; switched off."));
        return again;
    }

    /// <summary>Restores the Windows look; the saved choice stays for the next start.</summary>
    public static void Suspend()
    {
        lock (Gate)
        {
            _watch?.Dispose(); _watch = null;
            if (_injectedInto != 0) Publish(Look.Windows);
            if (AppSettings.Peek().TaskbarEngineLoading) { var settings = AppSettings.Load(); settings.TaskbarEngineLoading = false; settings.Save(); }
        }
    }

    private static (int Mode, uint Argb) Paint(Look look) => look switch
    {
        Look.Clear => (1, 0x00000000u),
        Look.DarkBlur => (3, 0x99101418u),
        Look.LightBlur => (3, 0x99F2F4F8u),
        Look.Accent => (2, 0xE0000000u | AccentRgb()),
        _ => (0, 0u)
    };

    private static uint AccentRgb()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
        // DWM stores the accent as ABGR.
        uint abgr = key?.GetValue("AccentColor") is int value ? unchecked((uint)value) : 0xFFD77800u;
        return ((abgr & 0xFF) << 16) | (abgr & 0xFF00) | ((abgr >> 16) & 0xFF);
    }

    private static void Publish(Look look)
    {
        var (mode, argb) = Paint(look);
        if (mode == 3 && AppSettings.Peek().TaskbarEnginePlainPaint) mode = 2;
        using (var key = Registry.CurrentUser.CreateSubKey(Key))
        {
            key.SetValue("Mode", mode, RegistryValueKind.DWord);
            key.SetValue("Color", unchecked((int)argb), RegistryValueKind.DWord);
            key.SetValue("Owner", Environment.ProcessId, RegistryValueKind.DWord);
        }
        if (EventWaitHandle.TryOpenExisting(ChangedEvent, out var changed))
            using (changed) changed.Set();
    }

    private static void Load()
    {
        int explorer = TaskbarProcess();
        if (explorer == 0) throw new InvalidOperationException("Native taskbar is not available (Explorer is not running).");
        if (explorer == _injectedInto) return;
        if (!IsLoaded(explorer))
        {
            int result = 0, attached = 0;
            var answers = new List<string>();
            // Each XAML UI thread of Explorer has its own numbered connection and the numbers can have gaps.
            for (int i = 1; i <= 32; i++)
            {
                result = InitializeXamlDiagnosticsEx("VisualDiagConnection" + i, (uint)explorer, null, DllPath, Tap, null);
                if (result >= 0) attached++;
                if (result != unchecked((int)0x80070490)) answers.Add($"{i}={result:X}");   // 80070490: no such connection
            }
            using (var key = Registry.CurrentUser.CreateSubKey(Key)) key.SetValue("Connections", string.Join(" ", answers));
            if (attached == 0) throw new InvalidOperationException($"The shell engine could not be loaded (0x{result:X8}).");
            RotatingLogger.Write($"Shell engine: loaded into Explorer {explorer}; connections {string.Join(" ", answers)}.");
        }
        _injectedInto = explorer;
        Watch(explorer);
    }

    // Explorer dying right after the load is treated as our fault: the engine goes off and stays off.
    private static void Watch(int explorer)
    {
        _watch?.Dispose();
        var loaded = Stopwatch.StartNew();
        _watch = new System.Threading.Timer(_ =>
        {
            lock (Gate)
            {
                if (TaskbarProcess() == explorer)
                {
                    if (loaded.Elapsed >= CrashWindow && AppSettings.Peek().TaskbarEngineLoading)
                    { var survived = AppSettings.Load(); survived.TaskbarEngineLoading = false; survived.Save(); }
                    return;
                }
                bool early = loaded.Elapsed < CrashWindow;
                _injectedInto = 0;
                _watch?.Dispose(); _watch = null;
                // Three Explorer exits in ten minutes are not a coincidence, however late each one came.
                var now = DateTime.UtcNow;
                Exits.Add(now);
                Exits.RemoveAll(t => now - t > TimeSpan.FromMinutes(10));
                if ((early || Exits.Count >= 3) && !Downgrade("Explorer stopped while the engine was loaded"))
                {
                    Exits.Clear();
                    Publish(Look.Windows);
                }
                else if (TaskbarProcess() != 0) Resume();   // load again into the new Explorer
                else Watch(0);                              // wait for the new taskbar
            }
        }, null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
    }

    private static bool IsLoaded(int process)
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

    [DllImport("Windows.UI.Xaml.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int InitializeXamlDiagnosticsEx(string endPointName, uint pid, string? diagnosticsDll, string tapDll, Guid tapClsid, string? data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? windowName);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
}
