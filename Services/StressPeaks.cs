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

        public StressPeaks Copy() { lock (_l) return (StressPeaks)MemberwiseClone(); }

        public void Note(TempSnapshot snap, float cpuLoad, float gpuLoad)
        {
            if (snap == null) return;
            lock (_l)
            {
                if (snap.CpuTemp is float ct && ct > 0) { CpuMin = CpuMin.HasValue ? Math.Min(CpuMin.Value, ct) : ct; CpuMax = CpuMax.HasValue ? Math.Max(CpuMax.Value, ct) : ct; }
                if (snap.GpuTemp is float gt && gt > 0) { GpuMin = GpuMin.HasValue ? Math.Min(GpuMin.Value, gt) : gt; GpuMax = GpuMax.HasValue ? Math.Max(GpuMax.Value, gt) : gt; }
                if (snap.CpuPowerW is float cp && cp > 0) CpuPowerMax = Math.Max(CpuPowerMax, cp);
                if (!float.IsNaN(cpuLoad) && cpuLoad >= 0) CpuLoadMax = Math.Max(CpuLoadMax, cpuLoad);
                if (!float.IsNaN(gpuLoad) && gpuLoad >= 0) GpuLoadMax = Math.Max(GpuLoadMax, gpuLoad);
                if (snap.GpuFreqMHz is float gf && gf > 0) GpuFreqMax = Math.Max(GpuFreqMax, gf);
                if (snap.GpuPowerW is float gp && gp > 0) GpuPowerMax = Math.Max(GpuPowerMax, gp);
                if (snap.GpuMemUsedMB is float gv && gv > 0) GpuVramMax = GpuVramMax.HasValue ? Math.Max(GpuVramMax.Value, gv) : gv;
            }
        }
    }
}
