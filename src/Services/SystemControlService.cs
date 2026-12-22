using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace MotionDesk.Services
{
    public sealed class PowerPlanInfo
    {
        public Guid Guid { get; init; }
        public string Name { get; init; } = "";
        public bool IsActive { get; init; }
    }

    // Backing service for the "Quick Settings" widget (ήχος/φωτεινότητα/σχέδιο ενέργειας σε ένα
    // πάνελ) — για το widget γρήγορων ρυθμίσεων. Κάθε κομμάτι
    // χρησιμοποιεί ήδη τεκμηριωμένα APIs, όχι κάτι εύθραυστο/χωρίς επίσημη υποστήριξη.
    public static class SystemControlService
    {
        // ---- Ήχος (NAudio, ήδη εξάρτηση του project — IAudioEndpointVolume στο προεπιλεγμένο
        // audio endpoint, το ίδιο που αλλάζει και ο μίκτης έντασης των Windows) ----
        private static MMDevice? GetDefaultRenderDevice()
        {
            if (RuntimeSessionPolicy.IsTerminating) return null;
            try
            {
                using var en = new MMDeviceEnumerator();
                return en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            }
            catch (Exception) { return null; }
        }

        public static float GetVolume()
        {
            using var dev = GetDefaultRenderDevice();
            try { return dev?.AudioEndpointVolume.MasterVolumeLevelScalar ?? 0f; }
            catch (Exception) { return 0f; }
        }

        internal static bool ValidVolume(float value) => float.IsFinite(value) && value >= 0f && value <= 1f;

        // Both values from one actual default render endpoint.
        internal static (float Volume, bool Muted, bool Available) GetVolumeSnapshot()
        {
            using var dev = GetDefaultRenderDevice();
            try
            {
                if (dev == null) return (0f, false, false);
                var endpoint = dev.AudioEndpointVolume;
                float value = endpoint.MasterVolumeLevelScalar;
                return ValidVolume(value) ? (value, endpoint.Mute, true) : (0f, false, false);
            }
            catch (Exception) { return (0f, false, false); }
        }

        public static void SetVolume(float scalar01)
        {
            using var dev = GetDefaultRenderDevice();
            try { if (dev != null) dev.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(scalar01, 0f, 1f); }
            catch (Exception) { }
        }

        // A slider gesture has one endpoint owner, not two or three enumerators.
        internal static void SetVolumeAndUnmute(float scalar01)
        {
            using var dev = GetDefaultRenderDevice();
            try
            {
                if (dev == null) return;
                var endpoint = dev.AudioEndpointVolume;
                endpoint.MasterVolumeLevelScalar = Math.Clamp(scalar01, 0f, 1f);
                if (scalar01 > 0 && endpoint.Mute) endpoint.Mute = false;
            }
            catch (Exception) { }
        }

        internal static void ToggleMute()
        {
            using var dev = GetDefaultRenderDevice();
            try
            {
                if (dev == null) return;
                var endpoint = dev.AudioEndpointVolume;
                endpoint.Mute = !endpoint.Mute;
            }
            catch (Exception) { }
        }

        public static bool GetMute()
        {
            using var dev = GetDefaultRenderDevice();
            try { return dev?.AudioEndpointVolume.Mute ?? false; }
            catch (Exception) { return false; }
        }

        public static void SetMute(bool mute)
        {
            using var dev = GetDefaultRenderDevice();
            try { if (dev != null) dev.AudioEndpointVolume.Mute = mute; }
            catch (Exception) { }
        }

        // ---- Φωτεινότητα οθόνης (WMI, root\WMI\WmiMonitorBrightness(Methods)) — λειτουργεί μόνο
        // για οθόνες που εκθέτουν αυτή την κλάση (σχεδόν πάντα laptop panels· σπάνια εξωτερικές
        // οθόνες μέσω DDC/CI). Αν δεν υπάρχει καμία instance, η κάρτα απλώς κρύβει το slider —
        // ίδιο μοτίβο "αν δεν υποστηρίζεται, κρύψου" με τα Dependencies της εφαρμογής.
        public static bool IsBrightnessSupported() => GetBrightnessSnapshot().HasValue;

        // A missing WMI provider is not a real 50% brightness reading.
        internal static int? GetBrightnessSnapshot()
        {
            if (RuntimeSessionPolicy.IsTerminating) return null;
            try
            {
                using var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightness");
                using var results = searcher.Get();
                foreach (ManagementObject mo in results)
                    using (mo) return Math.Clamp(Convert.ToInt32(mo["CurrentBrightness"]), 0, 100);
            }
            catch (Exception) { }
            return null;
        }

        // Preserve the historical fallback for existing callers; the widget uses the nullable snapshot.
        public static int GetBrightness() => GetBrightnessSnapshot() ?? 50;

        public static void SetBrightness(int percent0To100)
        {
            if (RuntimeSessionPolicy.IsTerminating) return;
            try
            {
                int v = Math.Clamp(percent0To100, 0, 100);
                using var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
                using var results = searcher.Get();
                foreach (ManagementObject mo in results)
                    using (mo) mo.InvokeMethod("WmiSetBrightness", new object[] { 0 /* timeout */, (byte)v });
            }
            catch (Exception) { }
        }

        // Native power policy APIs: no subprocess per widget refresh, no
        // localized console parsing or redirected pipe/process handles.
        private const uint AccessScheme = 16, NoMoreItems = 259, MoreData = 234;
        public static List<PowerPlanInfo> GetPowerPlans()
        {
            var plans = new List<PowerPlanInfo>();
            if (RuntimeSessionPolicy.IsTerminating) return plans;
            try
            {
                Guid? active = ReadActivePowerPlan();
                for (uint index = 0; index < 4096; index++)
                {
                    var bytes = new byte[16];
                    uint length = (uint)bytes.Length;
                    uint result = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, AccessScheme, index, bytes, ref length);
                    if (result == NoMoreItems) break;
                    if (result != 0 || length != 16) break;
                    var guid = new Guid(bytes);
                    plans.Add(new PowerPlanInfo { Guid = guid, Name = ReadPowerPlanName(guid), IsActive = active == guid });
                }
            }
            catch (Exception) { }
            return plans;
        }

        private static Guid? ReadActivePowerPlan()
        {
            IntPtr pointer = IntPtr.Zero;
            try
            {
                return PowerGetActiveScheme(IntPtr.Zero, out pointer) == 0 && pointer != IntPtr.Zero
                    ? Marshal.PtrToStructure<Guid>(pointer) : null;
            }
            finally { if (pointer != IntPtr.Zero) LocalFree(pointer); }
        }

        private static string ReadPowerPlanName(Guid guid)
        {
            uint size = 0;
            uint result = PowerReadFriendlyName(IntPtr.Zero, ref guid, IntPtr.Zero, IntPtr.Zero, null, ref size);
            if ((result != 0 && result != MoreData) || size < 2 || size > 65536) return guid.ToString();
            var bytes = new byte[(int)size];
            result = PowerReadFriendlyName(IntPtr.Zero, ref guid, IntPtr.Zero, IntPtr.Zero, bytes, ref size);
            if (result != 0 || size > bytes.Length || size % 2 != 0) return guid.ToString();
            string name = System.Text.Encoding.Unicode.GetString(bytes, 0, (int)size).TrimEnd('\0');
            return string.IsNullOrWhiteSpace(name) ? guid.ToString() : name;
        }

        public static void SetActivePowerPlan(Guid guid)
        {
            if (RuntimeSessionPolicy.IsTerminating) return;
            try { _ = PowerSetActiveScheme(IntPtr.Zero, ref guid); }
            catch (Exception) { }
        }

        [DllImport("powrprof.dll")]
        private static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr subgroup, uint access, uint index, [Out] byte[] buffer, ref uint size);
        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr guid);
        [DllImport("powrprof.dll")]
        private static extern uint PowerReadFriendlyName(IntPtr root, ref Guid scheme, IntPtr subgroup, IntPtr setting, [Out] byte[]? buffer, ref uint size);
        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);
    }
}
