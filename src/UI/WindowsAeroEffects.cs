using System.Runtime.CompilerServices;
using MotionDesk.Services;

namespace MotionDesk.UI;

// Independent preference: no changes to Start, shell owner, wallpaper or taskbar.
// Modern DWM material is requested only on OPSIS-owned windows; native content
// can remain opaque. High contrast and safe mode always take precedence.
internal static class WindowsAeroEffects
{
    // Product/module identity only; retain existing serialized setting names
    // and the independent Shell Picker contract for upgrades.
    internal const string Brand="EPIFANEIA";
    internal const string EnglishTitle=Brand+" — Restore Windows Aero features";
    internal const string GreekTitle=Brand+" — Επαναφορά δυνατοτήτων Windows Aero";
    internal sealed record Appearance(Color Tint, int Strength, int Shine);
    internal static Appearance ReadAppearance()
    {
        try
        {
            var p=StartStudioPreferences.Read();
            return new(Color.FromArgb(255,(p.WindowsAeroTintRgb>>16)&255,(p.WindowsAeroTintRgb>>8)&255,p.WindowsAeroTintRgb&255),
                p.WindowsAeroTintStrength,p.WindowsAeroShine);
        }
        catch { return new(Color.FromArgb(124,181,222),35,55); }
    }
    internal static Color Blend(Color original, Color tint, int strength)
    {
        int p=Math.Clamp(strength,0,100);
        int Mix(int a,int b)=>(a*(100-p)+b*p+50)/100;
        return Color.FromArgb(original.A,Mix(original.R,tint.R),Mix(original.G,tint.G),Mix(original.B,tint.B));
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct FrameMargins {public int Left,Right,Top,Bottom;}
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref FrameMargins margins);
    internal static bool TryExtendFrame(IntPtr hwnd,int top)
    {
        if(hwnd==IntPtr.Zero)return false;
        try {var margin=new FrameMargins{Top=Math.Max(0,top)};return DwmExtendFrameIntoClientArea(hwnd,ref margin)>=0;}
        catch(DllNotFoundException){return false;}catch(EntryPointNotFoundException){return false;}
    }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmIsCompositionEnabled([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]out bool enabled);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmGetColorizationColor(out uint color,[System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]out bool opaque);
    internal sealed record HostObservation(int Build,bool? Composition,Color? Colorization,bool? OpaqueBlend,bool BackdropSupported,bool Permitted);
    internal static bool SupportsBackdrop(int build)=>build>=22621;
    internal static Color DecodeColorization(uint value)=>Color.FromArgb(unchecked((int)value));
    internal static HostObservation ObserveHost()
    {
        int build=Environment.OSVersion.Version.Build;
        bool? composition=null,opaque=null;Color? tint=null;
        try
        {
            if(DwmIsCompositionEnabled(out bool composed)>=0)composition=composed;
            if(DwmGetColorizationColor(out uint color,out bool blend)>=0){tint=DecodeColorization(color);opaque=blend;}
        }
        catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        return new(build,composition,tint,opaque,SupportsBackdrop(build),MaterialPermitted);
    }
    internal sealed record FrameResult(bool Accepted,string Detail);
    // Shared own-window frame contract, used by production caption and live
    // material sample. Successful API readback is not a pixel/blur guarantee.
    internal static FrameResult RequestOwnFrame(Form form,int material,int top)
    {
        if(form.IsDisposed||form.Disposing||!form.IsHandleCreated)return new(false,"Window handle unavailable");
#if SIGNATURE_COMPOSITION_PREVIEW
        // Same per-form material lease as the shared full/secondary frame.
        // Preserve the host's additional admission policy and diagnostic.
        if(material is not (2 or 3)||top<0||top>1024)
        {
            Opsis.UI.GlassBackdrop.ApplyCaption(form,null,0);
            return new(false,"Unsupported material or extent");
        }
        var host=ObserveHost();
        if(!host.Permitted||!host.BackdropSupported||host.Composition!=true)
        {
            Opsis.UI.GlassBackdrop.ApplyCaption(form,null,0);
            return new(false,"Material suspended or DWM composition unavailable");
        }
        bool accepted=Opsis.UI.GlassBackdrop.ApplyCaption(form,material,top);
        return new(accepted,accepted?
            "Backdrop readback and frame extension accepted; visibility depends on composition":
            "Shared backdrop ownership, runtime policy or frame request refused");
#else
        return RequestOwnFrame(form.Handle,material,top);
#endif
    }
    internal static void ClearOwnFrame(Form form,bool mica=false)
    {
        if(form.IsDisposed||form.Disposing||!form.IsHandleCreated)return;
#if SIGNATURE_COMPOSITION_PREVIEW
        if(mica){RequestOwnFrame(form,2,0);return;}
        Opsis.UI.GlassBackdrop.ApplyCaption(form,null,0);
#else
        TryExtendFrame(form.Handle,0);
        GlassBlur.TryApplySystemBackdrop(form.Handle,mica?2:1);
#endif
    }

    internal static FrameResult RequestOwnFrame(IntPtr hwnd,int material,int top)
    {
        if(hwnd==IntPtr.Zero)return new(false,"Window handle unavailable");
        void Fallback(){TryExtendFrame(hwnd,0);GlassBlur.TryApplySystemBackdrop(hwnd,1);}
        try
        {
            if(!MaterialPermitted){Fallback();return new(false,"Material suspended by system or session policy");}
            if(!SupportsBackdrop(Environment.OSVersion.Version.Build)){Fallback();return new(false,"System backdrop type requires Windows 11 build 22621 or later");}
            if(DwmIsCompositionEnabled(out bool composed)<0||!composed){Fallback();return new(false,"DWM composition unavailable");}
            if(material is not (2 or 3)||top<0||top>1024){Fallback();return new(false,"Unsupported material or extent");}
            if(!GlassBlur.TryApplySystemBackdrop(hwnd,material)){Fallback();return new(false,"DWM backdrop rejected");}
            if(!TryRead(hwnd,out int read)||read!=material){Fallback();return new(false,"DWM backdrop readback differs");}
            if(!TryExtendFrame(hwnd,top)){Fallback();return new(false,"DWM frame extension rejected");}
            return new(true,"Backdrop readback and frame extension accepted; visibility depends on composition");
        }
        catch(DllNotFoundException){Fallback();return new(false,"DWM unavailable");}
        catch(EntryPointNotFoundException){Fallback();return new(false,"DWM API unavailable");}
    }
    // These are documented, set-only DWM flags. Only our own opted-in
    // custom frames participate. They do not invoke desktop Peek, override
    // a system policy, or promise that another application's preview works.
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    internal sealed class OwnPeekPolicy
    {
        private IntPtr _handle;
        private bool? _disallow,_exclude;
        private string? _lastFailure;
        internal string? LastFailure=>_lastFailure;
        // A numeric HWND may be reused after recreation. Explicitly forget
        // the prior generation even when Windows allocates the same value.
        internal void ForgetHandle()
        {
            _handle=IntPtr.Zero;_disallow=_exclude=null;_lastFailure=null;Status="Not evaluated";
        }
        internal string Status {get;private set;}="Not evaluated";
        private static bool Permitted=>WindowsPlatformCapabilities.IsSupportedHost&&
            !MotionDesk.Appearance.AppearanceService.IsolatedRun&&!RuntimeSessionPolicy.IsTerminating&&
            !SafeModeService.IsSafeMode&&!SystemInformation.HighContrast&&!SystemInformation.TerminalServerSession&&
            !AppActivity.Snapshot.Locked&&!AppActivity.Snapshot.Remote&&
            !WindowsUpdateGuard.RequiresReview&&!WindowsUpdateGuard.RuntimeHold;
        internal void Refresh(Form form,bool custom)
        {
            if(!form.IsHandleCreated||form.IsDisposed)return;
            var hwnd=form.Handle;
            if(hwnd!=_handle){ForgetHandle();_handle=hwnd;}
            string mode="Follow";
            bool admitted=custom&&Permitted;
            string? preferenceFailure=null;
            if(admitted)
            {
                try{mode=StartStudioPreferences.Read().WindowsAeroOwnPeekMode;}
                catch(Exception ex){preferenceFailure="Peek preference unavailable: "+ex.Message;}
            }
            // Follow initially leaves both flags untouched. After an explicit
            // request, relinquish our policy by returning our HWND to the
            // normal false/false attributes, never touching third-party HWNDs.
            var failures=new List<string>();
            if(preferenceFailure!=null)failures.Add(preferenceFailure);
            void Set(int attr,bool desired,ref bool? previous)
            {
                if(mode=="Follow"&&previous==null)return;
                if(previous==desired)
                {
                    if(mode=="Follow")previous=null;
                    return;
                }
                try
                {
                    int value=desired?1:0;
                    int hr=DwmSetWindowAttribute(hwnd,attr,ref value,4);
                    if(hr>=0)previous=mode=="Follow"?null:desired;
                    else failures.Add("DWM Peek attribute "+attr+" HRESULT 0x"+hr.ToString("X8"));
                }
                catch(DllNotFoundException){failures.Add("DWM unavailable");}
                catch(EntryPointNotFoundException){failures.Add("DWM Peek API unavailable");}
            }
            Set(11,mode=="Suppress",ref _disallow);
            Set(12,mode=="KeepVisible",ref _exclude);
            string? failure=failures.Count==0?null:string.Join("; ",failures.Distinct());
            if(failure!=null&&failure!=_lastFailure)RotatingLogger.Write(failure);
            _lastFailure=failure;
            Status=failure!=null?"DWM request incomplete":!admitted?"Suspended / Follow Windows":
                mode=="Follow"?"Follow Windows":"DWM requests accepted: "+mode+" (set-only)";
        }
    }
#if !SIGNATURE_COMPOSITION_PREVIEW
    private sealed class SecondaryLease
    {
        internal IntPtr Handle;
        internal readonly AeroBackdropLease Lease=new();
    }
    private static readonly ConditionalWeakTable<Form, SecondaryLease> Owned = new();
    private static void ForgetSecondaryHandle(object? sender,EventArgs e)
    {
        if(sender is Form form)Owned.Remove(form);
    }
#endif
    internal static bool Requested
    {
        get
        {
            try { return StartStudioPreferences.Read().RestoreWindowsAero; }
            catch (Exception ex) { RotatingLogger.Write("Windows Aero preference: "+ex.Message); return false; }
        }
    }
    internal static bool MaterialPermitted => WindowsPlatformCapabilities.IsSupportedHost &&
        !MotionDesk.Appearance.AppearanceService.IsolatedRun && !RuntimeSessionPolicy.IsTerminating &&
        !SafeModeService.IsSafeMode && !SystemInformation.HighContrast && !SystemInformation.TerminalServerSession &&
        !AppActivity.Snapshot.Locked && !AppActivity.Snapshot.Remote && !WindowsUpdateGuard.RequiresReview && !WindowsUpdateGuard.RuntimeHold &&
        Opsis.UI.GlassEnvironment.TransparencyEnabled;
    internal static bool Effective => Requested && MaterialPermitted;

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int size);
    private static bool TryRead(IntPtr h,out int value)
    {
        value=0;
        try { return DwmGetWindowAttribute(h,38,out value,4)>=0 && value is >=0 and <=4; }
        catch(DllNotFoundException){return false;}catch(EntryPointNotFoundException){return false;}
    }
    internal static void ApplySecondary(Form f)
    {
        if (!f.IsHandleCreated || f.IsDisposed || f.Disposing) return;
#if SIGNATURE_COMPOSITION_PREVIEW
        // Single shared per-form owner for primary Glass and secondary EPIFANEIA.
        Opsis.UI.GlassBackdrop.ApplySecondary(f, Effective);
#else
        // HandleDestroyed is the generation boundary, not the numeric HWND.
        // Reinstall one static handler only; the weak table does not root forms.
        f.HandleDestroyed-=ForgetSecondaryHandle;
        f.HandleDestroyed+=ForgetSecondaryHandle;
        var handle=f.Handle;
        var state=Owned.GetValue(f,_=>new SecondaryLease());
        if(state.Handle!=handle){state.Lease.Reset();state.Handle=handle;}
        bool CurrentGeneration()=>!f.IsDisposed&&!f.Disposing&&f.IsHandleCreated&&f.Handle==handle&&
            Owned.TryGetValue(f,out var live)&&ReferenceEquals(live,state);
        int? Read()=>CurrentGeneration()&&TryRead(handle,out int value)?value:null;
        bool Write(int value)=>CurrentGeneration()&&GlassBlur.TryApplySystemBackdrop(handle,value);
        state.Lease.Refresh(Effective,Read(),Write,Read);
#endif
    }
}
