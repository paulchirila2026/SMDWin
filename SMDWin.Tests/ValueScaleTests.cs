using System;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    public class ValueScaleTests
    {
        [Theory]
        [InlineData(ScaleKind.Load, 0, 0x45C1F0u)]
        [InlineData(ScaleKind.Load, 100, 0xC07BFFu)]
        [InlineData(ScaleKind.Load, 500, 0xC07BFFu)]
        [InlineData(ScaleKind.Heat, 62, 0x79CF5Au)]
        [InlineData(ScaleKind.Heat, 120, 0xFF4D5Eu)]
        [InlineData(ScaleKind.Latency, -4, 0x3FD0A4u)]
        public void Ends_AndStops(ScaleKind kind, double v, uint rgb) => Assert.Equal(rgb, ValueScale.ColorAt(kind, v, light: false));

        [Fact]
        public void NotANumber_IsTheStartOfTheScale() => Assert.Equal(0x45C1F0u, ValueScale.ColorAt(ScaleKind.Load, double.NaN, false));

        [Fact]
        public void FullLoad_IsNeverRed()
        {
            foreach (bool light in new[] { false, true })
            {
                uint c = ValueScale.ColorAt(ScaleKind.Load, 100, light);
                Assert.True((c & 0xFF) > ((c >> 16) & 0xFF));   // more blue than red
            }
        }

        [Theory]
        [InlineData(60, 300, 6, 10)]
        [InlineData(300, 300, 5, 60)]
        [InlineData(900, 300, 5, 180)]
        [InlineData(3600, 300, 6, 600)]
        [InlineData(60, 130, 2, 30)]
        [InlineData(3, 300, 0, 0)]
        public void TimeDivisions(int seconds, double width, int cols, int step)
            => Assert.Equal((cols, step), ChartTime.Division(seconds, width));

        [Fact]
        public void Labels()
        {
            Assert.Equal("10 s/div", ChartTime.Label(10));
            Assert.Equal("1 min/div", ChartTime.Label(60));
        }
    }
}
