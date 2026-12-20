using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    public class BenchTimelineTests
    {
        private sealed class Clock { public double T; public double Now() => T; }

        [Fact]
        public void CoolingAndGraphics_AreSeparate()
        {
            // 19.12 report: cooling 10 s then graphics 39 s — the graphics time must be 39 s, not the 10 s of the pause
            var c = new Clock(); var tl = new BenchTimeline(c.Now);
            tl.Begin("Processor"); c.T = 29.4;
            tl.Begin("Memory"); c.T = 51.9;
            tl.Begin("Cooldown"); c.T = 61.9;
            tl.Begin("Graphics"); c.T = 70; tl.Begin("Graphics"); c.T = 100.9;   // a sub-step does not split the phase
            tl.Begin("Storage"); c.T = 112.7;
            tl.Close(true);
            var t = tl.Totals();
            Assert.Equal(5, t.Count);
            Assert.Equal("Cooldown", t[2].Step); Assert.Equal(10, t[2].Seconds, 3);
            Assert.Equal("Graphics", t[3].Step); Assert.Equal(39, t[3].Seconds, 3);
            Assert.Equal(112.7, tl.Total, 3);    // the intervals explain the whole run
        }

        [Fact]
        public void StoppedRun_MarksTheOpenPhaseIncomplete()
        {
            var c = new Clock(); var tl = new BenchTimeline(c.Now);
            tl.Begin("Graphics"); c.T = 5;
            tl.Close(false);
            var t = tl.Totals();
            Assert.Single(t);
            Assert.Equal("Graphics (incomplete)", t[0].Step);
            Assert.Equal(5, t[0].Seconds, 3);
        }
    }
}
