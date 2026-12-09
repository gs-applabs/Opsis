using NAudio.CoreAudioApi;

namespace MotionDesk.Services
{
    // Wraps the WASAPI master peak meter of the default render (output) device,
    // so wallpapers/widgets can react to whatever audio the system is currently playing.
    // Ξαναδιαβάζει την προεπιλεγμένη συσκευή εξόδου ανά ~5s: πριν κρατούσε για πάντα τη συσκευή της
    // στιγμής δημιουργίας, οπότε μετά από αλλαγή εξόδου (ακουστικά/Bluetooth/HDMI) ο δείκτης έμενε στο 0.
    public class AudioPeakService : System.IDisposable
    {
        private static readonly System.TimeSpan RefreshEvery = System.TimeSpan.FromSeconds(5);
        private readonly MMDeviceEnumerator? _enumerator;
        private MMDevice? _device;
        private string? _deviceId;
        private bool _disposed;
        private System.DateTime _lastResolve = System.DateTime.MinValue;

        public AudioPeakService()
        {
            if (RuntimeSessionPolicy.IsTerminating) return;
            try { _enumerator = new MMDeviceEnumerator(); }
            catch (System.Runtime.InteropServices.COMException) { _enumerator = null; }
            ResolveDevice();
        }

        private void ResolveDevice()
        {
            _lastResolve = System.DateTime.UtcNow;
            if (_disposed || RuntimeSessionPolicy.IsTerminating || _enumerator == null) return;
            MMDevice? current = null;
            try
            {
                current = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                string id = current.ID;
                if (id == _deviceId) return;
                var old = _device;
                _device = current; _deviceId = id; current = null;
                old?.Dispose();
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                var failed = _device;
                _device = null; _deviceId = null;
                failed?.Dispose();
            }
            finally { current?.Dispose(); }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            var device = _device;
            _device = null; _deviceId = null;
            try { device?.Dispose(); }
            finally { _enumerator?.Dispose(); }
        }

        public float GetPeak()
        {
            if (_disposed || RuntimeSessionPolicy.IsTerminating) return 0f;
            if (System.DateTime.UtcNow - _lastResolve > RefreshEvery) ResolveDevice();
            try
            {
                return _device?.AudioMeterInformation?.MasterPeakValue ?? 0f;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // Η συσκευή αφαιρέθηκε/άλλαξε — ξαναδοκιμάζουμε στο επόμενο poll.
                var failed = _device;
                _device = null; _deviceId = null; // same endpoint ID may now require a fresh COM wrapper
                try { failed?.Dispose(); } catch (System.Runtime.InteropServices.COMException) { }
                _lastResolve = System.DateTime.MinValue;
                return 0f;
            }
        }
    }
}
