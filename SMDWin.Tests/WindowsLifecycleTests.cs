using System;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    // The edition decides the date, not only the build.
    public class WindowsLifecycleTests
    {
        private static readonly DateTime Today = new(2026, 12, 18);

        [Fact]
        public void Win11_23H2_Pro_EndedOverAYearAgo()
        {
            var s = WindowsLifecycle.Evaluate(22631, "Professional", Today);   // 11.11.2025 → 402 days before
            Assert.Equal(WindowsLifecycle.Level.EndedLongAgo, s.Level);
            Assert.Equal(new DateTime(2025, 11, 11), s.End);
        }

        [Fact]
        public void Win11_23H2_Enterprise_Ended()
            => Assert.Equal(WindowsLifecycle.Level.Ended, WindowsLifecycle.Evaluate(22631, "Enterprise", Today).Level);   // 10.11.2026

        [Fact]
        public void Win10_Ltsc2021_EndsSoon()
        {
            var s = WindowsLifecycle.Evaluate(19044, "EnterpriseS", Today);
            Assert.Equal(WindowsLifecycle.Level.EndsSoon, s.Level);
            Assert.Equal(25, s.DaysLeft);
        }

        [Fact]
        public void Win10_IoTLtsc2021_Supported()
            => Assert.Equal(WindowsLifecycle.Level.Supported, WindowsLifecycle.Evaluate(19044, "IoTEnterpriseS", Today).Level);

        [Fact]
        public void Win10_21H2_Pro_EndedLongAgo()
            => Assert.Equal(WindowsLifecycle.Level.EndedLongAgo, WindowsLifecycle.Evaluate(19044, "Professional", Today).Level);

        [Fact]
        public void Win11_25H2_Home_Supported()
            => Assert.Equal(WindowsLifecycle.Level.Supported, WindowsLifecycle.Evaluate(26200, "Core", Today).Level);

        [Fact]
        public void PreviewBuild_Unknown()
            => Assert.Equal(WindowsLifecycle.Level.Unknown, WindowsLifecycle.Evaluate(26300, "Professional", Today).Level);

        [Fact]
        public void Win10_22H2_Enterprise_UsesConsumerRowWhenMissing()
            => Assert.Equal(new DateTime(2025, 10, 14), WindowsLifecycle.Evaluate(19045, "Enterprise", Today).End);
    }
}
