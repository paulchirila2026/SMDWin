using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace SMDWin.Services
{
    /// <summary>
    /// GPU load the way Task Manager shows it: Windows keeps one "GPU Engine" counter per process and per engine (3D, Copy,
    /// Video Encode…). The load of an engine is the sum over all processes; the GPU load is the busiest engine, not the sum
    /// of all engines (summing 3D 62 % + Copy 15 % + … gave 100 % where Task Manager says 62 %).
    /// </summary>
    internal static class GpuEngineLoad
    {
        private static Dictionary<string, CounterSample> _prev = new();
        private static PerformanceCounterCategory? _cat;
        private static bool _broken;

        /// <summary>Busiest engine %, video encode %, video decode %. ok = false on the first call or when the counters are
        /// missing; the caller then keeps its old method.</summary>
        public static (bool ok, float load, float encode, float decode) Read()
        {
            if (_broken) return (false, 0, 0, 0);
            long costStart = Stopwatch.GetTimestamp();
            try
            {
                _cat ??= new PerformanceCounterCategory("GPU Engine");
                var data = _cat.ReadCategory()["Utilization Percentage"];
                if (data == null) { _broken = true; return (false, 0, 0, 0); }
                var cur = new Dictionary<string, CounterSample>(data.Count);
                var perEngine = new Dictionary<string, double>();
                bool any = false;
                foreach (InstanceData inst in data.Values)
                {
                    string name = inst.InstanceName;
                    var sample = inst.Sample;
                    cur[name] = sample;
                    if (!_prev.TryGetValue(name, out var before)) continue;
                    double v = CounterSample.Calculate(before, sample);
                    if (!double.IsFinite(v) || v < 0) continue;
                    any = true;
                    // "pid_1234_luid_0x…_phys_0_eng_3_engtype_3D" → the engine key without the process part
                    int at = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                    string key = at >= 0 ? name.Substring(at) : name;
                    perEngine[key] = (perEngine.TryGetValue(key, out var s) ? s : 0) + v;
                }
                _prev = cur;
                if (!any) return (false, 0, 0, 0);
                double load = 0, enc = 0, dec = 0;
                foreach (var kv in perEngine)
                {
                    double v = Math.Min(100, kv.Value);
                    if (v > load) load = v;
                    if (kv.Key.Contains("engtype_VideoEncode", StringComparison.OrdinalIgnoreCase) && v > enc) enc = v;
                    if (kv.Key.Contains("engtype_VideoDecode", StringComparison.OrdinalIgnoreCase) && v > dec) dec = v;
                }
                return (true, (float)load, (float)enc, (float)dec);
            }
            catch (Exception ex)
            {
                _broken = true;
                AppLogger.Warning(ex, "GpuEngineLoad: GPU Engine counters unavailable, using the older method");
                return (false, 0, 0, 0);
            }
            finally { CostMeter.Add("GPU load counters", costStart); }
        }
    }
}
