using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace SMDWin.Services
{
    /// <summary>
    /// The "black box" of the tests: while a test runs, a few times a second it writes to the disk what every part was doing.
    /// When the PC freezes completely nothing can be saved any more, so the file has to be there already: it is created full size at
    /// the start and every sample is written in place, straight to the disk, without Windows' write cache. After a restart the
    /// file without an end mark says when the PC stopped, in which stage, and which part had stopped answering before the rest.
    /// </summary>
    public static class BlackBox
    {
        public const int RecordSize = 512;              // one sector: a sample is written whole or not at all
        public const int HeaderRecords = 32;            // 16 KB: the PC and the test, as JSON; the last record is the end mark
        public const int RingRecords = 32736;           // about 16 MB, close to 2 hours at 5 samples a second; then the oldest are replaced
        public const int PeriodMs = 200;
        private const int KeepFiles = 12;

        // ── signs of life: every part writes the time of its last finished piece of work ──────────────────────────────────
        private static long _gpu, _image, _ram, _disk, _ui;
        public static void GpuAlive()   => Volatile.Write(ref _gpu, Environment.TickCount64);
        public static void ImageAlive() => Volatile.Write(ref _image, Environment.TickCount64);
        public static void RamAlive()   => Volatile.Write(ref _ram, Environment.TickCount64);
        public static void DiskAlive()  => Volatile.Write(ref _disk, Environment.TickCount64);
        public static long ImageAt => Volatile.Read(ref _image);
        public static void UiAlive()    => Volatile.Write(ref _ui, Environment.TickCount64);
        public static void GpuResting() { Volatile.Write(ref _gpu, 0); Volatile.Write(ref _image, 0); }
        // which of the two is being tested: a last sign of life after the end of a stage must not look like a part that stopped later
        private static volatile bool _ramTested, _diskTested;
        public static void Expect(bool ram, bool disk) { RamDiskResting(); _ramTested = ram; _diskTested = disk; }
        // errors of the whole recording: the counters of the single tests start again from zero with every stage, these never go back
        private static int _errCpu, _errRam, _errGpu, _errDisk, _gpuSeen;
        public static void CpuError(int n = 1) => Interlocked.Add(ref _errCpu, n);
        public static void RamError(int n) => Interlocked.Add(ref _errRam, n);
        public static void DiskError(int n = 1) => Interlocked.Add(ref _errDisk, n);
        public static int CpuErrors => Volatile.Read(ref _errCpu);
        public static int RamErrors => Volatile.Read(ref _errRam);
        public static int DiskErrors => Volatile.Read(ref _errDisk);

        /// <summary>The operation the picture is busy with; written before it starts, so a stop inside it leaves its name.</summary>
        private static volatile string _step = "";
        public static string Step { get => _step; set => _step = value; }
        /// <summary>Where the flight of the scene is, in seconds; a repeated test can start from the same place.</summary>
        public static double Flight;
        /// <summary>Incidents marked so far (by the person or by a long pause of the picture).</summary>
        private static int _marks; public static int Marks => Volatile.Read(ref _marks); public static void Mark() => Interlocked.Increment(ref _marks);
        /// <summary>Why nothing is recorded (disk full, no rights…); empty = it works.</summary>
        public static string Failed { get; private set; } = "";

        public static void RamDiskResting() { _ramTested = _diskTested = false; Volatile.Write(ref _ram, 0); Volatile.Write(ref _disk, 0); }

        /// <summary>The last sensor values read (set by TempReader); the box writes them with their age, it never reads sensors itself.</summary>
        public static TempSnapshot? LastSensors;
        public static float Fps;
        public static long VideoMemoryMB;
        public static int VideoMemoryErrors;
        private static volatile string _stage = "";
        public static string Stage { get => _stage; set => _stage = Clean(value); }

        public sealed class Header
        {
            public int Format { get; set; } = 1;
            public string App { get; set; } = "";
            public string Machine { get; set; } = "";
            public int Pid { get; set; }
            public DateTime Started { get; set; }
            public string Test { get; set; } = "";
            public string Detail { get; set; } = "";
            public string Cpu { get; set; } = "";
            public string Gpu { get; set; } = "";
            public string GpuDriver { get; set; } = "";
            public string GpuDriverDate { get; set; } = "";
            public string Windows { get; set; } = "";
            public string LastUpdate { get; set; } = "";
            public string LastUpdateDate { get; set; } = "";
            public int Services { get; set; }
            public double RamGB { get; set; }
            public bool Laptop { get; set; }
        }

        /// <summary>One sample. The ages are in milliseconds since the part last finished something; -1 = the part was not being tested.</summary>
        public sealed class Sample
        {
            public long Seq; public DateTime Time; public string Stage = "";
            public int GpuAge = -1, ImageAge = -1, CpuAge = -1, RamAge = -1, DiskAge = -1, UiAge = -1;
            public float? CpuTemp, GpuTemp, GpuHot, GpuVram, CpuMHz, GpuMHz, CpuW, GpuW, VCore, V12, V5, V3, CpuLoad, GpuLoad, Fps, RamPct;
            public long VramMB; public int SensorAge = -1, WriteMs;
            public int ErrCpu, ErrGpu, ErrRam, ErrVram, ErrDisk, Mark;
            public string Step = ""; public double Flight;
        }

        public sealed class Session
        {
            public string Path = "";
            public Header Info = new();
            public List<Sample> Samples = new();
            public string? End;                 // why the test ended; null = it never got to end
            public Sample? Last => Samples.Count > 0 ? Samples[^1] : null;
            /// <summary>The most errors seen anywhere in the recording, not only at its end.</summary>
            public int Errors(Func<Sample, int> of) => Samples.Count > 0 ? Samples.Max(of) : 0;
        }

        public static string Folder => AppPaths.Data("BlackBox");
        public static bool Running => _rec != null;
        public static DateTime? LastWrite { get; private set; }
        public static Header? Current { get; private set; }

        private static readonly object _lock = new();
        /// <summary>One recording. Everything that belongs to it is in here: a slow disk can keep the last one busy after the next one has started.</summary>
        private sealed class Rec { public volatile bool Stop, Dirty; public volatile string End = ""; public long Seq; public int Period = PeriodMs; public Thread? Thread; public volatile string File = ""; }
        private static volatile Rec? _rec;
        /// <summary>The file of the recording that runs or ran last.</summary>
        public static string CurrentFile { get; private set; } = "";

        // ── writing ───────────────────────────────────────────────────────────────────────────────────────────────────────

        /// <summary>Starts recording (does nothing when it already records). The big file is made on the box's own thread.</summary>
        public static void Start(string test, string detail = "", int periodMs = PeriodMs)
        {
            lock (_lock)
            {
                if (_rec != null) return;
                LastWrite = null; Failed = ""; Fps = 0; VideoMemoryErrors = 0; VideoMemoryMB = 0; _step = ""; Flight = 0;
                Interlocked.Exchange(ref _errCpu, 0); Interlocked.Exchange(ref _errRam, 0); Interlocked.Exchange(ref _errDisk, 0); Interlocked.Exchange(ref _errGpu, 0); Interlocked.Exchange(ref _marks, 0); _gpuSeen = GpuStressService.IntegrityErrorCount;
                var info = new Header { App = AppVersionInfo.Short, Machine = SafeMachine(), Pid = Environment.ProcessId, Started = DateTime.Now, Test = Clean(test), Detail = Clean(detail) };
                Current = info;
                var rec = new Rec { Period = periodMs }; _rec = rec;
                rec.Thread = new Thread(() => Loop(info, rec)) { IsBackground = true, Name = "SMDWin-BlackBox", Priority = ThreadPriority.AboveNormal };
                rec.Thread.Start();
            }
        }

        /// <summary>Something about the test became known after the start (the card, the level): written into the header.</summary>
        public static void Describe(string gpu, string detail) { if (Current is { } h && _rec is { } r) { if (gpu.Length > 0) h.Gpu = gpu; h.Detail = Clean(detail); r.Dirty = true; } }

        /// <summary>The test ended normally (stopped, time up, temperature limit…).</summary>
        public static void Stop(string reason)
        {
            Rec? r;
            lock (_lock)
            {
                r = _rec; if (r == null) return;
                r.End = Clean(reason); r.Stop = true; _rec = null;
            }
            r.Thread?.Join(1500);
            Stage = "";
        }

        private static string SafeMachine() { try { return MachineIdentity.Current; } catch (Exception ex) { AppLogger.Swallowed(ex); return ""; } }

        private static void Loop(Header info, Rec rec)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                Prune();
                string path = System.IO.Path.Combine(Folder, $"box-{info.Started:yyyyMMdd-HHmmss-fff}.smdbox");
                using var f = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 1, FileOptions.WriteThrough);
                rec.File = path; CurrentFile = path;
                WriteHeader(f, info);
                // the first sample goes in before the rest of the file is made: a freeze right at the start still leaves something
                f.Position = HeaderRecords * RecordSize; f.Write(Format(Collect(0, rec.Seq++)), 0, RecordSize); f.Flush(true); LastWrite = DateTime.Now;
                // the whole file exists before the test gets heavy: later writes change no file system information, only its content
                var zero = new byte[1024 * 1024];
                long total = (long)(HeaderRecords + RingRecords) * RecordSize;
                f.Position = (HeaderRecords + 1) * RecordSize;
                while (f.Position < total) f.Write(zero, 0, (int)Math.Min(zero.Length, total - f.Position));
                f.Flush(true);

                // the slower facts (driver, updates, services) come on another thread and are added to the header when they are ready
                var facts = new Thread(() => { try { FillFacts(info); rec.Dirty = true; } catch (Exception ex) { AppLogger.Debug($"BlackBox facts: {ex.Message}"); } })
                { IsBackground = true, Name = "SMDWin-BlackBoxFacts" };
                facts.Start();

                var sw = new Stopwatch(); int lastMs = 0;
                long next = Environment.TickCount64;
                while (!rec.Stop)
                {
                    if (rec.Dirty) { rec.Dirty = false; WriteHeader(f, info); }
                    byte[] line = Format(Collect(lastMs, rec.Seq));
                    f.Position = (HeaderRecords + rec.Seq % RingRecords) * (long)RecordSize;
                    sw.Restart();
                    f.Write(line, 0, line.Length);
                    f.Flush(true);
                    lastMs = (int)sw.ElapsedMilliseconds;
                    LastWrite = DateTime.Now;
                    rec.Seq++;
                    next += rec.Period;
                    long wait = next - Environment.TickCount64;
                    if (wait > 0) Thread.Sleep((int)wait); else next = Environment.TickCount64;
                }
                f.Position = (HeaderRecords - 1) * RecordSize;
                f.Write(Pad("END|" + rec.End + "|" + DateTime.Now.ToString("o", CultureInfo.InvariantCulture)), 0, RecordSize);
                f.Flush(true);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "BlackBox"); if (ReferenceEquals(_rec, rec)) Failed = ex.Message; }
        }

        private static int Age(long tick) => tick == 0 ? -1 : (int)Math.Clamp(Environment.TickCount64 - tick, 0, int.MaxValue);

        private static Sample Collect(int writeMs, long seq)
        {
            int g = GpuStressService.IntegrityErrorCount; if (g > _gpuSeen) _errGpu += g - _gpuSeen; _gpuSeen = g;
            var t = LastSensors;
            var s = new Sample
            {
                Seq = seq, Time = DateTime.Now, Stage = _stage, WriteMs = writeMs,
                GpuAge = Age(Volatile.Read(ref _gpu)), ImageAge = Age(Volatile.Read(ref _image)), CpuAge = Age(CpuStressor.NewestBeat),
                RamAge = _ramTested ? Age(Volatile.Read(ref _ram)) : -1, DiskAge = _diskTested ? Age(Volatile.Read(ref _disk)) : -1, UiAge = Age(Volatile.Read(ref _ui)),
                ErrCpu = CpuErrors, ErrGpu = _errGpu, ErrRam = RamErrors, ErrVram = VideoMemoryErrors, ErrDisk = DiskErrors, Mark = Marks, Step = _step, Flight = Flight,
                Fps = Fps > 0 ? Fps : null, VramMB = VideoMemoryMB,
            };
            if (t != null)
            {
                s.SensorAge = (int)Math.Clamp(t.Age.TotalMilliseconds, 0, int.MaxValue);
                s.CpuTemp = t.CpuTemp; s.GpuTemp = t.GpuTempIsCpu ? null : t.GpuTemp; s.GpuHot = t.GpuHotSpot; s.GpuVram = t.GpuVramTemp;
                s.CpuMHz = t.CpuFreqMHz; s.GpuMHz = t.GpuFreqMHz; s.CpuW = t.CpuPowerW; s.GpuW = t.GpuPowerW; s.VCore = t.CpuVCoreV;
                s.V12 = t.Rail12V; s.V5 = t.Rail5V; s.V3 = t.Rail3V3; s.CpuLoad = t.CpuLoadPct; s.GpuLoad = t.GpuLoadPct;
                if (s.VramMB == 0 && t.GpuMemUsedMB is float mb) s.VramMB = (long)mb;
            }
            return s;
        }

        // ── the record: plain text, one line of 512 bytes; the number at both ends shows that it was written whole ─────────

        internal static byte[] Format(Sample s)
        {
            var c = CultureInfo.InvariantCulture;
            string N(float? v, string f = "0.##") => v is float x && float.IsFinite(x) ? x.ToString(f, c) : "";
            string line = string.Join("|", "S", s.Seq.ToString(c), s.Time.ToString("yyyy-MM-ddTHH:mm:ss.fff", c), Clean(s.Stage),
                s.GpuAge.ToString(c), s.ImageAge.ToString(c), s.CpuAge.ToString(c), s.RamAge.ToString(c), s.DiskAge.ToString(c), s.UiAge.ToString(c),
                N(s.CpuTemp), N(s.GpuTemp), N(s.GpuHot), N(s.GpuVram), N(s.CpuMHz, "0"), N(s.GpuMHz, "0"), N(s.CpuW), N(s.GpuW), N(s.VCore, "0.###"),
                N(s.V12, "0.###"), N(s.V5, "0.###"), N(s.V3, "0.###"), N(s.CpuLoad, "0"), N(s.GpuLoad, "0"), N(s.Fps, "0.#"), N(s.RamPct, "0"),
                s.VramMB.ToString(c), s.SensorAge.ToString(c), s.WriteMs.ToString(c),
                s.ErrCpu.ToString(c), s.ErrGpu.ToString(c), s.ErrRam.ToString(c), s.ErrVram.ToString(c),
                Clean(s.Step), s.Flight.ToString("0.0", c), s.Mark.ToString(c), s.ErrDisk.ToString(c), s.Seq.ToString(c));
            return Pad(line);
        }

        internal static Sample? Parse(string line)
        {
            var p = line.TrimEnd('\0', ' ', '\n', '\r').Split('|');
            if (p.Length is not (34 or 38) || p[0] != "S" || p[1] != p[^1]) return null;   // 34 = written before build 209
            var c = CultureInfo.InvariantCulture;
            int I(int i) => int.TryParse(p[i], NumberStyles.Integer, c, out int v) ? v : 0;
            float? F(int i) => float.TryParse(p[i], NumberStyles.Float, c, out float v) ? v : null;
            if (!long.TryParse(p[1], NumberStyles.Integer, c, out long seq) ||
                !DateTime.TryParseExact(p[2], "yyyy-MM-ddTHH:mm:ss.fff", c, DateTimeStyles.None, out var time)) return null;
            bool more = p.Length == 38;
            return new Sample
            {
                Step = more ? p[33] : "", Flight = more && double.TryParse(p[34], NumberStyles.Float, c, out double fl) ? fl : 0, Mark = more ? I(35) : 0, ErrDisk = more ? I(36) : 0,
                Seq = seq, Time = time, Stage = p[3], GpuAge = I(4), ImageAge = I(5), CpuAge = I(6), RamAge = I(7), DiskAge = I(8), UiAge = I(9),
                CpuTemp = F(10), GpuTemp = F(11), GpuHot = F(12), GpuVram = F(13), CpuMHz = F(14), GpuMHz = F(15), CpuW = F(16), GpuW = F(17), VCore = F(18),
                V12 = F(19), V5 = F(20), V3 = F(21), CpuLoad = F(22), GpuLoad = F(23), Fps = F(24), RamPct = F(25),
                VramMB = I(26), SensorAge = I(27), WriteMs = I(28), ErrCpu = I(29), ErrGpu = I(30), ErrRam = I(31), ErrVram = I(32),
            };
        }

        private static string Clean(string? s) => (s ?? "").Replace('|', '/').Replace('\n', ' ').Replace('\r', ' ');

        private static byte[] Pad(string line)
        {
            var b = new byte[RecordSize];
            Array.Fill(b, (byte)' ');
            byte[] text = Encoding.UTF8.GetBytes(line);
            Array.Copy(text, b, Math.Min(text.Length, RecordSize - 1));
            b[RecordSize - 1] = (byte)'\n';
            return b;
        }

        private static void WriteHeader(FileStream f, Header h)
        {
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(h, new JsonSerializerOptions { WriteIndented = true });
            var b = new byte[(HeaderRecords - 1) * RecordSize];
            Array.Fill(b, (byte)' ');
            Array.Copy(json, b, Math.Min(json.Length, b.Length));
            f.Position = 0; f.Write(b, 0, b.Length); f.Flush(true);
        }

        // ── the PC when the test started ──────────────────────────────────────────────────────────────────────────────────

        private static void FillFacts(Header h)
        {
            void Try(Action a) { try { a(); } catch (Exception ex) { AppLogger.Debug($"BlackBox fact: {ex.Message}"); } }
            void Each(string wql, Action<System.Management.ManagementObject> a)
            {
                using var s = WmiHelper.Searcher(wql);
                using var col = s.Get();
                foreach (System.Management.ManagementObject o in col) using (o) a(o);
            }
            static string S(System.Management.ManagementObject o, string n) => (o[n]?.ToString() ?? "").Trim();
            string gpu = h.Gpu;
            Try(() => Each("SELECT Name FROM Win32_Processor", o => { if (h.Cpu.Length == 0) h.Cpu = S(o, "Name"); }));
            Try(() =>
            {
                string main = gpu.Length > 0 ? gpu : GpuStressService.HardwareAdapters().OrderByDescending(a => a.VramMB).Select(a => a.Name).FirstOrDefault() ?? "";
                Each("SELECT Name,DriverVersion,DriverDate FROM Win32_VideoController", o =>
                {
                    if (h.GpuDriver.Length > 0 && !string.Equals(S(o, "Name"), main, StringComparison.OrdinalIgnoreCase)) return;
                    h.Gpu = S(o, "Name"); h.GpuDriver = S(o, "DriverVersion");
                    string d = S(o, "DriverDate"); if (d.Length >= 8) h.GpuDriverDate = $"{d[..4]}-{d.Substring(4, 2)}-{d.Substring(6, 2)}";
                });
            });
            Try(() => Each("SELECT Caption,BuildNumber,TotalVisibleMemorySize FROM Win32_OperatingSystem", o =>
            {
                h.Windows = S(o, "Caption").Replace("Microsoft ", "") + " · " + S(o, "BuildNumber");
                if (o["TotalVisibleMemorySize"] is ulong kb) h.RamGB = Math.Round(kb / 1048576.0, 1);
            }));
            Try(() => { int n = 0; Each("SELECT Name FROM Win32_Service WHERE State='Running'", _ => n++); h.Services = n; });
            Try(() =>
            {
                DateTime newest = DateTime.MinValue;
                Each("SELECT HotFixID,InstalledOn FROM Win32_QuickFixEngineering", o =>
                {
                    if (DateTime.TryParse(S(o, "InstalledOn"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d > newest)
                    { newest = d; h.LastUpdate = S(o, "HotFixID"); h.LastUpdateDate = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
                });
            });
            Try(() => h.Laptop = System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus is var b && (b & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0 && b != System.Windows.Forms.BatteryChargeStatus.Unknown);
        }

        // ── reading ───────────────────────────────────────────────────────────────────────────────────────────────────────

        private static void Prune()
        {
            foreach (var old in new DirectoryInfo(Folder).GetFiles("box-*.smdbox").OrderByDescending(x => x.Name).Skip(KeepFiles - 1))
                try { old.Delete(); } catch (Exception ex) { AppLogger.Swallowed(ex); }
        }

        public static Session? Load(string path)
        {
            try
            {
                using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var all = new byte[(int)Math.Min(f.Length, (long)(HeaderRecords + RingRecords) * RecordSize)];
                int got = 0; while (got < all.Length) { int n = f.Read(all, got, all.Length - got); if (n <= 0) break; got += n; }
                int head = (HeaderRecords - 1) * RecordSize;
                if (got < head) return null;
                var s = new Session { Path = path };
                s.Info = JsonSerializer.Deserialize<Header>(Encoding.UTF8.GetString(all, 0, head).Trim('\0', ' ')) ?? new Header();
                string end = got >= head + RecordSize ? Encoding.UTF8.GetString(all, head, RecordSize).Trim('\0', ' ', '\n') : "";
                if (end.StartsWith("END|", StringComparison.Ordinal)) s.End = end.Split('|')[1];
                for (int o = HeaderRecords * RecordSize; o + RecordSize <= got; o += RecordSize)
                    if (all[o] == (byte)'S' && Parse(Encoding.UTF8.GetString(all, o, RecordSize)) is Sample x) s.Samples.Add(x);
                s.Samples.Sort((a, b) => a.Seq.CompareTo(b.Seq));
                return s;
            }
            catch (Exception ex) { AppLogger.Debug($"BlackBox.Load {path}: {ex.Message}"); return null; }
        }

        /// <summary>All the recordings, newest first.</summary>
        public static List<Session> All()
        {
            var list = new List<Session>();
            try
            {
                if (Directory.Exists(Folder))
                    foreach (var f in new DirectoryInfo(Folder).GetFiles("box-*.smdbox").OrderByDescending(x => x.Name))
                        if (!string.Equals(_rec?.File, f.FullName, StringComparison.OrdinalIgnoreCase) && Load(f.FullName) is Session s) list.Add(s);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "BlackBox.All"); }
            return list;
        }

        private static string SeenMark(Session s) => s.Path + ".seen";
        /// <summary>What the person said about the stop ("froze", "restarted" or nothing yet).</summary>
        public static string SeenAnswer(Session s) { try { return File.Exists(SeenMark(s)) ? File.ReadAllText(SeenMark(s)).Trim() : ""; } catch (Exception ex) { AppLogger.Swallowed(ex); return ""; } }
        public static void MarkSeen(Session s, string answer = "") { try { File.WriteAllText(SeenMark(s), answer); } catch (Exception ex) { AppLogger.Swallowed(ex); } }

        /// <summary>The newest recording that never got to its end, on this PC, not shown yet; null when there is none.</summary>
        public static Session? Unfinished()
        {
            var s = All().FirstOrDefault(x => BlackBoxVerdict.SameMachine(x.Info));
            if (s == null || s.End != null || File.Exists(SeenMark(s))) return null;
            // a recording of a moment is worth showing only when Windows started again after it (a freeze right at the start of the test)
            return s.Samples.Count >= 3 || DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64) > s.Info.Started ? s : null;
        }
    }
}
