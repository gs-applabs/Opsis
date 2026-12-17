using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace MotionDesk.Services
{
    /// <summary>Native Windows controls for P0 mouse and screen saver; no shell hooks.</summary>
    public static class DesktopEffects
    {
        private const uint SpiGetMouseTrails = 0x005E;
        private const uint SpiSetMouseTrails = 0x005D;
        private const uint PersistAndBroadcast = 0x03;
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool Spi(uint action, uint value, ref int data, uint flags);

        // Documented SPI values; explicit per-user changes, never an automatic
        // override of accessibility or another shell profile.
        private const uint GetArrange=0x0082, SetArrange=0x0083, GetAnimation=0x0048, SetAnimation=0x0049;
        [StructLayout(LayoutKind.Sequential)]
        private struct AnimationInfo { public uint Size; public int MinAnimate; }
        [DllImport("user32.dll", EntryPoint="SystemParametersInfoW", SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SpiValue(uint action,uint value,IntPtr data,uint flags);
        [DllImport("user32.dll", EntryPoint="SystemParametersInfoW", SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SpiAnimation(uint action,uint value,ref AnimationInfo data,uint flags);
        private static void RequireAeroWrite()
        {
            if (MotionDesk.Appearance.AppearanceService.IsolatedRun || !WindowsPlatformCapabilities.IsSupportedHost ||
                SafeModeService.IsSafeMode || RuntimeSessionPolicy.IsTerminating ||
                WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold || SystemInformation.HighContrast)
                throw new InvalidOperationException("Windows visual settings unavailable in this session.");
        }
        public static bool GetWindowArrangement()
        {
            int value=0;
            if(!Spi(GetArrange,0,ref value,0)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            return value!=0;
        }
        public static bool GetMinimizeAnimation()
        {
            var a=new AnimationInfo{Size=(uint)Marshal.SizeOf<AnimationInfo>()};
            if(!SpiAnimation(GetAnimation,a.Size,ref a,0)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            return a.MinAnimate!=0;
        }
        private static void WriteArrangement(bool enabled)
        {
            if(!SpiValue(SetArrange,0,enabled?new IntPtr(1):IntPtr.Zero,PersistAndBroadcast))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        private static void WriteAnimation(bool enabled)
        {
            var a=new AnimationInfo{Size=(uint)Marshal.SizeOf<AnimationInfo>(),MinAnimate=enabled?1:0};
            if(!SpiAnimation(SetAnimation,a.Size,ref a,PersistAndBroadcast))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        internal static void ApplyAeroNativeOptions(bool observedSnap,bool observedAnimation,bool snap,bool animation)
        {
            RequireAeroWrite();
            var before=new Dictionary<string,bool>{{"Snap",observedSnap},{"Animation",observedAnimation}};
            var next=new Dictionary<string,bool>{{"Snap",snap},{"Animation",animation}};
            bool Read(string id)=>id=="Snap"?GetWindowArrangement():GetMinimizeAnimation();
            void Write(string id,bool value) { if(id=="Snap") WriteArrangement(value); else WriteAnimation(value); }
            // Reuse the shared verified transaction. Reject stale dialog values
            // and preserve external edits during rollback.
            foreach(var pair in before)
                if(Read(pair.Key)!=pair.Value) throw new InvalidOperationException("Windows settings changed; reload them before applying.");
            ShellPreferenceTransaction.Apply(before,next,Read,Write,RequireAeroWrite);
        }

        // Per-user Explorer preference, NOT the administrative policy. No
        // assumption about Windows' default when the value is absent.
        private const string ShakePath=@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        private const string ShakeValue="DisallowShaking";
        private const string ShakePolicyPath=@"Software\Policies\Microsoft\Windows\Explorer";
        private const string ShakePolicyValue="NoWindowMinimizingShortcuts";
        public static bool ShakeManaged()
        {
            foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})
            {
                using var key=hive.OpenSubKey(ShakePolicyPath);
                if(key?.GetValue(ShakePolicyValue)!=null)return true;
            }
            return false;
        }
        public static int? ReadShakePreference()
        {
            using var key=Registry.CurrentUser.OpenSubKey(ShakePath);
            var raw=key?.GetValue(ShakeValue,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            if(raw==null)return null;
            if(raw is not int value || value is not (0 or 1) || key!.GetValueKind(ShakeValue)!=RegistryValueKind.DWord)
                throw new InvalidDataException("Unsupported native Shake preference.");
            return value;
        }
        private static void RequireShakeWrite()
        {
            RequireAeroWrite();
            if(ShakeManaged())throw new InvalidOperationException("Aero Shake is managed by Windows policy.");
            OpsisModCompatibility.RequireDirectNativeWrite("Explorer");
        }
        private static void WriteShakePreference(int? value)
        {
            if(value==null)
            {
                using var key=Registry.CurrentUser.OpenSubKey(ShakePath,true);
                key?.DeleteValue(ShakeValue,false);
            }
            else
            {
                using var key=Registry.CurrentUser.CreateSubKey(ShakePath);
                key.SetValue(ShakeValue,value.Value,RegistryValueKind.DWord);
            }
        }
        internal static void ApplyShakePreference(int? observed,int? requested)
        {
            if(requested is not (null or 0 or 1))throw new ArgumentOutOfRangeException(nameof(requested));
            RequireShakeWrite();
            if(ReadShakePreference()!=observed)throw new InvalidOperationException("Aero Shake changed outside OPSIS; refresh first.");
            ShellPreferenceTransaction.Apply(new Dictionary<string,int?>{{ShakeValue,observed}},
                new Dictionary<string,int?>{{ShakeValue,requested}},_=>ReadShakePreference(),
                (_,v)=>WriteShakePreference(v),RequireShakeWrite);
            // Explorer may cache the preference. No restart or policy override;
            // settings UI is the supported route to confirm behavior.
        }

        public static int GetMouseTrails()
        {
            int value = 0;
            if (!Spi(SpiGetMouseTrails, 0, ref value, 0))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            return value;
        }
        public static void SetMouseTrails(int count)
        {
            // 0 disables Windows native pointer trails; 2-16 are accepted so previously configured trail lengths can be restored.
            if (count != 0 && (count < 2 || count > 16))
                throw new ArgumentOutOfRangeException(nameof(count));
            int unused = 0;
            if (!Spi(SpiSetMouseTrails, (uint)count, ref unused, PersistAndBroadcast))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        public static bool CanPreviewSystemScreenSaver()
        {
            return ResolveSystemScreenSaver() != null;
        }

        public static void PreviewSystemScreenSaver()
        {
            var file = ResolveSystemScreenSaver()
                ?? throw new InvalidOperationException("No built-in system screen saver is configured.");
            // Never execute arbitrary paths read from the user's registry.
            Process.Start(new ProcessStartInfo(file, "/s") { UseShellExecute = false });
        }

        private static string? ResolveSystemScreenSaver()
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            var configured = (key?.GetValue("SCRNSAVE.EXE") as string)?.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(configured)) return null;
            var system32 = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.System));
            var full = Path.GetFullPath(Path.IsPathRooted(configured)
                ? configured : Path.Combine(system32, configured));
            // Only Microsoft system-directory savers, never paths in user-writable locations.
            if (!string.Equals(Path.GetDirectoryName(full), system32, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetExtension(full), ".scr", StringComparison.OrdinalIgnoreCase)
                || !File.Exists(full)) return null;
            return full;
        }

        public static void OpenMouseSettings() => Open("ms-settings:mousetouchpad");
        public static void OpenScreenSaverSettings()
        {
            Process.Start(new ProcessStartInfo("control.exe", "desk.cpl,,@screensaver") { UseShellExecute = true });
        }
        private static void Open(string uri) => Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
    }
}
