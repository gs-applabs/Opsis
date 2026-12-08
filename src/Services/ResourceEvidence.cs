using System;
namespace MotionDesk.Services;

// Shared validity rules, no sampling or additional resource owner.
internal static class ResourceEvidence
{
    internal enum LoadState { Unknown, Calm, Over }
    internal static bool Valid(double? value) =>
        value is double n && double.IsFinite(n) && n >= 0 && n <= 100;

    internal static double? RamUsed(double available, double total) =>
        double.IsFinite(total) && double.IsFinite(available) && total > 0 && available >= 0 && available <= total
            ? (1 - available / total) * 100 : null;

    internal static LoadState Evaluate(double? cpu, double? gpu, double? ram,
        double cpuLimit, double gpuLimit, double ramLimit, int margin)
    {
        bool unknown = false;
        bool Over(double? value, double limit)
        {
            if (limit <= 0) return false;
            if (!Valid(value)) { unknown = true; return false; }
            return value!.Value > Math.Max(0, limit - margin);
        }
        if (Over(cpu, cpuLimit) || Over(gpu, gpuLimit) || Over(ram, ramLimit)) return LoadState.Over;
        return unknown ? LoadState.Unknown : LoadState.Calm;
    }
}
