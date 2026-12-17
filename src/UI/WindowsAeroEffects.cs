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
    private sealed record Applied(IntPtr Handle,int Before,bool Yielded=false);
    private static readonly ConditionalWeakTable<Form, Applied> Owned = new();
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
        !AppActivity.Snapshot.Locked && !WindowsUpdateGuard.RequiresReview && !WindowsUpdateGuard.RuntimeHold &&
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
        if (!f.IsHandleCreated || f.IsDisposed) return;
        if (Owned.TryGetValue(f,out var old) && old.Handle!=f.Handle) {Owned.Remove(f);old=null;}
        if (!TryRead(f.Handle,out int current)) return;
        if (Effective)
        {
            if(old!=null)
            {
                if(!old.Yielded&&current!=3){Owned.Remove(f);Owned.Add(f,old with {Yielded=true});}
                return; // do not fight a later change by another owner
            }
            if(current is not (0 or 1))return; // preserve an explicit competing material
            if(GlassBlur.TryApplySystemBackdrop(f.Handle,3))
            {
                // Remember an accepted request even if immediate readback is unavailable.
                Owned.Add(f,new Applied(f.Handle,current));
                if(TryRead(f.Handle,out int actual)&&actual!=3)
                {Owned.Remove(f);Owned.Add(f,new Applied(f.Handle,current,true));}
            }
        }
        else if (old!=null)
        {
            if(old.Yielded||current!=3){Owned.Remove(f);return;}
            if(GlassBlur.TryApplySystemBackdrop(f.Handle,old.Before)&&TryRead(f.Handle,out int restored)&&restored==old.Before)
                Owned.Remove(f);
        }
    }
}
