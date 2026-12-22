using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SMDWin.Services;
using SMDWin.Views;
using Orientation = System.Windows.Controls.Orientation;
using WpfPoint = System.Windows.Point;
using WpfColor = System.Windows.Media.Color;

namespace SMDWin
{
    /// <summary>
    /// The battery test: the laptop runs without the charger, the level is read every 15 seconds, and at the end the window says how
    /// much energy the battery really gave (kept apart from what the battery's own controller reports).
    /// </summary>
    public partial class BatteryTestWindow : Window
    {
        private readonly DispatcherTimer _batTimer   = new() { Interval = TimeSpan.FromSeconds(15) };
        private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };

        private bool _running, _closed, _stopping;
        private DateTime _startTime;
        private int _startBatPct = -1, _currentBatPct = -1;
        private readonly List<(DateTime Time, int Pct)> _history = new();   // the whole test, one point every 15 s

        public BatteryTestWindow()
        {
            InitializeComponent();
            PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
            SourceInitialized += (_, _) =>
            {
                try { ThemeManager.ApplyTitleBarColor(new System.Windows.Interop.WindowInteropHelper(this).Handle, SettingsService.Current.ThemeName); }
                catch (Exception ex) { AppLogger.Debug($"BatteryTest title bar: {ex.Message}"); }
            };
            void OnTheme() => Dispatcher.BeginInvoke(new Action(DrawChart));
            ThemeManager.ThemeChanged += OnTheme;

            _batTimer.Tick   += (_, _) => _ = ReadAsync();
            _clockTimer.Tick += (_, _) => { ShowElapsed(); ShowStatus(); };
            Loaded += (_, _) =>
            {
                ApplyLanguage();
                ShowStatus();
                _clockTimer.Start();   // also before the test: the status line follows the charger
                _ = ReadAsync();
            };
            Closed += (_, _) =>
            {
                _closed = true;
                ThemeManager.ThemeChanged -= OnTheme;
                _batTimer.Stop();
                _clockTimer.Stop();
            };
        }

        private static string PT(string en, params object?[] a)
        {
            string t = LiteralTexts.Translate(en);
            return a.Length > 0 ? string.Format(t, a) : t;
        }

        private void ApplyLanguage()
        {
            Title = "SMD Win — " + PT("Battery test");
            TxtBatWindowTitle.Text  = PT("Battery test");
            TxtTestSubtitle.Text    = PT("Measures how long the laptop really works without the charger");
            TxtElapsedLabel.Text    = PT("Test time");
            TxtEstimatedLabel.Text  = PT("Time left (estimate)");
            TxtDrawLabel.Text       = PT("Average draw");
            TxtBatHistoryLabel.Text = PT("Battery level during the test");
            TxtResultTitle.Text     = PT("Result");
            BtnCloseTest.Content    = PT("Close");
            BtnToggleTest.Content   = PT("Start the test");
            Ring.HasValue = false;

            PanelSteps.Children.Clear();
            string[] steps =
            {
                PT("The charger is unplugged"),
                PT("The test is started, and the laptop is used as usual"),
                PT("After at least 30 minutes the test is stopped and the result appears here"),
            };
            for (int i = 0; i < steps.Length; i++)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 5) };
                var num = new TextBlock { Text = (i + 1).ToString(), FontWeight = FontWeights.SemiBold, FontSize = Ui.FontS, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                num.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                var circle = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Child = num, Margin = new Thickness(0, 0, 12, 0) };
                circle.SetResourceReference(Border.BackgroundProperty, "GaugeTrackBrush");
                row.Children.Add(circle);
                var t = new TextBlock { Text = steps[i], FontSize = Ui.FontM, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 520 };
                t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                row.Children.Add(t);
                PanelSteps.Children.Add(row);
            }
        }

        private static bool OnCharger()
        {
            try { return System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online; }
            catch (Exception ex) { AppLogger.Swallowed(ex); return false; }
        }

        /// <summary>One line under the chart: what to do now. The charger is watched before and during the test.</summary>
        private void ShowStatus()
        {
            if (_stopping || ResultCard.Visibility == Visibility.Visible) return;
            bool ac = OnCharger();
            string text = _running
                ? ac ? PT("The charger is plugged in — the test does not measure anything until it is unplugged") : PT("Test running. The laptop can be used as usual.")
                : ac ? PT("Unplug the charger, then start the test") : PT("Ready to start");
            if (TxtTestStatus.Text != text) TxtTestStatus.Text = text;
            StatusDot.SetResourceReference(StatusMark.FillProperty, ac ? "StatusCheckBrush" : "StatusGoodBrush");
        }

        private void ShowElapsed()
        {
            if (!_running) return;
            var t = DateTime.Now - _startTime;
            TxtElapsed.Text = $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}";
        }

        // 21.12: kept apart — what the controller says (wear, full capacity) and what this test measured (energy really taken
        // out per % of charge, the lowest voltage under load)
        private int _startRemainingMWh = -1, _lastRemainingMWh = -1;
        private double _minVoltageV = double.MaxValue, _sumDischargeW; private int _nDischarge;

        private void ReadLive()
        {
            try
            {
                using var srch = SMDWin.Services.WmiHelper.Searcher(new ManagementScope(@"root\WMI"),
                    new ObjectQuery("SELECT RemainingCapacity,Voltage,DischargeRate FROM BatteryStatus"), TimeSpan.FromSeconds(10));
                using var col = srch.Get();
                foreach (ManagementObject o in col)
                {
                    using (o)
                    {
                        int rem = Convert.ToInt32(o["RemainingCapacity"] ?? 0);
                        double v = Convert.ToDouble(o["Voltage"] ?? 0) / 1000.0;
                        double w = Convert.ToDouble(o["DischargeRate"] ?? 0) / 1000.0;
                        if (rem > 0) { if (_startRemainingMWh < 0) _startRemainingMWh = rem; _lastRemainingMWh = rem; }
                        if (v > 1 && w > 0.5) _minVoltageV = Math.Min(_minVoltageV, v);   // under load only
                        if (w > 0.5) { _sumDischargeW += w; _nDischarge++; }
                    }
                    break;
                }
            }
            catch (Exception ex) { SMDWin.Services.AppLogger.Debug($"Battery test live: {ex.Message}"); }
        }

        private bool _reading;

        /// <summary>The level (Win32_Battery) and, during the test, the live figures — off the UI thread (WMI took up to a second and froze
        /// the window every 15 s).</summary>
        private async System.Threading.Tasks.Task ReadAsync()
        {
            if (_reading) return;
            _reading = true;
            try
            {
                bool live = _running;
                int pct = await System.Threading.Tasks.Task.Run(() => { if (live) ReadLive(); return ReadLevel(); });
                if (_closed || pct < 0) return;
                _currentBatPct = pct;
                Ring.Show(pct, pct >= 50 ? "StatusGoodBrush" : pct >= 20 ? "StatusCheckBrush" : "StatusProblemBrush");
                if (!_running) return;
                if (_startBatPct < 0) _startBatPct = pct;
                _history.Add((DateTime.Now, pct));
                DrawChart();
                if (_nDischarge > 0) TxtDraw.Text = (_sumDischargeW / _nDischarge).ToString("0.0") + " W";
                double drained = _history[0].Pct - pct, mins = (_history[^1].Time - _history[0].Time).TotalMinutes;
                if (drained > 0 && mins > 0)
                {
                    var est = TimeSpan.FromMinutes(pct / (drained / mins));
                    TxtEstimated.Text = $"{(int)est.TotalHours} h {est.Minutes:00} min";
                }
            }
            catch (Exception ex) { AppLogger.Debug($"Battery test read: {ex.Message}"); }
            finally { _reading = false; }
        }

        private static int ReadLevel()
        {
            try
            {
                using var srch = WmiHelper.Searcher("SELECT EstimatedChargeRemaining FROM Win32_Battery", TimeSpan.FromSeconds(10));
                using var col = srch.Get();
                foreach (ManagementObject o in col)
                    using (o) return Math.Clamp(Convert.ToInt32(o["EstimatedChargeRemaining"] ?? 0), 0, 100);
            }
            catch (Exception ex) { AppLogger.Debug($"Battery level: {ex.Message}"); }
            return -1;
        }

        private void TestBatChart_SizeChanged(object s, SizeChangedEventArgs e) => DrawChart();

        /// <summary>The level from the start of the test until now, on a 0 – 100 % scale, with the hours under it.</summary>
        private void DrawChart()
        {
            try
            {
                TestBatChart.Children.Clear();
                PanelSteps.Visibility = _history.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                double w = TestBatChart.ActualWidth, h = TestBatChart.ActualHeight;
                if (_history.Count == 0 || w < 60 || h < 50) return;
                const double left = 42, bottom = 20;
                double pw = w - left, ph = h - bottom - 6;
                double Y(double pct) => 6 + ph * (1 - pct / 100.0);

                void Label(string text, double x, double y, bool right = false)
                {
                    var t = new TextBlock { Text = text, FontSize = Ui.FontXS };
                    t.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    if (right) Canvas.SetRight(t, 0); else Canvas.SetLeft(t, x);
                    Canvas.SetTop(t, y);
                    TestBatChart.Children.Add(t);
                }
                foreach (int p in new[] { 0, 50, 100 })
                {
                    var g = new System.Windows.Shapes.Line { X1 = left, X2 = w, Y1 = Y(p), Y2 = Y(p), StrokeThickness = 1, Opacity = 0.6 };
                    g.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "CardFootLineBrush");
                    TestBatChart.Children.Add(g);
                    Label(p + "%", 0, Y(p) - 8);
                }
                var t0 = _history[0].Time;
                double span = Math.Max(60, (_history[^1].Time - t0).TotalSeconds);
                Label(t0.ToString("HH:mm"), left, h - 16);
                Label(_history[^1].Time.ToString("HH:mm"), 0, h - 16, right: true);

                var pts = new PointCollection(_history.Select(p => new WpfPoint(left + pw * (p.Time - t0).TotalSeconds / span, Y(p.Pct))));
                if (pts.Count == 1) pts.Add(new WpfPoint(left + 2, pts[0].Y));
                var ink = (TryFindResource("DataBrush") as SolidColorBrush)?.Color ?? Colors.SteelBlue;
                var area = new System.Windows.Shapes.Polygon
                {
                    Points = new PointCollection(pts) { new WpfPoint(pts[^1].X, Y(0)), new WpfPoint(left, Y(0)) },
                    Fill = new LinearGradientBrush(WpfColor.FromArgb(70, ink.R, ink.G, ink.B), WpfColor.FromArgb(0, ink.R, ink.G, ink.B), 90),
                };
                TestBatChart.Children.Add(area);
                TestBatChart.Children.Add(new System.Windows.Shapes.Polyline { Points = pts, Stroke = new SolidColorBrush(ink), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round });
            }
            catch (Exception ex) { AppLogger.Debug($"Battery test chart: {ex.Message}"); }
        }

        private void ToggleTest_Click(object sender, RoutedEventArgs e) { if (!_running) StartTest(); else StopTest(); }

        private void StartTest()
        {
            if (_stopping) return;
            _running = true; _startTime = DateTime.Now; _history.Clear(); _startBatPct = -1;
            _startRemainingMWh = -1; _lastRemainingMWh = -1; _minVoltageV = double.MaxValue; _sumDischargeW = 0; _nDischarge = 0;
            ResultCard.Visibility = Visibility.Collapsed;
            TxtEstimated.Text = TxtDraw.Text = "—";
            BtnToggleTest.Content = PT("Stop the test");
            ShowElapsed(); ShowStatus();
            _ = ReadAsync();
            _batTimer.Start();
        }

        private async void StopTest()
        {
            if (_stopping) return;
            _stopping = true;
            try
            {
                _running = false;
                _batTimer.Stop();
                BtnToggleTest.IsEnabled = false;
                TxtTestStatus.Text = PT("Working out the result…");
                var elapsed = DateTime.Now - _startTime;
                int level = await System.Threading.Tasks.Task.Run(() => { ReadLive(); return ReadLevel(); });
                if (_closed) return;
                if (level >= 0) _currentBatPct = level;
                int drained = _startBatPct > 0 && _currentBatPct > 0 ? _startBatPct - _currentBatPct : 0;
                await ShowResultAsync(drained, elapsed);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "Battery test result"); }
            finally
            {
                _stopping = false;
                if (!_closed) { BtnToggleTest.IsEnabled = true; BtnToggleTest.Content = PT("Start again"); }
            }
        }

        private async System.Threading.Tasks.Task ShowResultAsync(int drainedPct, TimeSpan elapsed)
        {
            var info = await new BatteryService().GetBatteryInfoAsync();
            if (_closed) return;
            var lines = new List<(string Mark, string Text)>();
            const string Good = "StatusGoodBrush", Check = "StatusCheckBrush", Bad = "StatusProblemBrush", Plain = "TextSecondaryBrush";

            bool tooWeak = info.FullCapacityMWh > 0 && info.DesignCapacityMWh > 0 && info.FullCapacityMWh < info.DesignCapacityMWh * 0.4;
            if (tooWeak) lines.Add((Bad, PT("Under 40% of its capacity when new — it should be replaced")));
            else if (info.Present && drainedPct > 0) lines.Add((Good, PT("Works: it powers the laptop without the charger")));
            else lines.Add((Check, PT("The level did not drop during the test: a longer test without the charger is needed")));

            if (info.WearPct is int wear && info.DesignCapacityMWh > 0)
                lines.Add((Plain, PT("Wear (reported by the battery): {0}% — full capacity {1} Wh of {2} Wh when new", wear,
                    (info.FullCapacityMWh / 1000.0).ToString("0.0"), (info.DesignCapacityMWh / 1000.0).ToString("0.0"))));
            else lines.Add((Plain, PT("Wear: the battery does not report its capacity")));

            int usedMWh = _startRemainingMWh > 0 && _lastRemainingMWh > 0 ? _startRemainingMWh - _lastRemainingMWh : 0;
            if (drainedPct >= 10 && usedMWh > 0)
            {
                double measuredWh = usedMWh / 1000.0 / (drainedPct / 100.0);
                lines.Add((Plain, PT("Measured in this test: {0} Wh taken out for {1}% of charge — about {2} Wh for a full charge", (usedMWh / 1000.0).ToString("0.0"), drainedPct, measuredWh.ToString("0.0"))));
                if (info.FullCapacityMWh > 0 && measuredWh < info.FullCapacityMWh / 1000.0 * 0.8)
                    lines.Add((Check, PT("The battery gives clearly less than it reports — its charge gauge is off or a cell is weak")));
            }
            else lines.Add((Plain, PT("Measured capacity: needs at least 10% of discharge in the test")));

            if (_minVoltageV < double.MaxValue)
            {
                bool sags = info.DesignVoltageV > 0 && _minVoltageV < info.DesignVoltageV * 0.85;
                lines.Add((sags ? Check : Plain, PT("Lowest voltage under load: {0} V", _minVoltageV.ToString("0.00")) + (sags ? " — " + PT("low for this battery (it sags under load)") : "")));
            }
            AppLogger.Info("Battery test result ({0}, {1}% used):\n  {2}", elapsed.ToString(@"hh\:mm\:ss"), drainedPct, string.Join("\n  ", lines.Select(l => l.Text)));

            PanelResult.Children.Clear();
            foreach (var (mark, text) in lines)
            {
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var m = new StatusMark { Width = 14, Height = 14, Margin = new Thickness(0, 2, 9, 0), VerticalAlignment = VerticalAlignment.Top, IsInfo = mark == Plain };
                m.SetResourceReference(StatusMark.FillProperty, mark);
                row.Children.Add(m);
                var t = new TextBlock { Text = text, FontSize = Ui.FontM, TextWrapping = TextWrapping.Wrap };
                t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                row.Children.Add(t);
                PanelResult.Children.Add(row);
            }
            ResultCard.Visibility = Visibility.Visible;
            TxtTestStatus.Text = PT("Test finished: {0}% used in {1} min", drainedPct, Math.Max(1, (int)Math.Round(elapsed.TotalMinutes)));
            StatusDot.SetResourceReference(StatusMark.FillProperty, lines[0].Mark);
            if (ActualHeight < 740 && SystemParameters.WorkArea.Height > 780) Height = 760;   // room for the result next to the chart
        }

        private void CloseTest_Click(object sender, RoutedEventArgs e) => Close();
    }
}
