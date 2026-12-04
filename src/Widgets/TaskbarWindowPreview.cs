using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.UI;

namespace MotionDesk.Widgets;

/// <summary>One explicitly opened, compositor-owned live thumbnail. No PrintWindow,
/// capture bitmaps, hover polling or changes to Explorer thumbnails.</summary>
internal sealed class TaskbarWindowPreview : Form
{
    private static TaskbarWindowPreview? _current;
    private IntPtr _thumbnail;
    internal static TaskbarWindowPreview? CurrentForTest => _current;
    internal bool ThumbnailAttached => _thumbnail != IntPtr.Zero;
    internal bool HoverMode => _hover;
    private readonly IntPtr _source;
    private readonly uint _sourcePid, _sourceThread;
    private readonly bool _hover;
    private readonly Rectangle _anchor;
    private Rectangle AnchorBounds => _anchor;
    protected override bool ShowWithoutActivation => _hover;

    internal static bool MatchesIdentity(uint pid, uint thread, uint actualPid, uint actualThread) =>
        pid != 0 && thread != 0 && pid == actualPid && thread == actualThread;
    internal static bool MatchesExpectedIdentity(uint expectedPid, uint expectedThread, uint actualPid, uint actualThread) =>
        expectedPid == 0 && expectedThread == 0 ? actualPid != 0 && actualThread != 0 :
            MatchesIdentity(expectedPid, expectedThread, actualPid, actualThread);
    internal static (uint Pid, uint Thread) Identity(IntPtr source)
    {
        uint thread = GetWindowThreadProcessId(source, out uint pid);
        return (pid,thread);
    }
    internal static bool MatchesWindow(IntPtr source,uint pid,uint thread)
    {
        var actual=Identity(source);
        return IsWindow(source) && MatchesIdentity(pid,thread,actual.Pid,actual.Thread);
    }
    private bool SourceStillOwned => MatchesWindow(_source,_sourcePid,_sourceThread);
    // Reuse the same per-window capture policy as DeskFlip, and the same
    // presentation policy as the desktop switcher. Never add a second capture API.
    internal static bool PreviewAllowed(bool sourceOwned, bool captureAllowed, bool presentation,
        bool runtimeAllowed) => sourceOwned && captureAllowed && !presentation && runtimeAllowed;
    internal static bool ActivationAllowed(bool beforeClose, bool afterClose) => beforeClose && afterClose;
    private static bool RuntimeAllowed => !WindowsUpdateGuard.RequiresReview &&
        !WindowsUpdateGuard.RuntimeHold && !SafeModeService.IsSafeMode;
    private static bool MayShowSource(IntPtr source, bool owned) =>
        owned && RuntimeAllowed &&
        PreviewAllowed(owned, DeskFlipOverlay.AllowsWindowSnapshot(source),
            MonitorTopologyService.IsPresentationDisplay(), true);
    private bool SourceStillAdmitted => MayShowSource(_source, SourceStillOwned);
    internal static void CloseHoverOutside(Point point)
    {
        if (_current is { _hover:true } window &&
            (!window.SourceStillAdmitted || !window.Bounds.Contains(point) && !window.AnchorBounds.Contains(point)))
            CloseCurrent();
    }
    internal static void CloseHoverFor(Rectangle anchor)
    {
        if (_current is { _hover:true } window && window.AnchorBounds.IntersectsWith(anchor)) CloseCurrent();
    }
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = 32, AutoEllipsis = true };

    internal static void CloseCurrent() { _current?.Close(); _current = null; }
    internal static void ValidateCurrent()
    {
        if (_current != null && !_current.SourceStillAdmitted) CloseCurrent();
    }
    internal static void Open(IntPtr source, string title, Rectangle anchor, string style, bool hover=false, uint expectedPid=0,uint expectedThread=0)
    {
        if (source == IntPtr.Zero || !IsWindow(source) || style is not ("Compact" or "Large") ||
            WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold || SafeModeService.IsSafeMode) return;
        var identity=Identity(source);
        if (!MatchesExpectedIdentity(expectedPid,expectedThread,identity.Pid,identity.Thread)) return;
        if (!MayShowSource(source, true)) return;
        if (hover && _current != null) return; // never replace an explicit preview
        CloseCurrent();
        var window = _current = new TaskbarWindowPreview(source, title, style,anchor,hover,identity.Pid,identity.Thread);
        try
        {
            var work = Screen.FromRectangle(anchor).WorkingArea;
            OpsisVolumeFlyout.CloseCurrent();
            window.Location = PopupPlacement.NearBar(anchor, work, window.Size);
            if (!window.SourceStillAdmitted) { window.Dispose(); return; }
            window.Show();
        }
        catch { window.Dispose(); throw; }
    }

    private TaskbarWindowPreview(IntPtr source, string title, string style,Rectangle anchor,bool hover,uint pid,uint thread)
    {
        _source = source; _sourcePid=pid; _sourceThread=thread; _anchor=anchor; _hover=hover; Text = title;
        StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ClientSize = style == "Large" ? new Size(480, 300) : new Size(280, 190);
        BackColor = UiTheme.PageBackground; ForeColor = UiTheme.TextPrimary;
        _status.Text = title; Controls.Add(_status);
        var activate = new Button { Dock = DockStyle.Bottom, Height = 32, Text = "Activate / Ενεργοποίηση" };
        activate.Click += (_, _) =>
        {
            bool admitted = SourceStillAdmitted;
            Close();
            if (ActivationAllowed(admitted, SourceStillAdmitted))
                WinApi.BringToFront(_source);
        };
        Controls.Add(activate);
        Shown += (_, _) =>
        {
            AppSettings.SettingsSaved += OnAdmissionChanged;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            Attach();
        };
        Resize += (_, _) => UpdateThumbnail();
        FormClosed += (_, _) => CleanupPreview();
        Disposed += (_, _) => CleanupPreview();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => OnAdmissionChanged();

    private void OnAdmissionChanged()
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            try { BeginInvoke((Action)OnAdmissionChanged); }
            catch (InvalidOperationException) { }
            return;
        }
        if (!SourceStillAdmitted) Close();
    }

    private void CleanupPreview()
    {
        AppSettings.SettingsSaved -= OnAdmissionChanged;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        Release();
        if (ReferenceEquals(_current, this)) _current = null;
    }

    private void Attach()
    {
        if (!SourceStillAdmitted) { Close(); return; }
        if (DwmRegisterThumbnail(Handle, _source, out _thumbnail) != 0) { _thumbnail = IntPtr.Zero; _status.Text = "Live thumbnail unavailable"; return; }
        UpdateThumbnail();
    }
    private void UpdateThumbnail()
    {
        if (_thumbnail == IntPtr.Zero) return;
        if (!SourceStillAdmitted) { Release(); Close(); return; }
        if (DwmQueryThumbnailSourceSize(_thumbnail, out var size) != 0 || size.Width <= 0 || size.Height <= 0)
        { Release(); _status.Text = "Live thumbnail unavailable"; return; }
        var available = new Rectangle(8, 36, Math.Max(1, ClientSize.Width - 16), Math.Max(1, ClientSize.Height - 76));
        double scale = Math.Min((double)available.Width / size.Width, (double)available.Height / size.Height);
        int w = Math.Max(1, (int)(size.Width * scale)), h = Math.Max(1, (int)(size.Height * scale));
        int x = available.Left + (available.Width - w) / 2, y = available.Top + (available.Height - h) / 2;
        var p = new Properties { Flags = 0x1 | 0x4 | 0x8 | 0x10, Destination = new Rect { Left = x, Top = y, Right = x + w, Bottom = y + h },
            Opacity = 255, Visible = true, SourceClientAreaOnly = false };
        if (DwmUpdateThumbnailProperties(_thumbnail, ref p) != 0) { Release(); _status.Text = "Live thumbnail unavailable"; }
    }
    private void Release() { if (_thumbnail != IntPtr.Zero) { DwmUnregisterThumbnail(_thumbnail); _thumbnail = IntPtr.Zero; } }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeSize { public int Width, Height; }
    [StructLayout(LayoutKind.Sequential)] private struct Properties
    {
        public uint Flags; public Rect Destination; public Rect Source; public byte Opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool Visible;
        [MarshalAs(UnmanagedType.Bool)] public bool SourceClientAreaOnly;
    }
    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out NativeSize size);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref Properties properties);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window,out uint processId);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(IntPtr window);
}
