using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace SMDWin.Services
{
    /// <summary>
    /// 21.12: checks the processor one logical core at a time. The test thread is pinned to the core (SetThreadAffinityMask)
    /// and runs, for a few seconds each:
    ///  - a fixed chain of multiply-adds (FMA) compared bit for bit with the answer computed at the start;
    ///  - a SHA-256 of fixed data compared with its known hash;
    ///  - a cache walk: a 4 MB table filled from a fixed seed, read in a pseudo-random order, its sum compared with the sum
    ///    computed at the start (exercises L2 / L3 and the memory controller).
    /// Each core gets its error count and its speed; a core much slower than the other cores of its kind (P or E) is named.
    /// A whole-processor stress test can hide one bad core among many good ones — this is the test that finds it.
    /// </summary>
    public static class CpuCoreCheck
    {
        public sealed class CoreResult
        {
            public int Index { get; init; }
            public string Kind { get; init; } = "";       // "P", "E" or "" when the processor has one kind
            public double OpsPerSec { get; set; }
            public int Errors { get; set; }
            public bool Skipped { get; set; }             // could not be pinned (more than 64 logical cores, group > 0)
            public bool Slow { get; set; }                // under 80 % of the median of its kind
        }

        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] private static extern UIntPtr SetThreadAffinityMask(IntPtr hThread, UIntPtr mask);

        private const int CacheLen = 1 << 20;   // 1 M ints = 4 MB

        public static Task<List<CoreResult>> RunAsync(double secondsPerCore, IProgress<(int Core, int Total)>? progress, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<List<CoreResult>>();
            var t = new Thread(() =>
            {
                try { tcs.SetResult(Run(secondsPerCore, progress, ct)); }
                catch (Exception ex) { tcs.SetException(ex); }
            }) { IsBackground = true, Name = "SMDWin-CoreCheck", Priority = ThreadPriority.Normal };
            t.Start();
            return tcs.Task;
        }

        private static List<CoreResult> Run(double secondsPerCore, IProgress<(int, int)>? progress, CancellationToken ct)
        {
            int n = Environment.ProcessorCount;
            IReadOnlyList<CpuTopologyService.CoreKind> kinds = Array.Empty<CpuTopologyService.CoreKind>();
            try { kinds = CpuTopologyService.GetPerCoreKinds(); } catch { }
            bool hybrid = kinds.Distinct().Count() > 1 && kinds.Count == n;

            // known answers, computed once before the run
            float[]? fmaGolden = Fma.IsSupported ? CpuStressor.FmaCheckBlock() : null;
            var shaData = new byte[64 * 1024]; new Random(4242).NextBytes(shaData);
            byte[] shaGolden = SHA256.HashData(shaData);
            var table = new int[CacheLen]; var rnd = new Random(777);
            for (int i = 0; i < CacheLen; i++) table[i] = rnd.Next();
            long cacheGolden = CacheWalk(table);

            var results = new List<CoreResult>();
            IntPtr me = GetCurrentThread();
            try
            {
                for (int c = 0; c < n && !ct.IsCancellationRequested; c++)
                {
                    progress?.Report((c + 1, n));
                    var r = new CoreResult
                    {
                        Index = c,
                        Kind = hybrid ? (kinds[c] == CpuTopologyService.CoreKind.Efficiency ? "E" : "P") : "",
                    };
                    results.Add(r);
                    if (c >= 64 || SetThreadAffinityMask(me, (UIntPtr)(1UL << c)) == UIntPtr.Zero) { r.Skipped = true; continue; }
                    Thread.Sleep(20);   // let the scheduler move the thread
                    long ops = 0;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    while (sw.Elapsed.TotalSeconds < secondsPerCore && !ct.IsCancellationRequested)
                    {
                        if (fmaGolden != null && !CpuStressor.SameBits(CpuStressor.FmaCheckBlock(), fmaGolden)) r.Errors++;
                        if (!SHA256.HashData(shaData).AsSpan().SequenceEqual(shaGolden)) r.Errors++;
                        if (CacheWalk(table) != cacheGolden) r.Errors++;
                        ops++;
                    }
                    r.OpsPerSec = ops / Math.Max(0.001, sw.Elapsed.TotalSeconds);
                }
            }
            finally
            {
                // back to all cores
                try { SetThreadAffinityMask(me, (UIntPtr)(n >= 64 ? ulong.MaxValue : (1UL << n) - 1)); } catch { }
            }

            // a core much slower than the others of its kind
            foreach (var g in results.Where(x => !x.Skipped && x.OpsPerSec > 0).GroupBy(x => x.Kind))
            {
                var speeds = g.Select(x => x.OpsPerSec).OrderBy(v => v).ToList();
                double median = speeds[speeds.Count / 2];
                foreach (var x in g) x.Slow = speeds.Count >= 2 && x.OpsPerSec < median * 0.8;
            }
            AppLogger.Info("CPU per-core check: {0}", string.Join(" · ", results.Select(x =>
                $"#{x.Index}{x.Kind} {(x.Skipped ? "skipped" : $"{x.OpsPerSec:F1}/s err {x.Errors}{(x.Slow ? " SLOW" : "")}")}")));
            return results;
        }

        /// <summary>Reads the table in a fixed pseudo-random order (each step depends on the value read) and sums it.</summary>
        private static long CacheWalk(int[] t)
        {
            long sum = 0; uint idx = 1;
            for (int i = 0; i < 400_000; i++)
            {
                int v = t[idx & (CacheLen - 1)];
                sum += v;
                idx = idx * 1664525u + 1013904223u + (uint)v;
            }
            return sum;
        }
    }
}
