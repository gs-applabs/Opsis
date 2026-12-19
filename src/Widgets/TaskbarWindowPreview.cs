using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.UI;

namespace MotionDesk.Widgets;

/// <summary>One owned popup with one or several compositor-owned live thumbnails. No PrintWindow,
/// capture bitmaps, hover polling or changes to Explorer thumbnails.</summary>
internal sealed class TaskbarWindowPreview : Form
{
    private static TaskbarWindowPreview? _current;
    private IntPtr _thumbnail;
    internal static TaskbarWindowPreview? CurrentForTest => _current;
    internal bool ThumbnailAttached => AttachedCount>0;
    internal int AttachedCount=>(_thumbnail==IntPtr.Zero?0:1)+_groupSlots.Count(slot=>slot.Thumbnail!=IntPtr.Zero);
    private sealed class GroupSlot(HistoricalTaskGroups.Target target,Button title,Label status)
    {
        internal readonly HistoricalTaskGroups.Target Target=target;
        internal readonly Button Title=title;
        internal readonly Label Status=status;
        internal IntPtr Thumbnail;
        internal Rectangle Picture;
    }
    private readonly List<GroupSlot> _groupSlots=new();
    private const int MaxGroup=6;
    internal int GroupCount=>_groupSlots.Count;
    internal static Size GroupGrid(int count,int columns)
    {
        if(count<2||count>MaxGroup||columns<1||columns>3)return Size.Empty;
        columns=Math.Min(count,columns);
        return new Size(columns,(count+columns-1)/columns);
    }
    private static bool TargetAdmitted(HistoricalTaskGroups.Target target)
        =>MayShowSource(target.Handle,MatchesWindow(target.Handle,target.Pid,target.Thread));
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
    private static bool RuntimeAllowed => !RuntimeSessionPolicy.IsTerminating && !WindowsUpdateGuard.RequiresReview &&
        !WindowsUpdateGuard.RuntimeHold && !SafeModeService.IsSafeMode;
    private static bool MayShowSource(IntPtr source, bool owned) =>
        owned && RuntimeAllowed &&
        PreviewAllowed(owned, DeskFlipOverlay.AllowsWindowSnapshot(source),
            MonitorTopologyService.IsPresentationDisplay(), true);
    private bool SourceStillAdmitted => _groupSlots.Count==0?MayShowSource(_source, SourceStillOwned):
        _groupSlots.All(slot=>TargetAdmitted(slot.Target));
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
    internal static void Open(IntPtr source, string title, Rectangle anchor, string style, bool hover=false, uint expectedPid=0,uint expectedThread=0,string era="Opsis")
    {
        if (source == IntPtr.Zero || !IsWindow(source) || style is not ("Compact" or "Large") ||
            WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold || SafeModeService.IsSafeMode) return;
        var identity=Identity(source);
        if (!MatchesExpectedIdentity(expectedPid,expectedThread,identity.Pid,identity.Thread)) return;
        if (!MayShowSource(source, true)) return;
        if (hover && _current != null) return; // never replace an explicit preview
        CloseCurrent();
        var window = _current = new TaskbarWindowPreview(source, title, style,anchor,hover,identity.Pid,identity.Thread,era);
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

    // Returns false if the whole group cannot be previewed safely. The
    // existing member menu remains the explicit selection fallback.
    internal static bool OpenGroup(HistoricalTaskGroups.Target[] members,Rectangle anchor,string style,string era,bool hover=false)
    {
        if(style is not ("Compact" or "Large")||members.Length<2||members.Length>MaxGroup||
            members.Select(member=>member.Handle).Distinct().Count()!=members.Length||
            !RuntimeAllowed||members.Any(member=>!TargetAdmitted(member)))return false;
        if(hover&&_current!=null)return false;
        var work=Screen.FromRectangle(anchor).WorkingArea;
        int tileWidth=style=="Large"?220:172,tileHeight=style=="Large"?158:124;
        int columns=Math.Clamp((work.Width-24)/(tileWidth+8),1,3);
        var grid=GroupGrid(members.Length,columns);
        var size=new Size(grid.Width*(tileWidth+8)+8,grid.Height*(tileHeight+8)+8);
        if(size.Width+20>work.Width||size.Height+42>work.Height)return false;
        CloseCurrent();
        var window=_current=new TaskbarWindowPreview(members,anchor,hover,era,grid,tileWidth,tileHeight,size);
        try
        {
            OpsisVolumeFlyout.CloseCurrent();
            window.Location=PopupPlacement.NearBar(anchor,work,window.Size);
            if(!window.SourceStillAdmitted){window.Dispose();return false;}
            window.Show();
            return !window.IsDisposed;
        }
        catch{window.Dispose();throw;}
    }

    private TaskbarWindowPreview(HistoricalTaskGroups.Target[] members,Rectangle anchor,bool hover,string era,
        Size grid,int tileWidth,int tileHeight,Size size)
    {
        _source=members[0].Handle;_sourcePid=members[0].Pid;_sourceThread=members[0].Thread;
        _anchor=anchor;_hover=hover;Text="Window group / Ομάδα παραθύρων";
        StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;TopMost=true;
        FormBorderStyle=FormBorderStyle.FixedToolWindow;AutoScaleMode=AutoScaleMode.None;ClientSize=size;
        Font=EraShellTypography.Body(era);
        var palette=EraTaskbarArt.For(era);
        BackColor=SystemInformation.HighContrast?SystemColors.Window:palette?.Bar??UiTheme.PageBackground;
        ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:palette?.Ink??UiTheme.TextPrimary;
        for(int i=0;i<members.Length;i++)
        {
            var target=members[i];
            int x=8+(i%grid.Width)*(tileWidth+8),y=8+(i/grid.Width)*(tileHeight+8);
            var title=new Button{Bounds=new Rectangle(x,y,tileWidth,30),Text=target.Title,AutoEllipsis=true,
                AccessibleName="Activate / Ενεργοποίηση: "+target.Title,UseMnemonic=false};
            EraExplorerControls.Apply(title,era,SystemInformation.HighContrast);
            var status=new Label{Bounds=new Rectangle(x,y+30,tileWidth,tileHeight-30),Text="Live thumbnail unavailable",
                TextAlign=ContentAlignment.MiddleCenter,AutoEllipsis=true,ForeColor=ForeColor,BackColor=BackColor};
            var slot=new GroupSlot(target,title,status){Picture=status.Bounds};
            title.Click+=(_,_)=>ActivateMember(target);
            status.Click+=(_,_)=>ActivateMember(target);
            _groupSlots.Add(slot);Controls.Add(status);Controls.Add(title);
        }
        Shown+=(_,_)=>{
            AppSettings.SettingsSaved+=OnAdmissionChanged;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=OnDisplayChanged;
            AttachGroup();
        };
        // Group destinations are fixed pixel rectangles. Close on DPI changes
        // rather than leave stale compositor destination geometry.
        DpiChanged+=(_,_)=>Close();
        FormClosed+=(_,_)=>CleanupPreview();
        Disposed+=(_,_)=>CleanupPreview();
    }
    private void ActivateMember(HistoricalTaskGroups.Target target)
    {
        bool admitted=TargetAdmitted(target);
        Close();
        if(ActivationAllowed(admitted,TargetAdmitted(target)))WinApi.BringToFront(target.Handle);
    }
    private void AttachGroup()
    {
        if(!SourceStillAdmitted){Close();return;}
        foreach(var slot in _groupSlots)
        {
            if(!TargetAdmitted(slot.Target)){Close();return;}
            if(DwmRegisterThumbnail(Handle,slot.Target.Handle,out slot.Thumbnail)!=0){slot.Thumbnail=IntPtr.Zero;continue;}
            if(!TargetAdmitted(slot.Target)||!SetThumbnail(slot.Thumbnail,slot.Picture))
            {
                DwmUnregisterThumbnail(slot.Thumbnail);slot.Thumbnail=IntPtr.Zero;
            }
            else slot.Status.Text="";
        }
        if(!SourceStillAdmitted)Close();
    }

    private TaskbarWindowPreview(IntPtr source, string title, string style,Rectangle anchor,bool hover,uint pid,uint thread,string era)
    {
        _source = source; _sourcePid=pid; _sourceThread=thread; _anchor=anchor; _hover=hover; Text = title;
        StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ClientSize = style == "Large" ? new Size(480, 300) : new Size(280, 190);
        var palette=EraTaskbarArt.For(era);
        bool high=SystemInformation.HighContrast;
        Font=EraShellTypography.Body(era);
        BackColor=high?SystemColors.Window:palette?.Bar??UiTheme.PageBackground;
        ForeColor=high?SystemColors.WindowText:palette?.Ink??UiTheme.TextPrimary;
        _status.Text = title; Controls.Add(_status);
        var activate = new EraCommandButton { Dock = DockStyle.Bottom, Height = 32, Text = "Activate / Ενεργοποίηση" };
        EraExplorerControls.Apply(activate,era,high);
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

    protected override void OnHandleDestroyed(EventArgs e)
    {
        Release();
        base.OnHandleDestroyed(e);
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
        var available = new Rectangle(8, 36, Math.Max(1, ClientSize.Width - 16), Math.Max(1, ClientSize.Height - 76));
        if(!SetThumbnail(_thumbnail,available)){Release();_status.Text="Live thumbnail unavailable";}
    }
    internal static Rectangle FitThumbnail(Rectangle available,Size source)
    {
        if(available.Width<=0||available.Height<=0||source.Width<=0||source.Height<=0)return Rectangle.Empty;
        double scale=Math.Min((double)available.Width/source.Width,(double)available.Height/source.Height);
        int w=Math.Max(1,(int)(source.Width*scale)),h=Math.Max(1,(int)(source.Height*scale));
        return new Rectangle(available.Left+(available.Width-w)/2,available.Top+(available.Height-h)/2,w,h);
    }
    private static bool SetThumbnail(IntPtr thumbnail,Rectangle available)
    {
        if(DwmQueryThumbnailSourceSize(thumbnail,out var size)!=0)return false;
        var fit=FitThumbnail(available,new Size(size.Width,size.Height));
        if(fit.IsEmpty)return false;
        var p=new Properties{Flags=0x1|0x4|0x8|0x10,Destination=new Rect{Left=fit.Left,Top=fit.Top,Right=fit.Right,Bottom=fit.Bottom},
            Opacity=255,Visible=true,SourceClientAreaOnly=false};
        return DwmUpdateThumbnailProperties(thumbnail,ref p)==0;
    }
    private void Release()
    {
        if(_thumbnail!=IntPtr.Zero){DwmUnregisterThumbnail(_thumbnail);_thumbnail=IntPtr.Zero;}
        foreach(var slot in _groupSlots)
            if(slot.Thumbnail!=IntPtr.Zero){DwmUnregisterThumbnail(slot.Thumbnail);slot.Thumbnail=IntPtr.Zero;}
    }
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
