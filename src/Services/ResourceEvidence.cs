using System;
using System.Collections.Generic;
namespace MotionDesk.Services;

// Shared validity rules, no sampling or additional resource owner.
internal static class ResourceEvidence
{
    internal enum LoadState { Unknown, Calm, Over }

    // Cooperative elapsed-time cap: always allow one item, then yield until
    // the next existing timer tick. A single slow synchronous item cannot
    // be preempted safely. The rotating cursor avoids starving later items.
    internal static int RunBudgetedBatch<T>(IReadOnlyList<T> items, ref int next,
        TimeSpan budget, Action<T> work, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(work);
        if (budget <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(budget));
        if (items.Count == 0) { next = 0; return 0; }
        clock ??= TimeProvider.System;
        long began = clock.GetTimestamp();
        next = Math.Clamp(next, 0, items.Count - 1);
        int processed = 0;
        while (processed < items.Count)
        {
            int index = next;
            next = (next + 1) % items.Count;
            work(items[index]);
            processed++;
            if (clock.GetElapsedTime(began) >= budget) break;
        }
        return processed;
    }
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
            // Zero is the explicit disabled threshold; malformed configuration
            // must not masquerade as calm or release a safety hold.
            if (limit == 0) return false;
            if (!double.IsFinite(limit) || limit < 0 || limit > 100 ||
                margin < 0 || margin > 100 || !Valid(value))
            { unknown = true; return false; }
            return value!.Value > Math.Max(0, limit - margin);
        }
        if (Over(cpu, cpuLimit) || Over(gpu, gpuLimit) || Over(ram, ramLimit)) return LoadState.Over;
        return unknown ? LoadState.Unknown : LoadState.Calm;
    }
}
