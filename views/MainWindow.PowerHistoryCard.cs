using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>Power › Battery, on a tall window: the charge over the last 24 hours or 3 days. It takes the height that stayed empty under
    /// "Recent starts and stops" (Paul, 29.12).</summary>
    public partial class MainWindow
    {
        private Border? _prHistCard;
        private BatteryHistoryChart? _prHistChart;
        private TextBlock? _prHistTitle, _prHistSub, _prHistEmpty;
        private StackPanel? _prHistSwitch;
        private double _prHistHours = 24;
        private bool _prHistBusy; private int _prHistSeed;
        private Grid? _prHistTop, _prHistCards;

        internal const double HistoryMinHeight = 170, PowerCardsMin = 250, PowerCardsMax = 342;

        /// <summary>How the height left between the battery and the last starts is shared.</summary>
        /// <param name="rest">what is left there</param>
        /// <param name="cards">what the three cards need</param>
        /// <returns>the height of the cards, when the history fits under them; null = the cards take everything</returns>
        internal static double? CardsHeight(double rest, double cards)
        {
            double least = Math.Max(cards, PowerCardsMin);
            return rest - least < HistoryMinHeight ? null : Math.Max(least, Math.Min(PowerCardsMax, rest - HistoryMinHeight - 40));
        }

        private bool _prHistFitQueued;

        private void QueueFitHistory()
        {
            if (_prHistFitQueued) return;
            _prHistFitQueued = true;
            Dispatcher.BeginInvoke(new Action(() => { _prHistFitQueued = false; FitBatteryHistory(); }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void FitBatteryHistory()
        {
            try
            {
                if (_prHistCard?.Parent is not Grid grid || _prHistTop == null || _prHistCards == null || grid.RowDefinitions.Count < 4 || grid.ActualHeight <= 0) return;
                double rest = grid.ActualHeight - _prHistTop.DesiredSize.Height - (_prEventsStrip?.DesiredSize.Height ?? 0);
                double? cards = CardsHeight(rest, _prHistCards.DesiredSize.Height);
                AppLogger.Info($"PRHIST grid {grid.ActualHeight:0} rest {rest:0} need {_prHistCards.DesiredSize.Height:0} cards {cards?.ToString("0") ?? "-"}"); 
                var (r1, r2) = (grid.RowDefinitions[1], grid.RowDefinitions[2]);
                bool show = cards != null;
                if (show == (_prHistCard.Visibility == Visibility.Visible) && Math.Abs(r1.MinHeight - (cards ?? 0)) < 1) return;
                r1.Height = show ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
                r1.MinHeight = cards ?? 0;
                r2.Height = show ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
                _prHistCard.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (show) UpdateBatteryHistory(null);
                Dispatcher.BeginInvoke(new Action(() => { AppLogger.Info($"PRHIST drawn: card {_prHistCard.ActualWidth:0}x{_prHistCard.ActualHeight:0}, chart {_prHistChart?.ActualHeight:0}, title {_prHistTitle?.Text}, sub {_prHistSub?.Text}, strip bottom gap {grid.ActualHeight - (_prEventsStrip?.TranslatePoint(new System.Windows.Point(0, _prEventsStrip.ActualHeight), grid).Y ?? 0):0}"); foreach (var b in _prHistSwitch!.Children.OfType<Wpf.Ui.Controls.Button>().ToList()) b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); AppLogger.Info("PRHIST after click: " + _prHistTitle?.Text); }), System.Windows.Threading.DispatcherPriority.ContextIdle);
            }
            catch (Exception ex) { AppLogger.Error($"FitBatteryHistory: {ex.Message}"); }
        }

        private Border BatteryHistoryCard()
        {
            if (_prHistCard != null) return _prHistCard;
            if (FindName("PowerNewGrid") is Grid host)
                host.SizeChanged += (_, _) => QueueFitHistory();
            if (_prEventsStrip != null) _prEventsStrip.SizeChanged += (_, _) => QueueFitHistory();
            _prHistCard = PrCard("history", "", out var head, out var body, out _prHistTitle);
            _prHistCard.Margin = new Thickness(0, 12, 0, 0);
            _prHistSwitch = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            PrDockRight(head, PrTrack(_prHistSwitch));
            DockPanel.SetDock(_prHistTitle, Dock.Left);
            head.Children.Add(_prHistTitle);
            _prHistSub = PrText("", "TextSecondaryBrush", Ui.FontS);
            _prHistSub.Margin = new Thickness(18, 0, 0, 0);
            _prHistSub.VerticalAlignment = VerticalAlignment.Center;
            _prHistSub.TextTrimming = TextTrimming.CharacterEllipsis;
            head.Children.Add(_prHistSub);
            _prHistChart = new BatteryHistoryChart();
            body.Children.Add(_prHistChart);
            _prHistEmpty = PrText("", "TextSecondaryBrush", Ui.FontS, wrap: true);
            _prHistEmpty.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            _prHistEmpty.VerticalAlignment = VerticalAlignment.Center;
            body.Children.Add(_prHistEmpty);
            return _prHistCard;
        }

        private void RenderBatteryHistory()
        {
            if (_prHistCard == null || _prHistChart == null || _prHistTitle == null || _prHistSub == null || _prHistEmpty == null || _prHistSwitch == null) return;
            bool day = _prHistHours <= 24;
            _prHistTitle.Text = day ? PT("Battery in the last 24 hours") : PT("Battery in the last 3 days");
            // rebuilt only when it changes: this runs with every reading, and a click must not lose its button
            string look = $"{_prHistHours}|{LanguageService.CurrentCode}";
            bool rebuild = _prHistSwitch.Tag as string != look;
            _prHistSwitch.Tag = look;
            if (rebuild) _prHistSwitch.Children.Clear();
            if (rebuild) foreach (double hrs in new[] { 24.0, 72.0 })
                _prHistSwitch.Children.Add(PrSeg(hrs <= 24 ? "24 h" : PT("3 days"), Math.Abs(hrs - _prHistHours) < 1, () => { _prHistHours = hrs; RenderBatteryHistory(); }));
            var now = DateTime.Now;
            var pts = BatteryHistory.Last(_prHistHours, now);
            var (bat, ac) = BatteryHistory.Times(pts);
            static string Span(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{t.Minutes} min";
            bool some = pts.Count >= 2;
            _prHistSub.Text = some ? PT("on battery {0} · on the charger {1} (green)", Span(bat), Span(ac)) : "";
            _prHistEmpty.Text = some ? "" : _prHistBusy ? PT("Reading…") : PT("Windows has no battery history here yet. The line grows while SMD Win runs.");
            _prHistChart.Show(pts, _prHistHours, now);
        }

        /// <summary>Called with every battery reading and when the page is laid out.</summary>
        private void UpdateBatteryHistory(SMDWin.Models.BatteryInfo? info)
        {
            try
            {
                if (info is { Present: true }) BatteryHistory.Add(DateTime.Now, info.ChargePercent, info.IsAC);
                if (_prHistCard is not { Parent: not null, Visibility: Visibility.Visible }) return;
                RenderBatteryHistory();
                if (_prHistBusy) return;
                _prHistBusy = true;
                _ = Task.Run(BatteryHistory.Refresh).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    _prHistBusy = false;
                    if (t.IsFaulted) AppLogger.Debug($"Battery history: {t.Exception?.InnerException?.Message}");
                    RenderBatteryHistory();
                })), TaskScheduler.Default);
            }
            catch (Exception ex) { AppLogger.Error($"UpdateBatteryHistory: {ex.Message}"); }
        }
    }
}
