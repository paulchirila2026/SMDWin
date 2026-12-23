using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SMDWin.Services
{
    public sealed class PsuStressService
    {
        public bool   IsRunning   { get; private set; }
        private DateTime? _startedUtc;
        public DateTime? StartedUtc => IsRunning ? _startedUtc : null;
        public string StatusText  { get; private set; } = "";

        private static int _integrityErrorCount;
        public static int IntegrityErrorCount => _integrityErrorCount;

        private CancellationTokenSource? _cts;
        private Thread? _ramThread;
        private Thread? _diskThread;

        public void Start() => Start(true, true);
        /// <summary>Only the memory, only the disk or both (the game test loads them in separate stages).</summary>
        public void Start(bool ram, bool disk)
        {
            if (IsRunning) return;
            StressPriorityCoordinator.NotifyStressStarted();
            IsRunning  = true;
            _startedUtc = DateTime.UtcNow;
            StatusText = "Starting…";
            System.Threading.Interlocked.Exchange(ref _integrityErrorCount, 0);
            Volatile.Write(ref _ramFault, null);
            Volatile.Write(ref _diskFault, null);
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;

            // RAM — write+read loop over a large buffer (uses bandwidth + DRAM power).
            // The size adapts to free memory: at most 512 MB, but never over 25% of the available RAM.
            _ramThread = new Thread(() =>
            {
                try
                {
                    long availMB = RamFullScanService.GetAvailablePhysicalMB();
                    long targetMB = availMB > 0 ? Math.Min(512, availMB / 4) : 128;
                    if (targetMB < 64)
                    {
                        ReportFault(ref _ramFault, $"RAM: too little free memory ({availMB} MB) — RAM load skipped");
                        return;
                    }
                    int sz = (int)(targetMB * 1024 * 1024 / sizeof(int));
                    var buf = new int[sz];
                    int seed = 0x5A5A5A5A;
                    while (!ct.IsCancellationRequested)
                    {
                        // every value of the buffer is written and read back; the pattern changes and is turned over at every pass,
                        // so each bit is seen both as 0 and as 1
                        int mismatches = 0; const int Part = 1 << 20;
                        for (int i = 0; i < sz && !ct.IsCancellationRequested; i += Part) FillPattern(buf.AsSpan(i, Math.Min(Part, sz - i)), i, seed);
                        for (int i = 0; i < sz && !ct.IsCancellationRequested; i += Part) mismatches += CountWrong(buf.AsSpan(i, Math.Min(Part, sz - i)), i, seed);
                        seed = seed switch { 0x5A5A5A5A => ~0x5A5A5A5A, ~0x5A5A5A5A => 0x33CC33CC, 0x33CC33CC => ~0x33CC33CC, _ => 0x5A5A5A5A };
                        if (mismatches > 0)
                        {
                            System.Threading.Interlocked.Add(ref _integrityErrorCount, mismatches); BlackBox.RamError(mismatches);
                            AppLogger.Warning($"PsuStress.RamThread: {mismatches} RAM mismatches detected in a single pass. Session total: {_integrityErrorCount}.");
                        }
                        if (!ct.IsCancellationRequested) BlackBox.RamAlive();
                    }
                }
                catch (ThreadInterruptedException) { }
                catch (Exception ex)
                {
                    AppLogger.Warning(ex, "PsuStress.RamThread");
                    ReportFault(ref _ramFault, "RAM load stopped: " + ex.Message);
                }
            })
            // BelowNormal — the same principle as CpuStressor/GpuStressService: fills idle time, but the scheduler preempts it
            // instantly when the UI needs the CPU.
            { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "PsuStress_RAM" };
            BlackBox.Expect(ram, disk);
            if (ram) _ramThread.Start(); else _ramThread = null;

            if (!KeepWriteLimit) _written = 0;
            _diskThread = new Thread(() => DiskLoop(ct))
            { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "PsuStress_Disk" };
            if (disk) _diskThread.Start(); else _diskThread = null;

            StatusText = "Running — RAM + Disk at maximum load";
        }

        // ── Disk ─────────────────────────────────────────────────────────
        // The goal is the storage drive's power draw, NOT its wear:
        //   • one 256 MB file written ONCE;
        //   • random 1 MB reads WITHOUT cache (NO_BUFFERING) — they load the disk, zero wear;
        //   • writes capped at MaxSessionWriteMB for the whole session;
        //   • free space checked first; any error becomes visible (DiskFault), never silent.
        private const int  DiskFileMB          = 256;
        private const int  DiskMinFreeMB       = 2048;
        private const long MaxSessionWriteMB   = 2048;
        private const int  ReadBlock           = 1024 * 1024;   // a multiple of 4096 (sector alignment)
        public  const string TempFilePrefix    = "psu_stress_";

        /// <summary>True = the limit of written data covers all the starts of this object (the game test starts the disk again in every pass).</summary>
        public bool KeepWriteLimit { get; set; }
        private long _written;   // bytes

        internal static void FillPattern(Span<int> s, int first, int seed)
        {
            int n = System.Numerics.Vector<int>.Count, i = 0; var idx = new int[n]; for (int k = 0; k < n; k++) idx[k] = first + k;
            var v = new System.Numerics.Vector<int>(idx); var step = new System.Numerics.Vector<int>(n); var x = new System.Numerics.Vector<int>(seed);
            for (; i <= s.Length - n; i += n) { (v ^ x).CopyTo(s.Slice(i)); v += step; }
            for (; i < s.Length; i++) s[i] = (first + i) ^ seed;
        }
        internal static int CountWrong(ReadOnlySpan<int> s, int first, int seed)
        {
            int n = System.Numerics.Vector<int>.Count, i = 0, wrong = 0; var idx = new int[n]; for (int k = 0; k < n; k++) idx[k] = first + k;
            var v = new System.Numerics.Vector<int>(idx); var step = new System.Numerics.Vector<int>(n); var x = new System.Numerics.Vector<int>(seed);
            for (; i <= s.Length - n; i += n) { if (new System.Numerics.Vector<int>(s.Slice(i)) != (v ^ x)) for (int k = 0; k < n; k++) if (s[i + k] != ((first + i + k) ^ seed)) wrong++; v += step; }
            for (; i < s.Length; i++) if (s[i] != ((first + i) ^ seed)) wrong++;
            return wrong;
        }

        private unsafe void DiskLoop(CancellationToken ct)
        {
            string tmpDir  = Path.GetTempPath();
            string tmpFile = Path.Combine(tmpDir, $"{TempFilePrefix}{Guid.NewGuid():N}.tmp");
            void* aligned = null;
            try
            {
                var root = Path.GetPathRoot(tmpDir);
                if (!string.IsNullOrEmpty(root))
                {
                    var di = new DriveInfo(root);
                    long freeMB = di.AvailableFreeSpace / (1024 * 1024);
                    if (freeMB < DiskFileMB + DiskMinFreeMB)
                    {
                        ReportFault(ref _diskFault, $"Disk load skipped: only {freeMB} MB free on {root}");
                        return;
                    }
                }

                // 1) The working file, written only once
                byte[] chunk = new byte[4 * 1024 * 1024];
                new Random().NextBytes(chunk);
                long limit = MaxSessionWriteMB * 1024 * 1024;
                int fileMB = Interlocked.Read(ref _written) < limit ? DiskFileMB : 64;   // past the limit only a small file, to spare the drive
                using (var fs = new FileStream(tmpFile, FileMode.CreateNew, FileAccess.Write,
                           FileShare.None, chunk.Length, FileOptions.WriteThrough))
                {
                    for (int i = 0; i < fileMB / 4 && !ct.IsCancellationRequested; i++)
                    {
                        fs.Write(chunk, 0, chunk.Length);
                        Interlocked.Add(ref _written, chunk.Length);
                    }
                }
                if (ct.IsCancellationRequested) return;

                // 2) Uncached reads (buffer aligned to 4096, a NO_BUFFERING requirement) + rare writes, capped per session.
                aligned = System.Runtime.InteropServices.NativeMemory.AlignedAlloc(ReadBlock, 4096);
                var span = new Span<byte>(aligned, ReadBlock);
                const FileOptions NoBuffering = (FileOptions)0x20000000;
                long blocks = (long)fileMB * 1024 * 1024 / ReadBlock;
                var rnd = new Random();
                long iter = 0;
                using var readHandle = File.OpenHandle(tmpFile, FileMode.Open, FileAccess.Read,
                                                       FileShare.ReadWrite, NoBuffering);
                while (!ct.IsCancellationRequested)
                {
                    long offset = rnd.NextInt64(blocks) * ReadBlock;
                    int got = RandomAccess.Read(readHandle, span, offset);
                    if (ct.IsCancellationRequested) break;
                    // the file is the same 4 MB again and again, so what must come back is known
                    if (got != ReadBlock) { ReportFault(ref _diskFault, $"Disk load stopped: {got} bytes read instead of {ReadBlock}"); break; }
                    if (!span.SequenceEqual(chunk.AsSpan((int)(offset % chunk.Length), ReadBlock))) { BlackBox.DiskError(); AppLogger.Warning("PsuStress.Disk: other data read back at {0} MB", offset / ReadBlock); }
                    if (!ct.IsCancellationRequested) BlackBox.DiskAlive();

                    // one 4 MB write every ~64 reads, only while the session cap has not been reached
                    if (++iter % 64 == 0 && Interlocked.Read(ref _written) < limit)
                    {
                        using var fs = new FileStream(tmpFile, FileMode.Open, FileAccess.Write,
                                           FileShare.ReadWrite, chunk.Length, FileOptions.WriteThrough);
                        fs.Position = rnd.NextInt64(fileMB / 4) * chunk.Length;
                        fs.Write(chunk, 0, chunk.Length);
                        Interlocked.Add(ref _written, chunk.Length);
                    }
                }
                AppLogger.Info("PsuStress.Disk: stopped; written this session {0} MB (cap {1} MB)",
                    Interlocked.Read(ref _written) / (1024 * 1024), MaxSessionWriteMB);
            }
            catch (ThreadInterruptedException) { }
            catch (Exception ex)
            {
                AppLogger.Warning(ex, "PsuStress.DiskThread");
                ReportFault(ref _diskFault, "Disk load stopped: " + ex.Message);
            }
            finally
            {
                if (aligned != null) System.Runtime.InteropServices.NativeMemory.AlignedFree(aligned);
                try { if (File.Exists(tmpFile)) File.Delete(tmpFile); } catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); }
            }
        }

        // Worker thread errors, read by the UI (a single notification per session).
        private static string? _ramFault, _diskFault;
        public string? RamFault  => Volatile.Read(ref _ramFault);
        public string? DiskFault => Volatile.Read(ref _diskFault);

        private static void ReportFault(ref string? slot, string message)
        {
            Volatile.Write(ref slot, message);
            AppLogger.Warning("PsuStress: {0}", message);
        }

        /// <summary>Deletes the work files left after a session that was interrupted abruptly (crash / kill).</summary>
        public static void SweepOrphanedTempFiles()
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(Path.GetTempPath(), TempFilePrefix + "*.tmp"))
                {
                    try { File.Delete(f); AppLogger.Info("PsuStress: orphan file deleted: {0}", f); }
                    catch (Exception ex) { AppLogger.Debug("PsuStress: orphan locked {0}: {1}", f, ex.Message); }
                }
            }
            catch (Exception ex) { AppLogger.Debug("PsuStress.SweepOrphanedTempFiles: {0}", ex.Message); }
        }

        public void Stop()
        {
            if (!IsRunning) return;
            StressPriorityCoordinator.NotifyStressStopped();
            _startedUtc = null;
            IsRunning  = false;   // instant — UI vede oprit imediat
            StatusText = "Stopping…";

            var cts        = _cts;
            var ramThread   = _ramThread;
            var diskThread  = _diskThread;
            _cts        = null;
            _ramThread  = null;
            _diskThread = null;

            try { cts?.Cancel(); } catch (Exception ex) { AppLogger.Debug($"PsuStress.Stop.Cancel: {ex.Message}"); }

            Task.Run(() =>
            {
                try { ramThread?.Interrupt(); } catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); }
                try { diskThread?.Interrupt(); } catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); }
                try { ramThread?.Join(3000); } catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); }
                try { diskThread?.Join(3000); } catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); }
                try { cts?.Dispose(); } catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); }
                if (!IsRunning) BlackBox.RamDiskResting();
                if (!IsRunning) StatusText = "Stopped";   // does not overwrite a run started in the meantime
            });
        }
    }
}
