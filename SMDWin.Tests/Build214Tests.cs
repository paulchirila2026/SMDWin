using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using SMDWin.Services;
using Xunit;
using C = SMDWin.Services.BenchSlowdown.Cause;
using K = SMDWin.Services.RunWatch.Kind;

namespace SMDWin.Tests
{
    /// <summary>Build 214: an interrupted run is not a result, and heat is named only when it was heat.</summary>
    public class Build214Tests
    {
        [Theory]
        [InlineData(0.65, 74, 0, 0, true, "Power")]      // the Dell of 23.12: on battery, 74 °C in the processor test
        [InlineData(0.65, 74, 0, 20, false, "Power")]
        [InlineData(0.65, 97, 10, 0, true, "Heat")]      // a reported temperature limit wins over the battery
        [InlineData(0.65, 95, 0, 0, false, "Heat")]
        [InlineData(0.65, 70, 0, 0, false, "Unknown")]
        [InlineData(0.95, 97, 10, 0, true, "None")]
        public void TheCauseComesFromTheProcessorTest(double kept, double temp, double heat, double power, bool battery, string cause)
            => Assert.Equal(cause, BenchSlowdown.Of(kept, 4100, 2600, temp, heat, power, battery).ToString());

        [Fact]
        public void WithoutTheSustainedTest_OnlyALargeDropOfTheClockCounts()
        {
            Assert.Equal(C.None, BenchSlowdown.Of(null, 4000, 3400, 95, 5, 0, false));
            Assert.Equal(C.Heat, BenchSlowdown.Of(null, 4000, 2500, 95, 5, 0, false));
            Assert.Equal(C.None, BenchSlowdown.Of(null, 0, 0, 95, 5, 0, false));
        }

        private static RunWatch Watch(Func<string> phase) => new(phase, start: false);

        [Fact]
        public void SleepInTheMemoryTest_BelongsToTheMemoryTest()
        {
            string phase = "Memory"; using var w = Watch(() => phase);
            w.Step(1000, 1000, 1000); w.Step(1250, 1250, 1200);
            phase = "Storage"; w.Step(76_250, 1300, 1200);   // 75 s on the clock, 50 ms awake
            var g = Assert.Single(w.Gaps);
            Assert.Equal((K.Slept, "Memory", 75.0), (g.Kind, g.Phase, g.Seconds));
            Assert.Equal(75, w.Lost("Memory")); Assert.Equal(0, w.Lost("Storage")); Assert.True(w.Slept); Assert.Equal(0, w.WindowSilent);
        }

        [Fact]
        public void StandingStillAwake_IsNotCalledSleep()
        {
            using var w = Watch(() => "Processor");
            w.Step(1000, 1000, 1000); w.Step(9000, 9000, 1000);
            Assert.Equal(K.Stood, Assert.Single(w.Gaps).Kind);
        }

        [Fact]
        public void OnlyTheWindowSilent_LosesNoMeasurement()
        {
            using var w = Watch(() => "Storage");
            for (long t = 1000; t <= 13_000; t += 250) w.Step(t, t, 1000);
            w.Step(13_250, 13_250, 13_200);
            var g = Assert.Single(w.Gaps);
            Assert.Equal((K.Window, 12.2), (g.Kind, g.Seconds)); Assert.Equal(0, w.Lost()); Assert.Equal(12.2, w.WindowSilent);
        }

        [Fact]
        public void AShortHiccup_IsNothing()
        {
            using var w = Watch(() => "Storage");
            w.Step(1000, 1000, 1000); w.Step(3500, 3500, 3400); w.Step(3750, 3750, 3700);
            Assert.Empty(w.Gaps);
        }

        [Fact]
        public void KeepAwake_CanBeHeldTwice_AndLetGoTwice()
        {
            var a = KeepAwake.Begin("test"); var b = KeepAwake.Begin("test 2"); a.Dispose(); a.Dispose(); b.Dispose();
        }

        [Fact]
        public void WhiteTextOnTheMainButtons_IsReadable()
        {
            Exception? error = null;
            var t = new Thread(() =>
            {
                string style0 = SettingsService.Current.ThemeStyle;
                try
                {
                    foreach (string style in new[] { "Blue", "Sections" }) foreach (string theme in new[] { "Dark", "Light" })
                    {
                        SettingsService.Current.ThemeStyle = style; var r = new ResourceDictionary(); ThemeManager.Apply(theme, r);
                        Assert.True(Contrast(((SolidColorBrush)r["PrimaryFillBrush"]).Color) >= 4.45, $"{style} {theme}");
                    }
                }
                catch (Exception ex) { error = ex; }
                finally { SettingsService.Current.ThemeStyle = style0; }
            });
            t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); Assert.True(error == null, error?.ToString());
            Assert.True(Contrast(ThemeManager.FillForWhiteText(Color.FromRgb(0x7F, 0xB2, 0xFF)).Color) >= 4.45);
        }

        private static double Contrast(Color c)
        {
            static double L(byte v) { double x = v / 255.0; return x <= .03928 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); }
            return 1.05 / (.2126 * L(c.R) + .7152 * L(c.G) + .0722 * L(c.B) + .05);
        }
    }
}
