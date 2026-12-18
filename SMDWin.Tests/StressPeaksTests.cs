using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    // The stress report's peaks come from here, not from the on-screen Min/Max boxes (which a chart-range change resets).
    public class StressPeaksTests
    {
        [Fact]
        public void KeepsTheHighestValueOfEveryTest()
        {
            var p = new StressPeaks();
            p.Note(new TempSnapshot { CpuTemp = 94, GpuTemp = 45, CpuPowerW = 74.9f, GpuPowerW = 7.4f, GpuMemUsedMB = 260 }, 100, 25);   // test 1: processor
            p.Note(new TempSnapshot { CpuTemp = 55, GpuTemp = 70, CpuPowerW = 19f, GpuPowerW = 76.1f, GpuFreqMHz = 2100, GpuMemUsedMB = 1000 }, 15, 100); // test 2: video card
            var c = p.Copy();
            Assert.Equal(94f, c.CpuMax);
            Assert.Equal(70f, c.GpuMax);
            Assert.Equal(74.9f, c.CpuPowerMax);
            Assert.Equal(76.1f, c.GpuPowerMax);
            Assert.Equal(100f, c.CpuLoadMax);
            Assert.Equal(100f, c.GpuLoadMax);
            Assert.Equal(2100f, c.GpuFreqMax);
            Assert.Equal(1000f, c.GpuVramMax);
        }

        [Fact]
        public void IgnoresMissingReadings()
        {
            var p = new StressPeaks();
            p.Note(new TempSnapshot(), float.NaN, float.NaN);
            var c = p.Copy();
            Assert.Null(c.CpuMax);
            Assert.Equal(0f, c.CpuPowerMax);
            Assert.Equal(0f, c.GpuLoadMax);
        }

        [Fact]
        public void PowerLimitStep_BoostThenHeld()
        {
            var t0 = new System.DateTime(2026, 12, 17, 16, 9, 54);
            var pts = new System.Collections.Generic.List<(System.DateTime, float)>();
            for (int s = 0; s < 180; s++) pts.Add((t0.AddSeconds(s), s < 85 ? 72f : 60f));   // the LOQ of 17.12
            var r = StressPeaks.PowerLimitStep(pts);
            Assert.NotNull(r);
            Assert.Equal(72f, r!.Value.Boost);
            Assert.InRange(r.Value.Held, 59.9f, 60.1f);
        }

        [Fact]
        public void PowerLimitStep_FlatPower_None()
        {
            var t0 = System.DateTime.Today;
            var pts = new System.Collections.Generic.List<(System.DateTime, float)>();
            for (int s = 0; s < 180; s++) pts.Add((t0.AddSeconds(s), 65f));
            Assert.Null(StressPeaks.PowerLimitStep(pts));
        }
    }
}
