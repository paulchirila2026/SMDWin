using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;

namespace SMDWin.Services
{
    /// <summary>
    /// Counts how often a named piece of work runs and how long it takes in total (wall time on the calling thread).
    /// The CPU-WATCH line prints the totals once a minute, so the expensive part shows up in the log without a profiler.
    /// </summary>
    public static class CostMeter
    {
        private sealed class Slot { public long Count; public long Ticks; }
        private static readonly ConcurrentDictionary<string, Slot> _slots = new();

        /// <summary>Records one run that started at <paramref name="startTimestamp"/> (Stopwatch.GetTimestamp()).</summary>
        public static void Add(string name, long startTimestamp)
        {
            try
            {
                long d = Stopwatch.GetTimestamp() - startTimestamp;
                var s = _slots.GetOrAdd(name, _ => new Slot());
                System.Threading.Interlocked.Increment(ref s.Count);
                System.Threading.Interlocked.Add(ref s.Ticks, d);
            }
            catch (Exception ex) { AppLogger.Debug($"CostMeter: {ex.Message}"); }
        }

        /// <summary>"name N× total ms" for every slot since the last call, busiest first; resets the counters.</summary>
        public static string TakeReport(double seconds)
        {
            try
            {
                var parts = _slots
                    .Select(kv => (kv.Key, n: System.Threading.Interlocked.Exchange(ref kv.Value.Count, 0),
                                   ms: System.Threading.Interlocked.Exchange(ref kv.Value.Ticks, 0) * 1000.0 / Stopwatch.Frequency))
                    .Where(x => x.n > 0)
                    .OrderByDescending(x => x.ms)
                    .Select(x => $"{x.Key} {x.n}× {x.ms:F0} ms ({x.ms / (seconds * 10):F1}% of one core)");
                string r = string.Join(", ", parts);
                return r.Length == 0 ? "none" : r;
            }
            catch (Exception ex) { return "unavailable: " + ex.Message; }
        }
    }
}
