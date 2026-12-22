using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SMDWin.Services;
using SMDWin.Views;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>
    /// Draws the dials, bars and the battery in every theme: a drawing that throws fails the build. With SMDWIN_VISUAL_DIR set
    /// (the build server) the sheets are also saved as pictures.
    /// </summary>
    public class VisualSheetTests
    {
        [Fact]
        public void EveryTheme_DrawsItsDialsAndBars()
        {
            Exception? error = null;
            var t = new Thread(() =>
            {
                try
                {
                    string style0 = SettingsService.Current.ThemeStyle;
                    foreach (string style in new[] { "Blue", "Graphite", "Duotone", "Sections" })
                        foreach (string theme in new[] { "Dark", "Light" })
                        {
                            SettingsService.Current.ThemeStyle = style;
                            var res = new ResourceDictionary();
                            ThemeManager.Apply(theme, res);
                            Save(Sheet(res), $"dials-{style}-{theme}.png");
                        }
                    SettingsService.Current.ThemeStyle = style0;

                    // the splash: built as at start-up, half way
                    var splash = new SplashWindow();
                    splash.SetProgress(62);
                    var content = (FrameworkElement)splash.Content;
                    splash.Content = null;
                    content.Width = 520; content.Height = 300; content.Resources = splash.Resources;
                    Save(content, "splash.png");
                    splash.Close();
                }
                catch (Exception ex) { error = ex; }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            Assert.True(error == null, error?.ToString());
        }

        private static FrameworkElement Sheet(ResourceDictionary res)
        {
            var root = new StackPanel { Width = 1180, Resources = res };
            root.SetResourceReference(Panel.BackgroundProperty, "BgCardBrush");
            WrapPanel Row() { var w = new WrapPanel { Margin = new Thickness(10) }; root.Children.Add(w); return w; }

            var big = Row();
            foreach (double v in new[] { 3.0, 38, 64, 81, 97 })
            {
                var g = new PercentGauge { Width = 150, Height = 134, Margin = new Thickness(6), ShowPeak = true, Caption = "load" };
                g.Value = Math.Min(100, v + 14); g.Value = v;
                big.Children.Add(g);
            }
            big.Children.Add(new PercentGauge { Width = 150, Height = 134, Margin = new Thickness(6), HasValue = false });

            var small = Row();
            foreach (double size in new[] { 104.0, 84, 64, 46 })
                small.Children.Add(new PercentGauge { Width = size, Height = size * 0.9, Margin = new Thickness(6), ShowValue = false, WarnAt = 101, CritAt = 101, Value = 72 });
            foreach (var (v, key) in new[] { (92.0, "StatusGoodBrush"), (34.0, "StatusCheckBrush"), (64.0, "DataBrush") })
                small.Children.Add(new LevelRing { Width = 104, Height = 104, Margin = new Thickness(6), Value = v, FillKey = key });
            small.Children.Add(new ScoreDial { Width = 140, Height = 122, Margin = new Thickness(6), Score = 7.4, Caption = "of 10" });

            var speed = Row();
            var sg = new SpeedGauge { Width = 250, Height = 215, Stops = new[] { 100.0, 600, 1000 }, Unit = "MB/s" };
            sg.Value = 840; sg.Value = 512;
            speed.Children.Add(sg);
            foreach (double lit in new[] { 7.0, 14 }) speed.Children.Add(new PlanDial { Width = 255, Height = 150, Margin = new Thickness(10), Lit = lit });
            var bats = new StackPanel { Margin = new Thickness(10) };
            foreach (var (p, c) in new[] { (82.0, false), (55.0, true), (14.0, false) }) bats.Children.Add(new BatteryPicture { Width = 132, Height = 58, Percent = p, Charging = c, Margin = new Thickness(0, 0, 0, 8) });
            speed.Children.Add(bats);

            var bars = new StackPanel { Width = 520, Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var (p, key) in new[] { (22.0, "DataBarBrush"), (64.0, "DataBarBrush"), (100.0, "DataBarBrush"), (92.0, "StatusWarnBrush") })
                bars.Children.Add(new LevelBar { Percent = p, FillKey = key, Margin = new Thickness(0, 0, 0, 12) });
            var chart = new MiniLineChart { Width = 520, Height = 90, Max = 100, Capacity = 60 };
            for (int i = 0; i < 60; i++) chart.Push(45 + 30 * Math.Sin(i / 6.0) + 8 * Math.Sin(i * 1.7));
            bars.Children.Add(chart);
            var heat = new MiniLineChart { Width = 520, Height = 90, Min = 20, Max = 105, Capacity = 60, Scale = ScaleKind.Heat, WarnLine = 95, WarnText = "95 °C" };
            for (int i = 0; i < 60; i++) heat.Push(58 + 38 * Math.Exp(-Math.Pow((i - 34) / 7.0, 2)));
            bars.Children.Add(heat);
            var lamps = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            foreach (var key in new[] { "StatusGoodBrush", "AccentBrush", "StatusCheckBrush", "StatusProblemBrush", "TextSecondaryBrush" })
            {
                var m = new StatusMark { Width = 14, Height = 14, Margin = new Thickness(0, 0, 14, 0) };
                m.SetResourceReference(StatusMark.FillProperty, key);
                lamps.Children.Add(m);
            }
            bars.Children.Add(lamps);
            root.Children.Add(bars);
            var logos = Row();
            foreach (double s in new[] { 128.0, 64, 48, 32, 24, 16 }) logos.Children.Add(new SmdLogo { Width = s, Height = s, Margin = new Thickness(8) });
            logos.Children.Add(new SmdLogo { Width = 150, Height = 150, Margin = new Thickness(8), ShowScale = true, Level = 9 });
            logos.Children.Add(new SmdLogo { Width = 64, Height = 64, Margin = new Thickness(8), Spin = 3 });
            logos.Children.Add(new SmdLogo { Width = 64, Height = 64, Margin = new Thickness(8), Glint = 7, PulseGlow = 1, PulseDot = 0.5 });
            logos.Children.Add(new SmdLogo { Width = 16, Height = 16, Margin = new Thickness(8), Level = 5, DimColor = Colors.White, DimOpacity = 0.32 });
            logos.Children.Add(new TaskBadgeLamp { Width = 36, Height = 36, Margin = new Thickness(8) });
            return root;
        }

        private static void Save(FrameworkElement e, string name)
        {
            e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            e.Arrange(new Rect(e.DesiredSize));
            e.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(e.ActualWidth * 1.5), (int)Math.Ceiling(e.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
            bmp.Render(e);
            string? dir = Environment.GetEnvironmentVariable("SMDWIN_VISUAL_DIR");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var f = File.Create(Path.Combine(dir, name));
            enc.Save(f);
        }
    }
}
