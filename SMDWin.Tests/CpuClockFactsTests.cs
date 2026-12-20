using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    // A steady clock is normal on processors without turbo and on hybrid ones (one rule for the three detectors).
    public class CpuClockFactsTests
    {
        [Theory]
        [InlineData("Intel(R) Pentium(R) CPU B950 @ 2.10GHz", true)]
        [InlineData("Intel(R) Celeron(R) CPU 1000M @ 1.80GHz", true)]
        [InlineData("Intel(R) Core(TM) i3-7100U CPU @ 2.40GHz", true)]
        [InlineData("Intel(R) Core(TM) i5-7200U CPU @ 2.50GHz", false)]
        [InlineData("AMD Ryzen 7 4800H with Radeon Graphics", false)]
        public void NoTurboByNameWhenNotInDatabase(string name, bool expected)
            => Assert.Equal(expected, CpuClockFacts.Classify(name, null, null, false).NoTurbo);

        [Fact]
        public void DatabaseWins()
        {
            Assert.True(CpuClockFacts.Classify("Intel(R) Core(TM) i3-7100U CPU @ 2.40GHz", 2.4, null, true).NoTurbo);   // boost not given: the name decides
            Assert.True(CpuClockFacts.Classify("Intel Core i3-7100U", 2.4, 2.4, true).NoTurbo);                          // boost = base: no turbo
            Assert.Equal(CpuClockFacts.Turbo.Unknown, CpuClockFacts.TurboState(2.4, null, true));
            Assert.False(CpuClockFacts.Classify("Intel Core i5-7200U", 2.5, 3.1, true).NoTurbo);
        }

        [Theory]
        [InlineData("12th Gen Intel(R) Core(TM) i5-12450HX", true)]
        [InlineData("13th Gen Intel(R) Core(TM) i3-1315U", true)]
        [InlineData("Intel(R) Core(TM) Ultra 7 155H", true)]
        [InlineData("12th Gen Intel(R) Core(TM) i5-12400F", false)]
        [InlineData("Intel(R) Core(TM) i5-10210U CPU @ 1.60GHz", false)]
        public void Hybrid(string name, bool expected)
            => Assert.Equal(expected, CpuClockFacts.Classify(name, null, null, false).Hybrid);
    }
}
