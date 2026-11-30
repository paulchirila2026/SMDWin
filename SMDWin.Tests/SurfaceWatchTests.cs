using SMDWin.Views;
using Xunit;

namespace SMDWin.Tests
{
    // Surface Scan watchdog: pause when the disk is too hot, stop when sectors are being reallocated during the scan.
    public class SurfaceWatchTests
    {
        [Theory]
        [InlineData(40, 55, 0, 0, "go")]
        [InlineData(55, 55, 0, 0, "pause")]
        [InlineData(72, 70, 3, 0, "pause")]
        [InlineData(40, 55, 8, 0, "stop")]
        [InlineData(60, 55, 120, 110, "stop")]
        [InlineData(-1, 55, -1, -1, "go")]      // no temperature, no counter: the scan goes on as before
        public void Decision(int temp, int hot, long realloc, long baseRealloc, string expected)
            => Assert.Equal(expected, MainWindow.SurfaceWatchDecision(temp, hot, realloc, baseRealloc));
    }
}
