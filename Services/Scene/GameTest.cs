using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Buffer = SharpDX.Direct3D11.Buffer;
using Device = SharpDX.Direct3D11.Device;
using Forms = System.Windows.Forms;

namespace SMDWin.Services.Scene
{
    /// <summary>The choices of the game test (kept in the settings).</summary>
    public sealed class GameTestOptions
    {
        public int Mode { get; set; }                       // 0 = the full test, 1 = in the background, while the PC is used
        /// <summary>Where the flight starts, in seconds (a repeated stage begins shortly before the place where it stopped). Not kept.</summary>
        [System.Text.Json.Serialization.JsonIgnore] public double StartAt { get; set; }
        public string Card { get; set; } = "";              // empty = the dedicated card (the one with the most memory of its own)
        public int Level { get; set; }                      // 0 = automatic, 1..4 = Low .. Ultra
        public int Minutes { get; set; } = 20;              // 0 = until stopped
        public bool[] Parts { get; set; } = { true, true, true, true, true, true };   // graphics, processor, memory, disk, power jumps, all
        public int CpuLimit { get; set; } = 97;             // °C, 0 = no limit
        public int GpuLimit { get; set; } = 90;
        public int VideoMemoryPct { get; set; } = 90;
        public int FpsCap { get; set; }                     // 0 = none
        public int Light { get; set; }                      // 0 = from noon to sunset, slowly, 1 = morning, 2 = noon, 3 = sunset
        public int Info { get; set; }                       // 0 = everything, 1 = only the clock, 2 = nothing
    }

    public sealed class GameTestResult
    {
        public string Reason = ""; public bool Problem; public TimeSpan Ran; public string Card = "", Level = "", Stage = "";
        public float CpuMax, GpuMax, FpsAvg, FpsLow; public int Errors, VideoErrors; public long VideoTestedMB, VideoHeldMB;
        /// <summary>Parts that were asked for but could not be tested (too little free memory or disk space…); the test is then not complete.</summary>
        public List<string> NotDone = new();
        /// <summary>The moments marked by hand or by a pause over one second, and the file with the values around them.</summary>
        public List<(DateTime At, bool ByHand)> Marks = new(); public string MarksFile = ""; public bool Background;
        /// <summary>The exact error of the graphics driver, and pauses of the picture.</summary>
        public string Detail = ""; public int LongestMs, Pauses; public bool NoTemperature, NoRecording;
    }

    /// <summary>
    /// Runs the game test: its own window and threads (a busy program window cannot slow it down), the scene, the load of the parts in
    /// stages, the check of the video memory, the temperature limits and the black box.
    /// </summary>
    public sealed class GameTest
    {
        public static readonly string[] StageNames = { "Graphics card", "Processor", "Memory", "Disk", "Power jumps", "Everything at once", "Only the scene" };
        private static readonly double[] StageShare = { 1.4, 1, 1, .7, 1, 1.4, 1 };

        private readonly GameTestOptions _o; private readonly System.Drawing.Rectangle _screen; private readonly Func<string, string> _tr;
        private volatile bool _stop; private volatile string _reason = "";
        private readonly CpuStressor _cpu = new CpuStressor(); private readonly PsuStressService _ramDisk = new PsuStressService { KeepWriteLimit = true }; private PowerPulse? _pulse;
        private int _stage = -1; private long _t0; private double _stageFrac; private double _left = -1; private readonly List<int> _plan = new List<int>();
        private int _hotCpu, _hotGpu; private float _cpuMax, _gpuMax; private volatile string _levelName = ""; private string _cardName = "";
        private double _fpsSum; private int _fpsN; private float _fpsLow = 9999; private volatile float _fps; private readonly float[] _frameMs = new float[120]; private int _frameAt;
        private volatile bool _ready; private long _videoTested; public GameTestResult Result { get; } = new GameTestResult();
        public event Action<GameTestResult>? Ended;

        public GameTest(GameTestOptions o, System.Drawing.Rectangle screen, Func<string, string> translate) { _o = o; _screen = screen; _tr = translate; }

        /// <summary>The name of a level: "High" on a graph or a chip is another word than "High" for the picture.</summary>
        public static string LevelText(string name, Func<string, string> tr) { string t = tr("Picture detail: " + name); int i = t.LastIndexOf(": ", StringComparison.Ordinal); return i > 0 ? t.Substring(i + 2) : name; }

        public void Start()
        {
            if (Quiet) _plan.Add(6); else for (int i = 0; i < 6; i++) if (i >= _o.Parts.Length || _o.Parts[i]) _plan.Add(i); if (_plan.Count == 0) _plan.Add(6);   // nothing chosen = only the scene
            BlackBox.Stage = "Opening the graphics card"; BlackBox.Start(Quiet ? "Test in the background" : "Game test", "", Quiet ? 500 : BlackBox.PeriodMs);   // recorded from the first moment: opening the card can freeze a PC too
            var t = new Thread(WindowThread) { IsBackground = true, Name = "SMDWin-GameWindow" }; t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        /// <summary>In the background: a small window, 30 pictures a second and no other load, so the PC can be used as always.</summary>
        private bool Quiet => _o.Mode == 1; private int Minutes => Quiet ? 0 : _o.Minutes; private int FpsCap => Quiet ? 30 : _o.FpsCap;

        private volatile string _note = ""; private long _noteUntil;
        /// <summary>Notes the moment in the black box; the values around it are saved at the end.</summary>
        private void Mark(bool byHand)
        {
            int n; lock (Result.Marks) { if (!byHand && Result.Marks.Count >= 40) return; Result.Marks.Add((DateTime.Now, byHand)); n = Result.Marks.Count; } BlackBox.Mark();
            _note = string.Format(_tr("Incident {0} noted at {1}"), n, DateTime.Now.ToString("HH:mm:ss")); _noteUntil = Environment.TickCount64 + 6000; if (byHand) System.Media.SystemSounds.Asterisk.Play();
        }
        [DllImport("kernel32.dll")] private static extern bool QueryUnbiasedInterruptTime(out ulong t);
        /// <summary>Seconds of running, without the time the PC slept: a night of sleep is not a pause of the picture.</summary>
        private static double Awake() => QueryUnbiasedInterruptTime(out ulong t) ? t / 1e7 : Environment.TickCount64 / 1000.0;

        public void Stop(string reason)
        {
            if (_reason.Length == 0) _reason = reason; _stop = true;
            ThreadPool.UnsafeQueueUserWorkItem(_ => Load(-1), null);   // the load ends at once, without waiting for a picture that may be stuck
        }

        // ── the window ──────────────────────────────────────────────────────────────────────────────────────────────────────

        private sealed class SceneForm : Forms.Form
        {
            public Action? Marked; public bool Calm; protected override bool ShowWithoutActivation => Calm;
            [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint key); [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr h, int id);
            protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (!RegisterHotKey(Handle, 1, 0x4003, 0x4D)) AppLogger.Info("Game test: Ctrl+Alt+M is used by another program"); }   // works even when another window is in front
            protected override void OnHandleDestroyed(EventArgs e) { UnregisterHotKey(Handle, 1); base.OnHandleDestroyed(e); }
            protected override void WndProc(ref Forms.Message m) { if (m.Msg == 0x0312) Marked?.Invoke(); base.WndProc(ref m); }
            public SceneForm() { SetStyle(Forms.ControlStyles.Opaque | Forms.ControlStyles.UserPaint | Forms.ControlStyles.AllPaintingInWmPaint, true); }
            protected override void OnPaintBackground(Forms.PaintEventArgs e) { }
        }

        [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint f);

        private void WindowThread()
        {
            Thread? render = null;
            try
            {
                using var f = new SceneForm { Text = "SMD Win — " + _tr("Game test"), BackColor = System.Drawing.Color.Black, StartPosition = Forms.FormStartPosition.Manual, FormBorderStyle = Forms.FormBorderStyle.None, Bounds = _screen, KeyPreview = true, ShowInTaskbar = true, Calm = Quiet }; f.Marked = () => Mark(true);
                if (Quiet) { var a = Forms.Screen.FromRectangle(_screen).WorkingArea; int fw = Math.Clamp(a.Width * 2 / 5, 480, 960), fh = fw * 9 / 16; f.FormBorderStyle = Forms.FormBorderStyle.Sizable; f.Bounds = new System.Drawing.Rectangle(a.Right - fw - 16, a.Bottom - fh - 48, fw, fh + 32); }
                try { f.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? ""); } catch (Exception ex) { AppLogger.Swallowed(ex); }
                void Toggle()
                {
                    if (f.FormBorderStyle == Forms.FormBorderStyle.None) { var s = Forms.Screen.FromControl(f).WorkingArea; f.FormBorderStyle = Forms.FormBorderStyle.Sizable; f.Bounds = new System.Drawing.Rectangle(s.X + s.Width / 8, s.Y + s.Height / 8, s.Width * 3 / 4, s.Height * 3 / 4); }
                    else { var s = Forms.Screen.FromControl(f).Bounds; f.FormBorderStyle = Forms.FormBorderStyle.None; f.Bounds = s; }
                }
                f.KeyDown += (_, e) => { if (e.KeyCode == Forms.Keys.Escape) Stop("stopped"); else if (e.KeyCode is Forms.Keys.F11 or Forms.Keys.F) Toggle(); else if (e.KeyCode == Forms.Keys.M && e.Modifiers == Forms.Keys.None) Mark(true); else if (e.KeyCode == Forms.Keys.H) _o.Info = (_o.Info + 1) % 3; };
                f.DoubleClick += (_, _) => Toggle();
                f.FormClosing += (_, e) => { if (!_closing) { e.Cancel = true; Stop("stopped"); } };
                long moved = Environment.TickCount64; bool hidden = false; var at = System.Drawing.Point.Empty;
                f.MouseMove += (_, e) => { if (e.Location == at) return; at = e.Location; moved = Environment.TickCount64; if (hidden) { Forms.Cursor.Show(); hidden = false; } };
                var tick = new Forms.Timer { Interval = 200 }; tick.Tick += (_, _) => { BlackBox.UiAlive(); if (!hidden && f.Focused && f.FormBorderStyle == Forms.FormBorderStyle.None && Environment.TickCount64 - moved > 2500) { Forms.Cursor.Hide(); hidden = true; } if (_closing) f.Close(); }; tick.Start();
                f.Shown += (_, _) =>
                {
                    IntPtr h = f.Handle; if (!Quiet) { SetThreadExecutionState(0x80000003); f.Activate(); }   // in the background the PC keeps its own rules for sleep
                    render = new Thread(() => RenderThread(h, () => f.ClientSize)) { IsBackground = true, Name = "SMDWin-GameScene" }; render.SetApartmentState(ApartmentState.MTA); render.Start();
                    new Thread(ControlThread) { IsBackground = true, Name = "SMDWin-GameControl", Priority = ThreadPriority.AboveNormal }.Start();
                };
                Forms.Application.Run(f); if (hidden) Forms.Cursor.Show(); SetThreadExecutionState(0x80000000);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "GameTest window"); if (_reason.Length == 0) { _reason = "could not start: " + ex.Message; Result.Problem = true; } _stop = true; Finish(); }
        }
        private volatile bool _closing; private int _finished;

        private void Finish()
        {
            if (Interlocked.Exchange(ref _finished, 1) != 0) return;
            _stop = true; Load(-1); Faults(); Result.NoRecording = BlackBox.Failed.Length > 0 || BlackBox.LastWrite == null; BlackBox.GpuResting(); BlackBox.RamDiskResting(); Result.Reason = _reason.Length > 0 ? _reason : "finished"; BlackBox.Stop(Result.Reason);
            Result.Background = Quiet; List<DateTime> at; lock (Result.Marks) at = Result.Marks.ConvertAll(m => m.At); if (at.Count > 0) Result.MarksFile = IncidentFile.Save(BlackBox.CurrentFile, at);
            Result.Ran = _ready ? TimeSpan.FromMilliseconds(Environment.TickCount64 - _t0) : TimeSpan.Zero; Result.CpuMax = _cpuMax; Result.GpuMax = _gpuMax; Result.FpsAvg = _fpsN > 0 ? (float)(_fpsSum / _fpsN) : 0; Result.FpsLow = _fpsN > 0 ? _fpsLow : 0;
            Result.Errors = BlackBox.CpuErrors + BlackBox.RamErrors + BlackBox.DiskErrors; if (_ready && _plan.Any(NeedsVideo) && _o.VideoMemoryPct > 0 && _videoTested == 0) NotDone("Video memory"); Result.NoTemperature = _wasBlind; if (Result.NotDone.Count > 0 || Result.NoRecording) Result.Problem = true; Result.VideoErrors = BlackBox.VideoMemoryErrors; Result.VideoTestedMB = _videoTested; Result.Card = _cardName; Result.Level = _levelName; Result.Stage = _stage >= 0 ? StageNames[_stage] : ""; if (Result.Errors + Result.VideoErrors > 0) Result.Problem = true;
            _closing = true; try { Ended?.Invoke(Result); } catch (Exception ex) { AppLogger.Warning(ex, "GameTest.Ended"); }
        }

        // ── stages, limits, sensors ────────────────────────────────────────────────────────────────────────────────────────

        private void ControlThread()
        {
            var reader = TempReader.Borrow(out bool owned); bool reading = false; long lastRead = 0;
            try
            {
                while (!_stop)
                {
                    Thread.Sleep(100); if (!_ready) { _alive = 0; continue; } Faults(); Watch(); double sec = (Environment.TickCount64 - _t0) / 1000.0; double total = Minutes * 60.0;
                    if (total > 0 && sec >= total) { Stop("finished"); break; }
                    // without an end, a full pass takes 20 minutes and starts again
                    double pass = total > 0 ? total : 1200, x = sec % pass, sum = _plan.Sum(p => StageShare[p]), at = 0; int stage = _plan[_plan.Count - 1]; _stageFrac = 1;
                    foreach (int p in _plan) { double len = pass * StageShare[p] / sum; if (x < at + len) { stage = p; _stageFrac = (x - at) / len; break; } at += len; }
                    _left = total > 0 ? total - sec : -1; if (stage != _stage) { _stage = stage; BlackBox.Stage = StageNames[stage]; Load(stage); }
                    _pulse?.Step(sec);
                    if (!reading && Environment.TickCount64 - lastRead > 900) { reading = true; lastRead = Environment.TickCount64; ThreadPool.UnsafeQueueUserWorkItem(_ => { try { if (BlackBox.LastSensors is not { } s || s.Age.TotalMilliseconds > 850) reader.Read(); } catch (Exception ex) { AppLogger.Debug($"GameTest sensors: {ex.Message}"); } finally { reading = false; } }, null); Limits(); }
                }
            }
            catch (Exception ex) { AppLogger.Warning(ex, "GameTest control"); Stop("stopped"); }
            finally
            {
                // the picture has 15 seconds to end by itself; a driver that never comes back must not keep the program waiting
                for (int i = 0; i < 150 && _finished == 0; i++) Thread.Sleep(100);
                if (_finished == 0) { Result.Problem = true; if (_reason is "" or "stopped" or "finished") _reason = "the picture stopped"; Finish(); }
                if (owned) try { reader.CloseSafely(2000); } catch (Exception ex) { AppLogger.Swallowed(ex); }
            }
        }

        private int _alive; private volatile bool _blind, _wasBlind; private DateTime _lastTemp; private long _tempAt; private readonly object _loadLock = new();
        internal static bool NeedsVideo(int stage) => stage is 0 or 2 or 5;
        private void NotDone(string part) { lock (Result.NotDone) if (!Result.NotDone.Contains(part)) Result.NotDone.Add(part); }
        private void Faults() { if (_stage is 2 or 5 && _ramDisk.RamFault != null) NotDone("Memory"); if (_stage is 3 or 5 && _ramDisk.DiskFault != null) NotDone("Disk"); }

        /// <summary>The picture gives no sign for 20 seconds while the rest of the program works: this is the graphics card or its driver, not the whole PC.</summary>
        private void Watch()
        {
            long at = BlackBox.ImageAt; bool still = at > 0 && Environment.TickCount64 - at > 20000; _alive = still ? _alive + 1 : 0;   // counted in a row: after sleep the picture needs a moment
            if (_alive >= 50) { Result.Problem = true; Stop("the picture stopped"); }
        }

        private void Limits()
        {
            var t = BlackBox.LastSensors; long now = Environment.TickCount64; if (_tempAt == 0) _tempAt = now; if (t != null && t.CapturedUtc != _lastTemp && t.IsFresh(TimeSpan.FromSeconds(6)) && (t.CpuTemp > 0 || t.GpuTemp > 0)) _tempAt = now;
            _blind = now - _tempAt > 15000 && (_o.CpuLimit > 0 || _o.GpuLimit > 0); if (_blind) _wasBlind = true;   // no temperatures: the limits cannot protect the PC, and this is said
            if (t == null || t.CapturedUtc == _lastTemp /* every reading counts once */ || !t.IsFresh(TimeSpan.FromSeconds(6))) return; _lastTemp = t.CapturedUtc;
            float c = t.CpuTemp ?? 0, g = t.GpuTempIsCpu ? 0 : t.GpuTemp ?? 0; _cpuMax = Math.Max(_cpuMax, c); _gpuMax = Math.Max(_gpuMax, g);
            _hotCpu = _o.CpuLimit > 0 && c >= _o.CpuLimit ? _hotCpu + 1 : 0; _hotGpu = _o.GpuLimit > 0 && (g >= _o.GpuLimit || t.GpuHotSpot >= _o.GpuLimit + 18 || t.GpuVramTemp >= 110) ? _hotGpu + 1 : 0;   // three reads in a row: one odd value does not stop the test
            if (_hotCpu >= 3) { Result.Problem = true; Stop("processor too hot"); } else if (_hotGpu >= 3) { Result.Problem = true; Stop("graphics card too hot"); }
        }

        private void Load(int stage)
        {
            lock (_loadLock) try
            {
                if (_stop) stage = -1;   // nothing starts any more once the test was told to stop
                bool cpu = stage is 1 or 5, ram = stage is 2 or 5, disk = stage is 3 or 5; if (!cpu && _cpu.Running) _cpu.Stop(); if (_ramDisk.IsRunning) { _ramDisk.Stop(); BlackBox.RamDiskResting(); } if (stage != 4) { _pulse?.Dispose(); _pulse = null; }
                if (cpu && !_cpu.Running) { _cpu.IntensityPct = 100; _cpu.Start(Environment.ProcessorCount, stage == 5 ? 2 : 1); } if (ram || disk) _ramDisk.Start(ram, disk); if (stage == 4) _pulse = new PowerPulse(Math.Max(1, Environment.ProcessorCount - 1));
            }
            catch (Exception ex) { AppLogger.Warning(ex, "GameTest.Load"); if (stage is >= 0 and < 6) NotDone(StageNames[stage]); }
        }

        /// <summary>Power jumps: everything at full load for two seconds, then nothing for two seconds, all threads at the same moment.</summary>
        private sealed class PowerPulse : IDisposable
        {
            private volatile bool _on, _end; public bool On => _on;
            public PowerPulse(int n)
            {
                for (int i = 0; i < n; i++) new Thread(() =>
                {
                    var x = Vector256.Create(1.1f); var y = Vector256.Create(1.3f); var a = Vector256.Create(1.0000001f); var b = Vector256.Create(.0000001f); double d = 1;
                    while (!_end) { if (!_on) { Thread.Sleep(4); continue; } if (Fma.IsSupported) for (int k = 0; k < 20000; k++) { x = Fma.MultiplyAdd(x, a, b); y = Fma.MultiplyAdd(y, a, b); } else for (int k = 0; k < 20000; k++) d = Math.Sqrt(d * 1.0000001 + 1e-7); }
                    GC.KeepAlive(x.GetElement(0) + y.GetElement(0) + d);
                }) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "SMDWin-PowerJumps" }.Start();
            }
            public void Step(double sec) => _on = sec % 4 < 2;
            public void Dispose() => _end = true;
        }

        // ── the picture ─────────────────────────────────────────────────────────────────────────────────────────────────────

        /// <summary>The scene takes a few hundred MB while it runs; after the test the program goes back to the size it had before.</summary>
        private static void GiveBack() => System.Threading.Tasks.Task.Delay(1500).ContinueWith(_ => { System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce; GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true); });

        internal static Stream Resource(string name) => typeof(GameTest).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        internal static string ShaderText() { using var r = new StreamReader(Resource("SMDWinScene/Kotor.hlsl")); return r.ReadToEnd(); }
        /// <summary>A picture as plain RGBA, brought to size x size; a negative size asks for a strip of eight squares, as the trees have.</summary>
        internal static byte[] Decode(byte[] file, int size)
        {
            int h = Math.Abs(size), w = size < 0 ? h * 8 : h;
            BitmapSource b; using (var m = new MemoryStream(file)) b = BitmapDecoder.Create(m, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); if (b.PixelWidth != w) b = new TransformedBitmap(b, new ScaleTransform(w / (double)b.PixelWidth, h / (double)b.PixelHeight));
            var p = new byte[w * h * 4]; b.CopyPixels(p, w * 4, 0); for (int i = 0; i < p.Length; i += 4) (p[i], p[i + 2]) = (p[i + 2], p[i]); return p;
        }

        /// <summary>The level by the memory of the card; after a few seconds of flight it goes down if the card cannot keep up, then stays fixed.</summary>
        public static int AutoLevel(long vramMB) => vramMB >= 7400 ? 3 : vramMB >= 4800 ? 2 : vramMB >= 1800 ? 1 : 0;

        /// <summary>Windows tells apart a card that hung, one that was taken away and one whose driver failed.</summary>
        internal static string DriverError(int code) => (uint)code switch { 0x887A0005 => "DEVICE_REMOVED", 0x887A0006 => "DEVICE_HUNG", 0x887A0007 => "DEVICE_RESET", 0x887A0020 => "DRIVER_INTERNAL_ERROR", _ => "" } is { Length: > 0 } n ? $"{n} (0x{code:X8})" : $"0x{code:X8}";

        private void RenderThread(IntPtr hwnd, Func<System.Drawing.Size> client)
        {
            Device? dev = null; SwapChain? swap = null; KotorScene? scene = null; RenderTargetView? back = null; VideoMemory? vm = null; HudPainter? hud = null; HudTextures? ht = null; var fences = new Queue<Query>(); var spare = new Stack<Query>();
            try
            {
                Adapter1? pick = null; long best = -1; using (var fac = new Factory1())
                {
                    for (int i = 0; i < fac.GetAdapterCount1(); i++) { var a = fac.GetAdapter1(i); var d = a.Description1; long v = (d.Flags & AdapterFlags.Software) != 0 || d.VendorId == 0x1414 ? -1 : (long)d.DedicatedVideoMemory; if (v >= 0 && _o.Card.Length > 0 && string.Equals(d.Description.Trim(), _o.Card, StringComparison.OrdinalIgnoreCase)) v = long.MaxValue / 2; if (v > best) { pick?.Dispose(); pick = a; best = v; } else a.Dispose(); }
                }
                if (pick == null) throw new InvalidOperationException(_tr("No hardware graphics card was found")); _cardName = pick.Description1.Description.Trim(); long vram = (long)pick.Description1.DedicatedVideoMemory / 1048576; BlackBox.Describe(_cardName, "");
                dev = new Device(pick, DeviceCreationFlags.BgraSupport, FeatureLevel.Level_11_1, FeatureLevel.Level_11_0); pick.Dispose(); var ctx = dev.ImmediateContext;
                var size = client(); int w = Math.Max(64, size.Width), h = Math.Max(64, size.Height);
                using (var dx = dev.QueryInterface<SharpDX.DXGI.Device>()) using (var ad = dx.Adapter) using (var fa = ad.GetParent<Factory>())
                {
                    swap = new SwapChain(fa, dev, new SwapChainDescription { BufferCount = 1, ModeDescription = new ModeDescription(w, h, new Rational(0, 1), Format.R8G8B8A8_UNorm), IsWindowed = true, OutputHandle = hwnd, SampleDescription = new SampleDescription(1, 0), SwapEffect = SwapEffect.Discard, Usage = Usage.RenderTargetOutput }); fa.MakeWindowAssociation(hwnd, WindowAssociationFlags.IgnoreAll);
                }
                void Back() { using var t = swap!.GetBackBuffer<Texture2D>(0); back = new RenderTargetView(dev, t); } Back();
                hud = new HudPainter(_tr); hud.Start(); int level = _o.Level > 0 ? _o.Level - 1 : Quiet ? Math.Min(1, AutoLevel(vram)) : AutoLevel(vram); string hlsl = ShaderText(); bool auto = _o.Level == 0; long seenHud = -1;
                ht = new HudTextures(dev); ctx.ClearRenderTargetView(back, new SharpDX.Color4(.03f, .045f, .07f, 1)); swap.Present(0, 0);
                void Build() { BlackBox.GpuResting(); BlackBox.Stage = "Loading the scene"; scene?.Dispose(); scene = null; var L = SceneLevel.All[level]; KotorWorld wo; using (var s = Resource("SMDWinScene/kotor.pak")) wo = KotorScene.Load(s, L); scene = new KotorScene(dev!, wo, L, hlsl, Decode); scene.Resize(w, h); _levelName = L.Name; BlackBox.Stage = "Measuring the graphics card"; }
                Build(); var clock = Stopwatch.StartNew(); double flight = Math.Max(0, _o.StartAt), last = 0, awake = Awake(); int probe = 0; double probeFrom = 0; var quads = new List<HudQuad>(); long fpsFrom = Environment.TickCount64; int fpsCount = 0, skip = 3;
                AppLogger.Info("Game test: {0}, {1} MB, level {2}{3}", _cardName, vram, _levelName, auto ? " (automatic)" : "");
                while (!_stop)
                {
                    size = client(); if (size.Width > 0 && size.Height > 0 && (size.Width != w || size.Height != h)) { BlackBox.Step = "changing the size of the picture"; w = size.Width; h = size.Height; ctx.ClearState(); back?.Dispose(); back = null; swap.ResizeBuffers(1, w, h, Format.R8G8B8A8_UNorm, SwapChainFlags.None); Back(); scene!.Resize(w, h); skip = 3; }
                    double now = clock.Elapsed.TotalSeconds, dt = now - last; last = now; flight += Math.Min(dt, .1); BlackBox.Flight = flight;   // after a hitch the flight goes on from where it was
                    double aw = Awake(), gap = aw - awake; awake = aw; if (!_ready || skip > 0) { if (_ready) skip--; } else { int ms = (int)Math.Min(gap * 1000, 1e6); if (ms > Result.LongestMs) Result.LongestMs = ms; if (ms >= 1000) { Result.Pauses++; Mark(false); } }
                    double hour = _o.Light switch { 1 => 8.6, 2 => 12.2, 3 => 19.1, _ => KotorScene.DayAt(_ready ? (Environment.TickCount64 - _t0) / 1000.0 : 0, Minutes) };
                    float S = Math.Clamp(Math.Min(h / 1080f, w / 1500f), .62f, 2.2f); if (hud.Latest is { } card && card.Version != seenHud) { seenHud = card.Version; ht.Update(ctx, card); }
                    hud.Ask(new HudState { Note = Environment.TickCount64 < _noteUntil ? _note : _blind ? _tr("No temperatures: the limits do not protect") : "", Scale = S, Info = Quiet && _o.Info == 0 ? 1 : _o.Info, Ran = _ready ? (Environment.TickCount64 - _t0) / 1000.0 : 0, Left = _left, Fps = _fps, Stage = _stage, StageNumber = _stage < 0 ? 0 : _plan.IndexOf(_stage) + 1, StageCount = _plan.Count, StageFrac = _stageFrac, Level = _levelName, Auto = auto, Card = _cardName, VideoTestedMB = Interlocked.Read(ref _videoTested), VideoHeldMB = vm?.HeldMB ?? 0, VramMB = vram, Ready = _ready, FrameMs = _frameMs, FrameAt = _frameAt });
                    BlackBox.Step = "drawing the scene"; ht.Quads(quads, w, S, Quiet && _o.Info == 0 ? 1 : _o.Info, DateTime.Now); scene!.Render(back!, flight, hour, quads);
                    if (vm != null && _ready) { bool heavy = NeedsVideo(_stage); BlackBox.Step = "checking the video memory"; if (heavy || fpsCount % 24 == 0) { vm.Step(ctx, !heavy ? 1 : FpsCap > 0 ? 2 : _fps > 140 ? 8 : _fps > 90 ? 4 : 2);   // a strong card draws the scene too easily: the memory check fills the rest of its time
                    _videoTested = vm.TestedMB; BlackBox.VideoMemoryErrors = vm.Errors; } BlackBox.VideoMemoryMB = vm.HeldMB + scene.BytesUsed / 1048576; }
                    BlackBox.Step = "sending the picture to the screen"; swap.Present(0, 0); BlackBox.ImageAlive(); BlackBox.Step = "waiting for the graphics card";
                    // at most two pictures on their way: the wait is where a card that stopped answering is noticed
                    var q = spare.Count > 0 ? spare.Pop() : new Query(dev, new QueryDescription { Type = QueryType.Event }); ctx.End(q); fences.Enqueue(q);
                    while (fences.Count > (_ready ? 2 : 1)) { var f = fences.Peek(); if (ctx.GetData(f, AsynchronousFlags.None, out SharpDX.Mathematics.Interop.RawBool done) && done) { spare.Push(fences.Dequeue()); BlackBox.GpuAlive(); } else if (_stop) break; else Thread.Sleep(0); }
                    var rm = dev.DeviceRemovedReason; if (rm.Failure) throw new SharpDX.SharpDXException(rm);
                    _frameMs[_frameAt] = (float)((clock.Elapsed.TotalSeconds - now) * 1000); _frameAt = (_frameAt + 1) % _frameMs.Length; fpsCount++; long tk = Environment.TickCount64; if (tk - fpsFrom >= 1000) { _fps = fpsCount * 1000f / (tk - fpsFrom); fpsFrom = tk; fpsCount = 0; BlackBox.Fps = _fps; if (_ready && !(_pulse != null)) { _fpsSum += _fps; _fpsN++; _fpsLow = Math.Min(_fpsLow, _fps); } }
                    if (!_ready)
                    {
                        // the measuring at the start (10 seconds in all): too heavy → one level down and measured again
                        if (probe == 0) { probe = 1; probeFrom = now; }
                        else if (now - probeFrom > (auto ? 4 : 1.5)) { if (auto && level > 0 && _fps < 28) { level--; Build(); probe = 0; continue; } if (_o.VideoMemoryPct > 0 && _plan.Any(NeedsVideo)) { BlackBox.GpuResting(); BlackBox.Stage = "Filling the video memory"; vm = new VideoMemory(dev, vram, _o.VideoMemoryPct, scene.BytesUsed / 1048576); } skip = 3; _t0 = Environment.TickCount64; _ready = true; BlackBox.Describe(_cardName, LevelText(_levelName, _tr)); }
                    }
                    double cap = _pulse != null && !_pulse.On ? 12 : FpsCap; if (cap > 0) { double rest = 1 / cap - (clock.Elapsed.TotalSeconds - now); if (rest > .001) Thread.Sleep((int)(rest * 1000)); }
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warning(ex, "GameTest scene"); Result.Problem = true; bool reset = ex is SharpDX.SharpDXException s && (uint)s.ResultCode.Code is 0x887A0005 or 0x887A0006 or 0x887A0007 or 0x887A0020;
                int why = 0; if (reset) { try { why = dev?.DeviceRemovedReason.Code ?? 0; } catch (Exception x) { AppLogger.Swallowed(x); } if (why == 0) why = ((SharpDX.SharpDXException)ex).ResultCode.Code; Result.Detail = DriverError(why) + " · " + BlackBox.Step; AppLogger.Warning("Game test: driver error {0}", Result.Detail); }
                if (_reason.Length == 0) _reason = reset ? "graphics driver restarted" : (_ready ? "ended by an error: " : "could not start: ") + ex.Message; _stop = true;
            }
            finally
            {
                if (vm != null && !Result.Problem) try { vm.Collect(dev!.ImmediateContext, 1000); _videoTested = vm.TestedMB; BlackBox.VideoMemoryErrors = vm.Errors; } catch (Exception ex) { AppLogger.Swallowed(ex); }
                if (vm != null) Result.VideoHeldMB = vm.HeldMB; foreach (var q in fences) q.Dispose(); foreach (var q in spare) q.Dispose(); hud?.Dispose(); try { dev?.ImmediateContext.ClearState(); vm?.Dispose(); ht?.Dispose(); scene?.Dispose(); back?.Dispose(); swap?.Dispose(); dev?.ImmediateContext.Flush(); dev?.Dispose(); } catch (Exception ex) { AppLogger.Swallowed(ex); }
                scene = null; Finish(); GiveBack();
            }
        }
    }

    /// <summary>
    /// Fills the free video memory with values that can be calculated again, and checks them block by block while the scene is drawn; each
    /// checked block gets new values. A wrong value means a fault of the video memory (or an overclock that is too high).
    /// </summary>
    internal sealed class VideoMemory : IDisposable
    {
        private const int BlockMB = 64; private readonly List<(Buffer B, UnorderedAccessView U)> _blocks = new(); private readonly List<uint> _seed = new(); private readonly ComputeShader _fill, _check; private readonly Buffer _cb, _count, _read; private readonly UnorderedAccessView _countU; private int _next; private int _waiting; private uint _run = 1; private readonly HashSet<int> _bad = new();
        public int Errors { get; private set; } public long TestedMB { get; private set; } public long HeldMB => _blocks.Count * (long)BlockMB;
        private const string Src = @"RWByteAddressBuffer B : register(u0); RWByteAddressBuffer C : register(u1); cbuffer P : register(b0) { uint seed; uint a, b, c; };
uint4 V(uint i) { uint4 x = i * 4u + uint4(0, 1, 2, 3); x = (x ^ seed) * 2654435761u; x ^= x >> 15; x *= 2246822519u; x ^= x >> 13; return x; }
[numthreads(256, 1, 1)] void Fill(uint3 t : SV_DispatchThreadID) { uint i = t.x + t.y * 65536; B.Store4(i * 16, V(i)); }
[numthreads(256, 1, 1)] void Check(uint3 t : SV_DispatchThreadID) { uint i = t.x + t.y * 65536; uint4 d = B.Load4(i * 16) ^ V(i); if (any(d != 0)) C.InterlockedAdd(0, 1); }";
        public VideoMemory(Device d, long vramMB, int pct, long usedMB)
        {
            ComputeShader Cs(string n) { using var r = SharpDX.D3DCompiler.ShaderBytecode.Compile(Src, n, "cs_5_0"); if (r.Bytecode == null) throw new InvalidOperationException(r.Message); return new ComputeShader(d, r.Bytecode.Data); }
            _fill = Cs("Fill"); _check = Cs("Check"); _cb = new Buffer(d, 16, ResourceUsage.Default, BindFlags.ConstantBuffer, CpuAccessFlags.None, ResourceOptionFlags.None, 0);
            _count = new Buffer(d, 16, ResourceUsage.Default, BindFlags.UnorderedAccess, CpuAccessFlags.None, ResourceOptionFlags.BufferAllowRawViews, 0); _countU = Raw(d, _count, 16); _read = new Buffer(d, 16, ResourceUsage.Staging, BindFlags.None, CpuAccessFlags.Read, ResourceOptionFlags.None, 0);
            // a card without memory of its own borrows the computer's: a small part is enough there. A reserve stays for Windows and the screen.
            long goal = vramMB < 900 ? 256 : Math.Max(0, vramMB * pct / 100 - usedMB - 350); if (Free(d) is long free) goal = Math.Min(goal, Math.Max(0, free - 200)); var x = d.ImmediateContext;
            while ((_blocks.Count + 1) * (long)BlockMB <= goal)
            {
                try { var b = new Buffer(d, BlockMB * 1048576, ResourceUsage.Default, BindFlags.UnorderedAccess, CpuAccessFlags.None, ResourceOptionFlags.BufferAllowRawViews, 0); _blocks.Add((b, Raw(d, b, BlockMB * 1048576))); _seed.Add(_run++ * 7919); Run(x, _fill, _blocks.Count - 1); if (_blocks.Count % 8 == 0) x.Flush(); }
                catch (SharpDX.SharpDXException ex) when ((uint)ex.ResultCode.Code == 0x8007000E) { break; }   // full
            }
            AppLogger.Info("Video memory check: {0} MB held of {1} MB", HeldMB, vramMB);
        }
        /// <summary>What Windows still allows this program to take on the card, in MB; null = the question is not known (before Windows 10).</summary>
        private static long? Free(Device d)
        {
            try { using var dx = d.QueryInterface<SharpDX.DXGI.Device>(); using var ad = dx.Adapter; using var a3 = ad.QueryInterfaceOrNull<Adapter3>(); if (a3 == null) return null; var i = a3.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local); return i.Budget > 0 ? Math.Max(0, (i.Budget - i.CurrentUsage) / 1048576) : null; }
            catch (Exception ex) { AppLogger.Swallowed(ex); return null; }
        }
        /// <summary>Waits for the check that is still on its way: an error in the last blocks counts too.</summary>
        public void Collect(DeviceContext x, int ms) { x.Flush(); long end = Environment.TickCount64 + ms; while (_waiting > 0 && Environment.TickCount64 < end) { Read(x); if (_waiting > 0) Thread.Sleep(5); } if (_waiting > 0) AppLogger.Warning("Video memory check: the last {0} MB were not confirmed", _waiting * BlockMB); }
        private static UnorderedAccessView Raw(Device d, Buffer b, int bytes) => new(d, b, new UnorderedAccessViewDescription { Format = Format.R32_Typeless, Dimension = UnorderedAccessViewDimension.Buffer, Buffer = new UnorderedAccessViewDescription.BufferResource { FirstElement = 0, ElementCount = bytes / 4, Flags = UnorderedAccessViewBufferFlags.Raw } });
        private void Run(DeviceContext x, ComputeShader s, int i) { var p = new SharpDX.Int4((int)_seed[i], 0, 0, 0); x.UpdateSubresource(ref p, _cb); x.ComputeShader.Set(s); x.ComputeShader.SetConstantBuffer(0, _cb); x.ComputeShader.SetUnorderedAccessViews(0, _blocks[i].U, _countU); x.Dispatch(256, BlockMB * 1048576 / 16 / 65536, 1); x.ComputeShader.SetUnorderedAccessViews(0, new UnorderedAccessView?[] { null, null }!); }
        public void Step(DeviceContext x, int blocks)
        {
            if (_blocks.Count == 0) return;
            Read(x); if (_waiting > 0) return;
            Begin(x, blocks);
        }
        private void Read(DeviceContext x)
        {
            if (_waiting > 0) { try { var m = x.MapSubresource(_read, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.DoNotWait); if (m.DataPointer != IntPtr.Zero) { int e = Marshal.ReadInt32(m.DataPointer); x.UnmapSubresource(_read, 0); TestedMB += _waiting * BlockMB; _waiting = 0; if (e > 0) { Errors += e; AppLogger.Warning("Video memory check: {0} wrong values", e); } } } catch (SharpDX.SharpDXException ex) when ((uint)ex.ResultCode.Code == 0x887A000A) { } }
        }
        private void Begin(DeviceContext x, int blocks)
        {
            x.ClearUnorderedAccessView(_countU, new SharpDX.Mathematics.Interop.RawInt4(0, 0, 0, 0));
            for (int k = 0; k < blocks; k++) { int i = _next; _next = (_next + 1) % _blocks.Count; Run(x, _check, i); _seed[i] = _run++ * 7919; Run(x, _fill, i); _waiting++; } x.CopyResource(_count, _read);
        }
        public void Dispose() { foreach (var (b, u) in _blocks) { u.Dispose(); b.Dispose(); } _countU.Dispose(); _count.Dispose(); _read.Dispose(); _cb.Dispose(); _fill.Dispose(); _check.Dispose(); }
    }
}
