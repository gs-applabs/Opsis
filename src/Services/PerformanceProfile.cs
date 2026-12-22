using System;
using System.Collections.Generic;

namespace MotionDesk.Services
{
    /// <summary>The parts of Opsis that scale with the machine. Each can be forced to its own tier in the settings.</summary>
    public enum PerfFeature { Wallpaper, Widgets, DeskStrip, DeskContainers, Clock, SystemMonitor, Effects }

    /// <summary>
    /// ONE table of what each hardware tier allows (the single place to tune), and the rules that pick the tier a feature really uses:
    /// the detected/forced base tier, lowered while the machine is under pressure (<see cref="PerformanceGovernor"/>), unless that feature has its own override.
    /// </summary>
    public sealed record PerformanceProfile(
        HardwareTier Tier,
        int WallpaperFps,          // frame cap of the canvas wallpapers
        double RenderScale,        // 1 = full resolution, 0.5 = quarter of the pixels (wallpaper canvas / mirrors)
        int WaveLayers,
        int GlowBlur,
        bool Shading,
        int MaxWebViews,           // WebView2 wallpaper windows alive at the same time (one per monitor)
        double RefreshScale,       // multiplier on the refresh interval of widgets / system monitor (2 = half as often)
        bool BlurEffects,          // Mica / acrylic / blur-behind
        bool Animations,           // dock magnification, container animations, decorative pulses
        bool HardwareDecode,       // let WebView2 / Media Foundation use the GPU for video
        bool Allow3D)              // the future 3D wallpaper (Low = static fallback)
    {
        public static PerformanceProfile For(HardwareTier tier) => tier switch
        {
            HardwareTier.Low => new(HardwareTier.Low, 15, 0.5, 2, 0, false, 1, 2.5, false, false, true, false),
            HardwareTier.High => new(HardwareTier.High, 60, 1.0, 4, 30, true, 4, 1.0, true, true, true, true),
            _ => new(HardwareTier.Balanced, 30, 1.0, 3, 16, true, 2, 1.0, true, true, true, false),
        };

        /// <summary>The profile one feature uses right now: its own override if the user set one, otherwise the effective tier (base tier lowered by the governor).</summary>
        public static PerformanceProfile ForFeature(PerfFeature feature)
        {
            var own = FeatureOverride(feature);
            return For(own ?? PerformanceGovernor.EffectiveTier);
        }

        /// <summary>Interval of a timer after the profile of its feature is applied: slower on weaker tiers, never below the base.</summary>
        public static int Interval(PerfFeature feature, int baseMs) => (int)Math.Round(baseMs * ForFeature(feature).RefreshScale);

        // These are actual scheduling/render limits consumed by existing owners.
        // They are not per-service CPU or RAM attribution estimates.
        internal int WallpaperPixelBudget => Tier switch
        {
            HardwareTier.Low => 1280 * 720,
            HardwareTier.High => 3840 * 2160,
            _ => 1920 * 1080
        };
        internal int CustomWidgetRefreshMs => (int)Math.Round(1000 * RefreshScale);
        internal int CustomWidgetWorkMs => Tier switch { HardwareTier.Low => 12, HardwareTier.High => 24, _ => 16 };
        internal int DeskStripPollMs => Tier == HardwareTier.Low ? 3500 : 1500;
        internal int DeskStripAnimationMs => Animations ? 16 : 33;

        // AppSettings.Peek is the sole read cache, invalidated after each durable Save.
        public static HardwareTier? FeatureOverride(PerfFeature feature)
        {
            try
            {
                var map = AppSettings.Peek().PerfFeatureTier;
                return map != null && map.TryGetValue(feature.ToString(), out var raw) &&
                    Enum.TryParse<HardwareTier>(raw, out var tier) && Enum.IsDefined(tier) ? tier : null;
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); return null; }
        }

        public static void SetFeatureOverride(PerfFeature feature, HardwareTier? tier)
        {
            if (!Enum.IsDefined(feature) || (tier.HasValue && !Enum.IsDefined(tier.Value)))
                throw new ArgumentOutOfRangeException(nameof(tier));
            AppSettings.Update(a =>
            {
                a.PerfFeatureTier ??= new Dictionary<string, string>();
                if (tier == null) a.PerfFeatureTier.Remove(feature.ToString()); else a.PerfFeatureTier[feature.ToString()] = tier.Value.ToString();
            });
            PerformanceGovernor.RaiseChanged();
        }
    }

    /// <summary>One sample of how busy the machine is (percent, 0-100). Null = not measured.</summary>
    public readonly record struct LoadSample(double? Cpu, double? Gpu, double? Ram, bool OnBattery, bool LowBattery);

    /// <summary>
    /// Dynamic scaling: when the machine stays under pressure for 10 s the effective tier drops one step (never below Low); it climbs back one step
    /// after the load has stayed calm for 45 s. The two thresholds and the different delays are the hysteresis that keeps it from flickering.
    /// Disabled while the user forces a tier (Settings -> Performance) or switched dynamic scaling off.
    /// </summary>
    public static class PerformanceGovernor
    {
        public static readonly TimeSpan DegradeAfter = TimeSpan.FromSeconds(10);
        public static readonly TimeSpan RestoreAfter = TimeSpan.FromSeconds(45);

        public static event Action<HardwareTier>? EffectiveChanged;

        private static readonly object Sync = new();
        private static int _drop;                    // how many steps below the base tier
        private static DateTime? _pressureSince, _calmSince;
        private static System.Threading.Timer? _timer;
        private static bool _started;
        private static int _generation, _sampling;

        private static bool Above(double? value, double limit) => ResourceEvidence.Valid(value) && value!.Value > limit;
        private static bool Below(double? value, double limit) => ResourceEvidence.Valid(value) && value!.Value < limit;

        public static bool IsPressure(LoadSample s) =>
            Above(s.Cpu, 88) || Above(s.Gpu, 92) || Above(s.Ram, 92) || s.LowBattery;

        // Missing CPU/RAM evidence cannot justify restoring higher rendering quality.
        // GPU is optional for the existing lightweight system sampler.
        public static bool IsCalm(LoadSample s) =>
            Below(s.Cpu, 60) && Below(s.Ram, 85) && (s.Gpu == null || Below(s.Gpu, 75)) && !s.LowBattery;

        /// <summary>The tier after lowering <paramref name="baseTier"/> by <paramref name="drop"/> steps.</summary>
        public static HardwareTier Lower(HardwareTier baseTier, int drop) => (HardwareTier)Math.Max(0, (int)baseTier - Math.Max(0, drop));

        public static HardwareTier EffectiveTier
        {
            get { lock (Sync) return Lower(HardwareProfileService.CurrentTier, _drop); }
        }

        /// <summary>Pure state step (testable): returns the new drop after one sample taken at <paramref name="now"/>.</summary>
        internal static int Step(int drop, HardwareTier baseTier, LoadSample s, DateTime now, ref DateTime? pressureSince, ref DateTime? calmSince)
        {
            int maxDrop = (int)baseTier;               // Low cannot go lower
            if (IsPressure(s))
            {
                calmSince = null; pressureSince ??= now;
                if (drop < maxDrop && now - pressureSince >= DegradeAfter) { drop++; pressureSince = now; }
            }
            else if (IsCalm(s))
            {
                pressureSince = null; calmSince ??= now;
                if (drop > 0 && now - calmSince >= RestoreAfter) { drop--; calmSince = now; }
            }
            else { pressureSince = null; calmSince = null; }      // in between: hold the current level
            return drop;
        }

        public static bool Enabled => HardwareProfileService.GetOverride() == null && AppSettings.Peek().PerfDynamic;

        internal static bool NeedsSampler(bool enabled, HardwareTier tier, bool safeMode) =>
            enabled && tier != HardwareTier.Low && !safeMode;

        internal enum AdaptiveState { Disabled, Forced, LowTier, SafeMode, SessionPaused, NotScheduled, Scheduled }
        internal sealed record PolicySnapshot(HardwareTier BaseTier, HardwareTier EffectiveTier, AdaptiveState State,
            HardwareTier Widgets, HardwareTier DeskStrip, HardwareTier Effects, HardwareTier SystemMonitor);

        internal static AdaptiveState DescribeState(bool saved, bool forced, HardwareTier tier,
            bool safeMode, bool permitted, bool scheduled)
        {
            if (safeMode) return AdaptiveState.SafeMode;
            if (forced) return AdaptiveState.Forced;
            if (!saved) return AdaptiveState.Disabled;
            if (tier == HardwareTier.Low) return AdaptiveState.LowTier;
            if (!permitted) return AdaptiveState.SessionPaused;
            return scheduled ? AdaptiveState.Scheduled : AdaptiveState.NotScheduled;
        }

        // Read-only projection of the existing governor and configuration.
        // "Scheduled" describes timer ownership, not a measured reduction or sensor reading.
        internal static PolicySnapshot CapturePolicy()
        {
            lock (Sync)
            {
                var tier = HardwareProfileService.CurrentTier;
                var effective = Lower(tier, _drop);
                var state = DescribeState(AppSettings.Peek().PerfDynamic,
                    HardwareProfileService.GetOverride().HasValue, tier,
                    SafeModeService.IsSafeMode, SessionSamplingAllowed, _started && _timer != null);
                HardwareTier Feature(PerfFeature f) => PerformanceProfile.FeatureOverride(f) ?? effective;
                return new(tier,effective,state,Feature(PerfFeature.Widgets),Feature(PerfFeature.DeskStrip),
                    Feature(PerfFeature.Effects),Feature(PerfFeature.SystemMonitor));
            }
        }

        internal static bool SessionSamplingAllowed => RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.AdaptiveSampling);
        internal static void ReconcileSession() => RefreshSampler();
        internal static int DropWithoutSampler(int currentDrop, bool eligible) => eligible ? currentDrop : 0;

        /// <summary>Feeds one sample (called by the sampling timer, or by tests through <see cref="Step"/>).</summary>
        public static void Feed(LoadSample s, DateTime now)
        {
            HardwareTier before, after;
            lock (Sync)
            {
                before = Lower(HardwareProfileService.CurrentTier, _drop);
                if (!Enabled) { _drop = 0; _pressureSince = _calmSince = null; }
                else if (SessionSamplingAllowed) _drop = Step(_drop, HardwareProfileService.CurrentTier, s, now, ref _pressureSince, ref _calmSince);
                after = Lower(HardwareProfileService.CurrentTier, _drop);
            }
            if (before != after) CoreEventDispatch.Publish(EffectiveChanged, after, ex => System.Diagnostics.Debug.WriteLine(ex));
        }

        public static void RaiseChanged() => CoreEventDispatch.Publish(EffectiveChanged, EffectiveTier, ex => System.Diagnostics.Debug.WriteLine(ex));

        /// <summary>Maintain one optional, non-overlapping sampler while adaptive scaling can act.</summary>
        public static void Start()
        {
            lock (Sync)
            {
                if (_started || RuntimeSessionPolicy.IsTerminating) return;
                _started = true;
                HardwareProfileService.ProfileChanged += OnProfileChanged;
                AppSettings.SettingsSaved += RefreshSampler;
            }
            RefreshSampler();
        }

        public static void Stop()
        {
            lock (Sync)
            {
                if (!_started) return;
                _started = false;
                HardwareProfileService.ProfileChanged -= OnProfileChanged;
                AppSettings.SettingsSaved -= RefreshSampler;
                _generation++;
                _timer?.Dispose(); _timer = null;
                _drop = 0; _pressureSince = _calmSince = null;
            }
        }

        internal static void StopForHost()
        {
            Stop();
            // The generation check makes old callbacks inert. Drain any
            // in-flight native sample outside Sync; never wait holding its lock.
            if (!SpinWait.SpinUntil(() => Volatile.Read(ref _sampling) == 0, TimeSpan.FromSeconds(2)))
                throw new TimeoutException("Performance sampler did not drain within two seconds.");
        }

        private static void OnProfileChanged(HardwareTier _)
        {
            lock (Sync) { _drop = 0; _pressureSince = _calmSince = null; }
            RefreshSampler();
            RaiseChanged();
        }

        private static void RefreshSampler()
        {
            bool changed = false;
            HardwareTier tier;
            lock (Sync)
            {
                if (!_started) return;
                tier = HardwareProfileService.CurrentTier;
                bool eligible = NeedsSampler(Enabled, tier, SafeModeService.IsSafeMode);
                if (!eligible || !SessionSamplingAllowed)
                {
                    if (_timer != null) { _generation++; _timer.Dispose(); _timer = null; }
                    // A session pause must not raise quality while the machine is under pressure.
                    // Only a genuinely disabled/forced/low-tier profile resets the drop.
                    int retained = DropWithoutSampler(_drop, eligible);
                    changed = _drop != retained;
                    _drop = retained; _pressureSince = _calmSince = null;
                }
                else if (_timer == null)
                {
                    int generation = ++_generation;
                    _timer = new System.Threading.Timer(_ => Sample(generation), null, 2000, 2000);
                }
            }
            if (changed) CoreEventDispatch.Publish(EffectiveChanged, tier, ex => System.Diagnostics.Debug.WriteLine(ex));
        }

        private static void Sample(int generation)
        {
            if (Interlocked.Exchange(ref _sampling, 1) != 0) return;
            try
            {
                lock (Sync) { if (!_started || generation != _generation || !Enabled || !SessionSamplingAllowed) return; }
                var m = SystemMonitorService.Instance.GetSnapshot();
                double? ram = m.RamUsedPercent;
                var p = System.Windows.Forms.SystemInformation.PowerStatus;
                bool onBattery = p.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline;
                bool low = onBattery && p.BatteryLifePercent > 0 && p.BatteryLifePercent < 0.2f;
                HardwareTier before, after;
                lock (Sync)
                {
                    if (!_started || generation != _generation || !Enabled || !SessionSamplingAllowed) return;
                    var tier = HardwareProfileService.CurrentTier;
                    before = Lower(tier, _drop);
                    _drop = Step(_drop, tier, new LoadSample(m.CpuValid ? m.CpuPercent : null, null, ram, onBattery, low),
                        DateTime.UtcNow, ref _pressureSince, ref _calmSince);
                    after = Lower(tier, _drop);
                }
                if (before != after && !RuntimeSessionPolicy.IsTerminating)
                    CoreEventDispatch.Publish(EffectiveChanged, after, ex => System.Diagnostics.Debug.WriteLine(ex));
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            finally { Volatile.Write(ref _sampling, 0); }
        }
    }
}
