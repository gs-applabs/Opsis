using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

internal static class VirtualWorkspaces
{
    private const string Root = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
    private static readonly string Store = Path.Combine(AppPaths.AppDataFolder, "workspaces.json");
    private static System.Windows.Forms.Timer? _timer, _switchTimer;
    private static State _state = new();
    private static Guid _applied, _observed;
    private static Guid[] _knownDesktops = [];
    private static IVirtualDesktopManager? _manager;
    private static bool _started;
    private static int _observers;
    internal static event Action? Changed;

    private sealed class State
    {
        public string? Fallback { get; set; }
        public Dictionary<Guid, string> Wallpapers { get; set; } = new();
        public Dictionary<Guid, string> Names { get; set; } = new();
    }

    private static bool AutomaticAllowed => RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.VirtualWorkspaceWallpaper);
    public static bool OverridesSchedule => AutomaticAllowed && _applied != Guid.Empty && _state.Wallpapers.ContainsKey(_applied);

    internal static void Start()
    {
        if (_started || SafeModeService.IsSafeMode) return;
        _started = true;
        try
        {
            if (File.Exists(Store)) _state = JsonSerializer.Deserialize<State>(AtomicFile.ReadAllText(Store)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        { RotatingLogger.Write("Workspaces: " + ex.Message); }
        RefreshPolling();
    }

    internal static bool NeedsPolling(int assignments, int observers, bool automaticAllowed = true) =>
        (automaticAllowed && assignments > 0) || observers > 0;

    internal static void ReconcileSession()
    {
        if (!_started && AutomaticAllowed) Start();
        if (!_started) return;
        RefreshPolling();
        if (_timer != null && AutomaticAllowed) Tick();
    }

    private static void RefreshPolling()
    {
        if (!_started || !NeedsPolling(_state.Wallpapers.Count, _observers, AutomaticAllowed))
        {
            _timer?.Dispose(); _timer = null;
            _knownDesktops = [];
            _observed = Guid.Empty;
            ReleaseManagerIfIdle();
            return;
        }
        if (_timer != null) return;
        _timer = new System.Windows.Forms.Timer { Interval = 950 };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
    }

    internal static void BeginObservation()
    {
        if (SafeModeService.IsSafeMode) return;
        _observers++;
        Start();
        RefreshPolling();
    }

    internal static void EndObservation()
    {
        if (_observers > 0) _observers--;
        RefreshPolling();
    }

    internal static void Stop()
    {
        _started = false;
        _observers = 0;
        _timer?.Dispose();
        _timer = null;
        _switchTimer?.Dispose();
        _switchTimer = null;
        _applied = _observed = Guid.Empty;
        _knownDesktops = [];
        ReleaseManager();
    }

    private static void ReleaseManager()
    {
        var manager = _manager; _manager = null;
        if (manager == null) return;
        try { Marshal.FinalReleaseComObject(manager); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
    }

    private static void ReleaseManagerIfIdle()
    {
        if (_timer == null && _switchTimer == null) ReleaseManager();
    }

    internal static Guid[] DesktopIds()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Root);
        if (key?.GetValue("VirtualDesktopIDs") is not byte[] bytes || bytes.Length % 16 != 0) return [];
        return Enumerable.Range(0, bytes.Length / 16).Select(i => new Guid(bytes.AsSpan(i * 16, 16)))
            .Where(id => id != Guid.Empty).Distinct().ToArray();
    }

    internal static Guid CurrentDesktop()
    {
        using var process = Process.GetCurrentProcess();
        foreach (string path in new[] { $@"Software\Microsoft\Windows\CurrentVersion\Explorer\SessionInfo\{process.SessionId}\VirtualDesktops", Root })
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            if (key?.GetValue("CurrentVirtualDesktop") is byte[] { Length: 16 } bytes)
            {
                var id = new Guid(bytes);
                if (id != Guid.Empty) return id;
            }
        }

        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"));
            _manager ??= type == null ? null : (IVirtualDesktopManager?)Activator.CreateInstance(type);
            var hwnd = WinApi.GetForegroundWindow();
            if (_manager != null && hwnd != IntPtr.Zero && _manager.IsWindowOnCurrentVirtualDesktop(hwnd, out bool current) == 0 && current &&
                _manager.GetWindowDesktopId(hwnd, out Guid id) == 0 && id != Guid.Empty)
                return id;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { }
        finally { ReleaseManagerIfIdle(); }
        var desktops = DesktopIds();
        return desktops.Length == 1 ? desktops[0] : Guid.Empty;
    }

    internal static string? Name(Guid id)
    {
        Start();
        return _state.Names.TryGetValue(id, out string? name) ? name : null;
    }
    internal static bool HasWallpaper(Guid id)
    {
        Start();
        return _state.Wallpapers.ContainsKey(id);
    }

    internal static void SaveDefault()
    {
        Start(); // load the existing assignments before editing them
        _state.Fallback = JsonSerializer.Serialize(WallpaperSettings.Load());
        Persist();
    }

    internal static bool BindCurrent(string name)
    {
        Start(); // load the existing assignments before editing them
        var id = CurrentDesktop();
        if (id == Guid.Empty) return false;
        var wallpaper = JsonSerializer.Serialize(WallpaperSettings.Load());
        _state.Fallback ??= wallpaper;
        _state.Wallpapers[id] = wallpaper;
        if (name.Trim().Length > 0) _state.Names[id] = name.Trim();
        _applied = id;
        Persist();
        RefreshPolling();
        Changed?.Invoke();
        return true;
    }

    internal static void Forget(Guid id)
    {
        Start(); // load the existing assignments before editing them
        if (!_state.Wallpapers.Remove(id)) return;
        _state.Names.Remove(id);
        Persist();
        if (_applied == id && _state.Fallback is { } fallback) ApplyWallpaper(fallback);
        RefreshPolling();
        Changed?.Invoke();
    }

    internal static void OpenTaskView()
    {
        CancelSwitch();
        // Explicit Task View actions must never dispatch back into DeskFlip.
        MotionDesk.Widgets.DeskFlipEngine.DisableWinTab();
        DesktopKey(0x09, ctrl: false);
    }
    internal static void OpenNativeStart()
    {
        // Explicit native fallback, not a hook or interception of the Windows key.
        const byte win = 0x5B;
        keybd_event(win, 0, 0, UIntPtr.Zero);
        keybd_event(win, 0, 2, UIntPtr.Zero);
    }

    // Native Show Desktop command, not hover Peek and not held synthetic keys.
    internal static void ToggleNativeDesktop()
    {
        if(MotionDesk.Appearance.AppearanceService.IsolatedRun||RuntimeSessionPolicy.IsTerminating||
            SafeModeService.IsSafeMode||WindowsUpdateGuard.RuntimeHold||WindowsUpdateGuard.RequiresReview||
            AppActivity.Snapshot.Locked||AppActivity.Snapshot.Remote)
            throw new InvalidOperationException("Desktop command unavailable in this session.");
        var type=Type.GetTypeFromProgID("Shell.Application")??throw new NotSupportedException("Windows shell automation unavailable.");
        object? shell=null;
        try
        {
            shell=Activator.CreateInstance(type)??throw new InvalidOperationException("Windows shell unavailable.");
            type.InvokeMember("ToggleDesktop",System.Reflection.BindingFlags.InvokeMethod,null,shell,null);
        }
        finally{if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);}
    }

    // These are explicit Windows 11 shell requests, not a notification reader,
    // a keyboard hook or a claim that the destination actually opened.
    internal static bool OpenSystemTray() => RequestNativePanel(0x42);
    internal static bool OpenNotifications() => RequestNativePanel(0x4E);
    internal static bool OpenQuickSettings() => RequestNativePanel(0x41);

    internal static bool NativePanelAllowed(bool supported, bool isolated, bool terminating,
        bool safe, bool held, bool locked, bool remote, bool modifiersDown) =>
        supported && !isolated && !terminating && !safe && !held && !locked && !remote && !modifiersDown;

    internal static bool IsNativePanelKey(byte key) => key is 0x42 or 0x4E or 0x41;

    internal static (ushort Key,bool Up)[] PanelChord(byte key) =>
        IsNativePanelKey(key) ? [(0x5B,false),(key,false),(key,true),(0x5B,true)] : [];

    // After partial insertion only release keys from the accepted prefix.
    // Do not retry the shortcut: its side effects are unknown.
    internal static (ushort Key,bool Up)[] ReleasePanelPrefix(byte key,uint accepted)
    {
        if (!IsNativePanelKey(key)) return [];
        return accepted switch { 1=>[(0x5B,true)], 2=>[(key,true),(0x5B,true)], 3=>[(0x5B,true)], _=>[] };
    }

    private static bool RequestNativePanel(byte key)
    {
        if (!IsNativePanelKey(key)) return false;
        try
        {
            var activity=AppActivity.Snapshot;
            bool held=new[]{0x10,0x11,0x12,0x5B,0x5C,(int)key}.Any(v=>GetAsyncKeyState(v)<0);
            if(!NativePanelAllowed(WindowsPlatformCapabilities.IsSupportedHost,
                MotionDesk.Appearance.AppearanceService.IsolatedRun,RuntimeSessionPolicy.IsTerminating,
                SafeModeService.IsSafeMode,WindowsUpdateGuard.RequiresReview||WindowsUpdateGuard.RuntimeHold,
                activity.Locked,activity.Remote||System.Windows.Forms.SystemInformation.TerminalServerSession,held))return false;
            WindowsUpdateGuard.RequireNativeWrite();
            // The input state may have changed during compatibility evaluation.
            activity=AppActivity.Snapshot;
            if(RuntimeSessionPolicy.IsTerminating||activity.Locked||activity.Remote||
                new[]{0x10,0x11,0x12,0x5B,0x5C,(int)key}.Any(v=>GetAsyncKeyState(v)<0))return false;
            var input=ToNativeInput(PanelChord(key));
            uint sent=SendInput((uint)input.Length,input,Marshal.SizeOf<PanelInput>());
            if(sent==(uint)input.Length)return true;
            var release=ToNativeInput(ReleasePanelPrefix(key,sent));
            if(release.Length>0) _=SendInput((uint)release.Length,release,Marshal.SizeOf<PanelInput>());
            return false;
        }
        catch(Exception ex){RotatingLogger.Write("Native shell request: "+ex.GetType().Name);return false;}
    }

    private static PanelInput[] ToNativeInput((ushort Key,bool Up)[] chord) =>
        chord.Select(k=>new PanelInput{Type=1,Data=new PanelInputUnion{Keyboard=new PanelKeyboard
        {Key=k.Key,Flags=k.Up?2u:0u}}}).ToArray();

    [StructLayout(LayoutKind.Sequential)]
    private struct PanelInput { public uint Type; public PanelInputUnion Data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct PanelInputUnion
    {
        [FieldOffset(0)] public PanelKeyboard Keyboard;
        // INPUT is a union; include MOUSEINPUT to preserve the native size.
        [FieldOffset(0)] public PanelMouse Mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct PanelKeyboard { public ushort Key, Scan; public uint Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PanelMouse { public int X,Y; public uint Data,Flags,Time; public UIntPtr Extra; }
    [DllImport("user32.dll",SetLastError=true)]
    private static extern uint SendInput(uint count,[In] PanelInput[] inputs,int size);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    internal static void CreateDesktop() { CancelSwitch(); DesktopKey(0x44); }
    internal static void CloseDesktop() { CancelSwitch(); DesktopKey(0x73); }
    internal static void Switch(bool next) { CancelSwitch(); DesktopKey(next ? (byte)0x27 : (byte)0x25); }

    internal static void CancelSwitch()
    {
        var timer = _switchTimer;
        _switchTimer = null;
        timer?.Stop();
        timer?.Dispose();
        ReleaseManagerIfIdle();
    }

    internal static void SwitchTo(Guid target)
    {
        if (target == Guid.Empty || RuntimeSessionPolicy.IsTerminating || SafeModeService.IsSafeMode) return;
        CancelSwitch();
        var timer = _switchTimer = new System.Windows.Forms.Timer { Interval = 340 };
        int attempts = 0;
        Guid previous = Guid.Empty;
        long requestedAt = 0;
        void Step()
        {
            if (!ReferenceEquals(_switchTimer, timer)) return;
            if (RuntimeSessionPolicy.IsTerminating || SafeModeService.IsSafeMode)
            {
                CancelSwitch(); return;
            }
            try
            {
            var ordered = DesktopIds();
            var current = CurrentDesktop();
            int index = Array.IndexOf(ordered, current), destination = Array.IndexOf(ordered, target);
            bool awaitingSwitch = previous == current && Environment.TickCount64 - requestedAt < 1500;
            if (index >= 0 && destination >= 0 && index != destination && awaitingSwitch) return;
            if (index < 0 || destination < 0 || index == destination || previous == current || attempts++ >= ordered.Length)
            {
                CancelSwitch();
                return;
            }
            previous = current;
            requestedAt = Environment.TickCount64;
            DesktopKey(destination > index ? (byte)0x27 : (byte)0x25);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or InvalidOperationException)
            {
                if (ReferenceEquals(_switchTimer, timer)) CancelSwitch();
                RotatingLogger.Write("Workspace switch stopped: " + ex.GetType().Name);
            }
        }
        timer.Tick += (_, _) => Step();
        timer.Start();
        Step();
    }

    private static void Tick()
    {
        try
        {
            var desktops = DesktopIds();
            bool topologyChanged = !desktops.SequenceEqual(_knownDesktops);
            var id = CurrentDesktop();
            if (id != _observed) { _observed = id; topologyChanged = true; }
            if (AutomaticAllowed && id != Guid.Empty && id != _applied)
            {
                var previous = _applied;
                _applied = id;
                try
                {
                    if (_state.Wallpapers.TryGetValue(id, out var wallpaper)) ApplyWallpaper(wallpaper);
                    else if (_state.Wallpapers.Count > 0 && _state.Fallback is { } fallback && (previous == Guid.Empty || _state.Wallpapers.ContainsKey(previous)))
                        ApplyWallpaper(fallback);
                }
                catch
                {
                    // Allow the next tick to retry if the wallpaper settings could not be written.
                    _applied = previous;
                    throw;
                }
                topologyChanged = true;
            }
            if (!topologyChanged) return;
            _knownDesktops = desktops;
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or COMException)
        { RotatingLogger.Write("Workspaces: " + ex.Message); }
    }

    private static void ApplyWallpaper(string serialized)
    {
        if (JsonSerializer.Deserialize<WallpaperSettings>(serialized) is not { } snapshot) return;
        var current = WallpaperSettings.Load();
        current.Mode = WallpaperSettings.NormalizeMode(snapshot.Mode);
        current.PageSource = snapshot.PageSource;
        current.ImagePath = snapshot.ImagePath;
        current.ImageFit = snapshot.ImageFit;
        current.AthensPhase = snapshot.AthensPhase;
        current.WeatherLandmarkId = snapshot.WeatherLandmarkId;
        current.WeatherLandmarks = snapshot.WeatherLandmarks;
        current.WeatherSimulation = snapshot.WeatherSimulation;
        current.TimeSimulation = snapshot.TimeSimulation;
        current.WindSimulation = snapshot.WindSimulation;
        current.WaveStyle = snapshot.WaveStyle;
        current.PaletteName = snapshot.PaletteName;
        if (current.Mode == "Video" && snapshot.CurrentPlaylistFile() is { } video)
        {
            current.AddVideoFiles([video]);
            int index = current.VideoPaths.FindIndex(path => string.Equals(path, video, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) current.CurrentVideoIndex = index;
        }
        current.Save();
        WallpaperHostEngine.Instance.RefreshAll();
    }

    private static void Persist()
    {
        Directory.CreateDirectory(AppPaths.AppDataFolder);
        AtomicFile.WriteAllText(Store, JsonSerializer.Serialize(_state));
    }

    private static void DesktopKey(byte key, bool ctrl = true)
    {
        const byte win = 0x5B, control = 0x11;
        keybd_event(win, 0, 0, UIntPtr.Zero);
        if (ctrl) keybd_event(control, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 2, UIntPtr.Zero);
        if (ctrl) keybd_event(control, 0, 2, UIntPtr.Zero);
        keybd_event(win, 0, 2, UIntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    [ComImport, Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr window, [MarshalAs(UnmanagedType.Bool)] out bool current);
        [PreserveSig] int GetWindowDesktopId(IntPtr window, out Guid id);
        [PreserveSig] int MoveWindowToDesktop(IntPtr window, in Guid id);
    }
}
