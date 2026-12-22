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

        internal sealed record AudioReading(string Id, float Volume, bool Muted);

        internal static AudioReading? GetVolumeTarget()
        {
            using var dev = GetDefaultRenderDevice();
            try
            {
                if (dev == null) return null;
                var endpoint = dev.AudioEndpointVolume;
                float value = endpoint.MasterVolumeLevelScalar;
                return ValidVolume(value) && !string.IsNullOrWhiteSpace(dev.ID)
                    ? new AudioReading(dev.ID, value, endpoint.Mute) : null;
            }
            catch (Exception) { return null; }
        }

        // Preserve the existing shape for callers that only need a display readout.
        internal static (float Volume, bool Muted, bool Available) GetVolumeSnapshot()
        {
            var reading = GetVolumeTarget();
            return reading == null ? (0f, false, false) : (reading.Volume, reading.Muted, true);
        }

        internal static bool SameAudioReading(AudioReading? expected, AudioReading? actual, bool checkVolume, bool checkMute) =>
            expected != null && actual != null && !string.IsNullOrWhiteSpace(expected.Id)
            && string.Equals(expected.Id, actual.Id, StringComparison.Ordinal)
            && ValidVolume(expected.Volume) && ValidVolume(actual.Volume)
            && (!checkVolume || Math.Abs(expected.Volume - actual.Volume) <= .005f)
            && (!checkMute || expected.Muted == actual.Muted);

        public static void SetVolume(float scalar01)
        {
            using var dev = GetDefaultRenderDevice();
            try { if (dev != null && float.IsFinite(scalar01)) dev.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(scalar01, 0f, 1f); }
            catch (Exception) { }
        }

        // Preserve the existing slider's positive-volume unmute behavior, but
        // never apply a previously displayed endpoint's values to a new device.
        internal static bool TrySetVolumeAndUnmute(AudioReading expected, float scalar01)
        {
            if (RuntimeSessionPolicy.IsTerminating || !ValidVolume(scalar01)) return false;
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                var endpoint = device.AudioEndpointVolume;
                AudioReading ReadDevice() => new(device.ID, endpoint.MasterVolumeLevelScalar, endpoint.Mute);
                bool StillDefault()
                {
                    if (RuntimeSessionPolicy.IsTerminating) return false;
                    using var active = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                    return string.Equals(active.ID, expected.Id, StringComparison.Ordinal);
                }
                if (!StillDefault() || !SameAudioReading(expected, ReadDevice(), true, true)) return false;
                endpoint.MasterVolumeLevelScalar = scalar01;
                bool requestedMute = scalar01 > 0f ? false : expected.Muted;
                var afterVolume = new AudioReading(expected.Id, scalar01, expected.Muted);
                if (!StillDefault() || !SameAudioReading(afterVolume, ReadDevice(), true, true)) return false;
                if (requestedMute != expected.Muted) endpoint.Mute = requestedMute;
                return StillDefault() && SameAudioReading(new AudioReading(expected.Id, scalar01, requestedMute), ReadDevice(), true, true);
            }
            catch (Exception) { return false; }
        }

        internal static bool TryToggleMute(AudioReading expected)
        {
            if (RuntimeSessionPolicy.IsTerminating) return false;
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                var endpoint = device.AudioEndpointVolume;
                var current = new AudioReading(device.ID, endpoint.MasterVolumeLevelScalar, endpoint.Mute);
                if (!SameAudioReading(expected,current,false,true) || RuntimeSessionPolicy.IsTerminating) return false;
                using (var active = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
                    if (!string.Equals(active.ID,expected.Id,StringComparison.Ordinal)) return false;
                if (endpoint.Mute != expected.Muted) return false;
                endpoint.Mute = !expected.Muted;
                using var readback = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                return string.Equals(readback.ID,expected.Id,StringComparison.Ordinal) && readback.AudioEndpointVolume.Mute == !expected.Muted;
            }
            catch (Exception) { return false; }
        }

        internal static void SetVolumeAndUnmute(float scalar01)
        {
            var target = GetVolumeTarget();
            if (target != null && float.IsFinite(scalar01)) _ = TrySetVolumeAndUnmute(target, Math.Clamp(scalar01, 0f, 1f));
        }

        internal static void ToggleMute()
        {
            var target = GetVolumeTarget();
            if (target != null) _ = TryToggleMute(target);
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

        // A single slider may address only one unambiguous active WMI monitor.
        // InstanceName is the WMI key, not a display ordinal or friendly name.
        internal sealed record BrightnessReading(string Instance, int Percent);

        internal static BrightnessReading? SelectBrightnessTarget(IEnumerable<BrightnessReading> readings)
        {
            var candidates = readings.Take(2).ToArray();
            if (candidates.Length != 1) return null;
            var target = candidates[0];
            return !string.IsNullOrWhiteSpace(target.Instance) && target.Percent >= 0 && target.Percent <= 100
                ? target : null;
        }

        internal static bool SameBrightnessReading(BrightnessReading? expected, BrightnessReading? actual) =>
            expected != null && actual != null && string.Equals(expected.Instance, actual.Instance, StringComparison.OrdinalIgnoreCase)
            && expected.Percent == actual.Percent;

        internal static BrightnessReading? GetBrightnessTarget()
        {
            if (RuntimeSessionPolicy.IsTerminating) return null;
            try
            {
                var readings = new List<BrightnessReading>();
                using var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightness");
                using var results = searcher.Get();
                foreach (ManagementObject mo in results)
                    using (mo)
                    {
                        if (mo["Active"] is not bool active) return null;
                        if (!active) continue;
                        if (mo["InstanceName"] is not string instance || mo["CurrentBrightness"] == null) return null;
                        readings.Add(new BrightnessReading(instance, Convert.ToInt32(mo["CurrentBrightness"])));
                        if (readings.Count > 1) return null;
                    }
                return SelectBrightnessTarget(readings);
            }
            catch (Exception) { return null; }
        }

        internal static int? GetBrightnessSnapshot() => GetBrightnessTarget()?.Percent;

        // Preserve the historical fallback for existing callers; the widget uses the nullable target.
        public static int GetBrightness() => GetBrightnessSnapshot() ?? 50;

        public static void SetBrightness(int percent0To100)
        {
            var target = GetBrightnessTarget();
            if (target != null) _ = TrySetBrightness(target, Math.Clamp(percent0To100, 0, 100));
        }

        internal static bool TrySetBrightness(BrightnessReading expected, int percent)
        {
            if (RuntimeSessionPolicy.IsTerminating || percent < 0 || percent > 100) return false;
            try
            {
                if (!SameBrightnessReading(expected, GetBrightnessTarget())) return false;
                string? methodPath = null;
                using var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
                using var results = searcher.Get();
                foreach (ManagementObject mo in results)
                    using (mo)
                    {
                        if (mo["Active"] is not bool active) return false;
                        if (!active || !string.Equals(mo["InstanceName"] as string, expected.Instance, StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (methodPath != null) return false; // duplicate method owner: do not guess
                        methodPath = mo.Path.Path;
                    }
                if (string.IsNullOrWhiteSpace(methodPath)) return false;
                using var target = new ManagementObject(methodPath);
                target.Get();
                if (target["Active"] is not true || !string.Equals(target["InstanceName"] as string, expected.Instance, StringComparison.OrdinalIgnoreCase)
                    || RuntimeSessionPolicy.IsTerminating || !SameBrightnessReading(expected, GetBrightnessTarget())) return false;
                var code = target.InvokeMethod("WmiSetBrightness", new object[] { 0u, (byte)percent });
                if (code == null || Convert.ToUInt32(code) != 0) return false;
                var actual = GetBrightnessTarget();
                return SameBrightnessReading(new BrightnessReading(expected.Instance, percent), actual);
            }
            catch (Exception) { return false; }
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

        // The widget must not overwrite an external plan change after its dropdown was rendered.
        internal static bool CanSelectPowerPlan(Guid? expectedActive, Guid? actualActive, Guid requested, IEnumerable<PowerPlanInfo> plans) =>
            expectedActive.HasValue && expectedActive.Value != Guid.Empty && actualActive == expectedActive &&
            requested != Guid.Empty && plans.Count(p => p.Guid == requested) == 1;

        internal static bool TrySetActivePowerPlan(Guid expectedActive, Guid requested)
        {
            if (RuntimeSessionPolicy.IsTerminating) return false;
            try
            {
                var plans = GetPowerPlans();
                if (!CanSelectPowerPlan(expectedActive, ReadActivePowerPlan(), requested, plans)) return false;
                if (requested == expectedActive) return true;
                if (RuntimeSessionPolicy.IsTerminating || ReadActivePowerPlan() != expectedActive) return false;
                return PowerSetActiveScheme(IntPtr.Zero, ref requested) == 0 && ReadActivePowerPlan() == requested;
            }
            catch (Exception) { return false; }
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
