using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace SMDWin.Services
{
    public static class RamFullScanService
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public const int ChunkSizeMB = 256;
        public const int MinFreeHeadroomMB = 1536; // always keep at least 1.5 GB free
        private const double TargetFraction = 0.75;  // target 75% of the currently free memory

        public class ChunkResult
        {
            public int Index;
            public int SizeMB;
            public bool Passed;
            public long Errors;
        }

        /// <summary>21.12: the first wrong words found (sector, offset in the sector, read / expected, test) — at most 10.</summary>
        public static System.Collections.Concurrent.ConcurrentQueue<string> FirstErrors { get; } = new();
        private static void Rec(int sector, long word, uint got, uint want, string test)
        {
            if (FirstErrors.Count >= 10) return;
            FirstErrors.Enqueue($"sector {sector} (+{ChunkSizeMB} MB × {sector}) offset 0x{word * 4:X8}: read 0x{got:X8}, expected 0x{want:X8}, bits 0x{got ^ want:X8} · {test}");
        }

        public class FullScanProgress
        {
            public int ChunkIndex;      // the current sector (0-based), or the number of finished sectors when IsFinished
            public int TotalChunks;
            public int ChunkSizeMB   = RamFullScanService.ChunkSizeMB;
            public int TargetTotalMB;
            public string PatternName = "";
            public double PercentDone;
            public long   ErrorCount;
            public string StatusText  = "";
            public bool   IsFinished;
            /// <summary>21.12: the run did not cover what it planned (stopped by the user, or memory ran out) — never a pass,
            /// whatever the error count. The errors found before the stop are kept.</summary>
            public bool   Incomplete;
            /// <summary>How much memory was really verified (GB) and what share of the installed memory that is.</summary>
            public double VerifiedGB;
            public double CoveragePct;
            public bool   Passed => IsFinished && !Incomplete && ErrorCount == 0;
            /// <summary>Set ONLY when a sector has just finished — the UI adds it to the sector map (WrapPanel of coloured squares)
            /// without keeping a separate history.</summary>
            public ChunkResult? FinishedChunk;
        }

        /// <summary>The share of the installed memory that a test covered (Windows itself and the programs keep the rest).</summary>
        public static double Coverage(double testedMB)
        {
            try
            {
                var ms = new MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MEMORYSTATUSEX>() };
                if (GlobalMemoryStatusEx(ref ms) && ms.ullTotalPhys > 0) return Math.Min(100, testedMB * 1048576.0 * 100 / ms.ullTotalPhys);
            }
            catch { }
            return 0;
        }

        /// <summary>How many MB are free NOW according to Windows (not the .NET GC — GlobalMemoryStatusEx reflects real physical
        /// memory, which is what matters for a test that must not cause swapping).</summary>
        public static long GetAvailablePhysicalMB()
        {
            var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (!GlobalMemoryStatusEx(ref status)) return 0;
            return (long)(status.ullAvailPhys / (1024 * 1024));
        }

        /// <summary>Computes the test target (MB) from the current free memory, applying the fraction + safety headroom described
        /// above. Exposed separately so the UI can show "will test ~X GB" BEFORE starting the test.</summary>
        public static long ComputeTargetMB()
        {
            long freeMB = GetAvailablePhysicalMB();
            if (freeMB <= 0) return ChunkSizeMB; // minimal fallback if WinAPI fails
            long budget = freeMB - MinFreeHeadroomMB;
            if (budget <= 0) return 0; // too little free memory to be safe
            long target = (long)(budget * TargetFraction);
            return Math.Max(0, target);
        }

        public static async Task RunAsync(IProgress<FullScanProgress> progress, CancellationToken ct)
        {
            await Task.Run(() =>
            {
                long targetMB = ComputeTargetMB();
                if (targetMB < ChunkSizeMB)
                {
                    progress.Report(new FullScanProgress
                    {
                        IsFinished = true,
                        ErrorCount = -1,
                        StatusText = string.Format(
                            LanguageService.Get("Ram", "FullScanInsufficientMem", "⚠ Not enough free RAM for a safe scan (minimum ~{0} MB free needed)."),
                            MinFreeHeadroomMB + ChunkSizeMB)
                    });
                    return;
                }

                int totalChunks = (int)Math.Max(1, targetMB / ChunkSizeMB);
                long totalErrors = 0;
                int finished = 0;
                while (FirstErrors.TryDequeue(out _)) { }
                int count = (ChunkSizeMB * 1024 * 1024) / sizeof(uint);

                // Patterns per sector — a subset chosen for a reasonable speed over many sectors (the full walking-bit stays in the
                // Quick test, on a small fixed buffer; here the classic "stuck bit"/coupling patterns are covered: all-0, all-1,
                // checkerboard + complement — enough for a large-volume scan).
                var patterns = new (uint write, string name)[]
                {
                    (0x00000000, "All Zeros"),
                    (0xFFFFFFFF, "All Ones"),
                    (0xAAAAAAAA, "Checkerboard"),
                    (0x55555555, "Checkerboard (inv)"),
                };

                // each sector's buffer stays REFERENCED until the end of the whole test: otherwise .NET often reuses the same memory
                // range (LOH) for repeated large allocations, and the test would re-test the same physical pages in different sectors.
                // The usage is already budgeted: ComputeTargetMB() sizes targetMB so ALL sectors fit at once (75% of free, minus a
                // 1.5 GB reserve).
                var liveBuffers = new List<TestMemory<uint>>(totalChunks);
                try
                {

                for (int chunk = 0; chunk < totalChunks && !ct.IsCancellationRequested; chunk++)
                {
                    TestMemory<uint> mem;
                    try { mem = new TestMemory<uint>(count); }
                    catch (OutOfMemoryException)
                    {
                        // Another process used memory in the meantime — stop here instead of failing the whole test; the sectors already
                        // scanned stay valid.
                        progress.Report(new FullScanProgress
                        {
                            ChunkIndex = chunk, TotalChunks = totalChunks,
                            TargetTotalMB = (int)targetMB, ErrorCount = totalErrors,
                            IsFinished = true, Incomplete = true,
                            VerifiedGB = chunk * ChunkSizeMB / 1024.0, CoveragePct = Coverage(chunk * (double)ChunkSizeMB),
                            StatusText = string.Format(
                                LanguageService.Get("Ram", "FullScanOom", "⚠ Insufficient memory at sector {0}/{1} — scan stopped, {2} sector(s) verified OK."),
                                chunk + 1, totalChunks, chunk)
                                + (totalErrors > 0 ? "  " + string.Format(LanguageService.Get("Ram", "FullScanErrorsSoFar", "Errors found before the stop: {0}"), totalErrors) : "")
                        });
                        return;
                    }
                    liveBuffers.Add(mem);   // before the test: whatever happens, it is given back at the end
                    var buf = mem.Span;

                    long chunkErrors = 0;
                    foreach (var (pat, name) in patterns)
                    {
                        if (ct.IsCancellationRequested) break;

                        progress.Report(new FullScanProgress
                        {
                            ChunkIndex = chunk, TotalChunks = totalChunks,
                            TargetTotalMB = (int)targetMB, PatternName = name,
                            PercentDone = (chunk + 0.0) * 60.0 / totalChunks,
                            ErrorCount = totalErrors + chunkErrors,
                            StatusText = string.Format(
                                LanguageService.Get("Ram", "FullScanSectorProgress", "Sector {0}/{1} — {2}…"),
                                chunk + 1, totalChunks, name)
                        });

                        for (int i = 0; i < count && !ct.IsCancellationRequested; i++)
                            buf[i] = pat;
                        Thread.MemoryBarrier();
                        for (int i = 0; i < count && !ct.IsCancellationRequested; i++)
                            if (buf[i] != pat) { chunkErrors++; Rec(chunk, i, buf[i], pat, name); }
                        Thread.MemoryBarrier();
                    }

                    totalErrors += chunkErrors;
                    if (!ct.IsCancellationRequested) finished++;
                    progress.Report(new FullScanProgress
                    {
                        ChunkIndex = chunk + 1, TotalChunks = totalChunks,
                        TargetTotalMB = (int)targetMB,
                        PercentDone = (chunk + 1) * 60.0 / totalChunks,
                        ErrorCount = totalErrors,
                        StatusText = chunkErrors == 0
                            ? string.Format(LanguageService.Get("Ram", "FullScanSectorOk", "✔ Sector {0}/{1} OK"), chunk + 1, totalChunks)
                            : string.Format(LanguageService.Get("Ram", "FullScanSectorErr", "✘ Sector {0}/{1} — {2} error(s)"), chunk + 1, totalChunks, chunkErrors),
                        FinishedChunk = new ChunkResult
                        {
                            Index = chunk, SizeMB = ChunkSizeMB,
                            Passed = chunkErrors == 0, Errors = chunkErrors
                        }
                    });
                }

                // ── Phase 2: the same memory again, on all processor threads at once ─────────────────────────────────────────
                // Errors often show only under load and heat (memory controller, marginal timings / XMP), and the fixed patterns
                // above miss addressing faults. Here: own address (each word holds a value derived from its place — catches
                // two addresses landing on the same cell), random data (data-dependent faults) and moving inversions
                // (write / verify / invert up and down — coupling between neighbouring cells).
                if (!ct.IsCancellationRequested && liveBuffers.Count > 0)
                {
                    long p2Errors = 0;
                    var po = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount), CancellationToken = ct };
                    ulong seed = (ulong)DateTime.UtcNow.Ticks;
                    uint Own(int b, int i) => (uint)(i * 2654435761u) ^ (uint)(b * 0x9E3779B9u) ^ 0xA5A5A5A5u;
                    uint Rnd(int b, int i) => (uint)DrivePattern.Word(seed, ((long)b << 32) | (uint)i);
                    void Report(string name, double pct) => progress.Report(new FullScanProgress
                    {
                        ChunkIndex = totalChunks, TotalChunks = totalChunks, TargetTotalMB = (int)targetMB, PatternName = name,
                        PercentDone = pct, ErrorCount = totalErrors + p2Errors,
                        StatusText = string.Format(LanguageService.Get("Ram", "FullScanLoadPhase", "All threads at once — {0}…"), name),
                    });
                    try
                    {
                        // own address
                        Report("own address", 62);
                        Parallel.For(0, liveBuffers.Count, po, b => { var x = liveBuffers[b].Span; for (int i = 0; i < x.Length; i++) x[i] = Own(b, i); });
                        Parallel.For(0, liveBuffers.Count, po, b => { var x = liveBuffers[b].Span; long e = 0; for (int i = 0; i < x.Length; i++) { uint w = Own(b, i); if (x[i] != w) { e++; Rec(b, i, x[i], w, "own address"); } } if (e > 0) Interlocked.Add(ref p2Errors, e); });
                        // 21.12: retention — the same values left alone for 30 s, read again (a cell that leaks its charge
                        // passes a write-then-read test but loses the value when it waits)
                        Report("retention (30 s idle)", 70);
                        ct.WaitHandle.WaitOne(30_000);
                        ct.ThrowIfCancellationRequested();
                        Parallel.For(0, liveBuffers.Count, po, b => { var x = liveBuffers[b].Span; long e = 0; for (int i = 0; i < x.Length; i++) { uint w = Own(b, i); if (x[i] != w) { e++; Rec(b, i, x[i], w, "retention 30 s"); } } if (e > 0) Interlocked.Add(ref p2Errors, e); });
                        // random data
                        Report("random data", 75);
                        Parallel.For(0, liveBuffers.Count, po, b => { var x = liveBuffers[b].Span; for (int i = 0; i < x.Length; i++) x[i] = Rnd(b, i); });
                        Parallel.For(0, liveBuffers.Count, po, b => { var x = liveBuffers[b].Span; long e = 0; for (int i = 0; i < x.Length; i++) { uint w = Rnd(b, i); if (x[i] != w) { e++; Rec(b, i, x[i], w, "random data"); } } if (e > 0) Interlocked.Add(ref p2Errors, e); });
                        // moving inversions
                        Report("moving inversions", 88);
                        const uint P = 0x5A5A5A5Au;
                        Parallel.For(0, liveBuffers.Count, po, b => { var x = liveBuffers[b].Span; for (int i = 0; i < x.Length; i++) x[i] = P; });
                        Parallel.For(0, liveBuffers.Count, po, b => { var x = liveBuffers[b].Span; long e = 0; for (int i = 0; i < x.Length; i++) { if (x[i] != P) e++; x[i] = ~P; } if (e > 0) Interlocked.Add(ref p2Errors, e); });
                        Parallel.For(0, liveBuffers.Count, po, b => { var x = liveBuffers[b].Span; long e = 0; for (int i = x.Length - 1; i >= 0; i--) { if (x[i] != ~P) e++; x[i] = P; } if (e > 0) Interlocked.Add(ref p2Errors, e); });
                        Parallel.For(0, liveBuffers.Count, po, b => { var x = liveBuffers[b].Span; long e = 0; for (int i = 0; i < x.Length; i++) if (x[i] != P) e++; if (e > 0) Interlocked.Add(ref p2Errors, e); });
                    }
                    catch (OperationCanceledException) { }
                    totalErrors += p2Errors;
                    if (p2Errors > 0) AppLogger.Warning($"RAM full scan: {p2Errors} error(s) in the all-threads phase");
                }

                if (!FirstErrors.IsEmpty) AppLogger.Warning("RAM full scan — first wrong words:\n  " + string.Join("\n  ", FirstErrors));
                bool cancelled = ct.IsCancellationRequested;
                // the sectors really finished (a stop leaves the list short), not the planned number
                int done = finished;
                double gbTested = done * ChunkSizeMB / 1024.0;
                progress.Report(new FullScanProgress
                {
                    ChunkIndex = done, TotalChunks = totalChunks,
                    TargetTotalMB = (int)targetMB,
                    PercentDone = cancelled ? done * 60.0 / totalChunks : 100,
                    ErrorCount = totalErrors,   // 21.12: errors found before a stop are kept (they were reset to 0)
                    IsFinished = true, Incomplete = cancelled,
                    VerifiedGB = gbTested, CoveragePct = Coverage(done * (double)ChunkSizeMB),
                    StatusText = cancelled
                        ? LanguageService.Get("Ram", "FullScanCancelled", "⚪ Scan cancelled") + " — " + string.Format(LanguageService.Get("Ram", "FullScanVerifiedSoFar", "{0} GB verified, {1} error(s)"), $"{gbTested:F1}", totalErrors)
                        : totalErrors == 0
                            ? string.Format(LanguageService.Get("Ram", "FullScanPassedFmt", "✅ PASSED — {0} GB verified, 0 errors"), $"{gbTested:F1}")
                              + "  " + string.Format(LanguageService.Get("Ram", "FullScanCoverage", "(about {0}% of the installed memory — the rest is used by Windows and programs)"), Coverage(done * (double)ChunkSizeMB).ToString("0"))
                            : string.Format(LanguageService.Get("Ram", "FullScanFailedFmt", "❌ FAILED — {0} error(s) in {1} GB tested"), totalErrors, $"{gbTested:F1}")
                });
                }
                finally { foreach (var m in liveBuffers) m.Dispose(); }
            }, ct);
        }
    }
}
