using SMDWin.Views;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>Build 213: the test bar in Temp &amp; Stress gives things up in a fixed order, and only because of the width.</summary>
    public class Build213Tests
    {
        [Fact]
        public void ANarrowerBar_NeverBringsSomethingBack()
        {
            int before = 0; var seen = new System.Collections.Generic.HashSet<int>();
            for (double w = 1700; w > 500; w--) { int l = StressBarFit.Level(w, 900, 170, 80, 190, 40); Assert.True(l >= before); before = l; seen.Add(l); }
            Assert.Equal(4, seen.Count);
        }

        [Theory]
        [InlineData(1360, StressBarFit.Everything)]
        [InlineData(1359, StressBarFit.ExtrasInMenu)]
        [InlineData(1209, StressBarFit.RangeInMenu)]
        [InlineData(1129, StressBarFit.NoLabels)]
        public void TheOrderIs_ResetAndPdf_ThenTheInterval_ThenTheLabels(double width, int level) => Assert.Equal(level, StressBarFit.Level(width, 900, 170, 80, 190, 40));
    }
}
