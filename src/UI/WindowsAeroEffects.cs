using System.Runtime.CompilerServices;
using MotionDesk.Services;

namespace MotionDesk.UI;

// Independent preference: no changes to Start, shell owner, wallpaper or taskbar.
// Modern DWM material is requested only on OPSIS-owned windows; native content
// can remain opaque. High contrast and safe mode always take precedence.
internal static class WindowsAeroEffects
{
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
    private sealed class Applied { }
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
        !SafeModeService.IsSafeMode && !SystemInformation.HighContrast &&
        Opsis.UI.GlassEnvironment.TransparencyEnabled;
    internal static bool Effective => Requested && MaterialPermitted;

    internal static void ApplySecondary(Form f)
    {
        if (!f.IsHandleCreated || f.IsDisposed) return;
        if (Effective)
        {
            if (GlassBlur.TryApplySystemBackdrop(f.Handle,3))
                Owned.GetValue(f,_=>new Applied());
        }
        else if (Owned.TryGetValue(f,out _))
        {
            if (GlassBlur.TryApplySystemBackdrop(f.Handle,1)) Owned.Remove(f);
        }
    }
}
