using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace SMDWin.Services
{
    /// <summary>
    /// Keeps the PC and the screen on while a measurement runs. Each user holds its own request, so one that ends does not take it away
    /// from another. (23.12, Dell XPS on battery: a benchmark lost 75 seconds in the memory test.) Closing the lid still puts the PC to sleep.
    /// </summary>
    internal sealed class KeepAwake : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Reason { public uint Version, Flags; [MarshalAs(UnmanagedType.LPWStr)] public string Text; }
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr PowerCreateRequest(ref Reason r);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool PowerSetRequest(IntPtr h, int type);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool PowerClearRequest(IntPtr h, int type);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        private IntPtr _h;

        private KeepAwake() { }
        public static KeepAwake Begin(string what)
        {
            var k = new KeepAwake();
            try
            {
                var r = new Reason { Version = 0, Flags = 1, Text = "SMD Win: " + what }; IntPtr h = PowerCreateRequest(ref r);
                if (h == IntPtr.Zero || h == new IntPtr(-1)) { AppLogger.Warning("KeepAwake: not available ({0})", Marshal.GetLastWin32Error()); return k; }
                k._h = h; bool ok = PowerSetRequest(h, 0 /* screen */) & PowerSetRequest(h, 1 /* system */); AppLogger.Info("KeepAwake: {0}, {1}", what, ok ? "on" : "refused");
            }
            catch (Exception ex) { AppLogger.Warning(ex, "KeepAwake"); }
            return k;
        }

        public void Dispose()
        {
            IntPtr h = Interlocked.Exchange(ref _h, IntPtr.Zero); if (h == IntPtr.Zero) return;
            try { PowerClearRequest(h, 0); PowerClearRequest(h, 1); CloseHandle(h); } catch (Exception ex) { AppLogger.Swallowed(ex); }
        }
    }

    /// <summary>
    /// Watches a run from its own thread and notes when it was interrupted: the PC slept, the whole program stood still, or only the window
    /// did not answer. A result measured across the first two is not a result.
    /// </summary>
    internal sealed class RunWatch : IDisposable
    {
        public enum Kind { Slept, Stood, Window }
        public sealed record Gap(Kind Kind, string Phase, double Seconds);
        /// <summary>Shorter pauses happen on a busy PC and change nothing.</summary>
        public const int StoodMs = 3000, WindowMs = 5000;

        private readonly Func<string> _phase; private readonly List<Gap> _gaps = new(); private readonly object _lock = new();
        private long _beat, _last = -1, _lastAwake, _silentSince = -1; private string _lastPhase = "", _silentPhase = ""; private volatile bool _stop;

        public RunWatch(Func<string> phase, bool start = true)
        {
            _phase = phase; Beat(); if (!start) return;
            new Thread(() =>
            {
                while (!_stop) { try { Step(Environment.TickCount64, AwakeMs(), Volatile.Read(ref _beat)); } catch (Exception ex) { AppLogger.Swallowed(ex); } Thread.Sleep(250); }
            }) { IsBackground = true, Name = "SMDWin-RunWatch", Priority = ThreadPriority.AboveNormal }.Start();
        }

        /// <summary>Called by the window, a few times a second.</summary>
        public void Beat() => Volatile.Write(ref _beat, Environment.TickCount64);
        public List<Gap> Gaps { get { lock (_lock) return _gaps.ToList(); } }

        /// <summary>Seconds in which nothing could be measured during a phase (null = the whole run).</summary>
        public double Lost(string? phase = null) => Gaps.Where(g => g.Kind != Kind.Window && (phase == null || g.Phase == phase)).Sum(g => g.Seconds);
        public double WindowSilent => Gaps.Where(g => g.Kind == Kind.Window).Sum(g => g.Seconds);
        public bool Slept => Gaps.Any(g => g.Kind == Kind.Slept);

        internal void Step(long now, long awake, long beat)
        {
            string phase = _phase() ?? "";
            if (_last >= 0 && now - _last >= StoodMs)
            {
                long gap = now - _last, asleep = gap - Math.Max(0, awake - _lastAwake);
                Add(new Gap(asleep > gap / 2 ? Kind.Slept : Kind.Stood, _lastPhase, gap / 1000.0));
                _silentSince = -1; Volatile.Write(ref _beat, now); beat = now;   // the window could not answer either: not counted twice
            }
            _last = now; _lastAwake = awake; _lastPhase = phase;
            if (_silentSince >= 0) { if (beat != _silentSince) { Add(new Gap(Kind.Window, _silentPhase, (beat - _silentSince) / 1000.0)); _silentSince = -1; } }
            else if (now - beat >= WindowMs) { _silentSince = beat; _silentPhase = phase; }
        }

        private void Add(Gap g) { lock (_lock) _gaps.Add(g); AppLogger.Warning("RunWatch: {0} for {1:0.0} s during “{2}”", g.Kind, g.Seconds, g.Phase); }

        [DllImport("kernel32.dll")] private static extern bool QueryUnbiasedInterruptTime(out ulong t);
        /// <summary>Milliseconds since the start of Windows, without the time asleep.</summary>
        internal static long AwakeMs() => QueryUnbiasedInterruptTime(out ulong t) ? (long)(t / 10000) : Environment.TickCount64;
        public void Dispose() => _stop = true;
    }

    /// <summary>Why the processor kept less than its speed in the processor test. Only what was seen during that test counts.</summary>
    internal static class BenchSlowdown
    {
        public enum Cause { None, Heat, Power, Unknown }

        /// <summary>Said without a figure only when the loss is within the noise of the measurement.</summary>
        public static bool KeptItsSpeed(double kept) => kept >= 0.95;

        /// <param name="kept">speed at the end / speed at the start of the full load (null = not measured)</param>
        /// <param name="clockMax">highest clock under full load; <paramref name="clockMin"/> the lowest</param>
        /// <param name="maxTemp">highest processor temperature in the processor test, not in the whole run</param>
        /// <param name="thermalSeconds">how long the processor or Windows reported a temperature limit; the same for power</param>
        public static Cause Of(double? kept, double clockMax, double clockMin, double maxTemp, double thermalSeconds, double powerSeconds, bool onBattery)
        {
            bool slowed = kept is double k ? k < 0.85 : clockMax > 0 && clockMin > 0 && clockMin < clockMax * 0.75;
            if (!slowed) return Cause.None;
            if (thermalSeconds >= 2 && thermalSeconds >= powerSeconds) return Cause.Heat;
            if (powerSeconds >= 2) return Cause.Power;
            if (maxTemp >= 92) return Cause.Heat;
            return onBattery ? Cause.Power : Cause.Unknown;
        }
    }
}
