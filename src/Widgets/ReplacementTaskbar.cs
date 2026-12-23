using System.Runtime.InteropServices;
using System.Text;
using MotionDesk.Services;
using MotionDesk.UI;

namespace MotionDesk.Widgets;

internal sealed class ReplacementTaskbar : Form
{
    private static readonly Dictionary<string, ReplacementTaskbar> Bars = new(StringComparer.OrdinalIgnoreCase);
    private static System.Windows.Forms.Timer? _timer;
    internal static bool ActivityDemand => _timer != null;
    // Read-only observation of the existing owner for the disposable VM test.
    internal static Form[] OverlayWindowsForTest() => Bars.Values.Cast<Form>().ToArray();
    internal static (IntPtr Handle, uint Pid) ShellIdentityForTest => _shellIdentity;
    private static HotkeyManager? _shortcut;
    private static long _windowsTrayUntil;
    private static (IntPtr Handle, uint Pid) _shellIdentity;
    private static long _compatibilityAt;
    private static IReadOnlyList<WinApi.AppWindow> _windows = Array.Empty<WinApi.AppWindow>();
    private static IReadOnlyList<MonitorTopologyService.Display> _displayIdentities = Array.Empty<MonitorTopologyService.Display>();
    private static long _identityAt;
    private static string _displaySignature = "";
    private readonly FlowLayoutPanel _apps = new() { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true };
    private readonly Panel _root = new() { Dock = DockStyle.Fill };
    private readonly Button _start = new();
    private readonly string _displayId;
    private string _startArtStyle = OpsisStartButtonArt.DefaultStyle;
    private readonly System.Drawing.Icon? _opsisIcon = LoadOpsisIcon();

    private static System.Drawing.Icon? LoadOpsisIcon()
    {
        try { return System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
        catch { return null; }
    }

    internal static void RefreshStartButtonArt()
    {
        foreach (var bar in Bars.Values)
        {
            bar._content = null;
            bar._start.Invalidate();
        }
        if (_timer != null) RefreshBars();
    }
    private readonly Button _taskView = new();
    private readonly Button _clock = new();
    private readonly Button _tray = new();
    private readonly ToolTip _appTips=new(){ShowAlways=true};
    private readonly Button _sound=new(), _network=new(), _notices=new(), _battery=new();
    private HistoricalTrayStatus.Snapshot _trayStatus=HistoricalTrayStatus.Snapshot.Unknown;
    private long _trayReadAt;
    private bool _trayRoom;
    private int _detachedAppExtent;
    private int _detachedCrossExtent;
    private string _textEra = "Opsis";
    private EraTaskbarArt.Palette? HistoricalPalette => EraTaskbarArt.For(_textEra);
    private readonly Button _desktop=new(){Text="▏",TabStop=true,Visible=false,AccessibleName="Show desktop / Εμφάνιση επιφάνειας εργασίας"};
    private bool _desktopRequested;
    private readonly ToolStripMenuItem _desktopOverflow = new() { Name = "float-show-desktop-overflow", Available = false };
    private string? _content;
    private bool _vertical;
    private OpsisTaskbarDesigner.Profile _visual = OpsisTaskbarDesigner.Default;
    private readonly System.Windows.Forms.Timer _pulse = new() { Interval = 300 };
    private Button? _activeItem;
    private IntPtr _activeHandle;
    private bool _pulseBright;
    private Button? _hoverItem;
    private long _hoverSince;
    private uint _hoverPid, _hoverThread;
    private bool _hoverOpened;
    internal static int CenterOffset(int available, int occupied) => Math.Max(0,(available-Math.Max(0,occupied))/2);

    // Allocate the actual detached bar, not its saved profile. Optional chrome
    // must not consume the entire app viewport. Requests are in priority order;
    // a zero extent means the corresponding control was not requested.
    internal static (int Start,int Apps,bool[] Optional) FitDetachedChrome(int extent,int requestedStart,int desiredApps,int[] requested)
    {
        extent=Math.Max(0,extent);
        int startMinimum=Math.Min(24,extent);
        int apps=Math.Clamp(desiredApps,0,extent-startMinimum);
        int start=Math.Clamp(requestedStart,startMinimum,extent-apps);
        int remaining=extent-apps-start;
        var keep=new bool[requested.Length];
        for(int i=0;i<requested.Length;i++)
        {
            if(requested[i]<=0||requested[i]>remaining)continue;
            keep[i]=true;
            remaining-=requested[i];
        }
        return (start,apps+remaining,keep);
    }
    private void ClearHover()
    {
        TaskbarWindowPreview.CloseHoverFor(Bounds);
        _hoverItem=null; _hoverOpened=false; _hoverSince=0;
    }
    private void UpdateHover()
    {
        if (!_visual.HoverPreview || _visual.ThumbnailStyle=="Off" || !Visible ||
            WindowsUpdateGuard.RuntimeHold || SafeModeService.IsSafeMode)
        { ClearHover(); return; }
        if (_hoverItem is not { IsDisposed:false, Visible:true } item ||
            !item.RectangleToScreen(item.ClientRectangle).Contains(Cursor.Position))
        {
            // Reset the dwell when the pointer leaves the item. The preview owner
            // independently keeps an already-open preview alive over its own bounds.
            _hoverItem = null; _hoverOpened = false; _hoverSince = 0;
            return;
        }
        if (_hoverOpened || Environment.TickCount64-_hoverSince<450 ||
            Control.MouseButtons!=MouseButtons.None || item.ContextMenuStrip?.Visible==true) return;
        _hoverOpened=true;
        var anchor=item.RectangleToScreen(item.ClientRectangle);
        if(item.Tag is HistoricalTaskGroups.Target[] members)
            TaskbarWindowPreview.OpenGroup(members,anchor,_visual.ThumbnailStyle,_textEra,hover:true);
        else if(item.Tag is IntPtr hwnd)
            TaskbarWindowPreview.Open(hwnd,item.AccessibleName??item.Text,anchor,_visual.ThumbnailStyle,
                hover:true,expectedPid:_hoverPid,expectedThread:_hoverThread,era:_textEra);
    }
    private bool SignatureLook => HistoricalPalette==null && AppSettings.Peek().ThemeMode == "SignatureGlass" && !SystemInformation.HighContrast;
    private bool CanPulse => HistoricalPalette==null && !IsDisposed && !Disposing && _visual.ActiveButtonAnimation && Visible &&
        _activeItem is { IsDisposed: false } && Opsis.UI.OpsisMotion.Enabled &&
        !SystemInformation.HighContrast && !AppActivity.IsPausedFor(Screen.FromControl(this));

    private void SyncPulse()
    {
        if (IsDisposed || Disposing) return;
        bool animate = CanPulse;
        _pulse.Interval = Math.Max(1, _visual.AnimationIntervalMs);
        _pulse.Enabled = animate;
        if (!animate && _activeItem is { IsDisposed: false } item)
        {
            _pulseBright = false;
            StyleButton(item,true);
        }
    }

    internal static bool AllowsReplacement(bool saved, bool permitted, bool review, bool held) => saved && permitted && !review && !held;
    private static bool Admission => AllowsReplacement(AppSettings.Peek().ReplaceWindowsTaskbar,
        RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.ReplacementTaskbar), WindowsUpdateGuard.RequiresReview, WindowsUpdateGuard.RuntimeHold) &&
        ShellAuthorityManager.JournalAllowsOverlay();

    internal static string StartShortcutStatus { get; private set; } = "Inactive";
    internal static string ChooseStartShortcut(bool primary, bool alternate, bool tertiary = false) =>
        primary ? "Ctrl+Esc" : alternate ? "Ctrl+Alt+Shift+Esc" : tertiary ? "Ctrl+Alt+Shift+Space" : "Unavailable";

    // The existing overlay is the only Opsis Start owner. Explicit invocation
    // follows the same admission policy and always retains native Start fallback.
    internal static bool OpenStartForScreen(Screen screen)
    {
        if (!Admission || !ShellAuthorityManager.CompatibilityAllowsOverlay())
        {
            Stop(); VirtualWorkspaces.OpenNativeStart(); return false;
        }
        if (Bars.TryGetValue(screen.DeviceName, out var bar) && bar.Visible)
            return bar.OpenOwnedStart();
        DesktopLauncher.CloseStart(); VirtualWorkspaces.OpenNativeStart(); return false;
    }

    internal static void RefreshSettings()
    {
        if (!Admission) { Stop(); return; }
        if (!ShellAuthorityManager.CompatibilityAllowsOverlay()) { Stop(); return; }
        _compatibilityAt = Environment.TickCount64;
        if (_timer == null)
        {
            _timer = new System.Windows.Forms.Timer { Interval = 950 };
            _timer.Tick += (_, _) => RefreshBars();
            _timer.Start();
            AppActivity.RequestRefresh();
            ThemeManager.Changed += RefreshBars;
            VirtualWorkspaces.Changed += MoveToActiveWorkspace;
            _shortcut = new HotkeyManager();
            void InvokeStart() => OpenStartForScreen(Screen.FromPoint(Cursor.Position));
            // Report the shortcut actually registered, never a theoretical binding.
            bool primary = _shortcut.RegisterStartShortcut(Keys.Escape, false, InvokeStart);
            bool alternate = !primary && _shortcut.RegisterStartShortcut(Keys.Escape, true, InvokeStart);
            bool tertiary = !primary && !alternate && _shortcut.RegisterStartShortcut(Keys.Space, true, InvokeStart);
            StartShortcutStatus = ChooseStartShortcut(primary, alternate, tertiary);
        }
        RefreshBars();
    }

    internal static void Stop()
    {
        StartShortcutStatus = "Inactive";
        DesktopLauncher.CloseStart();
        TaskbarWindowPreview.CloseCurrent();
        OpsisVolumeFlyout.CloseCurrent();
        if (_timer == null) return;
        _timer.Dispose();
        _timer = null;
        _shortcut?.Dispose();
        _shortcut = null;
        ThemeManager.Changed -= RefreshBars;
        VirtualWorkspaces.Changed -= MoveToActiveWorkspace;
        foreach (var bar in Bars.Values) bar.Dispose();
        Bars.Clear();
        _windows = [];
        TaskWindowSnapshot.ClearIfIdle();
        HistoricalTaskGroups.Invalidate();
        _displayIdentities = Array.Empty<MonitorTopologyService.Display>();
        _displaySignature = ""; _identityAt = 0; _windowsTrayUntil = 0;
        _shellIdentity = default; _compatibilityAt = 0;
        AppActivity.RequestRefresh();
    }

    private static void MoveToActiveWorkspace()
    {
        DesktopLauncher.CloseStart();
        foreach (var bar in Bars.Values) bar.Dispose();
        Bars.Clear();
        RefreshBars();
    }

    internal static void YieldToDeskStrip(Rectangle reservation)
    {
        if (_timer == null || reservation.IsEmpty) return;
        foreach (var bar in Bars.Values)
        {
            if (!bar.Visible || !bar.Bounds.IntersectsWith(reservation)) continue;
            bar.Hide();
            DesktopLauncher.CloseStartForDisplay(bar._displayId);
            TaskbarWindowPreview.CloseCurrent();
            OpsisVolumeFlyout.CloseCurrent();
        }
    }

    private static void RefreshBars()
    {
        if (!Admission) { Stop(); return; }
        if (_timer == null) return; // a stale queued callback cannot create another owner
        var identity = ReadNativeShellIdentity();
        if (ShellAuthorityManager.ObserveGeneration(ref _shellIdentity, identity, () =>
        {
            // Discard all previous shell-bound windows and previews, never reuse
            // HWND state across Explorer generations.
            DesktopLauncher.CloseStart();
            TaskbarWindowPreview.CloseCurrent();
            OpsisVolumeFlyout.CloseCurrent();
            foreach (var old in Bars.Values) old.Dispose();
            Bars.Clear();
            _windows = []; _displaySignature = ""; _identityAt = 0; _windowsTrayUntil = 0;
            TaskWindowSnapshot.Invalidate();
        }))
        {
            if (identity.Handle != IntPtr.Zero)
            {
                if (!WindowsUpdateGuard.CanStartNativeMutation() ||
                    !ShellAuthorityManager.CompatibilityAllowsOverlay()) { Stop(); return; }
                _compatibilityAt = Environment.TickCount64;
            }
        }
        // Native shell unavailable: keep only the existing low-rate timer,
        // with no overlay. Never launch, kill or patch Explorer ourselves.
        if (identity.Handle == IntPtr.Zero) return;
        if (Environment.TickCount64 - _compatibilityAt >= 45000)
        {
            _compatibilityAt = Environment.TickCount64;
            if (!ShellAuthorityManager.CompatibilityAllowsOverlay()) { Stop(); return; }
        }
        TaskbarWindowPreview.ValidateCurrent();
        TaskbarWindowPreview.CloseHoverOutside(Cursor.Position);
        if (Environment.TickCount64 < _windowsTrayUntil) return;
        var screens = Screen.AllScreens.ToDictionary(screen => screen.DeviceName, StringComparer.OrdinalIgnoreCase);
        foreach (var stale in Bars.Keys.Where(id => !screens.ContainsKey(id)).ToArray())
        {
            ReleaseBar(stale);
        }
        // Retain the immutable snapshot reference; do not copy it on every tick.
        _windows = TaskWindowSnapshot.ReadOrRequest();
        var shellBounds = NativeTaskbars(identity.Pid);
        if (shellBounds.Length == 0) { foreach (var id in Bars.Keys.ToArray()) ReleaseBar(id); return; }
        var active = WinApi.GetForegroundWindow();
        var pins = DeskStripHostEngine.Instance.GetPinnedApps();
        OpsisTaskbarDesigner.Profile profile;
        try { profile = OpsisTaskbarDesigner.Read(); }
        catch (Exception e) { RotatingLogger.Write("Taskbar visual profile: " + e.Message); profile = OpsisTaskbarDesigner.Default; }
        IReadOnlyDictionary<string, OpsisTaskbarDesigner.Profile> overrides;
        try { overrides = OpsisTaskbarDesigner.ReadMonitorProfiles(); }
        catch (Exception e) { RotatingLogger.Write("Monitor profile: " + e.Message); overrides = new Dictionary<string, OpsisTaskbarDesigner.Profile>(); }
        if (overrides.Count > 0)
        {
            var signature = string.Join("|", screens.OrderBy(x => x.Key).Select(x => x.Key + ":" + x.Value.Bounds));
            if (signature != _displaySignature || Environment.TickCount64 - _identityAt >= 15000)
            {
                _displayIdentities = MonitorTopologyService.Current();
                _displaySignature = signature; _identityAt = Environment.TickCount64;
            }
        }
        var dockReservations = DeskStripHostEngine.TaskbarReservations();
        foreach (var (id, screen) in screens)
        {
            var effective = profile;
            if (overrides.Count > 0)
            {
                var display = _displayIdentities.FirstOrDefault(x => x.DeviceName == id);
                if (display != null && overrides.TryGetValue(OpsisTaskbarDesigner.MonitorKey(display, _displayIdentities), out var local))
                    effective = local;
            }
            // A suppressed monitor must not instantiate a native overlay or retain its controls.
            var native = shellBounds.FirstOrDefault(bounds => Screen.FromRectangle(bounds).DeviceName == id);
            if (native.IsEmpty && !screen.Primary && !OpsisTaskbarDesigner.IsDetached(effective))
            { ReleaseBar(id); continue; }
            var localWindows = _windows.Where(window => Screen.FromHandle(window.Handle).DeviceName == id).ToArray();
            var bounds = OpsisTaskbarDesigner.CalculateBounds(effective, screen.Bounds, screen.WorkingArea, native,
                Math.Min(14, pins.Count) + localWindows.Length);
            bounds = ShellAuthorityManager.ResolveOverlay(effective, bounds, screen.WorkingArea, dockReservations);
            if (bounds.Width < 24 || bounds.Height < 24) { ReleaseBar(id); continue; }
            if (AppActivity.IsFullscreenOn(screen))
            { ReleaseBar(id); TaskbarWindowPreview.CloseCurrent(); OpsisVolumeFlyout.CloseCurrent(); continue; }
            if (!Bars.TryGetValue(id, out var bar)) Bars[id] = bar = new ReplacementTaskbar(id);
            if (bar.Bounds != bounds) bar.Bounds = bounds;
            if (!bar.Visible) bar.Show();
            bar.ApplyState(pins, localWindows, active, effective);
            DesktopLauncher.ReconcileStartAnchor(id, bounds, screen.WorkingArea);
            bar.UpdateHover();
            // Keep the overlay above Explorer without raising it over an open Start panel or another app.
            var visited = new HashSet<IntPtr>();
            for (IntPtr preceding = GetWindow(bar.Handle, 3); preceding != IntPtr.Zero && visited.Count < 1024 && visited.Add(preceding); preceding = GetWindow(preceding, 3))
            {
                if (!IsTray(preceding) || !GetWindowRect(preceding, out var rect) ||
                    !bounds.IntersectsWith(Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom))) continue;
                SetWindowPos(bar.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013);
                break;
            }
        }
    }

    private static void ReleaseBar(string id)
    {
        if (Bars.Remove(id, out var bar))
        {
            DesktopLauncher.CloseStartForDisplay(id);
            bar.Dispose();
        }
    }

    internal static bool StartOwnerIsCurrent(bool admitted, bool compatible, bool visible, bool fullscreen,
        (IntPtr Handle, uint Pid) owner, (IntPtr Handle, uint Pid) actual) =>
        admitted && compatible && visible && !fullscreen && owner.Handle != IntPtr.Zero && owner.Pid != 0 && owner == actual;

    private bool OpenOwnedStart()
    {
        var screen = Screen.AllScreens.FirstOrDefault(x => DesktopLauncher.SameStartDisplay(_displayId, x.DeviceName));
        var actual = ReadNativeShellIdentity();
        if (screen == null || !StartOwnerIsCurrent(Admission && WindowsUpdateGuard.CanStartNativeMutation(),
            ShellAuthorityManager.CompatibilityAllowsOverlay(), Visible && !IsDisposed && !Disposing &&
            Bars.TryGetValue(_displayId, out var owner) && ReferenceEquals(owner, this),
            AppActivity.IsFullscreenOn(screen), _shellIdentity, actual))
        { DesktopLauncher.CloseStart(); VirtualWorkspaces.OpenNativeStart(); return false; }
        try { DesktopLauncher.OpenStart(Bounds, screen); return true; }
        catch (Exception ex)
        {
            RotatingLogger.Write("Opsis Start failed: " + ex.GetType().Name);
            DesktopLauncher.CloseStart();
            VirtualWorkspaces.OpenNativeStart();
            return false;
        }
    }

    private ReplacementTaskbar(string displayId)
    {
        _displayId = displayId;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        _start.Text = "";
        _start.Paint += (_, e) => OpsisStartButtonArt.PaintButton(_start, e, _startArtStyle, _opsisIcon);
        _start.MouseEnter += (_, _) => _start.Invalidate();
        _start.MouseLeave += (_, _) => _start.Invalidate();
        _start.MouseDown += (_, _) => _start.Invalidate();
        _start.MouseUp += (_, _) => _start.Invalidate();
        _start.GotFocus += (_, _) => _start.Invalidate();
        _start.LostFocus += (_, _) => _start.Invalidate();
        _start.AccessibleName = MainWindow.StudioText("Start", "Έναρξη");
        _start.Click += (_, _) => OpenOwnedStart();
        _taskView.Text = "▣";
        _taskView.AccessibleName = MainWindow.StudioText("Task View", "Προβολή εργασιών");
        _taskView.Click += (_, _) => VirtualWorkspaces.OpenTaskView();
        _clock.AccessibleName = MainWindow.StudioText("Clock and calendar", "Ρολόι και ημερολόγιο");
        _clock.Click += (_, _) =>
        {
            if(HistoricalPalette==null){TrayApplicationContext.OpenPage?.Invoke("Widgets");return;}
            if(!Admission||SafeModeService.IsSafeMode)return;
            if(EraTaskbarArt.UnifiedQuickSettings(_textEra))RunGesture("Notifications");
            else OpenSettings("ms-settings:dateandtime");
        };
        _tray.AccessibleName=MainWindow.StudioText("Open Windows notification area","Περιοχή ειδοποιήσεων Windows");
        _tray.Click+=(_,_)=>OpenNativeTray();
        _tray.Text="⌃";
        _sound.AccessibleName=MainWindow.StudioText("Sound settings","Ρυθμίσεις ήχου");
        _network.AccessibleName=MainWindow.StudioText("Network settings","Ρυθμίσεις δικτύου");
        _notices.AccessibleName=MainWindow.StudioText("Notifications","Ειδοποιήσεις");
        _sound.Click+=(_,_)=>OpenTrayAction("sound");
        _network.Click+=(_,_)=>OpenTrayAction("network");
        _notices.Click+=(_,_)=>RunGesture("Notifications");
        _battery.AccessibleName=MainWindow.StudioText("Power and battery","Ενέργεια και μπαταρία");
        _battery.Click+=(_,_)=>OpenTrayAction("battery");
        _battery.Paint+=(_,e)=>{
            if(_textEra=="Opsis"&&!SystemInformation.HighContrast)
                SpectrumCommandArt.DrawStatus(e.Graphics,_battery.ClientRectangle,"battery",SpectrumShellStyle.Current,battery:_trayStatus.BatteryPercent,charging:_trayStatus.Charging);
            else EraTaskbarArt.DrawBattery(e.Graphics,_battery.ClientRectangle,_textEra,_battery.ForeColor,_trayStatus.BatteryPercent,_trayStatus.Charging,SystemInformation.HighContrast);
        };
 
        foreach(var (button,role) in new[]{(_sound,"sound"),(_network,"network"),(_notices,"notifications")})
        {
            _appTips.SetToolTip(button,button.AccessibleName);
            button.Paint+=(_,e)=>{
                if(_textEra=="Opsis"&&!SystemInformation.HighContrast)
                    SpectrumCommandArt.DrawStatus(e.Graphics,button.ClientRectangle,role,SpectrumShellStyle.Current,_trayStatus.VolumePercent,_trayStatus.Muted,_trayStatus.Link,_trayStatus.NetworkAvailable);
                else
                {
                    EraTaskbarArt.DrawTraySymbol(e.Graphics,button.ClientRectangle,_textEra,role,button.ForeColor,SystemInformation.HighContrast,
                        _trayStatus.VolumePercent,_trayStatus.Muted,_trayStatus.Link);
                    if(role=="network"&&_trayStatus.NetworkAvailable==false)EraTaskbarArt.DrawUnavailable(e.Graphics,button.ClientRectangle,button.ForeColor);
                }
            };
        }
        _desktop.Click+=(_,_)=>ToggleOwnedDesktop();
        var menu = new ContextMenuStrip();
        menu.Items.Add(MainWindow.StudioText("DeskStrip settings", "Ρυθμίσεις DeskStrip"), null, (_, _) => TrayApplicationContext.OpenPage?.Invoke("DeskStrip"));
        menu.Items.Add(MainWindow.StudioText("Open Windows notification area", "Περιοχή ειδοποιήσεων Windows"), null, (_, _) =>
        {
            OpenNativeTray();
        });
        menu.Items.Add("Windows Notification Center / Ειδοποιήσεις", null, (_, _) => RunGesture("Notifications"));
        menu.Items.Add("Windows Quick Settings / Γρήγορες ρυθμίσεις", null, (_, _) => RunGesture("Quick settings"));
        menu.Items.Add("Opsis Quick Settings / Γρήγορες ρυθμίσεις Opsis", null, (_, _) => RunGesture("Opsis Quick settings"));
        menu.Items.Add("Volume / Ένταση", null, (_, _) => RunGesture("Volume"));
        menu.Items.Add(MainWindow.StudioText("Task view", "Προβολή εργασιών"), null, (_, _) => RunGesture("Task view"));
        _desktopOverflow.Text = MainWindow.StudioText("Show desktop", "Εμφάνιση επιφάνειας εργασίας");
        _desktopOverflow.Click += (_,_)=>ToggleOwnedDesktop();
        menu.Items.Add(_desktopOverflow);
        menu.Items.Add(MainWindow.StudioText("Date and time settings", "Ρυθμίσεις ημερομηνίας και ώρας"), null, (_, _) => OpenSettings("ms-settings:dateandtime"));
        menu.Items.Add("OPSIS Widgets / Μικροεφαρμογές",null,(_,_)=>TrayApplicationContext.OpenPage?.Invoke("Widgets"));
        menu.Items.Add("Windows taskbar and tray settings / Ρυθμίσεις γραμμής εργασιών", null, (_, _) => OpenSettings("ms-settings:taskbar"));
        menu.Items.Add("Notification settings", null, (_, _) => OpenSettings("ms-settings:notifications"));
        menu.Items.Add("Sound settings", null, (_, _) => OpenSettings("ms-settings:sound"));
        menu.Items.Add(MainWindow.StudioText("Open Windows Start", "Έναρξη Windows"), null, (_, _) =>
        { DesktopLauncher.CloseStart(); VirtualWorkspaces.OpenNativeStart(); });
        menu.Items.Add(MainWindow.StudioText("Restore Windows taskbar", "Επαναφορά γραμμής εργασιών Windows"), null, (_, _) =>
        {
            BeginInvoke(() =>
            {
                try { ShellAuthorityManager.SetReplacementPreference(false); }
                catch (Exception ex) { RotatingLogger.WriteException("Windows taskbar restore failed", ex); MessageBox.Show(ex.Message, "Opsis"); }
            });
        });
        ContextMenuStrip = menu;
        foreach (var surface in new Control[] { _root, _apps })
        {
            surface.MouseUp += (_, e) => { if (e.Button == MouseButtons.Middle) RunGesture(_visual.EmptyMiddleClick); };
            surface.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) RunGesture(_visual.EmptyDoubleClick); };
        }
        Disposed += (_, _) => { ClearHover(); _pulse.Stop(); _pulse.Dispose(); menu.Dispose(); _appTips.Dispose(); _opsisIcon?.Dispose(); };
        _pulse.Tick += (_, _) =>
        {
            if (!CanPulse || _activeItem is not { IsDisposed: false } active) { SyncPulse(); return; }
            _pulseBright = !_pulseBright;
            active.FlatAppearance.BorderSize = _pulseBright ? 2 : 1;
            active.FlatAppearance.BorderColor = _pulseBright
                ? (_textEra=="Opsis"?SpectrumShellStyle.Current.Cyan:UiTheme.AccentCyan) : (_textEra=="Opsis"?SpectrumShellStyle.Current.Edge:UiTheme.TextSecondary);
        };
        VisibleChanged += (_, _) =>
        {
            if (!Visible) { ClearHover(); DesktopLauncher.CloseStartForDisplay(_displayId); }
            SyncPulse();
        };
        _root.Controls.AddRange([_apps, _tray, _sound, _network, _notices, _battery, _clock, _desktop, _taskView, _start]);
        Controls.Add(_root);
    }

    private void ToggleOwnedDesktop()
    {
        try
        {
            if(!Admission||!Visible||!_desktopRequested||SafeModeService.IsSafeMode||
                WindowsUpdateGuard.RequiresReview||WindowsUpdateGuard.RuntimeHold)return;
            DesktopLauncher.CloseStart();
            TaskbarWindowPreview.CloseCurrent();
            VirtualWorkspaces.ToggleNativeDesktop();
        }
        catch(Exception ex){RotatingLogger.Write("Desktop toggle: "+ex.Message);}
    }

    private static void OpenNativeTray()
    {
        if (!Admission || SafeModeService.IsSafeMode) return;
        _windowsTrayUntil=Environment.TickCount64+10000;
        DesktopLauncher.CloseStart();
        foreach(var bar in Bars.Values) bar.Hide();
        if(!VirtualWorkspaces.OpenSystemTray())
        {
            _windowsTrayUntil=0;
            RefreshBars();
            RotatingLogger.Write("Windows notification area request not confirmed.");
        }
    }

    private static void OpenSettings(string uri)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (Exception ex) { RotatingLogger.Write("Shell settings: " + ex.Message); }
    }

    private void RunGesture(string action)
    {
        if (!OpsisTaskbarDesigner.ValidGesture(action) || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold || SafeModeService.IsSafeMode) return;
        switch (action)
        {
            case "Task view": VirtualWorkspaces.OpenTaskView(); break;
            case "DeskFlip": DeskFlipEngine.Show(); break;
            case "Notifications":
                if(!VirtualWorkspaces.OpenNotifications())RotatingLogger.Write("Windows notifications request not confirmed.");
                break;
            case "Quick settings":
                if(!VirtualWorkspaces.OpenQuickSettings())RotatingLogger.Write("Windows Quick Settings request not confirmed.");
                break;
            case "Opsis Quick settings": OpsisVolumeFlyout.Open(Bounds, "Large", quickSettings: true); break;
            case "Volume":
                if (_visual.VolumeStyle == "Windows")
                {
                    if(!VirtualWorkspaces.OpenQuickSettings())RotatingLogger.Write("Windows volume request not confirmed.");
                }
                else OpsisVolumeFlyout.Open(Bounds, _visual.VolumeStyle);
                break;
        }
    }

    private void OpenTrayAction(string role)
    {
        if(!Admission||SafeModeService.IsSafeMode||!Visible)return;
        if(_textEra=="Opsis"){RunGesture("Opsis Quick settings");return;}
        if(EraTaskbarArt.UnifiedQuickSettings(_textEra)){RunGesture("Quick settings");return;}
        switch(role)
        {
            case "sound":RunGesture("Volume");break;
            case "network":OpenSettings("ms-settings:network");break;
            case "battery":OpenSettings("ms-settings:powersleep");break;
        }
    }
    private void RefreshHistoricalTray(bool force=false)
    {
        if(HistoricalPalette==null&&_textEra!="Opsis"){_battery.Visible=false;return;}
        long now=Environment.TickCount64;
        if(!force&&_trayReadAt!=0&&now-_trayReadAt<5000)return;
        _trayReadAt=now;
        var next=HistoricalTrayStatus.Read();
        bool changed=next!=_trayStatus;
        _trayStatus=next;
        _battery.Visible=_trayRoom&&next.BatteryPercent.HasValue;
        string batteryText=next.BatteryPercent is int percent
            ? $"Battery / Μπαταρία: {percent}%"+(next.Charging?" · Charging / Φόρτιση":"")
            : "Battery unavailable / Μη διαθέσιμη μπαταρία";
        _battery.AccessibleName=batteryText;
        _appTips.SetToolTip(_battery,batteryText);
        _appTips.SetToolTip(_network,next.NetworkAvailable switch
        {
            true=>"Network interface available (Internet not verified) / Διαθέσιμη διεπαφή δικτύου",
            false=>"No active network interface / Χωρίς ενεργή διεπαφή δικτύου",
            _=>"Network status unavailable / Άγνωστη κατάσταση δικτύου"
        });
        string soundText=next.Muted==true?"Muted / Σίγαση":
            next.VolumePercent is int level?$"Volume / Ένταση: {level}%":"Audio status unavailable / Άγνωστη κατάσταση ήχου";
        string suffix=(_textEra=="Opsis"||EraTaskbarArt.UnifiedQuickSettings(_textEra))?" · Quick settings / Γρήγορες ρυθμίσεις":"";
        _sound.AccessibleName=soundText+suffix;
        _appTips.SetToolTip(_sound,soundText+suffix);
        if(next.NetworkAvailable==true)
        {
            string kind=next.Link switch{HistoricalTrayStatus.LinkKind.Wireless=>"Wi-Fi interface / Διεπαφή Wi-Fi",
                HistoricalTrayStatus.LinkKind.Wired=>"Ethernet interface / Διεπαφή Ethernet",
                HistoricalTrayStatus.LinkKind.Mixed=>"Multiple interfaces / Πολλαπλές διεπαφές",_=>"Network interface / Διεπαφή δικτύου"};
            _appTips.SetToolTip(_network,kind+" · Internet not verified"+suffix);
        }
        _network.AccessibleName=_appTips.GetToolTip(_network);
        _battery.AccessibleName=batteryText+suffix;
        _appTips.SetToolTip(_battery,batteryText+suffix);
        if(changed||force){_battery.Invalidate();_network.Invalidate();_sound.Invalidate();}
    }

    private void ApplyState(IReadOnlyList<string> pins, IEnumerable<WinApi.AppWindow> windows, IntPtr active, OpsisTaskbarDesigner.Profile profile)
    {
        bool vertical = Height > Width;
        var list = windows.Where(window => window.Handle != Handle).ToArray();
        // These are Opsis-owned visuals; native Windows taskbar remains unchanged.
        _visual = profile;
        // Color-key transparency creates real gaps between existing controls.
        // No second taskbar window, no continuous animation and no native HWND edits.
        var gapColor = Color.FromArgb(255, 0, 254);
        bool contrast = SystemInformation.HighContrast;
        bool segmented = _visual.Segmented && !contrast;
        TransparencyKey = segmented ? gapColor : Color.Empty;
        _desktopRequested=false;
        string textEra="Opsis";
        try
        {
            var start=StartStudioPreferences.Read();
            _desktopRequested=start.WindowsAeroDesktopButton;
            _startArtStyle=start.StartButtonStyle;
            textEra=start.CompanionMenuStyle;
            _visual=OpsisTaskbarDesigner.WithAeroThumbnailMode(profile,start.WindowsAeroThumbnailMode);
        }
        catch (Exception ex) { RotatingLogger.Write("Opsis Start design: " + ex.Message); _startArtStyle = OpsisStartButtonArt.DefaultStyle; }
        _textEra=textEra;
        var historical=HistoricalPalette;
        var targets=list.Select(window=>{
            var identity=TaskbarWindowPreview.Identity(window.Handle);
            return new HistoricalTaskGroups.Target(window.Handle,identity.Pid,identity.Thread,window.Title);
        }).ToArray();
        bool combine=HistoricalTaskGroups.Supports(textEra);
        var observed=combine?HistoricalTaskGroups.ReadOrRequest(targets):new Dictionary<HistoricalTaskGroups.Identity,string>();
        var groups=HistoricalTaskGroups.Arrange(targets,observed,combine);
        var background=contrast?SystemColors.Window:segmented?gapColor:historical?.Bar??(textEra=="Opsis"?SpectrumShellStyle.Current.Base:UiTheme.NavBackground);
        BackColor=_root.BackColor=_apps.BackColor=background;
        Opacity = !SignatureLook && !contrast && _visual.Style == "Glass" && !segmented ? _visual.OpacityPercent / 100.0 : 1.0;
        var shellFont=EraShellTypography.Body(textEra);
        if (!ReferenceEquals(Font,shellFont)) Font=shellFont;
        var clockText=EraTaskbarArt.ClockText(textEra,DateTime.Now,vertical);
        if (_clock.Text != clockText) _clock.Text = clockText;
        string key = $"{_startArtStyle}|{textEra}|{SignatureLook}|{contrast}|{DeviceDpi}|{vertical}|{Width}|{Height}|{OpsisTaskbarDesigner.IsDetached(_visual)}|{_visual.Segmented}|{_visual.ThumbnailStyle}|{_visual.HoverPreview}|{_visual.Style}|{_visual.Alignment}|{_visual.ButtonWidth}|{_visual.ButtonGap}|{_visual.ShowTaskView}|{_visual.ShowClock}|{_desktopRequested}|{_visual.ActiveButtonAnimation}|{_visual.AnimationIntervalMs}|{UiTheme.TextPrimary.ToArgb()}|{UiTheme.Surface.ToArgb()}|" +
            string.Join('|', pins) + "|" + string.Join("|",groups.Select(group=>(group.AppId??"")+":"+string.Join(",",group.Members.Select(window=>$"{window.Handle}:{window.Pid}:{window.Thread}:{window.Title}"))));
        if (_content == key)
        {
            RefreshHistoricalTray();
            UpdateActiveItem(active);
            SyncPulse();
            return;
        }
        // A live context menu owns its controls until WinForms closes it.
        // Leave the previous key so the next refresh retries the rebuild.
        if (ContextMenuStrip?.Visible == true || _apps.Controls.Cast<Control>().Any(item => item.ContextMenuStrip?.Visible == true))
            return;
        _content = key;
        _start.Invalidate();
        _vertical = vertical;
        _start.Dock = _taskView.Dock = vertical ? DockStyle.Top : DockStyle.Left;
        _battery.Dock=_sound.Dock=_network.Dock=_notices.Dock=_tray.Dock = _clock.Dock = _desktop.Dock = vertical ? DockStyle.Bottom : DockStyle.Right;
        bool room=vertical?Height>=320:Width>=420;
        _trayRoom=room;
        bool spectrumTray=textEra=="Opsis";
        _sound.Visible=_network.Visible=(historical!=null||spectrumTray)&&room;
        // 11 uses the date/time region for notification center, not the
        // separate 10-era Action Center button.
        _notices.Visible=room&&(textEra=="10"||spectrumTray);
        _clock.AccessibleName=spectrumTray?"Widgets / Μικροεφαρμογές":historical==null?"Widgets / Μικροεφαρμογές":
            textEra=="11"?"Date and notifications / Ημερομηνία και ειδοποιήσεις":"Date and time settings / Ρυθμίσεις ημερομηνίας και ώρας";
        _appTips.SetToolTip(_clock,_clock.AccessibleName);
        _tray.Visible=historical!=null||spectrumTray;
        _tray.Text=EraTaskbarArt.TrayGlyph(textEra);
        _desktop.Visible=_desktopRequested;
        _desktopOverflow.Available=false;
        _taskView.Visible = _visual.ShowTaskView;
        _clock.Visible = _visual.ShowClock;
        _apps.FlowDirection = vertical ? FlowDirection.TopDown : FlowDirection.LeftToRight;
        ClearHover();
        _apps.Padding = Padding.Empty;
        _start.Size = new Size(!vertical && _startArtStyle == "Era XP" ? 94 : _visual.Style == "Compact" ? 60 : 66, _visual.Style == "Compact" ? 32 : 38);
        _taskView.Size = new Size(_visual.Style == "Compact" ? 35 : 42, _visual.Style == "Compact" ? 32 : 36);
        _clock.Size = new Size(historical!=null?Math.Max(68,DeviceDpi*82/96):104, _visual.Style == "Compact" ? 35 : 42);
        _tray.Size=vertical?new Size(32,Math.Max(23,DeviceDpi*24/96)):new Size(Math.Max(25,DeviceDpi*25/96),32);
        _desktop.Size=vertical?new Size(32,22):new Size(Math.Max(18,DeviceDpi/5),32);
        foreach(var shortcut in new[]{_sound,_network,_notices,_battery})
        {
            shortcut.Size=vertical?new Size(32,Math.Max(24,DeviceDpi*24/96)):new Size(Math.Max(25,DeviceDpi*25/96),32);
            shortcut.Invalidate();
        }
        // Normal native geometry retains its historical layout. Only detached
        // layouts fit optional controls to the available physical extent.
        _detachedAppExtent=0;
        _detachedCrossExtent=0;
        if(OpsisTaskbarDesigner.IsDetached(_visual))
        {
            int Axis(Control button)=>vertical?button.Height:button.Width;
            var optional=new[]{_tray,_taskView,_clock,_desktop,_sound,_network,_notices,_battery};
            // Use explicit requested state, not inherited WinForms visibility:
            // a parent may be temporarily hidden by the native tray handoff.
            bool trayRequested=historical!=null||spectrumTray;
            var requestedStates=new[]{trayRequested,_visual.ShowTaskView,_visual.ShowClock,_desktopRequested,
                trayRequested&&room,trayRequested&&room,room&&(textEra=="10"||spectrumTray),trayRequested&&room};
            var requested=optional.Select((button,index)=>requestedStates[index]?Axis(button):0).ToArray();
            var allocation=FitDetachedChrome(vertical?ClientSize.Height:ClientSize.Width,Axis(_start),
                Math.Max(32,Math.Min(64,DeviceDpi*48/96)),requested);
            if(vertical)_start.Height=allocation.Start;else _start.Width=allocation.Start;
            for(int i=0;i<optional.Length;i++)
            {
                if(ReferenceEquals(optional[i],_battery))_trayRoom=allocation.Optional[i];
                else optional[i].Visible=allocation.Optional[i];
            }
            // One command remains reachable when its requested button cannot fit.
            // No second preference and no duplicate entry when the button is shown.
            _desktopOverflow.Available=_desktopRequested&&!allocation.Optional[3];
            _detachedAppExtent=allocation.Apps;
            _root.PerformLayout();
            // The scroll owner needs cross-axis space for its scrollbar.
            // Reserve it conservatively so overflow cannot cut off the item.
            int cross=vertical?ClientSize.Width:ClientSize.Height;
            int scroll=vertical?SystemInformation.VerticalScrollBarWidth:SystemInformation.HorizontalScrollBarHeight;
            _detachedCrossExtent=Math.Max(1,cross-Math.Min(scroll,Math.Max(0,cross-16)));
        }
        foreach (var fixedButton in new[] { _start, _taskView, _clock, _desktop, _tray, _sound, _network, _notices, _battery }) StyleButton(fixedButton, false);
        RefreshHistoricalTray(true);
        _apps.FlowDirection = vertical ? FlowDirection.TopDown : FlowDirection.LeftToRight;
        _apps.SuspendLayout();
        try
        {
            _pulse.Stop();
            _activeItem = null;
            _activeHandle = active;
            _pulseBright = false;
            foreach (Control old in _apps.Controls.Cast<Control>().ToArray()) old.Dispose();
            foreach (var file in pins.Take(14))
            {
                AddItem(Path.GetFileNameWithoutExtension(file), ActionLaunch, false, iconPath:file);
                void ActionLaunch()
                {
                    if (SafeLaunch.IsAllowed(file))
                    {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true }); }
                        catch (System.ComponentModel.Win32Exception) { }
                    }
                }
            }
            foreach(var group in groups)
            {
                var first=group.Members[0];
                if(group.Members.Length==1)
                {
                    AddItem(first.Title,()=>{
                        if(!Admission||SafeModeService.IsSafeMode||!TaskbarWindowPreview.MatchesWindow(first.Handle,first.Pid,first.Thread))return;
                        if(WinApi.GetForegroundWindow()==first.Handle)WinApi.Minimize(first.Handle);
                        else WinApi.BringToFront(first.Handle);
                    },first.Handle==active,first.Handle,first.Pid,first.Thread,appId:group.AppId);
                }
                else AddItem(first.Title+" ("+group.Members.Length+")",()=>{},group.Members.Any(member=>member.Handle==active),
                    first.Handle,first.Pid,first.Thread,groupMembers:group.Members,appId:group.AppId);
            }
            if (!vertical && _visual.Alignment=="Center")
            {
                int occupied=_apps.Controls.Cast<Control>().Sum(item=>item.Width+item.Margin.Horizontal);
                _apps.Padding=new Padding(CenterOffset(_apps.ClientSize.Width,occupied),0,0,0);
            }
        }
        finally
        {
            _apps.ResumeLayout();
            SyncPulse();
        }
    }

    // Bounded disposable Windows VM fixture uses the actual controls and
    // ApplyState, without registering an overlay, enabling hooks or saving a profile.
    internal static ReplacementTaskbar CreateDetachedFixture()
    {
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")
            throw new InvalidOperationException("Disposable hosted VM required.");
        return new ReplacementTaskbar(Screen.PrimaryScreen!.DeviceName){TopMost=false};
    }
    internal void ApplyDetachedFixture(Rectangle bounds,OpsisTaskbarDesigner.Profile profile)
    {
        if(Bars.Values.Contains(this)||!OpsisTaskbarDesigner.IsDetached(profile))
            throw new InvalidOperationException("Fixture is not an admitted detached test surface.");
        Bounds=bounds;
        if(!Visible)Show();
        ApplyState(Enumerable.Repeat(Application.ExecutablePath,4).ToArray(),
            Array.Empty<WinApi.AppWindow>(),IntPtr.Zero,profile);
        _apps.AutoScrollPosition=Point.Empty;
        PerformLayout();_root.PerformLayout();_apps.PerformLayout();
    }
    internal (Rectangle Lane,Rectangle FirstItem,bool StartVisible,int OptionalVisible,int Items,bool IconsFit,bool CompactIconAccessible,int IconCount,bool DesktopButtonVisible,bool DesktopOverflowAvailable) DetachedFixtureObservation()
    {
        var buttons=_apps.Controls.OfType<Button>().ToArray();
        var first=buttons.FirstOrDefault();
        return (_apps.ClientRectangle,first?.Bounds??Rectangle.Empty,_start.Visible,
            new[]{_tray,_taskView,_clock,_desktop,_sound,_network,_notices,_battery}.Count(x=>x.Visible),buttons.Length,
            buttons.All(b=>b.Image==null||(b.Image.Width<=b.ClientSize.Width&&b.Image.Height<=b.ClientSize.Height)),
            buttons.All(b=>b.Text.Length!=0||(b.Image!=null&&!string.IsNullOrWhiteSpace(b.AccessibleName)&&b.TabStop)),
            buttons.Count(b=>b.Image!=null),_desktop.Visible,_desktopOverflow.Available);
    }

    private void AddItem(string label, Action click, bool active, IntPtr window = default,uint pid=0,uint thread=0,string? iconPath=null,
        HistoricalTaskGroups.Target[]? groupMembers=null,string? appId=null)
    {
        int gap=_visual.Segmented?Math.Max(3,_visual.ButtonGap):_visual.ButtonGap;
        int buttonWidth=_vertical?Math.Max(24,Width-2*Math.Max(3,_visual.ButtonGap)-2):_visual.ButtonWidth;
        int buttonHeight=OpsisTaskbarDesigner.ButtonHeight(_visual,_vertical,Height);
        if(_detachedAppExtent>0&&_detachedCrossExtent>0)
        {
            // Fit both dimensions and the actual margin, including narrow
            // vertical bars and horizontal bars with an overflow scrollbar.
            gap=Math.Min(gap,Math.Min(Math.Max(0,(_detachedAppExtent-24)/2),Math.Max(0,(_detachedCrossExtent-16)/2)));
            int main=Math.Max(1,_detachedAppExtent-2*gap);
            int cross=Math.Max(1,_detachedCrossExtent-2*gap);
            if(_vertical){buttonWidth=Math.Min(buttonWidth,cross);buttonHeight=Math.Min(buttonHeight,main);}
            else{buttonWidth=Math.Min(buttonWidth,main);buttonHeight=Math.Min(buttonHeight,cross);}
        }
        var item = new Button { Text = label, AutoEllipsis = true, AccessibleName = label,
            Width = buttonWidth,
            Height = buttonHeight,
            Margin = new Padding(gap), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            BackColor = active ? UiTheme.SurfaceHover : UiTheme.Surface, ForeColor = active ? UiTheme.AccentCyan : UiTheme.TextPrimary };
        item.Tag = groupMembers is {Length:>1}?groupMembers:(object)window;
        if((HistoricalPalette!=null||_textEra=="Opsis")&&!SystemInformation.HighContrast)
        {
            int side=Math.Clamp(DeviceDpi*(_textEra=="Opsis"?20:EraTaskbarArt.IconSize(_textEra))/96,16,64);
            bool detached=_detachedAppExtent>0&&_detachedCrossExtent>0;
            // Decode once at the effective button size, rather than clipping artwork.
            if(detached)side=Math.Min(side,Math.Max(1,Math.Min(item.ClientSize.Width,item.ClientSize.Height)-4));
            var artwork=HistoricalTaskIcon.TryLoad(iconPath,window,pid,thread,side);
            if(artwork!=null)
            {
                item.Image=artwork;
                item.Disposed+=(_,_)=>artwork.Dispose();
                bool eraIconOnly=EraTaskbarArt.IconOnly(_textEra)&&!_vertical;
                bool compactIconOnly=detached&&(item.Width<side+LogicalToDeviceUnits(42)||item.Height<LogicalToDeviceUnits(24));
                if(eraIconOnly||compactIconOnly)
                {
                    // Retain the real name in accessibility and tooltip.
                    item.Text="";
                    if(eraIconOnly&&!detached)item.Width=Math.Min(item.Width,Math.Max(side+16,DeviceDpi*48/96));
                    item.ImageAlign=ContentAlignment.MiddleCenter;
                    item.TabStop=true;
                }
                else
                {
                    item.ImageAlign=ContentAlignment.MiddleLeft;
                    item.TextImageRelation=TextImageRelation.ImageBeforeText;
                    item.TextAlign=ContentAlignment.MiddleLeft;
                }
            }
            _appTips.SetToolTip(item,label);
            item.Disposed+=(_,_)=>{if(!IsDisposed&&!Disposing)_appTips.SetToolTip(item,null);};
            if(_textEra=="Opsis")
                item.Paint+=(_,e)=>{if(ReferenceEquals(item,_activeItem)&&!SystemInformation.HighContrast)SpectrumShellStyle.ActiveMark(e.Graphics,item.ClientRectangle,SpectrumShellStyle.Current,_vertical);};
            if(EraTaskbarArt.IconOnly(_textEra))
                item.Paint+=(_,e)=>{
                    if(ReferenceEquals(item,_activeItem)&&!SystemInformation.HighContrast)
                        EraTaskbarArt.DrawActiveIndicator(e.Graphics,item.ClientRectangle,_textEra);
                };
        }
        StyleButton(item, active);
        if (active) { _activeItem = item; item.Invalidate(); }
        if(groupMembers is {Length:>1} members)
        {
            var menu=new ContextMenuStrip();
            foreach(var member in members)
            {
                var target=member;
                var entry=new ToolStripMenuItem(target.Title.Replace("&","&&"));
                entry.Click+=(_,_)=>{
                    if(!Admission||SafeModeService.IsSafeMode||!TaskbarWindowPreview.MatchesWindow(target.Handle,target.Pid,target.Thread))return;
                    WinApi.BringToFront(target.Handle);
                };
                menu.Items.Add(entry);
            }
            menu.Opening+=(_,e)=>{
                bool any=false;
                for(int index=0;index<members.Length;index++)
                {
                    var target=members[index];
                    bool valid=TaskbarWindowPreview.MatchesWindow(target.Handle,target.Pid,target.Thread);
                    menu.Items[index].Enabled=valid;any|=valid;
                }
                e.Cancel=!any||!Admission||SafeModeService.IsSafeMode;
            };
            HistoricalJumpList.Attach(menu,members[0],appId,()=>Admission&&!SafeModeService.IsSafeMode&&!IsDisposed&&!item.IsDisposed);
            item.ContextMenuStrip=menu;
            item.Click+=(_,_)=>{
                if(!Admission||SafeModeService.IsSafeMode||menu.IsDisposed)return;
                var at=item.RectangleToScreen(item.ClientRectangle);
                if(TaskbarWindowPreview.OpenGroup(members,at,_visual.ThumbnailStyle,_textEra))return;
                var work=Screen.FromControl(item).WorkingArea;
                bool above=at.Top-work.Top>work.Bottom-at.Bottom;
                menu.Show(item,above?Point.Empty:new Point(0,item.Height),
                    above?ToolStripDropDownDirection.AboveRight:ToolStripDropDownDirection.BelowRight);
            };
            if(_visual.HoverPreview&&_visual.ThumbnailStyle!="Off")
            {
                item.MouseEnter+=(_,_)=>{_hoverItem=item;_hoverSince=Environment.TickCount64;_hoverOpened=false;};
                item.MouseLeave+=(_,_)=>{if(ReferenceEquals(_hoverItem,item)){_hoverItem=null;_hoverSince=0;_hoverOpened=false;}};
            }
            item.Paint+=(_,e)=>{
                if(!SystemInformation.HighContrast)EraTaskbarArt.DrawGroupMark(e.Graphics,item.ClientRectangle,_textEra,members.Length,item.ForeColor);
            };
            var ui=System.Threading.SynchronizationContext.Current??new WindowsFormsSynchronizationContext();
            item.Disposed+=(_,_)=>ui.Post(_=>{if(!menu.IsDisposed){menu.Close();menu.Dispose();}},null);
        }
        else item.Click += (_, _) => click();
        if (groupMembers is not {Length:>1} && window != IntPtr.Zero && (_visual.ThumbnailStyle != "Off"||appId!=null))
        {
            var menu = new ContextMenuStrip();
            if(_visual.ThumbnailStyle!="Off")menu.Items.Add("Window preview / Προεπισκόπηση", null, (_, _) =>
            {
                if (TaskbarWindowPreview.MatchesWindow(window,pid,thread))
                    TaskbarWindowPreview.Open(window,label,item.RectangleToScreen(item.ClientRectangle),_visual.ThumbnailStyle,
                        expectedPid:pid,expectedThread:thread,era:_textEra);
            });
            if (_visual.HoverPreview)
            {
                item.MouseEnter += (_, _) =>
                {
                    if (!TaskbarWindowPreview.MatchesWindow(window,pid,thread)) return;
                    _hoverItem=item; _hoverSince=Environment.TickCount64; _hoverOpened=false;
                    _hoverPid=pid; _hoverThread=thread;
                };
                item.MouseLeave += (_, _) =>
                {
                    if (ReferenceEquals(_hoverItem,item))
                    { _hoverItem=null; _hoverSince=0; _hoverOpened=false; }
                };
            }
            HistoricalJumpList.Attach(menu,new HistoricalTaskGroups.Target(window,pid,thread,label),appId,
                ()=>Admission&&!SafeModeService.IsSafeMode&&!IsDisposed&&!item.IsDisposed);
            item.ContextMenuStrip = menu;
            var ui = System.Threading.SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            item.Disposed += (_, _) => ui.Post(_ =>
            {
                if (!menu.IsDisposed) { menu.Close(); menu.Dispose(); }
            }, null);
        }
        _apps.Controls.Add(item);
    }

    // A foreground change is not a content change. Keep existing controls,
    // menu instances, scroll position and keyboard focus rather than rebuild them.
    private void UpdateActiveItem(IntPtr active)
    {
        if (_activeHandle == active) return;
        _activeHandle = active;
        _pulseBright = false;
        var previous=_activeItem;
        if (previous is { IsDisposed: false }) StyleButton(previous, false);
        _activeItem = active == IntPtr.Zero ? null : _apps.Controls.OfType<Button>()
            .FirstOrDefault(button => button.Tag switch
            {
                IntPtr handle=>handle==active,
                HistoricalTaskGroups.Target[] members=>members.Any(member=>member.Handle==active),
                _=>false
            });
        if (_activeItem != null) { StyleButton(_activeItem, true); _activeItem.Invalidate(); }
        if(previous is { IsDisposed:false })previous.Invalidate();
    }

    private void StyleButton(Button button, bool active)
    {
        bool contrast = SystemInformation.HighContrast;
        button.FlatStyle = FlatStyle.Flat;
        button.UseVisualStyleBackColor = false;
        var historical=HistoricalPalette;
        if(!contrast && historical!=null)
        {
            bool chrome=ReferenceEquals(button,_start)||ReferenceEquals(button,_clock)||ReferenceEquals(button,_tray)||ReferenceEquals(button,_desktop)||ReferenceEquals(button,_taskView)||ReferenceEquals(button,_sound)||ReferenceEquals(button,_network)||ReferenceEquals(button,_notices)||ReferenceEquals(button,_battery);
            bool trayPart=ReferenceEquals(button,_clock)||ReferenceEquals(button,_tray)||ReferenceEquals(button,_sound)||
                ReferenceEquals(button,_network)||ReferenceEquals(button,_notices)||ReferenceEquals(button,_battery);
            button.BackColor=trayPart?EraTaskbarArt.TrayBackground(_textEra):chrome?historical.Bar:active?historical.Active:historical.Button;
            button.ForeColor=historical.Ink;
            button.FlatAppearance.BorderSize=chrome?0:active?1:historical.Raised?1:0;
            button.FlatAppearance.BorderColor=historical.Edge;
            button.FlatAppearance.MouseOverBackColor=historical.Hover;
            button.FlatAppearance.MouseDownBackColor=historical.Active;
            return;
        }
        if(!contrast&&_textEra=="Opsis")
        {
            SpectrumShellStyle.ApplyButton(button,SpectrumShellStyle.Current,active);
            return;
        }
        button.BackColor = contrast ? (active ? SystemColors.Highlight : SystemColors.Control) : active ? UiTheme.SurfaceHover : UiTheme.Surface;
        button.ForeColor = contrast ? (active ? SystemColors.HighlightText : SystemColors.ControlText) : active ? UiTheme.AccentCyan : UiTheme.TextPrimary;
        button.FlatAppearance.BorderSize = active || SignatureLook ? 1 : 0;
        button.FlatAppearance.BorderColor = contrast ? SystemColors.WindowText : active ? UiTheme.AccentCyan : UiTheme.Border;
        button.FlatAppearance.MouseOverBackColor = contrast ? SystemColors.Control : UiTheme.SurfaceHover;
        button.FlatAppearance.MouseDownBackColor = contrast ? SystemColors.Highlight : UiTheme.SurfaceHover;
    }

    internal static (IntPtr Handle, uint Pid) ReadNativeShellIdentity()
    {
        var handle = FindWindow("Shell_TrayWnd", null);
        if (handle == IntPtr.Zero || GetWindowThreadProcessId(handle, out uint pid) == 0 || pid == 0) return default;
        return (handle, pid);
    }

    // Read-only access for the existing designer's placement diagram. Reuse
    // the same PID-verified enumeration as the live replacement taskbar.
    internal static Rectangle[] ReadNativeTaskbarBounds()
    {
        var identity=ReadNativeShellIdentity();
        return identity.Pid==0?Array.Empty<Rectangle>():NativeTaskbars(identity.Pid);
    }

    private static Rectangle[] NativeTaskbars(uint shellPid)
    {
        var bounds = new List<Rectangle>();
        EnumWindows((hwnd, _) =>
        {
            if (IsTray(hwnd) && GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == shellPid && GetWindowRect(hwnd, out var rect)) bounds.Add(Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom));
            return true;
        }, IntPtr.Zero);
        return bounds.ToArray();
    }

    private static bool IsTray(IntPtr hwnd)
    {
        var name = new StringBuilder(48);
        GetClassName(hwnd, name, name.Capacity);
        return name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var parameters = base.CreateParams; parameters.ExStyle |= 0x80 | 0x08000000; return parameters; }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    private delegate bool Visitor(IntPtr hwnd, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? windowName);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint pid);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Visitor visitor, IntPtr parameter);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int capacity);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
}
