using SMDWin.Services;
using Xunit;
using S = SMDWin.Services.HealthSummary.State;

namespace SMDWin.Tests
{
    public class Build217Tests
    {
        [Fact]
        public void TheHealthSummary_CountsEveryCheckOnce()
        {
            var t = HealthSummary.Count(new[] { S.Check, S.Fine, S.NotTested, S.Ignored, S.Problem, S.Fine });
            Assert.Equal(1, t.Problems); Assert.Equal(1, t.ToCheck); Assert.Equal(1, t.NotTested); Assert.Equal(2, t.Fine);
            Assert.Equal(2, t.NeedAttention); Assert.Equal(5, t.Total);
        }

        [Fact]
        public void TheCards_AreOrderedByWhatNeedsAttention()
        {
            int problem = HealthSummary.Rank(new[] { S.Fine, S.Problem }), check = HealthSummary.Rank(new[] { S.Fine, S.Check, S.NotTested }),
                untested = HealthSummary.Rank(new[] { S.Fine, S.NotTested }), fine = HealthSummary.Rank(new[] { S.Fine, S.Ignored }), nothing = HealthSummary.Rank(new[] { S.Ignored });
            Assert.True(problem < check && check < untested && untested < fine && fine < nothing);
        }

        [Theory]
        [InlineData(100, "StatusGoodBrush")]
        [InlineData(70, "DataBrush")]
        [InlineData(40, "StatusCheckBrush")]
        [InlineData(39, "StatusProblemBrush")]
        public void TheHealthBar_TakesTheColourOfTheState(int health, string brush) => Assert.Equal(brush, StatusRules.BatteryBarBrush(health));

        [Fact]
        public void EightyFivePercent_IsNotKeptItsSpeed()
        {
            Assert.False(BenchSlowdown.KeptItsSpeed(0.85));
            Assert.True(BenchSlowdown.KeptItsSpeed(0.97));
        }
    }
}
