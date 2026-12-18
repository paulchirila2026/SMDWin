using System;

namespace SMDWin.Services
{
    /// <summary>
    /// The highest (and lowest) readings seen WHILE a stress test was running — kept only for the PDF report.
    /// The on-screen Min/Max boxes are reset when the chart range changes or "Reset Min/Max" is pressed;
    /// the report must never depend on them, so it reads its peaks from here.
    /// </summary>
    public sealed class StressPeaks
    {
        private readonly object _l = new();
        public float? CpuMin, CpuMax, GpuMin, GpuMax, GpuVramMax;
        public float CpuPowerMax, CpuLoadMax, GpuLoadMax, GpuFreqMax, GpuPowerMax;
        public float CpuFreqMin = float.MaxValue, CpuFreqMax; public double CpuFreqSum; public int CpuFreqCnt;

        /// <summary>Processor power while the processor itself is under full load (≥ 80 %), with the time — the short boost at the
        /// start and the power held afterwards tell a power limit (normal) from heat.</summary>
        private readonly System.Collections.Generic.List<(DateTime T, float W)> _cpuPower = new();

        public StressPeaks Copy()
        {
            lock (_l)
            {
                var c = (StressPeaks)MemberwiseClone();
                typeof(StressPeaks).GetField(nameof(_cpuPower), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                    .SetValue(c, new System.Collections.Generic.List<(DateTime, float)>(_cpuPower));
                return c;
            }
        }

        /// <summary>(boost, held) when the power clearly dropped after the first minute of full load: the boost = the highest
        /// reading in the first 60 s, held = the average after 120 s. Null when there is not enough data or no drop.</summary>
        public (float Boost, float Held)? PowerLimitStep()
        {
            lock (_l) return PowerLimitStep(_cpuPower);
        }

        public static (float Boost, float Held)? PowerLimitStep(System.Collections.Generic.IReadOnlyList<(DateTime T, float W)> pts)
        {
            if (pts.Count < 20) return null;
            var t0 = pts[0].T;
            float boost = 0; double sum = 0; int n = 0;
            foreach (var (t, w) in pts)
            {
                double s = (t - t0).TotalSeconds;
                if (s <= 60) boost = Math.Max(boost, w);
                else if (s >= 120) { sum += w; n++; }
            }
            if (n < 10 || boost <= 0) return null;
            float held = (float)(sum / n);
            return held < boost * 0.88f ? (boost, held) : null;
        }



        public void Note(TempSnapshot snap, float cpuLoad, float gpuLoad)
        {
            if (snap == null) return;
            lock (_l)
            {
                if (snap.CpuTemp is float ct && ct > 0) { CpuMin = CpuMin.HasValue ? Math.Min(CpuMin.Value, ct) : ct; CpuMax = CpuMax.HasValue ? Math.Max(CpuMax.Value, ct) : ct; }
                if (snap.GpuTemp is float gt && gt > 0) { GpuMin = GpuMin.HasValue ? Math.Min(GpuMin.Value, gt) : gt; GpuMax = GpuMax.HasValue ? Math.Max(GpuMax.Value, gt) : gt; }
                if (snap.CpuPowerW is float cp && cp > 0)
                {
                    CpuPowerMax = Math.Max(CpuPowerMax, cp);
                    if (!float.IsNaN(cpuLoad) && cpuLoad >= 80) { _cpuPower.Add((DateTime.Now, cp)); if (_cpuPower.Count > 20000) _cpuPower.RemoveAt(0); }
                }
                if (!float.IsNaN(cpuLoad) && cpuLoad >= 0) CpuLoadMax = Math.Max(CpuLoadMax, cpuLoad);
                if (!float.IsNaN(gpuLoad) && gpuLoad >= 0) GpuLoadMax = Math.Max(GpuLoadMax, gpuLoad);
                if (snap.CpuFreqMHz is float cf && cf > 0) { CpuFreqMin = Math.Min(CpuFreqMin, cf); CpuFreqMax = Math.Max(CpuFreqMax, cf); CpuFreqSum += cf; CpuFreqCnt++; }
                if (snap.GpuFreqMHz is float gf && gf > 0) GpuFreqMax = Math.Max(GpuFreqMax, gf);
                if (snap.GpuPowerW is float gp && gp > 0) GpuPowerMax = Math.Max(GpuPowerMax, gp);
                if (snap.GpuMemUsedMB is float gv && gv > 0) GpuVramMax = GpuVramMax.HasValue ? Math.Max(GpuVramMax.Value, gv) : gv;
            }
        }
    }
}
