using System;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    public class TaskBadgeAnimTests
    {
        [Fact]
        public void Glow_StaysVisible_AndLoopsWithoutAJump()
        {
            for (int i = 0; i <= 200; i++) Assert.InRange(TaskBadgeAnim.Glow(i / 100.0), 0.299, 1.001);
            Assert.True(Math.Abs(TaskBadgeAnim.Glow(0) - TaskBadgeAnim.Glow(0.9999)) < 0.01);
        }

        [Theory]
        [InlineData(0L, 0.0)]
        [InlineData(800L, 0.5)]
        [InlineData(1600L, 0.0)]
        [InlineData(2000L, 0.25)]
        public void PhaseAt_ComesFromTheClock(long ms, double expected)
            => Assert.True(Math.Abs(TaskBadgeAnim.PhaseAt(ms) - expected) < 0.0001);
    }
}
