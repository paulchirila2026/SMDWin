using System;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>The numbers behind the dials: the tint of the tip, the scale divisions and the mark of the recent maximum.</summary>
    public class DialMathTests
    {
        [Fact]
        public void Tip_StartsPlain_AndOnlyGrows()
        {
            Assert.Equal(0, DialMath.TipAmount(0));
            Assert.Equal(0, DialMath.TipAmount(0.35));
            double last = 0;
            for (int i = 0; i <= 100; i++) { double v = DialMath.TipAmount(i / 100.0); Assert.True(v >= last); last = v; }
            Assert.True(Math.Abs(last - DialMath.TipStrength) < 0.0001);
            Assert.Equal(0, DialMath.TipAmount(double.NaN));
            Assert.Equal(DialMath.TipAmount(1), DialMath.TipAmount(7));
        }

        [Theory]
        [InlineData(70, 50)]
        [InlineData(40, 20)]
        [InlineData(26, 10)]
        [InlineData(14, 0)]
        public void SmallerDials_HaveFewerMarks(double radius, int marks)
        {
            var (count, major) = DialMath.Divisions(radius);
            Assert.Equal(marks, count);
            Assert.True(major > 0 && count % major == 0);
        }

        [Fact]
        public void RecentPeak_IsHeld_ThenForgotten()
        {
            var p = new RecentPeak(60_000);
            Assert.True(double.IsNaN(p.Max(0)));
            p.Add(20, 0); p.Add(90, 1_000); p.Add(40, 2_000); p.Add(30, 30_000);
            Assert.Equal(90, p.Max(30_000));
            Assert.Equal(90, p.Max(61_000));
            Assert.Equal(40, p.Max(61_500));   // the 90 is older than a minute
            Assert.Equal(30, p.Max(62_500));
            Assert.True(double.IsNaN(p.Max(100_000)));
            p.Add(double.NaN, 100_000);
            Assert.True(double.IsNaN(p.Max(100_000)));
        }
    }
}
