using System;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace MotionDesk.Services
{
    // Πραγματικός multi-band equalizer (όχι προσομοίωση από ένα peak value): καταγράφει το
    // system audio output μέσω WASAPI loopback, τρέχει FFT σε κάθε buffer και ομαδοποιεί τα
    // bins σε N λογαριθμικές ζώνες συχνότητας (έτσι ακριβώς δουλεύουν οι περισσότεροι equalizers
    // — η μουσική ενέργεια κατανέμεται λογαριθμικά, όχι γραμμικά). Το NAudio.Dsp.FastFourierTransform
    // υπάρχει ήδη μέσα στο NAudio.Core (ήδη transitive dependency του NAudio.Wasapi που έχουμε) —
    // δεν χρειάστηκε νέο πακέτο.
    public sealed class AudioSpectrumService : IDisposable
    {
        private const int FftLength = 1024;
        private readonly int _m = (int)Math.Log(FftLength, 2.0);

        private readonly float[] _samples = new float[FftLength];
        private float[]? _leftSamples, _rightSamples;
        private bool _stereoReady;
        private bool _acquired;
        private bool _disposed;
        // A manually selected microphone is PRIVATE to this spectrum consumer.
        // Other widgets continue to use the shared system-output loopback.
        private readonly VisualizerInputCapture? _privateInput;
        private static readonly double[] Hamming = Enumerable.Range(0, FftLength)
            .Select(i => 0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (FftLength - 1))).ToArray();
        private readonly Complex[] _fftBuffer = new Complex[FftLength];

        public int BandCount { get; }
        private readonly float[] _bands;
        private int _captureGeneration = -1;
        private float _resumeFade = 1f;
        private readonly int[] _bandBinEdges;
        public bool IsAvailable => !_disposed && !RuntimeSessionPolicy.IsTerminating && _acquired && (_privateInput?.IsAvailable ?? SharedLoopbackCapture.IsAvailable);
        public bool HasRecentSignal => !_disposed && !RuntimeSessionPolicy.IsTerminating && _acquired && (_privateInput?.HasRecentSignal ?? SharedLoopbackCapture.HasRecentSignal);

        // "Audio Enhancement" — ζητήθηκε ρητά, εμπνευσμένο από τη ΛΟΓΙΚΗ του FXSound (github.com/
        // fxsound2/fxsound-app), όχι αντιγραφή: το FXSound τρέχει σαν system-wide Audio Processing
        // Object (APO) καταχωρημένο στον driver graph των Windows — πραγματική αλλαγή του ήχου
        // ΟΛΩΝ των εφαρμογών απαιτεί ακριβώς αυτόν τον μηχανισμό (ή εικονική κάρτα ήχου), κανένα
        // από τα δύο δεν είναι εφικτό μέσα σε μια συνεδρία .NET/WinForms χωρίς signed driver
        // component — ΔΕΝ προσποιούμαστε ότι το κάνουμε. Αυτό που είναι πραγματικό και δουλεύει:
        // configurable per-band κέρδος (ίδια ιδέα με τα presets ενός equalizer) εφαρμοσμένο στην
        // ΗΔΗ ζωντανή ανάλυση φάσματος (WASAPI loopback) — αλλάζει πραγματικά το πώς αποδίδεται/
        // απεικονίζεται ο ήχος στον visualizer, με πραγματικά δεδομένα, όχι fake.
        public float[] BandGains { get; }
        // Το δεύτερο στοιχείο είναι κλειδί τοπικοποίησης (Preset.<όνομα>.Desc), όχι κείμενο.
        public static readonly (string Name, string DescriptionKey)[] Presets =
        {
            ("Flat", "Preset.Flat.Desc"),
            ("Bass Boost", "Preset.BassBoost.Desc"),
            ("Treble Boost", "Preset.TrebleBoost.Desc"),
            ("Vocal Boost", "Preset.VocalBoost.Desc"),
            ("Loudness", "Preset.Loudness.Desc"),
        };

        public AudioSpectrumService(int bandCount = 20, string? privateInputDeviceId = null)
        {
            if(bandCount is <1 or >128)throw new ArgumentOutOfRangeException(nameof(bandCount));
            BandCount = bandCount;
            _bands = new float[bandCount];
            BandGains = new float[bandCount];
            Array.Fill(BandGains, 1f);
            _bandBinEdges = BuildLogBandEdges(bandCount, FftLength / 2);

            if (RuntimeSessionPolicy.IsTerminating) { _disposed = true; return; }
            if (string.IsNullOrWhiteSpace(privateInputDeviceId))
                SharedLoopbackCapture.Acquire(); // shared default OUTPUT for ordinary widgets
            else
                _privateInput = new VisualizerInputCapture(privateInputDeviceId); // isolated microphone
            _acquired = true;
        }

        internal static int[] BuildLogBandEdges(int bandCount, int totalBins)
        {
            if(bandCount<1 || totalBins<bandCount+2)throw new ArgumentOutOfRangeException(nameof(bandCount));
            var edges = new int[bandCount + 1];
            double logMin = Math.Log(2);
            double logMax = Math.Log(totalBins);
            for (int i = 0; i <= bandCount; i++)
            {
                double t = (double)i / bandCount;
                edges[i] = (int)Math.Round(Math.Exp(logMin + t * (logMax - logMin)));
            }
            // Reserve one FFT bin for every remaining band; no empty high-frequency bands.
            for (int i=1;i<=bandCount;i++)
                edges[i]=Math.Clamp(edges[i],edges[i-1]+1,totalBins-(bandCount-i));
            return edges;
        }

        // Επιστρέφει BandCount τιμές 0..1 (dB-scaled). Αν το loopback capture απέτυχε να
        // αρχικοποιηθεί (π.χ. καμία συσκευή ήχου), επιστρέφει όλα μηδέν αντί να πετάξει exception
        // — ο caller απλά βλέπει επίπεδες μπάρες, όχι crash.
        public float[] GetBands() => GetBands(false);

        internal float[] GetBands(bool stereoRequested)
        {
            if (_disposed || !_acquired || RuntimeSessionPolicy.IsTerminating) { ClearFrame(); return _bands; }

            // Bluetooth/HDMI device reconnect: fade from silence into the new live
            // FFT stream, without a flash of full-height spectrum bars.
            int generation = _privateInput?.Generation ?? SharedLoopbackCapture.Generation;
            if (generation != _captureGeneration)
            {
                _captureGeneration = generation;
                _resumeFade = 0f;
            }
            _stereoReady = false;
            if (stereoRequested && _privateInput == null)
            {
                _leftSamples ??= new float[FftLength]; _rightSamples ??= new float[FftLength];
            }
            else { if (_leftSamples != null) Array.Clear(_leftSamples); if (_rightSamples != null) Array.Clear(_rightSamples); }
            bool captured = _privateInput != null ? _privateInput.CopyLatest(_samples) :
                SharedLoopbackCapture.CopyLatest(_samples, stereoRequested ? _leftSamples : null, stereoRequested ? _rightSamples : null, out _stereoReady);
            if (!captured)
            {
                ClearFrame();
                return _bands;
            }
            {
                for (int i = 0; i < FftLength; i++)
                {
                    double window = Hamming[i];
                    _fftBuffer[i].X = (float)(_samples[i] * window);
                    _fftBuffer[i].Y = 0;
                }
            }

            FastFourierTransform.FFT(true, _m, _fftBuffer);

            for (int b = 0; b < BandCount; b++)
            {
                int startBin = Math.Max(1, _bandBinEdges[b]);
                int endBin = Math.Min(FftLength / 2, _bandBinEdges[b + 1]);
                double sumMag = 0;
                int count = 0;
                for (int bin = startBin; bin < endBin; bin++)
                {
                    float re = _fftBuffer[bin].X, im = _fftBuffer[bin].Y;
                    sumMag += Math.Sqrt(re * re + im * im);
                    count++;
                }
                double mag = count > 0 ? sumMag / count : 0;

                // dB-scale mapping: -60dB..0dB -> 0..1, τυπική αναλογία για audio visualizers.
                double db = 20 * Math.Log10(mag + 1e-6);
                float gain=float.IsFinite(BandGains[b])?Math.Clamp(BandGains[b],0f,4f):1f;
                double level = (db + 60) / 60.0 * gain;
                _bands[b] = (float)Math.Clamp(level * _resumeFade, 0.0, 1.0);
            }

            _resumeFade = Math.Min(1f, _resumeFade + 0.10f);
            return _bands;
        }

        private void ClearFrame()
        {
            Array.Clear(_bands);
            Array.Clear(_samples);
            Array.Clear(_fftBuffer);
            _stereoReady = false;
            if (_leftSamples != null) Array.Clear(_leftSamples);
            if (_rightSamples != null) Array.Clear(_rightSamples);
        }

        // Read after GetBands(), so the canvas spectrum and oscilloscope use the same captured samples.
        internal const int VisualizerFrequencyLength = FftLength / 2;
        internal const int VisualizerWaveformLength = 256;

        internal (byte[] Frequency, byte[] Waveform) GetVisualizerFrame()
        {
            var frequency = new byte[VisualizerFrequencyLength];
            var waveform = new byte[VisualizerWaveformLength];
            CopyVisualizerFrame(frequency, waveform);
            return (frequency, waveform);
        }

        // Caller-owned reusable buffers; the existing renderer's single-flight gate
        // prevents reuse while an asynchronous frame is still being serialized.
        internal void CopyVisualizerFrame(byte[] frequency, byte[] waveform)
        {
            if (frequency.Length != VisualizerFrequencyLength || waveform.Length != VisualizerWaveformLength)
                throw new ArgumentException("Unexpected visualizer buffer size.");
            if (_disposed || !_acquired || RuntimeSessionPolicy.IsTerminating)
            {
                Array.Clear(frequency);
                Array.Fill(waveform, (byte)128);
                return;
            }
            for (int i = 0; i < frequency.Length; i++)
            {
                float real = _fftBuffer[i].X, imaginary = _fftBuffer[i].Y;
                double db = 20 * Math.Log10(Math.Sqrt(real * real + imaginary * imaginary) + 1e-7);
                frequency[i] = (byte)Math.Clamp((db + 82) * 255 / 72, 0, 255);
            }
            for (int i = 0; i < waveform.Length; i++)
                waveform[i] = (byte)Math.Clamp(Math.Round(128 * (1 + _samples[i * FftLength / waveform.Length])), 0, 255);
        }

        internal bool CopyStereoVisualizerFrame(byte[] left, byte[] right)
        {
            if (left.Length != VisualizerWaveformLength || right.Length != VisualizerWaveformLength)
                throw new ArgumentException("Unexpected stereo visualizer buffer size.");
            if (_disposed || !_acquired || RuntimeSessionPolicy.IsTerminating || !_stereoReady || _privateInput != null || _leftSamples == null || _rightSamples == null)
            {
                Array.Fill(left, (byte)128); Array.Fill(right, (byte)128); return false;
            }
            for (int i = 0; i < left.Length; i++)
            {
                int index = i * FftLength / left.Length;
                left[i] = (byte)Math.Clamp(Math.Round(128 * (1 + _leftSamples[index])), 0, 255);
                right[i] = (byte)Math.Clamp(Math.Round(128 * (1 + _rightSamples[index])), 0, 255);
            }
            return true;
        }

        // Υπολογίζει την καμπύλη κέρδους ανά ζώνη για ένα preset — οι χαμηλές ζώνες (index 0) =
        // μπάσα, οι υψηλές (index BandCount-1) = πρίμα, λογαριθμικά κατανεμημένες (ίδια σύμβαση
        // με το BuildLogBandEdges παραπάνω).
        public void ApplyPreset(string presetName)
        {
            for (int b = 0; b < BandCount; b++)
            {
                double t = b / (double)Math.Max(1, BandCount - 1); // 0 = πιο μπάσο, 1 = πιο πρίμο
                BandGains[b] = presetName switch
                {
                    "Bass Boost" => (float)(1.0 + 0.9 * Math.Max(0, 1 - t * 2.2)),
                    "Treble Boost" => (float)(1.0 + 0.9 * Math.Max(0, (t - 0.45) * 1.8)),
                    "Vocal Boost" => (float)(1.0 + 0.7 * Math.Exp(-Math.Pow((t - 0.5) * 3.2, 2))),
                    "Loudness" => (float)(1.0 + 0.55 * Math.Max(0, 1 - t * 2.0) + 0.45 * Math.Max(0, (t - 0.55) * 2.2)),
                    _ => 1f, // "Flat"
                };
            }
        }

        internal void SetActive(bool active)
        {
            if (_disposed || _acquired == active || active && RuntimeSessionPolicy.IsTerminating) return;
            if (_privateInput != null) _privateInput.SetActive(active);
            else if (active) SharedLoopbackCapture.Acquire();
            else SharedLoopbackCapture.Release();
            _acquired = active;
            if (!active) { ClearFrame(); _captureGeneration = -1; }
        }

        public void Dispose()
        {
            if (_disposed) return;
            try { SetActive(false); }
            finally { _disposed = true; _acquired = false; ClearFrame(); _privateInput?.Dispose(); }
        }
    }
}
