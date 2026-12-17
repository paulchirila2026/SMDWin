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
    }
}
