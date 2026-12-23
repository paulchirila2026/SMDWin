using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SMDWin.Services;
using SMDWin.Services.Scene;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace SMDWin.Views
{
    /// <summary>Before the game test: how long, how detailed, what is loaded and when it stops by itself. The cards always fill the window.</summary>
    internal sealed class GameTestWindow : PageWindow
    {
        private readonly GameTestOptions _o = SettingsService.Current.GameTest; private readonly Action<GameTestOptions> _start; private readonly long _vram;
        private readonly TextBlock _levelNote = DialogKit.Text("", Ui.FontS, secondary: true), _timeNote = DialogKit.Text("", Ui.FontS, secondary: true);
        private List<(string Name, long VramMB)> _cards = new();

        public GameTestWindow(Action<GameTestOptions> start, Action? lastReport) : base(PT("Game test"), 1180, 820)
        {
            _start = start; try { _cards = GpuStressService.HardwareAdapters().OrderByDescending(c => c.VramMB).ToList(); } catch (Exception ex) { AppLogger.Swallowed(ex); }
            if (_o.Parts is not { Length: 6 }) _o.Parts = new[] { true, true, true, true, true, true };
            if (_o.Card.Length > 0 && _cards.All(c => c.Name != _o.Card)) _o.Card = "";   // the card was taken out
            _vram = _cards.Count == 0 ? 0 : _o.Card.Length > 0 ? _cards.First(c => c.Name == _o.Card).VramMB : _cards[0].VramMB;
            SubtitleText.Text = PT("A slow flight over the Bay of Kotor that puts the whole PC to work and notes what stops first");
            if (lastReport != null) TopButtons.Children.Add(Btn(PT("Last report"), false, lastReport));
            var go = Btn(PT("Start the test"), true, () => { SettingsService.Save(); Close(); _start(_o); }); go.IsEnabled = _cards.Count > 0; TopButtons.Children.Add(go);

            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var left = new Grid(); left.RowDefinitions.Add(new RowDefinition { MinHeight = 150 }); left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var pic = new Border { CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 12) };
            try { var b = new BitmapImage(); b.BeginInit(); b.UriSource = new Uri("pack://application:,,,/SMDWin;component/Assets/Scene/kotor.jpg"); b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze(); pic.Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Bottom }; } catch (Exception ex) { AppLogger.Swallowed(ex); }
            left.Children.Add(pic);
            void L(Border b, int r) { Grid.SetRow(b, r); left.Children.Add(b); }
            var time = new StackPanel(); time.Children.Add(Choice(new[] { (PT("Full test"), 0), (PT("In the background, while the PC is used"), 1) }, _o.Mode, v => { _o.Mode = v; Notes(); })); time.Children.Add(_howLong = Choice(new[] { ("15 min", 15), ("20 min", 20), (PT("1 hour"), 60), (PT("Until it stops"), 0) }, _o.Minutes, v => { _o.Minutes = v; Notes(); })); time.Children.Add(_timeNote); L(Card(PT("How the test runs"), time, new Thickness(0, 0, 0, 12)), 1);
            var partsCard = Card(PT("What is tested"), Parts()); _parts = partsCard; L(partsCard, 2);

            var right = new Grid(); right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); right.RowDefinitions.Add(new RowDefinition());
            void R(Border b, int r) { Grid.SetRow(b, r); right.Children.Add(b); }
            var gfx = new StackPanel(); var pick = new ComboBox { MinWidth = 260, Margin = new Thickness(0, 0, 0, 12), HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (var c in _cards) pick.Items.Add(new ComboBoxItem { Content = c.VramMB >= 900 ? $"{c.Name} · {c.VramMB / 1024.0:0.#} GB" : c.Name + " · " + PT("in the processor"), Tag = c.Name }); if (_cards.Count == 0) pick.Items.Add(new ComboBoxItem { Content = PT("No hardware graphics card was found") });
            pick.SelectedIndex = Math.Max(0, _cards.FindIndex(c => c.Name == _o.Card)); pick.SelectionChanged += (_, _) => { if (pick.SelectedItem is ComboBoxItem { Tag: string n }) { _o.Card = n == _cards[0].Name ? "" : n; Notes(); } };
            gfx.Children.Add(pick); gfx.Children.Add(Choice(new[] { (PT("Automatic"), 0), (Lv("Low"), 1), (Lv("Medium"), 2), (Lv("High"), 3), (Lv("Ultra"), 4) }, _o.Level, v => { _o.Level = v; Notes(); })); _levelNote.MinHeight = 34; gfx.Children.Add(_levelNote); R(Card(PT("Graphics"), gfx, new Thickness(0, 0, 0, 12)), 0);
            var stop = new StackPanel(); stop.Children.Add(Line(PT("Processor hotter than"), Choice(new[] { ("90 °C", 90), ("97 °C", 97), ("103 °C", 103), (PT("no limit"), 0) }, _o.CpuLimit, v => _o.CpuLimit = v))); stop.Children.Add(Line(PT("Graphics card hotter than"), Choice(new[] { ("85 °C", 85), ("90 °C", 90), ("95 °C", 95), (PT("no limit"), 0) }, _o.GpuLimit, v => _o.GpuLimit = v)));
            R(Card(PT("Stops by itself when"), stop, new Thickness(0, 0, 0, 12)), 1);
            var more = new StackPanel(); more.Children.Add(_vramLine = Line(PT("Video memory filled"), Choice(new[] { ("50 %", 50), ("75 %", 75), ("90 %", 90) }, _o.VideoMemoryPct, v => _o.VideoMemoryPct = v))); more.Children.Add(_fpsLine = Line(PT("Frames per second"), Choice(new[] { (PT("no limit"), 0), ("60", 60) }, _o.FpsCap, v => _o.FpsCap = v)));
            more.Children.Add(Line(PT("Daylight"), Choice(new[] { (PT("from noon to sunset, slowly"), 0), (PT("morning"), 1), (PT("noon"), 2), (PT("sunset"), 3) }, _o.Light, v => _o.Light = v))); more.Children.Add(Line(PT("On the screen"), Choice(new[] { (PT("all data"), 0), (PT("only the clock"), 1), (PT("nothing"), 2) }, _o.Info, v => _o.Info = v)));
            var hint = DialogKit.Text(PT("While it runs: Esc stops, F11 turns the full screen into a window that can be moved, H hides the data. M marks an incident (Ctrl+Alt+M from any program): the values around that moment are saved."), Ui.FontS, secondary: true); hint.Margin = new Thickness(0, 8, 0, 0); more.Children.Add(hint); R(Card(PT("More settings"), more), 2);
            g.Children.Add(left); Grid.SetColumn(right, 2); g.Children.Add(right);
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = g }; sv.SizeChanged += (_, _) => g.MinHeight = sv.ViewportHeight; Body.Children.Add(sv); Notes();
            Closed += (_, _) => SettingsService.Save();
        }

        private static string Lv(string name) => GameTest.LevelText(name, x => PT(x));

        private FrameworkElement? _howLong; private UIElement? _parts, _vramLine, _fpsLine;
        private void Notes()
        {
            bool quiet = _o.Mode == 1; if (_howLong != null) _howLong.Visibility = quiet ? Visibility.Collapsed : Visibility.Visible; foreach (var x in new[] { _parts, _vramLine, _fpsLine }) if (x != null) { x.IsEnabled = !quiet; x.Opacity = quiet ? .45 : 1; }
            long v = _o.Card.Length > 0 && _cards.Any(c => c.Name == _o.Card) ? _cards.First(c => c.Name == _o.Card).VramMB : _vram;
            _levelNote.Text = _o.Level switch
            {
                0 when quiet => PT("A simple picture, so that the PC stays free for work."),
                0 => PT("Chosen by the memory of the card and by a short measuring at the start — here about “{0}”. Then it stays fixed, so the runs can be compared.", Lv(SceneLevel.All[GameTest.AutoLevel(v)].Name)),
                1 => PT("For old PCs and graphics in the processor. The card still works at full load, only the picture is simpler."), 2 => PT("For ordinary, older graphics cards."),
                3 => PT("For cards with 6–8 GB: finer shadows, mirrors and trees."), _ => PT("For cards with 8 GB or more. On a weak card the picture is jerky, but the test stays correct."),
            };
            _timeNote.Text = quiet ? PT("A small window with the scene, 30 frames a second, nothing else is loaded. The PC is used as always and the black box records until the window is closed. For PCs that freeze after hours of light work.") : _o.Minutes switch { 0 => PT("Starts again after every 20 minutes. To be left overnight, for freezes that come rarely."), 60 => PT("Longer stages. Good for freezes that come after a while."), 15 => PT("One pass through all stages, shorter."), _ => PT("One pass through all stages.") };
        }

        private UIElement Parts()
        {
            (string, string)[] t = { (PT("Graphics card"), PT("scene at full speed")), (PT("Processor"), PT("calculations with known answers")), (PT("Memory"), PT("RAM and video memory, checked")), (PT("Disk"), PT("reads without cache")), (PT("Power jumps"), PT("full load ↔ rest every 2 seconds")), (PT("Everything at once"), PT("cooling and power supply")) };
            var u = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            for (int i = 0; i < 6; i++) { int k = i; var p = new StackPanel(); p.Children.Add(DialogKit.Text(t[i].Item1, Ui.FontM, semibold: true)); p.Children.Add(DialogKit.Text(t[i].Item2, Ui.FontS, secondary: true)); var c = new CheckBox { Content = p, IsChecked = _o.Parts[i], Margin = new Thickness(0, 3, 12, 3), VerticalContentAlignment = VerticalAlignment.Center }; c.Checked += (_, _) => _o.Parts[k] = true; c.Unchecked += (_, _) => _o.Parts[k] = false; u.Children.Add(c); }
            return u;
        }

        private static UIElement Line(string text, UIElement choice) { var d = new DockPanel { Margin = new Thickness(0, 0, 0, 2) }; DockPanel.SetDock(choice, Dock.Right); d.Children.Add(choice); var t = DialogKit.Text(text, Ui.FontM); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 12, 0); d.Children.Add(t); return d; }

        /// <summary>One choice out of a few, with the look of the choice bars of the pages.</summary>
        private static FrameworkElement Choice((string Text, int Value)[] items, int now, Action<int> set)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal }; var track = new Border { Child = row, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 6), Tag = "SegTrack" }; track.SetResourceReference(StyleProperty, "SegmentTrackStyle"); var all = new List<(Border B, TextBlock T, int V)>(); if (items.All(i => i.Value != now)) { now = items[0].Value; set(now); }
            void Mark(int v) { foreach (var (b, t, k) in all) { bool on = k == v; if (on) { b.SetResourceReference(Border.BackgroundProperty, "BgCardBrush"); b.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush"); } else { b.Background = System.Windows.Media.Brushes.Transparent; b.BorderBrush = System.Windows.Media.Brushes.Transparent; } t.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal; t.SetResourceReference(TextBlock.ForegroundProperty, on ? "TextPrimaryBrush" : "TextSecondaryBrush"); } }
            foreach (var (text, v) in items) { var t = new TextBlock { Text = text, FontSize = Ui.FontS, VerticalAlignment = VerticalAlignment.Center }; var b = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(11, 5, 11, 5), BorderThickness = new Thickness(1), Child = t, Cursor = System.Windows.Input.Cursors.Hand, Focusable = true }; System.Windows.Automation.AutomationProperties.SetName(b, text); void Pick() { Mark(v); set(v); } b.MouseLeftButtonUp += (_, _) => Pick(); b.KeyDown += (_, e) => { if (e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space) { Pick(); e.Handled = true; } }; all.Add((b, t, v)); row.Children.Add(b); }
            Mark(now); return track;
        }

        internal static string ReasonText(string r) => r switch
        {
            "finished" => PT("Finished — the PC did not stop"), "stopped" => PT("Stopped by hand"), "processor too hot" => PT("Stopped: the processor passed the temperature limit"), "graphics card too hot" => PT("Stopped: the graphics card passed the temperature limit"), "the picture stopped" => PT("The picture stopped, but the PC and the program kept working"), "graphics driver restarted" => PT("The graphics driver stopped answering and was restarted by Windows"),
            _ => r.StartsWith("could not start: ", StringComparison.Ordinal) ? PT("The test could not start: {0}", r.Substring(17)) : r.StartsWith("ended by an error: ", StringComparison.Ordinal) ? PT("The test ended because of an error: {0}", r.Substring(19)) : r,
        };

        /// <summary>What is said after the test, in plain lines.</summary>
        internal static string Summary(GameTestResult r)
        {
            var l = new List<string> { ReasonText(r.Reason) }; if (r.Ran.TotalSeconds < 1) return l[0];
            l.Add(""); l.Add(PT("Test time: {0} min {1} s · graphics “{2}” on {3}", (int)r.Ran.TotalMinutes, r.Ran.Seconds, Lv(r.Level), r.Card)); if (r.FpsAvg > 0) l.Add(PT("Frames per second: {0} on average, {1} at the lowest", r.FpsAvg.ToString("0"), r.FpsLow.ToString("0")));
            if (r.CpuMax > 0 || r.GpuMax > 0) l.Add(PT("Highest temperature: processor {0}, graphics card {1}", r.CpuMax > 0 ? r.CpuMax.ToString("0") + " °C" : "—", r.GpuMax > 0 ? r.GpuMax.ToString("0") + " °C" : "—"));
            l.Add(r.Errors > 0 ? PT("Calculation and memory errors: {0}", r.Errors) : PT("No errors found in what was tested")); if (r.VideoTestedMB > 0) l.Add(PT("Video memory checked: {0} GB, about {1} times, wrong values: {2}", (r.VideoHeldMB / 1024.0).ToString("0.0"), Math.Max(1, r.VideoTestedMB / Math.Max(1, r.VideoHeldMB)), r.VideoErrors));
            if (r.LongestMs >= 250) l.Add(PT("Longest pause of the picture: {0} ms", r.LongestMs) + (r.Pauses > 0 ? " · " + PT("pauses over one second: {0}", r.Pauses) : ""));
            if (r.Marks.Count > 0) { l.Add(PT("Incidents marked: {0}", string.Join(", ", r.Marks.Take(8).Select(m => m.At.ToString("HH:mm:ss") + (m.ByHand ? "" : " (" + PT("pause") + ")"))) + (r.Marks.Count > 8 ? "…" : ""))); if (r.MarksFile.Length > 0) l.Add(PT("The values around them are in the Reports folder: {0}", System.IO.Path.GetFileName(r.MarksFile))); }
            if (r.Detail.Length > 0) l.Add(PT("Error of the driver: {0}", r.Detail));
            if (r.NotDone.Count > 0) l.Add(PT("Could not be tested: {0}. The test is not complete.", string.Join(", ", r.NotDone.Select(x => PT(x)))));
            if (r.NoTemperature) l.Add(PT("The temperatures could not be read all the time, so the limits did not protect the PC."));
            if (r.NoRecording) l.Add(PT("The black box could not write to the disk: a freeze would have left no trace."));
            if (r.Reason is "graphics driver restarted" or "the picture stopped") { l.Add(""); l.Add(PT("This points to the graphics card, its driver or its power supply. The driver is the first thing to try: remove it completely and install another version.")); }
            else if (r.VideoErrors > 0) { l.Add(""); l.Add(PT("Wrong values in the video memory usually mean a faulty card or one that is overclocked too much.")); }
            else if (r.Reason.EndsWith("too hot", StringComparison.Ordinal)) { l.Add(""); l.Add(PT("The coolers, the fans and the thermal paste are worth checking before repeating the test.")); }
            return string.Join("\n", l);
        }
    }

    public partial class MainWindow
    {
        internal void GameTest_Click(object sender, RoutedEventArgs e)
        {
            if (AnyStressActive || GameTestRunning || _vramCts != null) { ShowToast(PT("Stop the stress test first"), "", 3000); return; }
            new GameTestWindow(StartGameTest, HasStopReport() ? () => _ = ShowLastReportAsync() : null) { Owner = this }.Show();
        }
        private static bool HasStopReport() { try { return BlackBox.All().Any(s => s.End == null && BlackBoxVerdict.SameMachine(s.Info)); } catch (Exception ex) { AppLogger.Swallowed(ex); return false; } }
        private async System.Threading.Tasks.Task ShowLastReportAsync() { var s = await System.Threading.Tasks.Task.Run(() => BlackBox.All().FirstOrDefault(x => x.End == null && BlackBoxVerdict.SameMachine(x.Info))); if (s != null) await BlackBoxWindow.ShowAsync(s, this, () => GameTest_Click(this, new RoutedEventArgs()), RepeatStage); }

        /// <summary>The stage in which the PC stopped, alone, from the same part of the flight. The kept settings do not change.</summary>
        private void RepeatStage(string stage, double flight)
        {
            int k = Array.IndexOf(GameTest.StageNames, stage); if (k < 0) return; if (AnyStressActive || GameTestRunning || _vramCts != null) { ShowToast(PT("Stop the stress test first"), "", 3000); return; }
            var o = System.Text.Json.JsonSerializer.Deserialize<GameTestOptions>(System.Text.Json.JsonSerializer.Serialize(SettingsService.Current.GameTest)) ?? new GameTestOptions();
            o.Mode = k == 6 ? 1 : 0; if (k < 6) o.Parts = Enumerable.Range(0, 6).Select(i => i == k).ToArray(); o.Minutes = 15; o.StartAt = Math.Max(0, flight - 20); StartGameTest(o);
        }

        private GameTest? _gameTest;
        private void StartGameTest(GameTestOptions o)
        {
            if (GameTestRunning || AnyStressActive || _vramCts != null) return; if (BlackBox.Running) BlackBox.Stop("stopped"); GameTestRunning = true; SetNavTaskBadge("TaskBadgeStress", true);
            var scr = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).Bounds; _gameTest = new GameTest(o, scr, x => PT(x));
            _gameTest.Ended += r => Dispatcher.BeginInvoke(new Action(() =>
            {
                GameTestRunning = false; _gameTest = null; SetNavTaskBadge("TaskBadgeStress", false); string text = GameTestWindow.Summary(r); ToolActivityLog.Add("Game test", text.Replace("\n", " · "), r.Problem ? "error" : "info");
                if (_appExiting) return; if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); AppDialog.Show(text, PT("Game test"), r.Problem ? AppDialog.Kind.Warning : AppDialog.Kind.Success, this);
            }));
            _gameTest.Start(); AppLogger.Info("Game test started: {0} min, level {1}, parts {2}", o.Minutes, o.Level, string.Join("", o.Parts.Select(p => p ? 1 : 0)));
        }
    }
}
