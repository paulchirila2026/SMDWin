using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace SMDWin.Services
{
    /// <summary>
    /// The processor load as Task Manager shows it ("Processor Information \ % Processor Utility"): time busy weighted by the
    /// real clock speed, so a CPU in turbo reads higher than the plain busy time the sensor library reports (e.g. 70 % in
    /// Task Manager while the sensor said 23 %). Created in the background (the first counter can take seconds); the first
    /// reading after creation is skipped, because it is meaningless (it was the cause of the "100 %" right after start).
    /// Returns null until a valid reading exists or on Windows versions without the counter.
    /// </summary>
    internal static class WinCpuUtility
    {
        private static PerformanceCounter? _pc;
        private static bool _starting, _unavailable, _primed;
        private static float? _last;
        private static DateTime _lastAt;
        private static readonly object _lock = new();

        public static float? Read()
        {
            if (_unavailable) return null;
            if (_pc == null) { StartOnce(); return null; }
            lock (_lock)
            {
                if ((DateTime.UtcNow - _lastAt).TotalMilliseconds < 700) return _last;   // too soon: the counter needs a gap
                try
                {
                    float v = _pc.NextValue();
                    _lastAt = DateTime.UtcNow;
                    if (!_primed) { _primed = true; return null; }
                    if (!float.IsFinite(v) || v < 0) return _last;
                    _last = Math.Min(100f, v);
                    return _last;
                }
                catch (Exception ex) { AppLogger.Debug($"WinCpuUtility: {ex.Message}"); _unavailable = true; return null; }
            }
        }

        private static void StartOnce()
        {
            lock (_lock) { if (_starting) return; _starting = true; }
            Task.Run(() =>
            {
                try
                {
                    var pc = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total", true);
                    pc.NextValue();
                    lock (_lock) { _pc = pc; _lastAt = DateTime.UtcNow; _primed = false; }
                }
                catch (Exception ex) { _unavailable = true; AppLogger.Info($"WinCpuUtility: counter unavailable ({ex.Message}) — the sensor load is used"); }
            });
        }
    }
}
