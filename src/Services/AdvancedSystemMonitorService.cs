using System.Diagnostics;
using System.Net.NetworkInformation;

namespace MotionDesk.Services;

public readonly record struct AdvancedMetrics(double CpuPercent, double AvailableMemoryMb, double TotalMemoryMb, double NetworkDownKbps, double NetworkUpKbps, int ProcessCount, string BatteryMode)
{
    public bool CpuValid { get; init; }
    public bool NetworkValid { get; init; }
    public bool ProcessCountValid { get; init; }
    public double? DownloadReading => NetworkValid && double.IsFinite(NetworkDownKbps) && NetworkDownKbps >= 0 ? NetworkDownKbps : null;
    public double? UploadReading => NetworkValid && double.IsFinite(NetworkUpKbps) && NetworkUpKbps >= 0 ? NetworkUpKbps : null;
    public int? ProcessReading => ProcessCountValid && ProcessCount >= 0 ? ProcessCount : null;
    public double? CpuReading => CpuValid && ResourceEvidence.Valid(CpuPercent) ? CpuPercent : null;
    public double? RamReading => ResourceEvidence.RamUsed(AvailableMemoryMb, TotalMemoryMb);
}

public sealed class AdvancedSystemMonitorService
{
    private static readonly Lazy<AdvancedSystemMonitorService> Lazy = new(() => new());
    public static AdvancedSystemMonitorService Instance => Lazy.Value;
    // Stable NetworkInterface.Id (GUID), not display Name (which Windows can rename).
    private readonly Dictionary<string, (long Down, long Up)> _adapterCounters = new(StringComparer.OrdinalIgnoreCase);
    private long? _lastNetwork;
    private bool _networkBaselineComplete;
    private DateTime _lastSnapshot = DateTime.MinValue;
    private AdvancedMetrics _cached;
    private int? _processCount;
    private DateTime _lastProcessCount = DateTime.MinValue;

    // Το Process.GetProcesses() δημιουργεί ένα Process object ανά διεργασία (εκατοντάδες, ανά
    // δευτερόλεπτο, από κάθε widget) και δεν γίνονταν ποτέ Dispose — συνεχής πίεση στο GC/handles.
    // Ο αριθμός διεργασιών δεν χρειάζεται ανανέωση πιο συχνά από κάθε 5s.
    private int? GetProcessCount(DateTime now)
    {
        if ((now - _lastProcessCount).TotalSeconds < 5 && _lastProcessCount != DateTime.MinValue) return _processCount;
        Process[]? procs = null;
        try { procs = Process.GetProcesses(); _processCount = procs.Length; }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        { _processCount = null; }
        finally { if (procs != null) foreach (var p in procs) p.Dispose(); }
        _lastProcessCount = now;
        return _processCount;
    }

    public AdvancedMetrics GetSnapshot()
    {
        lock (_snapshotLock) return ReadSnapshot();
    }

    // Only a complete interval over the same active interface IDs is a measured
    // aggregate. A reconnect, reset, failed baseline or first sample is a gap.
    internal static (double Down, double Up)? CalculateNetworkRate(
        IReadOnlyDictionary<string,(long Down,long Up)> previous,
        IReadOnlyDictionary<string,(long Down,long Up)> current, double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < .25 || seconds > 30 ||
            previous.Count != current.Count) return null;
        double down = 0, up = 0;
        foreach (var pair in current)
        {
            if (!previous.TryGetValue(pair.Key, out var before) ||
                before.Down < 0 || before.Up < 0 ||
                pair.Value.Down < before.Down || pair.Value.Up < before.Up) return null;
            down += (pair.Value.Down - before.Down) / 1024d / seconds;
            up += (pair.Value.Up - before.Up) / 1024d / seconds;
        }
        return double.IsFinite(down) && double.IsFinite(up) ? (down,up) : null;
    }

    private readonly object _snapshotLock = new();
    private AdvancedMetrics ReadSnapshot()
    {
        var now = DateTime.UtcNow;
        if (_lastSnapshot != DateTime.MinValue && (now - _lastSnapshot).TotalMilliseconds < 750)
            return _cached;

        var basic = SystemMonitorService.Instance.GetSnapshot();
        var current = new Dictionary<string, (long Down, long Up)>(StringComparer.OrdinalIgnoreCase);
        bool complete = true;
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                try
                {
                    if (string.IsNullOrWhiteSpace(ni.Id)) { complete = false; continue; }
                    var stats = ni.GetIPv4Statistics();
                    if (stats.BytesReceived < 0 || stats.BytesSent < 0 ||
                        !current.TryAdd(ni.Id, (stats.BytesReceived, stats.BytesSent))) complete = false;
                }
                catch (NetworkInformationException) { complete = false; }
                catch (NotSupportedException) { complete = false; }
            }
        }
        catch (NetworkInformationException) { complete = false; }
        catch (NotSupportedException) { complete = false; }
        long timestamp = Stopwatch.GetTimestamp();
        double seconds = _lastNetwork is long previousTime ? Stopwatch.GetElapsedTime(previousTime, timestamp).TotalSeconds : 0;
        var rate = _networkBaselineComplete && complete
            ? CalculateNetworkRate(_adapterCounters, current, seconds) : null;
        _adapterCounters.Clear();
        foreach (var counter in current) _adapterCounters.Add(counter.Key, counter.Value);
        _networkBaselineComplete = complete;
        _lastNetwork = timestamp;

        int? processCount = GetProcessCount(now);
        _cached = new AdvancedMetrics(
            basic.CpuPercent, basic.AvailableMemoryMb, basic.TotalMemoryMb,
            rate?.Down ?? 0, rate?.Up ?? 0, processCount ?? 0,
            PerformanceModeManager.GetRecommendedMode())
        {
            CpuValid = basic.CpuValid, NetworkValid = rate.HasValue, ProcessCountValid = processCount.HasValue
        };
        _lastSnapshot = now;
        return _cached;
    }
}
