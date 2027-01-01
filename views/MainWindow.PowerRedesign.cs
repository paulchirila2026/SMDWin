using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using SMDWin.Services;
using Button      = System.Windows.Controls.Button;
using CheckBox    = System.Windows.Controls.CheckBox;
using Orientation = System.Windows.Controls.Orientation;
using HAlign      = System.Windows.HorizontalAlignment;
using VAlign      = System.Windows.VerticalAlignment;
using Brush       = System.Windows.Media.Brush;
using Ellipse     = System.Windows.Shapes.Ellipse;
using WpfPanel    = System.Windows.Controls.Panel;
using WpfPoint    = System.Windows.Point;
using WpfCursors  = System.Windows.Input.Cursors;
using Polyline    = System.Windows.Shapes.Polyline;
using Polygon     = System.Windows.Shapes.Polygon;
using RadioButton = System.Windows.Controls.RadioButton;

namespace SMDWin.Views
{
    /// <summary>
    /// The Power page, redesigned (mockup v3 approved):
    ///  • a PC has one page: Power plan (block dial + needle, plans, processor) · When the PC is not used (one slider per time,
    ///    power button) · what keeps the PC awake (three lists side by side) · Start-up and shut-down; on a large screen also
    ///    Recent starts and stops, Power use now, and the advanced processor settings open in the plan card;
    ///  • a laptop has two tabs: Battery (charge ring, figures, health, battery saver, apps using the battery, power use) and
    ///    Power &amp; sleep (the PC page, with separate values for plugged in / on battery, the lid, and a plan per source).
    /// The cards are built here; the older page parts that still work (processor steps, advanced settings, verdict line,
    /// app list, start-up tiles, UPS) are moved into the new cards, so their existing code keeps filling them.
    /// </summary>
    public partial class MainWindow
    {
        private const string PlanSaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";
        private const string PlanBalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
        private const string PlanHighGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

        private bool _prInit;
        private string _prTab = "bat";      // laptop: "bat" (Battery) or "sleep" (Power & sleep)
        private string _prSrc = "ac";       // laptop: the power source the plan card shows and changes
        private bool _prBig;                // a large screen: more cards, advanced settings open
        private bool _prShort;              // a short screen: everything a little tighter
        private bool? _prLaidOutLaptop;
        private bool _prLaidOutBig, _prLaidOutHuge;
        private string _prLaidOutTab = "";
        private bool _prSync;
        private List<string> _prPlanGuids = new();
        private string? _prActivePlan;

        // the cards
        private Border? _prPlanCard, _prIdleCard, _prAwakeCard, _prStartupCard, _prEventsCard, _prUseCard;
        private Border? _prBatCard, _prHealthCard, _prSaverCard, _prAppsCard;
        private Border? _prEventsStrip;      // laptop, Battery tab: the recent starts and stops on one line
        private WrapPanel? _prEventsLine;
        // parts that change
        private PlanDial? _prDial;
        private TextBlock? _prPlanName, _prPlanDesc, _prCpuCaption, _prUsePcLine;
        private WrapPanel? _prPills;
        private StackPanel? _prSrcSwitch;
        private Border? _prAdvInline;
        private DockPanel? _prCpuHead;
        private StackPanel? _prIdleBody, _prAwakeBody, _prEventsBody, _prBatBody, _prHealthBody, _prSaverBody;
        private DockPanel? _prUseBody;   // the number on top, the bars and the monthly line at the bottom, the chart fills the rest
        private TextBlock? _prAwakeTitle;
        private int _prAwakeTab = -1;   // the open tab of "What keeps the PC awake" (kept across refreshes)
        private Border? _prAwakeBadge;
        private Border? _prSaverChip, _prHealthChip;

        // values read with the other settings (RefreshPowerSimpleAsync)
        private int? _idleHibAc, _idleHibDc, _bsThreshold;
        private bool? _bsDims;
        private int? _psCpuMinDc, _psCpuMaxDc;
        private PowerAdvancedService.BoostMode? _psCpuBoostDc;

        // power use (Power use now): the last 10 minutes and the average of this session
        private readonly List<(DateTime T, double W)> _prUseHist = new();
        // on battery, when the battery does not report its power: the charge level over time, to work the power out
        private readonly List<(DateTime T, int Pct)> _prPctHist = new();

        /// <summary>
        /// The laptop's power worked out from how fast the charge drops (for batteries that report no power reading): needs a
        /// drop of at least 2 % to be meaningful, so it appears a few minutes after unplugging.
        /// </summary>
        private double? PowerFromChargeDrop(SMDWin.Models.BatteryInfo bi)
        {
            if (bi.IsAC || bi.FullCapacityMWh <= 0 || _prPctHist.Count < 2) return null;
            var (t0, p0) = _prPctHist[0];
            var (t1, p1) = _prPctHist[^1];
            double h = (t1 - t0).TotalHours;
            if (p0 - p1 < 2 || h <= 0) return null;
            double w = (p0 - p1) / 100.0 * bi.FullCapacityMWh / 1000.0 / h;
            return w is > 0.5 and < 300 ? w : null;
        }
        private double _prUseSum;
        private int _prUseCount;
        private double? _prCpuW, _prGpuW, _prRestW, _prTotalW;
        private bool _prUseMeasured;
        private List<PowerEventsService.PowerEvent>? _prEvents;
        private double? _prHoursPerDay;
        private DateTime _prEventsRead;
        private System.Windows.Threading.DispatcherTimer? _prTimer;

        private static readonly int[] PrIdleSteps = { 1, 2, 3, 5, 10, 15, 20, 30, 45, 60, 90, 120, 180, 240, 300, 0 };

        // ════════════════════════════════════════════════════════════════════════════════════════
        //  Set-up (once)
        // ════════════════════════════════════════════════════════════════════════════════════════

        private void InitPowerRedesign()
        {
            if (_prInit) return;
            _prInit = true;
            try
            {
                if (FindName("PowerLegacyHost") is FrameworkElement legacy) legacy.Visibility = Visibility.Collapsed;
                if (FindName("IconPowerDefaults") is System.Windows.Shapes.Path ip) ip.Data = FluentIcons.Get("arrow_counterclockwise");
                if (FindName("TxtBtnPowerDefaults") is TextBlock td) td.Text = PSim("Defaults", "Reset to defaults");
                if (FindName("BtnPowerDefaults") is Button bd)
                {
                    bd.ToolTip = PSim("DefaultsTip", "Balanced plan, Normal processor and the recommended times — the settings that suit most PCs");
                    bd.Click += async (_, _) => await ResetPowerDefaultsAsync();
                }
                if (FindName("BtnPowerTabBattery") is Button tb) tb.Click += (_, _) => SetPowerTab("bat");
                if (FindName("BtnPowerTabSleep") is Button ts) ts.Click += (_, _) => SetPowerTab("sleep");
                if (FindName("BtnPowerCheck") is FrameworkElement pc)
                    pc.ToolTip = PSim("CheckTip", "Looks for settings and devices that waste power or stop sleep, and explains each one");
                if (FindName("TxtPowerSleepTitle") is FrameworkElement st) st.ToolTip = null;   // the old card, hidden

                BuildPowerCards();

                if (FindName("PanelBattery") is ScrollViewer sv)
                    sv.SizeChanged += (_, e) =>
                    {
                        // a smaller page: the parts that grow to fill it start again from their small size
                        if (e.PreviousSize.Height > 0 && (e.NewSize.Height < e.PreviousSize.Height - 1 || e.NewSize.Width < e.PreviousSize.Width - 1)) ResetPowerFit();
                        LayoutPowerCards();
                    };

                _prTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                _prTimer.Tick += (_, _) => PowerUseTick();
                _prTimer.Start();
                _ = ReadPowerEventsAsync();
            }
            catch (Exception ex) { AppLogger.Warning(ex, "InitPowerRedesign"); }
        }

        /// <summary>Takes an element out of its current parent, so it can be placed in a new card.</summary>
        private static T Detach<T>(T el) where T : FrameworkElement
        {
            switch (el.Parent)
            {
                case WpfPanel p: p.Children.Remove(el); break;
                case Decorator d: d.Child = null; break;
                case ContentControl c: c.Content = null; break;
                case Popup pp: pp.Child = null; break;
            }
            return el;
        }

        /// <summary>A card: icon + title on one line (extra items on the right), the body below.</summary>
        private Border PrCard(string icon, string title, out DockPanel head, out Grid body, out TextBlock titleBlock)
        {
            var card = new Border { Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(0), Cursor = WpfCursors.Arrow };
            if (TryFindResource("CompCardStyle") is Style st) card.Style = st;
            card.Padding = new Thickness(18, 14, 18, 14);
            card.Cursor = WpfCursors.Arrow;
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            head = new DockPanel { Margin = new Thickness(0, 0, 0, 10), LastChildFill = true };
            var ic = FluentIcons.Box(icon, 18, "TextPrimaryBrush");
            ic.Margin = new Thickness(0, 0, 10, 0);
            ic.VerticalAlignment = VAlign.Center;
            DockPanel.SetDock(ic, Dock.Left);
            head.Children.Add(ic);
            titleBlock = new TextBlock { Text = title, VerticalAlignment = VAlign.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            if (TryFindResource("DashRowName") is Style ts) titleBlock.Style = ts;
            root.Children.Add(head);
            body = new Grid();
            Grid.SetRow(body, 1);
            root.Children.Add(body);
            card.Child = root;
            return card;
        }

        /// <summary>Puts the title last, so the items docked right before it keep their place.</summary>
        private static void PrFinishHead(DockPanel head, TextBlock title) => head.Children.Add(title);

        private static void PrDockRight(DockPanel head, UIElement e)
        {
            if (e is FrameworkElement fe) { fe.VerticalAlignment = VAlign.Center; fe.Margin = new Thickness(8, 0, 0, 0); }
            DockPanel.SetDock(e, Dock.Right);
            head.Children.Add(e);
        }

        /// <summary>A choice button like the app's tabs (Storage, Events): the selected one raised, the others flat.</summary>
        private Wpf.Ui.Controls.Button PrSeg(object content, bool selected, Action click, string? tip = null)
        {
            var b = new Wpf.Ui.Controls.Button
            {
                Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary, Content = content, ToolTip = tip,
                BorderThickness = new Thickness(1), Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0, 0, 2, 0),
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal, FontSize = Ui.FontS,
            };
            if (selected)
            {
                b.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "SelBtnBg");
                b.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "SelBtnBorderBrush");
            }
            else
            {
                b.Background = System.Windows.Media.Brushes.Transparent;
                b.BorderBrush = System.Windows.Media.Brushes.Transparent;
            }
            b.Click += (_, _) => click();
            return b;
        }

        private Border PrTrack(UIElement content)
        {
            var t = new Border { Child = content, Tag = "SegTrack", HorizontalAlignment = HAlign.Left };
            if (TryFindResource("SegmentTrackStyle") is Style st) t.Style = st;
            return t;
        }

        private static StackPanel PrIconText(string icon, string? text, double size = 13)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var vb = new Viewbox { Width = size, Height = size, VerticalAlignment = VAlign.Center };
            var path = new System.Windows.Shapes.Path { Data = FluentIcons.Get(icon), Width = 24, Height = 24 };
            // the icon takes the text colour of the button it sits in
            path.SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding
            {
                Path = new PropertyPath("(0)", TextElement.ForegroundProperty),
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.Self),
            });
            vb.Child = path;
            sp.Children.Add(vb);
            if (!string.IsNullOrEmpty(text)) sp.Children.Add(new TextBlock { Text = text, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VAlign.Center });
            return sp;
        }

        private TextBlock PrText(string text, string brush = "TextPrimaryBrush", double? size = null, bool bold = false, bool wrap = false)
        {
            var t = new TextBlock
            {
                Text = text, FontSize = size ?? Ui.FontS, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
                VerticalAlignment = VAlign.Center,
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        private Border PrSurface(UIElement child, Thickness? pad = null)
        {
            var b = new Border { Child = child, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Padding = pad ?? new Thickness(12, 8, 12, 8) };
            b.SetResourceReference(Border.BackgroundProperty, "CardSurfaceBrush");
            b.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            return b;
        }

        // ════════════════════════════════════════════════════════════════════════════════════════
        //  The card shells and the parts moved in from the older page
        // ════════════════════════════════════════════════════════════════════════════════════════

        private void BuildPowerCards()
        {
            // Power plan
            _prPlanCard = PrCard("flash", PSim("PlanTitle", "Power plan"), out var ph, out var pb, out var pt);
            _prPlanCard.SizeChanged += (_, _) => FitEventsColumn();
            _prSrcSwitch = new StackPanel { Orientation = Orientation.Horizontal };
            var srcTrack = PrTrack(_prSrcSwitch);
            srcTrack.Visibility = Visibility.Collapsed;
            srcTrack.Tag = "SegTrack";
            srcTrack.Name = "PrSrcTrack";
            PrDockRight(ph, srcTrack);
            PrFinishHead(ph, pt);
            var plan = new StackPanel();
            _prPlanStack = plan;
            _prDial = new PlanDial { Height = 150, Width = 255, HorizontalAlignment = HAlign.Center, Margin = new Thickness(0, 0, 0, 2),
                                     LeftLabel = PSim("DialSaver", "Saver"), RightLabel = PSim("DialMax", "Max") };
            plan.Children.Add(_prDial);
            _prPlanName = PrText("—", "TextPrimaryBrush", Ui.FontTitle, bold: true);
            _prPlanName.HorizontalAlignment = HAlign.Center;
            if (TryFindResource("AppFontDisplay") is System.Windows.Media.FontFamily disp) _prPlanName.FontFamily = disp;
            plan.Children.Add(_prPlanName);
            _prPlanDesc = PrText("", "TextSecondaryBrush", Ui.FontS, wrap: true);
            _prPlanDesc.TextAlignment = TextAlignment.Center;
            _prPlanDesc.HorizontalAlignment = HAlign.Center;
            _prPlanDesc.Margin = new Thickness(0, 2, 0, 8);
            plan.Children.Add(_prPlanDesc);
            _prPills = new WrapPanel { HorizontalAlignment = HAlign.Center };
            plan.Children.Add(PrTrackCentered(_prPills));
            _prCpuHead = new DockPanel { Margin = new Thickness(0, 0, 0, 6), LastChildFill = true };
            _prCpuCaption = PrText(PSim("CpuTitle", "Processor"), "TextPrimaryBrush", Ui.FontM, bold: true);
            plan.Children.Add(_prCpuHead);
            // the processor steps, their explanation and "Advanced settings" (MainWindow.PowerSimple.cs / PowerAdvanced.cs)
            if (FindName("BtnPowerAdvanced") is FrameworkElement advBtn && advBtn.Parent is Grid advGrid)
            {
                Detach(advGrid);
                advGrid.HorizontalAlignment = HAlign.Right;
                DockPanel.SetDock(advGrid, Dock.Right);
                _prCpuHead.Children.Add(advGrid);
            }
            _prCpuHead.Children.Add(_prCpuCaption);
            if (FindName("CpuModeSeg") is FrameworkElement seg) plan.Children.Add(Detach(seg));
            if (FindName("TxtCpuModeExplain") is TextBlock ex) { Detach(ex); ex.Margin = new Thickness(0, 6, 0, 0); plan.Children.Add(ex); }
            _prAdvInline = new Border { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
            plan.Children.Add(_prAdvInline);
            _prUsePcLine = PrText("", "TextSecondaryBrush", Ui.FontS, wrap: true);
            _prUsePcLine.Margin = new Thickness(0, 10, 0, 0);
            _prUsePcLine.Visibility = Visibility.Collapsed;
            plan.Children.Add(_prUsePcLine);
            if (FindName("TxtUltimateRow") is FrameworkElement ult) ult.Visibility = Visibility.Collapsed;
            pb.Children.Add(plan);
            _prPlanHost = pb;
            pb.SizeChanged += (_, _) => FitPlanDial(pb);

            // When the PC is not used
            _prIdleCard = PrCard("weather_moon", PSim("IdleTitle", "When the PC is not used"), out var ih, out var ib, out var it);
            PrDockRight(ih, PrText(PSim("DragHint", "drag a slider"), "TextSecondaryBrush", Ui.FontXS));
            PrFinishHead(ih, it);
            _prIdleBody = new StackPanel();
            ib.Children.Add(_prIdleBody);
            _prIdleCard.SizeChanged += (_, _) => FitEventsColumn();

            // What keeps the PC awake
            _prAwakeCard = PrCard("weather_moon", PSim("AwakeTitle", "What keeps the PC awake"), out var ah, out var ab, out var at);
            _prAwakeTitle = at;
            var refresh = new Wpf.Ui.Controls.Button { Content = PSim("Refresh", "Refresh"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary, Padding = new Thickness(10, 3, 10, 3) };
            refresh.Click += (s, e) => PowerDiagRefresh_Click(s ?? refresh, e);
            PrDockRight(ah, refresh);
            // the count badge replaces the moon icon when something keeps the PC awake
            _prAwakeBadge = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 10, 0), Visibility = Visibility.Collapsed };
            DockPanel.SetDock(_prAwakeBadge, Dock.Left);
            ah.Children.Insert(1, _prAwakeBadge);
            PrFinishHead(ah, at);
            _prAwakeBody = new StackPanel();
            ab.Children.Add(_prAwakeBody);

            // Start-up and shut-down: the tiles (BuildStartupTiles), as a list
            _prStartupCard = PrCard("power", PSim("StartupTitle", "Start-up and shut-down"), out var sh, out var sb, out var stt);
            PrFinishHead(sh, stt);
            if (FindName("PowerStartupHost") is UniformGrid sth) { Detach(sth); sth.VerticalAlignment = VAlign.Top; sb.Children.Add(sth); }

            // Recent starts and stops (large screens)
            _prEventsCard = PrCard("history", PSim("EventsTitle", "Recent starts and stops"), out var eh, out var eb, out var ett);
            PrFinishHead(eh, ett);
            _prEventsBody = new StackPanel();
            var evScroll = new ScrollViewer { Content = _prEventsBody, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _prEventsScroll = evScroll;
            evScroll.SizeChanged += (_, _) => FitEventRows(evScroll);
            eb.Children.Add(evScroll);

            _prEventsLine = new WrapPanel();
            _prEventsStrip = new Border { Child = _prEventsLine, Padding = new Thickness(18, 8, 18, 6), Margin = new Thickness(0, 12, 0, 0) };
            _prEventsStrip.SetResourceReference(FrameworkElement.StyleProperty, "CompCardStyle");

            // Power use now
            _prUseCard = PrCard("flash", PSim("UseTitle", "Power use now"), out var uh, out var ub, out var utt);
            PrFinishHead(uh, utt);
            _prUseBody = new DockPanel { LastChildFill = true };
            ub.Children.Add(_prUseBody);

            // Battery
            _prBatCard = PrCard("battery_5", PSim("BatTitle", "Battery"), out var bh, out var bb, out var btt);
            PrFinishHead(bh, btt);
            _prBatBody = new StackPanel();
            bb.Children.Add(_prBatBody);
            if (FindName("BatVerdictBox") is FrameworkElement verdict) Detach(verdict);

            // Battery health
            _prHealthCard = PrCard("shield_checkmark", PSim("HealthTitle", "Battery health"), out var hh, out var hb, out var htt);
            _prHealthChip = new Border();
            PrDockRight(hh, _prHealthChip);
            PrFinishHead(hh, htt);
            _prHealthBody = new StackPanel();
            hb.Children.Add(_prHealthBody);

            // Battery saver
            _prSaverCard = PrCard("leaf_one", PSim("SaverTitle", "Battery saver"), out var vh, out var vb, out var vtt);
            _prSaverChip = new Border();
            PrDockRight(vh, _prSaverChip);
            PrFinishHead(vh, vtt);
            _prSaverBody = new StackPanel();
            vb.Children.Add(_prSaverBody);

            // Apps using the battery: the existing list (UpdatePowerTopList), in a grid whose second row it measures
            _prAppsCard = PrCard("apps_list", PSim("AppsTitle", "Apps using the battery"), out var ah2, out var ab2, out var att2);
            PrDockRight(ah2, PrText(PSim("AppsSub", "by processor use, now"), "TextSecondaryBrush", Ui.FontXS));
            PrFinishHead(ah2, att2);
            if (FindName("PowerTopList") is StackPanel top)
            {
                Detach(top);
                var g = new Grid();
                g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });
                g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                Grid.SetRow(top, 1);
                top.Margin = new Thickness(0);
                g.Children.Add(top);
                ab2.Children.Add(g);
            }

            // the UPS card (shown by LoadUpsInfoAsync when Windows reports one)
            if (FindName("UpsCard") is Border ups && FindName("PowerUpsHost") is Border upsHost)
            {
                Detach(ups);
                ups.Margin = new Thickness(0, 0, 0, 12);
                upsHost.Child = ups;
                // the host follows the card: without a UPS it is collapsed instead of an empty 0-px row
                upsHost.SetBinding(UIElement.VisibilityProperty,
                    new System.Windows.Data.Binding(nameof(UIElement.Visibility)) { Source = ups });
            }
        }

        private Border PrTrackCentered(WpfPanel content)
        {
            var t = PrTrack(content);
            t.HorizontalAlignment = HAlign.Center;
            t.Margin = new Thickness(0, 0, 0, 12);
            return t;
        }

        // ════════════════════════════════════════════════════════════════════════════════════════
        //  Layout: PC / laptop tab, small / large screen
        // ════════════════════════════════════════════════════════════════════════════════════════

        private void SetPowerTab(string tab)
        {
            _prTab = tab;
            LayoutPowerCards(force: true);
        }

        private void LayoutPowerCards(bool force = false)
        {
            try
            {
                if (!_prInit || FindName("PowerNewGrid") is not Grid grid) return;
                double w = (FindName("PanelBattery") as FrameworkElement)?.ActualWidth ?? 0;
                double h = (FindName("PanelBattery") as FrameworkElement)?.ActualHeight ?? 0;
                if (w <= 0) return;
                // "big": room for the recent events, the labels on every choice and the extra tiles (a 1080p screen);
                // "huge": also the large dial and the advanced settings open in the plan card (a 27" screen)
                bool big = w >= 1400 && h >= 760;
                bool huge = big && h >= 1000;
                // a short screen (1366 × 768, ~700 high): smaller dial, no explanation under the times
                _prShort = h < 720;
                bool laptop = _psLaptop;
                if (!force && _prLaidOutLaptop == laptop && _prLaidOutBig == big && _prLaidOutHuge == huge && _prLaidOutTab == _prTab) return;
                _prLaidOutLaptop = laptop; _prLaidOutBig = big; _prLaidOutHuge = huge; _prLaidOutTab = _prTab;
                _prBig = big;

                if (FindName("PowerTabsBar") is FrameworkElement bar) bar.Visibility = laptop ? Visibility.Visible : Visibility.Collapsed;
                if (FindName("TxtPowerSubtitle") is TextBlock sub)
                    sub.Text = laptop ? PSim("SubtitleLaptop", "Battery, power plan and sleep") : PSim("Subtitle", "How the PC saves energy, and what stops it from sleeping");
                UpdatePowerTabs();

                foreach (var c in new FrameworkElement?[] { _prPlanCard, _prIdleCard, _prAwakeCard, _prStartupCard, _prEventsCard, _prUseCard, _prBatCard, _prHealthCard, _prSaverCard, _prAppsCard, _prEventsStrip, _prHistCard })
                    if (c != null) Detach(c);
                grid.Children.Clear();
                grid.RowDefinitions.Clear();
                grid.ColumnDefinitions.Clear();
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                Grid Row(int r, params double[] stars)
                {
                    var g = new Grid { Margin = new Thickness(0, r == 0 ? 0 : 12, 0, 0) };
                    for (int i = 0; i < stars.Length; i++)
                    {
                        if (i > 0) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(stars[i], GridUnitType.Star) });
                    }
                    Grid.SetRow(g, r);
                    grid.Children.Add(g);
                    return g;
                }
                static void Put(Grid g, int col, FrameworkElement? e) { if (e == null) return; Grid.SetColumn(e, col * 2); g.Children.Add(e); }
                if (_prEventsCard != null) _prEventsCard.Margin = new Thickness(0);
                _prRightStack = null;
                bool sleepPage = !laptop || _prTab == "sleep";
                if (sleepPage)
                {
                    // S171 (mockup "Power — reorganized"): the plan and the idle times on top; below, three equal cards —
                    // what keeps the PC awake · recent starts and stops (8 rows, it showed 2 squeezed under the idle card) ·
                    // start-up and shut-down. A desktop on a big screen also gets the power-use card.
                    // 19.12: "Start-up and shut-down" goes under the idle times (the idle card was half empty next to the tall
                    // plan card); the bottom row keeps fewer, wider cards, so their titles are no longer cut
                    var r0 = Row(0, 1, 1.35);
                    Put(r0, 0, _prPlanCard);
                    var right = new Grid();
                    right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                    if (_prIdleCard != null) right.Children.Add(_prIdleCard);
                    if (_prStartupCard != null)
                    {
                        _prStartupCard.Margin = new Thickness(0, 12, 0, 0);
                        Grid.SetRow(_prStartupCard, 1);
                        right.Children.Add(_prStartupCard);
                    }
                    Put(r0, 1, right);
                    bool useCard = !laptop && big && !_prNoUse;
                    var r1 = useCard ? Row(1, 1, 1, 1) : Row(1, 1, 1);
                    Put(r1, 0, _prAwakeCard);
                    Put(r1, 1, _prEventsCard);
                    if (useCard) Put(r1, 2, _prUseCard);
                }
                else
                {
                    var r0 = Row(0, 1.45, 1);
                    Put(r0, 0, _prBatCard);
                    Put(r0, 1, _prHealthCard);
                    // three short cards; without a reading of the power use its card gives its place to the apps.
                    // 02.01: the charge of the last days under them when there is room for it, otherwise the cards take the rest (FitBatteryHistory)
                    grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });
                    var hc = BatteryHistoryCard();
                    hc.Visibility = Visibility.Collapsed;
                    Grid.SetRow(hc, 2);
                    grid.Children.Add(hc);
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var r1 = _prNoUse ? Row(1, 1, 2) : Row(1, 1, 1, 1);
                    Put(r1, 0, _prSaverCard);
                    if (_prEventsStrip != null) { Grid.SetRow(_prEventsStrip, 3); grid.Children.Add(_prEventsStrip); }
                    Put(r1, 1, _prAppsCard);
                    if (!_prNoUse) Put(r1, 2, _prUseCard);
                    _prHistTop = r0; _prHistCards = r1;
                    // the starts and the battery values arrive later than the layout and change these heights, not the one of the page
                    r0.SizeChanged += (_, _) => QueueFitHistory();
                    r1.SizeChanged += (_, _) => QueueFitHistory();
                    QueueFitHistory();
                }

                _prDialBase = huge ? 200 : _prShort ? 118 : 132;
                ResetPowerFit();
                if (_prUsePcLine != null) _prUsePcLine.Visibility = laptop || !big ? Visibility.Visible : Visibility.Collapsed;
                // the detailed processor settings (Boost mode, state range, USB suspend) are for technicians: always behind the
                // "Advanced settings" button, never open in the card (19.12)
                PlaceAdvancedPanel(false);
                RenderPowerCards();
                FitPowerCards();
                Dispatcher.BeginInvoke(new Action(FitEventsColumn), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "LayoutPowerCards"); }
        }

        // ── b206: the cards fill their height with content instead of staying half empty ──
        private StackPanel? _prPlanStack;
        private FrameworkElement? _prPlanHost;
        private ScrollViewer? _prEventsScroll;
        private bool _prFitQueued;
        private double _prDialBase = 132;
        private int _prEventRows;              // rows that fit in the card (0 = the minimum)
        private bool _prNoUse;                 // this PC gives no reading of the power use
        private int _prUseMisses;
        private int EventRowsMin => _psLaptop && _prTab == "bat" ? 3 : _prShort ? 5 : 7;

        private void ResetPowerFit()
        {
            if (_prDial != null) { _prDial.Height = _prDialBase; _prDial.Width = _prDialBase * 1.7; }
            if (_prEventRows != 0) { _prEventRows = 0; RenderEventsCard(); }
            QueuePowerFit();
        }

        /// <summary>Once the layout is done: a card that kept its size sends no SizeChanged, so the fit is asked for here.</summary>
        private void QueuePowerFit()
        {
            if (_prFitQueued) return;
            _prFitQueued = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _prFitQueued = false;
                if (_prPlanHost != null) FitPlanDial(_prPlanHost);
                if (_prEventsScroll != null) FitEventRows(_prEventsScroll);
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        /// <summary>The plan card is as tall as the two cards beside it: the dial takes the free height, up to a limit.</summary>
        private void FitPlanDial(FrameworkElement host)
        {
            try
            {
                if (_prDial == null || _prPlanStack == null || host.ActualHeight <= 0) return;
                double free = host.ActualHeight - _prPlanStack.DesiredSize.Height;
                if (free < 6) return;
                double h = Math.Min(Math.Min(250, _prDial.Height + free), Math.Max(_prDialBase, (host.ActualWidth - 20) / 1.7));
                if (h - _prDial.Height < 3) return;
                _prDial.Height = h;
                _prDial.Width = h * 1.7;
            }
            catch (Exception ex) { AppLogger.Debug($"FitPlanDial: {ex.Message}"); }
        }

        /// <summary>As many recent starts and stops as the card has room for.</summary>
        private void FitEventRows(ScrollViewer sv)
        {
            if (_prEvents == null || _prEventsBody == null || _prEventsBody.Children.Count == 0 || sv.ActualHeight <= 0) return;
            double row = _prEventsBody.Children[0] is FrameworkElement f && f.ActualHeight > 10 ? f.ActualHeight + 5 : 34;
            int n = Math.Clamp((int)(sv.ActualHeight / row), EventRowsMin, 24);
            if (n <= Math.Max(EventRowsMin, _prEventRows)) return;
            _prEventRows = n;
            Dispatcher.BeginInvoke(new Action(RenderEventsCard), System.Windows.Threading.DispatcherPriority.Background);
        }

        private Grid? _prRightStack;   // "When the PC is not used" + "Recent starts and stops", next to the plan card

        /// <summary>
        /// The recent events must not make the top row taller than the plan card (the page would no longer fit): the column gets
        /// the plan card's natural height (or what the idle card needs plus a few event rows) and the list scrolls inside.
        /// </summary>
        private void FitEventsColumn()
        {
            try
            {
                if (_prRightStack == null || _prPlanCard == null || _prIdleCard == null || _prRightStack.Parent == null) return;
                double plan = _prPlanCard.DesiredSize.Height, idle = _prIdleCard.DesiredSize.Height;
                if (plan <= 0 || idle <= 0) return;
                double h = Math.Max(plan, idle + 12 + 130);
                if (double.IsNaN(_prRightStack.Height) || Math.Abs(_prRightStack.Height - h) > 1) _prRightStack.Height = h;
            }
            catch (Exception ex) { AppLogger.Debug($"FitEventsColumn: {ex.Message}"); }
        }

        private Thickness? _advMargin;
        private double _advWidth = double.NaN;

        /// <summary>The advanced processor settings: open in the plan card on a large screen, a panel under the button otherwise.</summary>
        private void PlaceAdvancedPanel(bool inline)
        {
            if (FindName("PowerAdvancedPanel") is not Grid panel || FindName("PopupPowerAdvanced") is not Popup popup || _prAdvInline == null) return;
            _advMargin ??= panel.Margin;
            if (double.IsNaN(_advWidth)) _advWidth = panel.Width;
            var shadow = panel.Children.OfType<Border>().FirstOrDefault();
            if (inline)
            {
                if (panel.Parent != _prAdvInline) { Detach(panel); _prAdvInline.Child = panel; }
                panel.Width = double.NaN;
                panel.Margin = new Thickness(0);
                if (shadow != null) shadow.Visibility = Visibility.Collapsed;
                _prAdvInline.Visibility = Visibility.Visible;
                if (FindName("BtnPowerAdvanced") is FrameworkElement btn && btn.Parent is FrameworkElement g) g.Visibility = Visibility.Collapsed;
            }
            else
            {
                if (panel.Parent != popup) { Detach(panel); popup.Child = panel; }
                panel.Width = _advWidth;
                panel.Margin = _advMargin.Value;
                if (shadow != null) shadow.Visibility = Visibility.Visible;
                _prAdvInline.Visibility = Visibility.Collapsed;
                if (FindName("BtnPowerAdvanced") is FrameworkElement btn && btn.Parent is FrameworkElement g) g.Visibility = Visibility.Visible;
            }
            // the "Plugged in / On battery" row of the panel follows the switch in the plan card
            if (FindName("PowerProfileRow") is FrameworkElement pr) pr.Visibility = Visibility.Collapsed;
        }

        /// <summary>Everything drawn from the values already read (called after each read and on layout changes).</summary>
        private void RenderPowerCards()
        {
            if (!_prInit) return;
            RenderPlanCard();
            RenderIdleCard();
            RenderAwakeCard();
            RenderEventsCard();
            RenderPowerUse();
            if (_lastBatteryInfo is { Present: true } bi) RenderBattery(bi);
            UpdateBatteryHistory(_lastBatteryInfo);
            RenderSaverCard();
            UpdatePowerTabs();
        }

        private void UpdatePowerTabs()
        {
            if (FindName("BtnPowerTabBattery") is not Wpf.Ui.Controls.Button bat || FindName("BtnPowerTabSleep") is not Wpf.Ui.Controls.Button slp) return;
            void Mark(Wpf.Ui.Controls.Button b, bool on)
            {
                b.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                if (on)
                {
                    b.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "SelBtnBg");
                    b.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "SelBtnBorderBrush");
                }
                else { b.Background = System.Windows.Media.Brushes.Transparent; b.BorderBrush = System.Windows.Media.Brushes.Transparent; }
            }
            Mark(bat, _prTab == "bat");
            Mark(slp, _prTab == "sleep");

            var b1 = PrIconText("battery_5", PSim("TabBattery", "Battery"));
            if (_lastBatteryInfo is { Present: true } info)
            {
                int? health = info.HealthPercent;
                string txt = health is int hp ? string.Format(PSim("TabBatteryBadge", "{0} % · health {1} %"), info.ChargePercent, hp) : $"{info.ChargePercent} %";
                var chip = DiagChip(txt, health is < 70 ? "StatusCheckBrush" : "TextSecondaryBrush");
                chip.Margin = new Thickness(8, 0, 0, 0);
                b1.Children.Add(chip);
            }
            bat.Content = b1;
            var b2 = PrIconText("flash", PSim("TabSleep", "Power & sleep"));
            int issues = PowerIssueCount();
            if (issues > 0)
            {
                var chip = DiagChip(issues.ToString(), "StatusCheckBrush");
                chip.Margin = new Thickness(8, 0, 0, 0);
                b2.Children.Add(chip);
            }
            slp.Content = b2;
        }

        private int PowerIssueCount()
        {
            int bad = _pdBlockers?.Count(IsBadBlocker) ?? 0;
            int timers = _pdWakeTimers is null or not 0 ? _pdTimers?.Count ?? 0 : 0;
            return bad + timers;
        }

        // ════════════════════════════════════════════════════════════════════════════════════════
        //  Power plan
        // ════════════════════════════════════════════════════════════════════════════════════════

        private static double PlanLit(string? guid, string? ultimate) => guid?.ToLowerInvariant() switch
        {
            PlanSaverGuid => 4,
            PlanBalancedGuid => 7,
            PlanHighGuid => 10,
            null => 0,
            var g when g == ultimate?.ToLowerInvariant() => 14,
            _ => 7,
        };

        private string PlanTitle(string? guid)
        {
            string? g = guid?.ToLowerInvariant();
            if (g == PlanSaverGuid) return PSim("PlanSaver", "Power Saver");
            if (g == PlanBalancedGuid) return PSim("PlanBalanced", "Balanced");
            if (g == PlanHighGuid) return PSim("PlanHigh", "High Performance");
            if (g != null && g == SettingsService.Current.UltimatePlanGuid?.ToLowerInvariant()) return PSim("PlanUltimate", "Ultimate Performance");
            if (g != null && g == _prActivePlan && FindName("TxtActivePowerPlan") is TextBlock t && t.Text.Length > 1) return t.Text;
            return PSim("PlanCustom", "Custom plan");
        }

        private string PlanExplain(string? guid)
        {
            string? g = guid?.ToLowerInvariant();
            if (g == PlanSaverGuid) return PSim("PlanSaverSub", "Slower, but the longest battery life and the least heat");
            if (g == PlanBalancedGuid) return PSim("PlanBalancedSub", "Fast when needed, saves energy when idle");
            if (g == PlanHighGuid) return PSim("PlanHighSub", "Always ready for speed; uses more energy");
            if (g != null && g == SettingsService.Current.UltimatePlanGuid?.ToLowerInvariant()) return PSim("PlanUltimateSub", "No power saving at all — for desktops that do heavy work");
            return PSim("PlanCustomSub", "A plan made on this PC");
        }

        /// <summary>The plan used on the given source: the one chosen for it (laptop), otherwise the active plan.</summary>
        private string? PlanFor(string src)
        {
            if (!_psLaptop) return _prActivePlan;
            string? chosen = src == "ac" ? SettingsService.Current.PowerPlanAc : SettingsService.Current.PowerPlanDc;
            if (chosen != null && _prPlanGuids.Count > 0 && !_prPlanGuids.Contains(chosen.ToLowerInvariant())) chosen = null;
            return chosen?.ToLowerInvariant() ?? _prActivePlan;
        }

        private void RenderPlanCard()
        {
            if (_prDial == null || _prPills == null || _prSrcSwitch == null) return;
            _prActivePlan = PowerAdvancedService.ActiveSchemeGuid()?.ToLowerInvariant() ?? _prActivePlan;
            string? ult = SettingsService.Current.UltimatePlanGuid?.ToLowerInvariant();
            if (ult != null && _prPlanGuids.Count > 0 && !_prPlanGuids.Contains(ult)) ult = null;
            string? shown = PlanFor(_prSrc);
            _prDial.MoveTo(PlanLit(shown, ult));
            _prPlanName!.Text = PlanTitle(shown);
            _prPlanDesc!.Text = _psLaptop
                ? string.Format(PSim("PlanPerSource", "Plugged in: {0} · On battery: {1}"), PlanTitle(PlanFor("ac")), PlanTitle(PlanFor("dc")))
                  + (SettingsService.Current.PowerPlanAc != null && SettingsService.Current.PowerPlanAc != SettingsService.Current.PowerPlanDc
                     ? " — " + PSim("PlanSwitches", "switches by itself") : "")
                : PlanExplain(shown);
            _prPlanDesc.ToolTip = _psLaptop ? PSim("PlanSwitchTip", "SMD Win changes the plan when the charger is plugged in or out, while it runs. The processor and the times below are kept by Windows itself for each source.") : null;

            // the source switch (laptop)
            _prSrcSwitch.Children.Clear();
            if (_prSrcSwitch.Parent is FrameworkElement track) track.Visibility = _psLaptop && (_prTab == "sleep") ? Visibility.Visible : Visibility.Collapsed;
            if (_psLaptop)
            {
                _prSrcSwitch.Children.Add(PrSeg(PrIconText("plug_connected", PSim("PluggedIn", "Plugged in"), 12), _prSrc == "ac", () => SetPlanSource("ac")));
                _prSrcSwitch.Children.Add(PrSeg(PrIconText("battery_5", PSim("OnBattery", "On battery"), 12), _prSrc == "dc", () => SetPlanSource("dc")));
            }

            // the plans
            _prPills.Children.Clear();
            var plans = new List<(string Guid, string Name)> { (PlanSaverGuid, PlanTitle(PlanSaverGuid)), (PlanBalancedGuid, PlanTitle(PlanBalancedGuid)), (PlanHighGuid, PlanTitle(PlanHighGuid)) };
            foreach (var (guid, name) in plans)
            {
                string g = guid;
                _prPills.Children.Add(PrSeg(name, g == shown, () => _ = PickPlanAsync(g)));
            }
            if (!_psLaptop)
                _prPills.Children.Add(PrSeg(PSim("PlanUltimateShort", "Ultimate"), ult != null && ult == shown, () => _ = PickUltimateAsync(ult),
                    PSim("UltTip", "Windows' hidden plan for desktops: no power saving at all")));
            bool custom = shown != null && !plans.Any(p => p.Guid == shown) && shown != ult;
            if (custom) _prPills.Children.Add(PrSeg(PlanTitle(shown), true, () => { }));

            if (_prCpuCaption != null)
                _prCpuCaption.Text = _psLaptop
                    ? PSim("CpuTitle", "Processor") + " · " + (_prSrc == "ac" ? PSim("PluggedInLower", "plugged in") : PSim("OnBatteryLower", "on battery"))
                    : PSim("CpuTitle", "Processor");
        }

        private void SetPlanSource(string src)
        {
            _prSrc = src;
            // the advanced panel shows and changes the same source
            if (FindName(src == "ac" ? "RbPowerProfileAC" : "RbPowerProfileDC") is RadioButton rb) rb.IsChecked = true;
            SyncCpuModeButtons();
            RenderPlanCard();
        }

        private async Task PickPlanAsync(string guid)
        {
            try
            {
                if (!_psLaptop) { await ActivatePlanAsync(guid); return; }
                var s = SettingsService.Current;
                // the first choice for one source keeps the current plan for the other one, so nothing changes there
                if (s.PowerPlanAc == null && s.PowerPlanDc == null) { s.PowerPlanAc = _prActivePlan; s.PowerPlanDc = _prActivePlan; }
                if (_prSrc == "ac") s.PowerPlanAc = guid; else s.PowerPlanDc = guid;
                SettingsService.Save();
                bool onAc = PowerAdvancedService.IsOnAcPower() ?? true;
                ToolActivityLog.Add("Power", $"Plan {(_prSrc == "ac" ? "plugged in" : "on battery")}: {PlanTitle(guid)}", "info");
                if ((_prSrc == "ac") == onAc) await ActivatePlanAsync(guid);
                else
                {
                    ShowToastSuccess(string.Format(_prSrc == "dc" ? PSim("PlanLaterDc", "{0} on battery — used when the charger is unplugged") : PSim("PlanLaterAc", "{0} plugged in — used when the charger is connected"), PlanTitle(guid)));
                    RenderPlanCard();
                }
            }
            catch (Exception ex) { AppLogger.Warning(ex, "PickPlanAsync"); }
        }

        private async Task PickUltimateAsync(string? ult)
        {
            if (ult != null) { await ActivatePlanAsync(ult); return; }
            string? g = await Task.Run(PowerAdvancedService.AddUltimatePlan);
            if (g == null) { AppDialog.Show(PSim("UltFailed", "Windows did not create the Ultimate Performance plan on this PC."), "SMD Win", AppDialog.Kind.Warning); return; }
            SettingsService.Current.UltimatePlanGuid = g;
            SettingsService.Save();
            _prPlanGuids.Add(g.ToLowerInvariant());
            await ActivatePlanAsync(g);
        }

        private bool _planPerSourceHooked;

        /// <summary>Laptop with a plan chosen per source: switches the plan when the charger is plugged in or out (and once now).</summary>
        private void StartPlanPerSource()
        {
            if (_planPerSourceHooked) return;
            _planPerSourceHooked = true;
            try
            {
                Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) =>
                {
                    if (e.Mode == Microsoft.Win32.PowerModes.StatusChange)
                        Dispatcher.BeginInvoke(new Action(() => _ = ApplyPlanForSourceAsync()));
                };
                Closed += (_, _) => _planPerSourceHooked = false;
                _ = ApplyPlanForSourceAsync();
            }
            catch (Exception ex) { AppLogger.Debug($"StartPlanPerSource: {ex.Message}"); }
        }

        private async Task ApplyPlanForSourceAsync()
        {
            try
            {
                var s = SettingsService.Current;
                if (s.PowerPlanAc == null && s.PowerPlanDc == null) return;
                bool? onAc = PowerAdvancedService.IsOnAcPower();
                if (onAc == null) return;
                string? want = onAc.Value ? s.PowerPlanAc : s.PowerPlanDc;
                if (want == null) return;
                var (active, plans) = await Task.Run(() => (PowerAdvancedService.ActiveSchemeGuid()?.ToLowerInvariant(), PowerAdvancedService.ListPlanGuids()));
                if (string.Equals(active, want, StringComparison.OrdinalIgnoreCase)) return;
                if (plans.Count > 0 && !plans.Contains(want.ToLowerInvariant())) return;   // the plan was deleted meanwhile
                await Task.Run(() => PowerAdvancedService.SetActivePlan(want));
                AppLogger.Info($"Power plan switched for {(onAc.Value ? "plugged in" : "on battery")}: {want}");
                ToolActivityLog.Add("Power", $"Plan switched ({(onAc.Value ? "plugged in" : "on battery")})", "info");
                if (FindName("PanelBattery") is FrameworkElement page && page.IsVisible) { LoadActivePowerPlan(); await RefreshPowerSimpleAsync(); }
            }
            catch (Exception ex) { AppLogger.Debug($"ApplyPlanForSourceAsync: {ex.Message}"); }
        }

        // ════════════════════════════════════════════════════════════════════════════════════════
        //  When the PC is not used: one slider per time, plugged in / on battery side by side
        // ════════════════════════════════════════════════════════════════════════════════════════

        private void RenderIdleCard()
        {
            if (_prIdleBody == null) return;
            _prSync = true;
            try
            {
                _prIdleBody.Children.Clear();
                bool lap = _psLaptop;
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(lap ? 1.15 : 0.9, GridUnitType.Star), MinWidth = 150 });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (lap) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                int row = 0;
                void Add(UIElement e, int c) { Grid.SetRow(e, row); Grid.SetColumn(e, c); g.Children.Add(e); }
                void NewRow() => g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                if (lap)
                {
                    NewRow();
                    var h1 = PrIconText("plug_connected", PSim("PluggedIn", "Plugged in").ToUpperInvariant(), 11);
                    var h2 = PrIconText("battery_5", PSim("OnBattery", "On battery").ToUpperInvariant(), 11);
                    h1.Margin = h2.Margin = new Thickness(12, 0, 0, 4);
                    TextElement.SetFontSize(h1, Ui.FontXS); TextElement.SetFontSize(h2, Ui.FontXS);
                    h1.SetResourceReference(TextElement.ForegroundProperty, "TextSecondaryBrush");
                    h2.SetResourceReference(TextElement.ForegroundProperty, "TextSecondaryBrush");
                    Add(h1, 1); Add(h2, 2);
                    row++;
                }

                bool canSleep = _pdStates == null || _pdStates.HasS3 || _pdStates.HasModernStandby;
                bool hibOn = _pdStates?.HasHibernate == true;
                void AddSlider(string icon, string what, string title, string sub, int? ac, int? dc)
                {
                    if (ac is null && dc is null) return;
                    NewRow();
                    Add(IdleLabel(icon, title, sub), 0);
                    Add(PrIdleSlider(what, true, ac, title), 1);
                    if (lap) Add(PrIdleSlider(what, false, dc, title), 2);
                    row++;
                }
                void AddActions(string icon, string what, string title, int? ac, int? dc)
                {
                    if (ac is null && dc is null) return;
                    NewRow();
                    Add(IdleLabel(icon, title, ""), 0);
                    Add(PrActionChoice(what, true, ac, title, canSleep, hibOn), 1);
                    if (lap) Add(PrActionChoice(what, false, dc, title, canSleep, hibOn), 2);
                    row++;
                }

                AddSlider("desktop", "screen", PSim("ScreenOff", "Turn off the screen"), PSim("ScreenOffSub", "after no mouse or keyboard"), _idleScreenAc, _idleScreenDc);
                if (canSleep) AddSlider("weather_moon", "sleep", PSim("GoSleep", "Go to sleep"), PSim("GoSleepSub2", "pauses, wakes in seconds"), _idleSleepAc, _idleSleepDc);
                if (lap && hibOn && canSleep) AddSlider("document", "hib", PSim("ThenHibernate", "Then hibernate"), PSim("ThenHibernateSub", "saves to disk, turns off"), _idleHibAc, _idleHibDc);
                else AddSlider("hard_drive", "disk", PSim("DiskOff", "Stop the hard disks"), PSim("DiskOffSub", "only for HDDs, not SSDs"), _idleDiskAc, _idleDiskDc);
                AddActions("power", "button", PSim("PowerButtonShort", "Power button"), _btnAc, _btnDc);
                if (lap) AddActions("desktop", "lid", PSim("Lid", "Closing the lid"), _lidAc, _lidDc);

                if (g.RowDefinitions.Count == 0)
                {
                    _prIdleBody.Children.Add(PrText(PW("NowUnreadable", "The plan settings could not be read."), "TextSecondaryBrush", Ui.FontS, wrap: true));
                    return;
                }
                _prIdleBody.Children.Add(g);

                // one sentence under the settings
                var note = new TextBlock { FontSize = Ui.FontS, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
                note.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                if (lap)
                {
                    var b1 = new Run(PSim("SleepWord", "Sleep")) { FontWeight = FontWeights.SemiBold };
                    b1.SetResourceReference(TextElement.ForegroundProperty, "TextPrimaryBrush");
                    note.Inlines.Add(b1);
                    note.Inlines.Add(new Run(" " + PSim("SleepExplain", "pauses the laptop with everything open in memory: it wakes in seconds but still uses a little battery. ")));
                    var b2 = new Run(PSim("HibernateWord", "Hibernate")) { FontWeight = FontWeights.SemiBold };
                    b2.SetResourceReference(TextElement.ForegroundProperty, "TextPrimaryBrush");
                    note.Inlines.Add(b2);
                    note.Inlines.Add(new Run(" " + PSim("HibernateExplain", "saves everything to the disk and turns off completely: no battery used, it takes longer to start, and nothing is lost if the battery runs out.")));
                }
                else
                {
                    string scr = IdleText(_idleScreenAc), slp = IdleText(_idleSleepAc);
                    note.Text = !canSleep ? string.Format(PSim("ExplainNoSleep", "The screen goes off after {0}. This PC has no sleep state."), scr)
                              : _idleSleepAc is 0 or null ? string.Format(PSim("ExplainNever2", "The screen turns off after {0}; the PC never sleeps on its own."), scr)
                              : string.Format(PSim("ExplainSleep2", "The screen turns off after {0} and the PC sleeps after {1} without use."), scr, slp);
                }
                if (!_prShort) _prIdleBody.Children.Add(note);
            }
            catch (Exception ex) { AppLogger.Debug($"RenderIdleCard: {ex.Message}"); }
            finally { _prSync = false; }
        }

        private static int IdleIndex(int? seconds)
        {
            if (seconds is null || seconds <= 0) return PrIdleSteps.Length - 1;
            double min = seconds.Value / 60.0;
            int best = 0;
            for (int i = 0; i < PrIdleSteps.Length - 1; i++)
                if (Math.Abs(PrIdleSteps[i] - min) < Math.Abs(PrIdleSteps[best] - min)) best = i;
            return best;
        }

        /// <summary>A slider over the usual times (1 min … 5 h, Never); the value is written when the slider stops moving.</summary>
        private FrameworkElement PrIdleSlider(string what, bool ac, int? seconds, string title)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
            var s = new Slider
            {
                Minimum = 0, Maximum = PrIdleSteps.Length - 1, TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 2,
                Value = IdleIndex(seconds), VerticalAlignment = VAlign.Center, IsEnabled = seconds.HasValue,
            };
            var val = PrText(seconds.HasValue ? IdleText(PrIdleSteps[(int)s.Value] * 60) : "—", "TextPrimaryBrush", Ui.FontS, bold: true);
            val.HorizontalAlignment = HAlign.Right;
            Grid.SetColumn(val, 1);
            g.Children.Add(s);
            g.Children.Add(val);
            var debounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            debounce.Tick += async (_, _) =>
            {
                debounce.Stop();
                int minutes = PrIdleSteps[(int)Math.Round(s.Value)];
                await PrWriteIdleAsync(what, minutes, ac, title);
            };
            s.ValueChanged += (_, _) =>
            {
                int minutes = PrIdleSteps[(int)Math.Round(s.Value)];
                val.Text = IdleText(minutes * 60);
                val.SetResourceReference(TextBlock.ForegroundProperty, minutes == 0 ? "TextSecondaryBrush" : "TextPrimaryBrush");
                if (_prSync) return;
                debounce.Stop(); debounce.Start();
            };
            if (seconds is 0) val.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            var box = PrSurface(g, new Thickness(10, 3, 10, 3));
            box.Margin = new Thickness(12, 3, 0, 3);
            return box;
        }

        private async Task PrWriteIdleAsync(string what, int minutes, bool ac, string title)
        {
            try
            {
                await Task.Run(() => PowerAdvancedService.SetIdleMinutes(what, minutes, ac));
                int sec = minutes * 60;
                switch (what)
                {
                    case "screen": if (ac) _idleScreenAc = sec; else _idleScreenDc = sec; break;
                    case "sleep": if (ac) _idleSleepAc = sec; else _idleSleepDc = sec; break;
                    case "hib": if (ac) _idleHibAc = sec; else _idleHibDc = sec; break;
                    case "disk": if (ac) _idleDiskAc = sec; else _idleDiskDc = sec; break;
                }
                ToolActivityLog.Add("Power", $"{title} ({(ac ? "plugged in" : "battery")}): {IdleText(sec)}", "info");
                ShowToastSuccess(string.Format(PSim("Saved", "Saved — {0}: {1}"), title, IdleText(sec)));
            }
            catch (Exception ex) { AppDialog.Show(string.Format(LanguageService.S("Msg", "AdminRequiredFmt"), ex.Message), "SMD Win"); await RefreshPowerSimpleAsync(); }
        }

        /// <summary>Power button / lid: Do nothing · Sleep · Hibernate · Shut down (+ Turn off the screen when that is the setting).</summary>
        private FrameworkElement PrActionChoice(string what, bool ac, int? current, string title, bool canSleep, bool hibOn)
        {
            // the choices share the width of the column (all of them always visible), each in proportion to its label (
            // equal widths cut "Hibernate" and "Shut down" to "Hibern…" / "Shut d…" while "Sleep" had room to spare); a label
            // that still does not fit is shortened with "…" and the full name is in the tooltip
            var row = new Grid();
            var opts = new List<(int Value, string Icon)> { (0, "dismiss_circle") };
            if (canSleep || current == 1) opts.Add((1, "weather_moon"));
            if (hibOn || current == 2) opts.Add((2, "document"));
            opts.Add((3, "power"));
            if (current == 4) opts.Add((4, "desktop"));
            foreach (var (v, icon) in opts)
            {
                bool sel = current == v;
                int value = v;
                // every choice has its label; the icons only on a very large screen
                object content = _prLaidOutHuge ? PrIconText(icon, ActionShort(v), 12)
                                                : new TextBlock { Text = ActionShort(v), TextTrimming = TextTrimming.CharacterEllipsis };
                var b = PrSeg(content, sel, () => _ = PrWriteActionAsync(what, value, ac, title), ActionText(v));
                b.HorizontalAlignment = HAlign.Stretch;
                b.HorizontalContentAlignment = HAlign.Center;
                b.Padding = new Thickness(4, 3, 4, 3);
                b.Margin = new Thickness(0, 0, 1, 0);
                b.MinWidth = 0;
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ActionShort(v).Length + 3, GridUnitType.Star) });
                Grid.SetColumn(b, row.ColumnDefinitions.Count - 1);
                row.Children.Add(b);
            }
            // S141: when the labels do not fit ("Shut do…"), every choice shows only its icon; the name stays in the tooltip
            if (!_prLaidOutHuge)
            {
                var labels = opts.Select(o => ActionShort(o.Value)).ToList();
                bool iconsOnly = false;
                row.SizeChanged += (_, e) =>
                {
                    double need = 0;
                    foreach (var t in labels)
                    {
                        var ft = new FormattedText(t, System.Globalization.CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
                            new Typeface("Segoe UI"), Ui.FontS, System.Windows.Media.Brushes.Black, 1.0);
                        need += ft.Width + 14;
                    }
                    bool want = e.NewSize.Width > 0 && e.NewSize.Width < need;
                    if (want == iconsOnly) return;
                    iconsOnly = want;
                    int k = 0;
                    foreach (var child in row.Children.OfType<System.Windows.Controls.ContentControl>())
                    {
                        if (k >= opts.Count) break;
                        child.Content = want ? PrIconText(opts[k].Icon, null, 14) : new TextBlock { Text = labels[k], TextTrimming = TextTrimming.CharacterEllipsis };
                        k++;
                    }
                };
            }
            var track = PrTrack(row);
            track.Margin = new Thickness(12, 3, 0, 3);
            track.HorizontalAlignment = HAlign.Stretch;
            return track;
        }

        private static string ActionShort(int a) => a switch
        {
            0 => PSim("ActNothingShort", "Nothing"), 1 => PSim("ActSleep", "Sleep"), 2 => PSim("ActHibernate", "Hibernate"),
            3 => PSim("ActShutDown", "Shut down"), 4 => PSim("ActScreenOffShort", "Screen off"), _ => "?",
        };

        private async Task PrWriteActionAsync(string what, int action, bool ac, string title)
        {
            try
            {
                await Task.Run(() => PowerAdvancedService.SetButtonAction(what, action, ac));
                if (what == "lid") { if (ac) _lidAc = action; else _lidDc = action; }
                else { if (ac) _btnAc = action; else _btnDc = action; }
                ToolActivityLog.Add("Power", $"{title} ({(ac ? "plugged in" : "battery")}): {ActionText(action)}", "info");
                ShowToastSuccess(string.Format(PSim("Saved", "Saved — {0}: {1}"), title, ActionText(action)));
            }
            catch (Exception ex) { AppDialog.Show(string.Format(LanguageService.S("Msg", "AdminRequiredFmt"), ex.Message), "SMD Win"); }
            RenderIdleCard();
        }

        // ════════════════════════════════════════════════════════════════════════════════════════
        //  What keeps the PC awake: three lists side by side
        // ════════════════════════════════════════════════════════════════════════════════════════

        private void RenderAwakeCard()
        {
            if (_prAwakeBody == null || _prAwakeTitle == null || _prAwakeBadge == null) return;
            try
            {
                _prAwakeBody.Children.Clear();
                var ignoredNames = new HashSet<string>((_pdOverrides ?? new()).Select(o => CleanDeviceName(o.Name)), StringComparer.OrdinalIgnoreCase);
                int bad = _pdBlockers?.Count(b => IsBadBlocker(b) && !ignoredNames.Contains(CleanDeviceName(b.Name))) ?? 0;
                bool timersOn = _pdWakeTimers is null or not 0;
                int timers = timersOn ? _pdTimers?.Count ?? 0 : 0;
                int armed = _pdArmed?.Count ?? 0;
                int issues = bad + timers;

                if (_pdBlockers == null && _pdTimers == null && _pdArmed == null)
                {
                    _prAwakeTitle.Text = PSim("AwakeTitle", "What keeps the PC awake");
                    _prAwakeBadge.Visibility = Visibility.Collapsed;
                    _prAwakeBody.Children.Add(PrText(LanguageService.S("Power", "SleepReading", "Reading what keeps the PC awake…"), "TextSecondaryBrush", Ui.FontS));
                    return;
                }
                _prAwakeTitle.Text = issues == 0 ? PSim("AwakeNone", "Nothing keeps the PC awake")
                                   : issues == 1 ? PSim("AwakeOne", "1 thing keeps the PC awake or wakes it")
                                   : string.Format(PSim("AwakeMany", "{0} things keep the PC awake or wake it"), issues);
                _prAwakeBadge.Visibility = issues > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (issues > 0)
                {
                    var c = (TryFindResource("StatusCheckBrush") as SolidColorBrush)?.Color ?? Colors.Orange;
                    _prAwakeBadge.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, c.R, c.G, c.B));
                    var n = PrText(issues.ToString(), "StatusCheckBrush", Ui.FontS, bold: true);
                    n.HorizontalAlignment = HAlign.Center;
                    _prAwakeBadge.Child = n;
                }
                // the moon icon of the header gives its place to the badge
                if (_prAwakeBadge.Parent is DockPanel head && head.Children.Count > 0 && head.Children[0] is Viewbox moon)
                    moon.Visibility = issues > 0 ? Visibility.Collapsed : Visibility.Visible;

                // three tabs and one list over the full width (the three narrow columns cut the names)
                var tabs = new (string Dot, string Caption, Action<StackPanel> Fill)[]
                {
                    (bad > 0 ? "StatusCheckBrush" : "StatusGoodBrush", string.Format(PSim("ColStop", "Stop sleep · {0}"), bad), FillBlockers),
                    (timers > 0 ? "StatusCheckBrush" : "StatusGoodBrush", string.Format(PSim("ColWake", "Wake the PC · {0}"), timers), FillTimers),
                    ("TextSecondaryBrush", string.Format(PSim("ColCanWake", "Can wake it · {0}"), armed), FillDevices),
                };
                // first time: open the tab that has something to fix
                if (_prAwakeTab < 0) _prAwakeTab = bad > 0 ? 0 : timers > 0 ? 1 : 0;
                var seg = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(3), BorderThickness = new Thickness(1), HorizontalAlignment = HAlign.Left, Margin = new Thickness(0, 0, 0, 8) };
                seg.SetResourceReference(Border.BackgroundProperty, "BgCardBrush");
                seg.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
                var segRow = new StackPanel { Orientation = Orientation.Horizontal };
                seg.Child = segRow;
                var list = new StackPanel();
                var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = _prBig ? 300 : 210 };
                var tabBorders = new List<Border>();
                void Show(int idx)
                {
                    _prAwakeTab = idx;
                    for (int k = 0; k < tabBorders.Count; k++)
                    {
                        if (k == idx) tabBorders[k].SetResourceReference(Border.BackgroundProperty, "CardSurfaceBrush");
                        else tabBorders[k].Background = System.Windows.Media.Brushes.Transparent;
                        if (tabBorders[k].Child is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock tt)
                            tt.SetResourceReference(TextBlock.ForegroundProperty, k == idx ? "TextPrimaryBrush" : "TextSecondaryBrush");
                    }
                    list.Children.Clear();
                    tabs[idx].Fill(list);
                    scroll.ScrollToTop();
                }
                for (int i = 0; i < tabs.Length; i++)
                {
                    int idx = i;
                    var sp = new StackPanel { Orientation = Orientation.Horizontal };
                    var dot = new StatusMark { Width = 12, Height = 12, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VAlign.Center };
                    dot.SetResourceReference(StatusMark.FillProperty, tabs[i].Dot);
                    sp.Children.Add(dot);
                    sp.Children.Add(PrText(tabs[i].Caption, "TextSecondaryBrush", Ui.FontS, bold: true));
                    var tb = new Border { Child = sp, CornerRadius = new CornerRadius(7), Padding = new Thickness(12, 5, 12, 5), Cursor = System.Windows.Input.Cursors.Hand, Background = System.Windows.Media.Brushes.Transparent };
                    tb.MouseLeftButtonUp += (_, _) => Show(idx);
                    tabBorders.Add(tb);
                    segRow.Children.Add(tb);
                }
                // b206: few entries → the three lists one under another, no tabs (the card was half empty and the rest hidden)
                int entries = Math.Min(12, _pdBlockers?.Count ?? 0) + (_pdTimers?.Count ?? 0) + Math.Max(armed, _pdProgrammable?.Count ?? 0);
                if (entries <= 8 && !_prShort)
                {
                    foreach (var (dotKey, caption, fill) in tabs)
                    {
                        var hd = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, list.Children.Count == 0 ? 0 : 8, 0, 6) };
                        var dot = new StatusMark { Width = 12, Height = 12, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VAlign.Center };
                        dot.SetResourceReference(StatusMark.FillProperty, dotKey);
                        hd.Children.Add(dot);
                        hd.Children.Add(PrText(caption, "TextSecondaryBrush", Ui.FontS, bold: true));
                        list.Children.Add(hd);
                        fill(list);
                    }
                    scroll.MaxHeight = _prBig ? 380 : 300;
                    _prAwakeBody.Children.Add(scroll);
                }
                else
                {
                    _prAwakeBody.Children.Add(seg);
                    _prAwakeBody.Children.Add(scroll);
                    Show(Math.Clamp(_prAwakeTab, 0, tabs.Length - 1));
                }

                if (_pdLastWake != null)
                {
                    var t = new TextBlock { FontSize = Ui.FontS, Margin = new Thickness(0, 8, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = $"{_pdLastWake.When:dd.MM.yyyy HH:mm} · {_pdLastWake.Source}" };
                    t.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    t.Inlines.Add(new Run(string.Format(PSim("LastWake", "Last wake-up: {0} · "), Ago(_pdLastWake.When))));
                    var src = new Run(ShortWakeSource(_pdLastWake.Source)) { FontWeight = FontWeights.SemiBold };
                    src.SetResourceReference(TextElement.ForegroundProperty, "TextPrimaryBrush");
                    t.Inlines.Add(src);
                    _prAwakeBody.Children.Add(t);
                }
                else AppLogger.Debug("Power: no last wake-up event (Power-Troubleshooter 1) to show");
            }
            catch (Exception ex) { AppLogger.Debug($"RenderAwakeCard: {ex.Message}"); }
        }

        // ════════════════════════════════════════════════════════════════════════════════════════
        //  Recent starts and stops (large screens) and the hours a day the PC is on
        // ════════════════════════════════════════════════════════════════════════════════════════

        private async Task ReadPowerEventsAsync()
        {
            if ((DateTime.Now - _prEventsRead).TotalMinutes < 5 && _prEvents != null) return;
            _prEventsRead = DateTime.Now;
            try
            {
                var ev = await Task.Run(() => PowerEventsService.Read(14));
                _prEvents = ev;
                _prHoursPerDay = PowerEventsService.HoursOnPerDay(ev);
                RenderEventsCard();
                QueuePowerFit();
                RenderPowerUse();
            }
            catch (Exception ex) { AppLogger.Debug($"ReadPowerEventsAsync: {ex.Message}"); }
        }

        private void RenderEventsCard()
        {
            RenderEventsLine();
            if (_prEventsBody == null) return;
            _prEventsBody.Children.Clear();
            if (_prEvents == null) { _prEventsBody.Children.Add(PrText(PSim("EventsReading", "Reading the Windows log…"), "TextSecondaryBrush")); return; }
            if (_prEvents.Count == 0) { _prEventsBody.Children.Add(PrText(PSim("EventsNone", "No starts or stops in the Windows log for the last two weeks."), "TextSecondaryBrush", wrap: true)); return; }
            foreach (var e in _prEvents.Take(Math.Max(EventRowsMin, _prEventRows)))   // the page fits without scrolling; more when the card is taller (b206)
            {
                var (icon, text, warn) = EventText(e);
                var g = new DockPanel { LastChildFill = true };
                var when = PrText(WhenText(e.When), "TextSecondaryBrush", Ui.FontXS);
                when.Margin = new Thickness(10, 0, 0, 0);
                DockPanel.SetDock(when, Dock.Right);
                g.Children.Add(when);
                var ic = FluentIcons.Box(icon, 14, warn ? "StatusCheckBrush" : "TextSecondaryBrush");
                ic.Margin = new Thickness(0, 0, 8, 0);
                DockPanel.SetDock(ic, Dock.Left);
                g.Children.Add(ic);
                var t = PrText(text, "TextPrimaryBrush", Ui.FontS);
                t.ToolTip = $"{e.When:dd.MM.yyyy HH:mm:ss}";
                g.Children.Add(t);
                var row = PrSurface(g, new Thickness(10, 5, 10, 5));
                row.Margin = new Thickness(0, 0, 0, 5);
                if (warn) row.SetResourceReference(Border.BorderBrushProperty, "StatusCheckBrush");
                _prEventsBody.Children.Add(row);
            }
        }

        private static (string Icon, string Text, bool Warn) EventText(PowerEventsService.PowerEvent e) => e.Kind switch
            {
                PowerEventsService.Kind.Start => ("play", PSim("EvStart", "Started (full start)"), false),
                PowerEventsService.Kind.FastStart => ("play", PSim("EvFastStart", "Started (Fast Startup)"), false),
                PowerEventsService.Kind.Resume => ("play", PSim("EvResume", "Started from hibernate"), false),
                PowerEventsService.Kind.ShutDown => ("power", PSim("EvShutDown", "Shut down"), false),
                PowerEventsService.Kind.Unexpected => ("warning", PSim("EvUnexpected", "Unexpected shut-down — power loss or freeze"), true),
                PowerEventsService.Kind.Sleep => ("weather_moon", e.Detail == "hibernate" ? PSim("EvHibernate", "Hibernated") : PSim("EvSleep", "Went to sleep"), false),
                _ => ("weather_moon", e.Detail.Length > 0 ? string.Format(PSim("EvWakeBy", "Woke from sleep — {0}"), ShortWakeSource(e.Detail)) : PSim("EvWake", "Woke from sleep"), false),
            };

        /// <summary>The last events on one line (Battery tab): there the battery is the subject, a list was too much.</summary>
        private void RenderEventsLine()
        {
            if (_prEventsLine == null) return;
            _prEventsLine.Children.Clear();
            void Add(string text, string? when, string brush, bool bold)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 28, 4) };
                sp.Children.Add(PrText(text, brush, Ui.FontS, bold: bold));
                if (when != null) { var w = PrText(when, brush == "TextPrimaryBrush" ? "TextSecondaryBrush" : brush, Ui.FontS); w.Margin = new Thickness(8, 0, 0, 0); sp.Children.Add(w); }
                _prEventsLine!.Children.Add(sp);
            }
            Add(PSim("EventsTitle", "Recent starts and stops"), null, "TextPrimaryBrush", true);
            if (_prEvents == null) { Add(PSim("EventsReading", "Reading the Windows log…"), null, "TextSecondaryBrush", false); return; }
            if (_prEvents.Count == 0) { Add(PSim("EventsNone", "No starts or stops in the Windows log for the last two weeks."), null, "TextSecondaryBrush", false); return; }
            foreach (var e in _prEvents.Take(_prBig ? 5 : 3))
            {
                var (_, text, warn) = EventText(e);
                Add(text.Split(" — ")[0], WhenText(e.When), warn ? "StatusCheckBrush" : "TextPrimaryBrush", warn);
            }
        }

        private static string WhenText(DateTime when)
        {
            var d = when.Date;
            if (d == DateTime.Today) return string.Format(PSim("WhenToday", "today {0:HH:mm}"), when);
            if (d == DateTime.Today.AddDays(-1)) return string.Format(PSim("WhenYesterday", "yesterday {0:HH:mm}"), when);
            return when.ToString("dd.MM HH:mm");
        }

        // ════════════════════════════════════════════════════════════════════════════════════════
        //  Power use now
        // ════════════════════════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Every few seconds while the page is open: on battery the battery's own reading is the whole laptop (measured); on
        /// the charger or on a PC the processor and graphics card are measured and the rest of the PC is estimated.
        /// </summary>
        private void PowerUseTick()
        {
            try
            {
                if (FindName("PanelBattery") is not FrameworkElement page || !page.IsVisible) return;
                var bi = _lastBatteryInfo;
                double? cpu = _lastTempSnap?.CpuPowerW is float c && c > 0.3f ? (double?)c : null;
                double? gpu = _lastTempSnap?.GpuPowerW is float g && g > 0.3f ? (double?)g : null;
                bool laptop = _psLaptop;
                if (bi is { Present: true })
                {
                    if (bi.IsAC) _prPctHist.Clear();
                    else
                    {
                        if (_prPctHist.Count == 0 || _prPctHist[^1].Pct != bi.ChargePercent) _prPctHist.Add((DateTime.Now, bi.ChargePercent));
                        _prPctHist.RemoveAll(p => p.T < DateTime.Now.AddMinutes(-20));
                    }
                }
                double? total;
                if (laptop && bi is { Present: true, IsCharging: false, IsAC: false } && bi.DischargePowerW > 0.2)
                {
                    total = bi.DischargePowerW;
                    _prUseMeasured = true;
                    _prRestW = null;
                }
                else if (laptop && bi is { Present: true, IsAC: false } && PowerFromChargeDrop(bi) is double wd)
                {
                    // the battery reports no power: worked out from the charge drop (still the whole laptop)
                    total = wd;
                    _prUseMeasured = true;
                    _prRestW = null;
                }
                else if (cpu.HasValue || gpu.HasValue)
                {
                    // the rest: board, memory, disks, fans, screen (laptop) — a typical figure, written as an estimate
                    double rest = laptop ? 9 : 28;
                    total = (cpu ?? 0) + (gpu ?? 0) + rest;
                    _prUseMeasured = false;
                    _prRestW = rest;
                }
                else total = null;
                (_prCpuW, _prGpuW, _prTotalW) = (cpu, gpu, total);
                // three ticks without a reading: the card is taken off the page; it comes back with the first reading
                _prUseMisses = total.HasValue ? 0 : _prUseMisses + 1;
                bool noUse = _prUseMisses >= 3 || (_prNoUse && !total.HasValue);
                if (noUse != _prNoUse) { _prNoUse = noUse; LayoutPowerCards(force: true); }
                if (total.HasValue)
                {
                    _prUseHist.Add((DateTime.Now, total.Value));
                    _prUseHist.RemoveAll(p => p.T < DateTime.Now.AddMinutes(-30));   // S173: 30 min, 10 min was a flat line
                    _prUseSum += total.Value;
                    _prUseCount++;
                }
                RenderPowerUse();
                if (laptop && _prTab == "bat" && bi is { Present: true }) RenderBatteryChartOnly();
            }
            catch (Exception ex) { AppLogger.Debug($"PowerUseTick: {ex.Message}"); }
        }

        private void RenderPowerUse()
        {
            try
            {
                double? avg = _prUseCount > 0 ? _prUseSum / _prUseCount : null;
                double hpd = _prHoursPerDay ?? 8;
                double price = SettingsService.Current.ElectricityPricePerKwh;
                string cur = PSim("Currency", "lei");
                if (_prUsePcLine != null)
                    _prUsePcLine.Text = _prTotalW.HasValue
                        ? string.Format(PSim("UseLine", "Using now about {0:F0} W — processor + graphics measured, the rest estimated"), _prTotalW.Value)
                        : "";
                if (_prUseBody == null) return;
                _prUseBody.Children.Clear();
                if (!_prTotalW.HasValue)
                {
                    _prUseBody.Children.Add(PrText(PSim("UseNone", "The power use cannot be read on this PC right now (no sensor reading)."), "TextSecondaryBrush", Ui.FontS, wrap: true));
                    return;
                }
                var top = new StackPanel { Orientation = Orientation.Horizontal };
                var big = PrText($"{_prTotalW.Value:F0}", "TextPrimaryBrush", 34, bold: true);
                if (TryFindResource("NumFont") is System.Windows.Media.FontFamily nf) big.FontFamily = nf;
                top.Children.Add(big);
                var unit = PrText(" W", "TextSecondaryBrush", Ui.FontL);
                unit.VerticalAlignment = VAlign.Bottom; unit.Margin = new Thickness(2, 0, 10, 7);
                top.Children.Add(unit);
                var note = PrText(_prUseMeasured ? PSim("UseMeasuredBat", "measured by the battery: the whole laptop")
                                                 : PSim("UseEstimated", "≈ total: processor and graphics measured, the rest estimated"), "TextSecondaryBrush", Ui.FontXS, wrap: true);
                note.VerticalAlignment = VAlign.Bottom; note.Margin = new Thickness(0, 0, 0, 8); note.MaxWidth = 210;
                top.Children.Add(note);
                DockPanel.SetDock(top, Dock.Top);
                _prUseBody.Children.Add(top);
                var bars = new StackPanel();

                void Bar(string label, double w, string key)
                {
                    var g = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
                    g.Children.Add(PrText(label, "TextSecondaryBrush", Ui.FontXS));
                    var track = new Grid { Height = 5, VerticalAlignment = VAlign.Center, Margin = new Thickness(6, 0, 8, 0) };
                    double f = Math.Clamp(w / Math.Max(1, _prTotalW!.Value), 0, 1);
                    track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(f, GridUnitType.Star) });
                    track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - f, GridUnitType.Star) });
                    var bg = new Border { CornerRadius = new CornerRadius(3) };
                    bg.SetResourceReference(Border.BackgroundProperty, "GaugeTrackBrush");
                    Grid.SetColumnSpan(bg, 2);
                    track.Children.Add(bg);
                    var fg = new Border { CornerRadius = new CornerRadius(3) };
                    fg.SetResourceReference(Border.BackgroundProperty, key);
                    track.Children.Add(fg);
                    Grid.SetColumn(track, 1);
                    g.Children.Add(track);
                    var v = PrText($"{w:F0} W", "TextPrimaryBrush", Ui.FontXS, bold: true);
                    v.HorizontalAlignment = HAlign.Right;
                    Grid.SetColumn(v, 2);
                    g.Children.Add(v);
                    bars.Children.Add(g);
                }
                if (_prUseMeasured) Bar(PSim("UseWholeLaptop", "Whole laptop"), _prTotalW.Value, "DataBrush");
                else
                {
                    if (_prCpuW.HasValue) Bar(PSim("UseCpu", "Processor"), _prCpuW.Value, "DataBrush");
                    if (_prGpuW.HasValue) Bar(PSim("UseGpu", "Graphics card"), _prGpuW.Value, "StatusCheckBrush");
                    if (_prRestW.HasValue) Bar(_psLaptop ? PSim("UseRestLaptop", "Rest of the laptop (est.)") : PSim("UseRest", "Rest of the PC (est.)"), _prRestW.Value, "TextSecondaryBrush");
                }

                if (avg.HasValue)
                {
                    double kwh = avg.Value * hpd * 30 / 1000.0;
                    // small amounts keep a decimal (12 W × 1 h a day is 0.4 kWh, not 0)
                    static string Num(double x) => x < 10 ? x.ToString("0.0") : x.ToString("F0");
                    var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = true };
                    var right = new TextBlock { FontSize = Ui.FontXS, VerticalAlignment = VAlign.Center };
                    right.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    right.Inlines.Add(new Run("≈ "));
                    right.Inlines.Add(new Run($"{Num(kwh)} kWh ≈ {Num(kwh * price)} {cur}") { FontWeight = FontWeights.SemiBold });
                    right.Inlines.Add(new Run(PSim("PerMonth", "/month")));
                    right.ToolTip = string.Format(PSim("CostTip", "{0:F0} W on average × {1:F1} h a day × 30 days, at {2:F2} {3}/kWh"), avg.Value, hpd, price, cur);
                    DockPanel.SetDock(right, Dock.Right);
                    foot.Children.Add(right);
                    var left = new TextBlock { FontSize = Ui.FontXS, VerticalAlignment = VAlign.Center, TextWrapping = TextWrapping.Wrap };   // S141: wraps instead of "23.1 h/…"
                    left.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    left.Inlines.Add(new Run(PSim("AvgWhileOn", "Average while on: ")));
                    left.Inlines.Add(new Run($"{avg.Value:F0} W · {hpd:0.#} h") { FontWeight = FontWeights.SemiBold });
                    left.Inlines.Add(new Run(_prHoursPerDay.HasValue ? PSim("PerDay", "/day") : PSim("PerDayAssumed", "/day (assumed)")));
                    foot.Children.Add(left);
                    DockPanel.SetDock(foot, Dock.Bottom);
                    _prUseBody.Children.Add(foot);
                }
                DockPanel.SetDock(bars, Dock.Bottom);
                _prUseBody.Children.Add(bars);
                // the chart takes the height that is left in the card
                var spark = PrSparkline(_prUseHist.Select(p => p.W).ToList(), 0, "DataBrush", _prUseHist.Select(p => p.T).ToList());
                if (spark is FrameworkElement sf) { sf.VerticalAlignment = VAlign.Stretch; sf.Margin = new Thickness(0, 10, 0, 4); }   // S173: fills the card
                _prUseBody.Children.Add(spark);
            }
            catch (Exception ex) { AppLogger.Debug($"RenderPowerUse: {ex.Message}"); }
        }

        /// <summary>A small line chart with a fading fill (the last values, oldest first); <paramref name="fixedHeight"/> 0 = it
        /// takes the height its parent gives it.</summary>
        private FrameworkElement PrSparkline(List<double> values, double fixedHeight, string brushKey, List<DateTime>? times = null)
        {
            // one reading so far: a flat line at that value instead of an empty card with "Collecting data…"
            if (values.Count == 1) values = new List<double> { values[0], values[0] };
            var canvas = new Canvas { ClipToBounds = true, Margin = new Thickness(0, 8, 0, 6), Background = System.Windows.Media.Brushes.Transparent, MinHeight = 46 };
            if (fixedHeight > 0) canvas.Height = fixedHeight;
            void Draw()
            {
                canvas.Children.Clear();
                double w = canvas.ActualWidth, height = canvas.ActualHeight;
                if (w <= 0 || height <= 0 || values.Count < 2) return;
                // S171: the scale around the values (a steady 10 W from 0 to 11.5 W filled the whole card — a big block);
                // the scale is written at the right
                double vMin = values.Min(), vMax = values.Max(), pad = Math.Max(2, (vMax - vMin) * 0.6);
                double min = Math.Max(0, Math.Floor((vMin - pad) / 5) * 5), max = Math.Max(min + 5, Math.Ceiling((vMax + pad) / 5) * 5);
                var pts = new PointCollection();
                for (int i = 0; i < values.Count; i++)
                    pts.Add(new WpfPoint(i * w / (values.Count - 1), height - (values[i] - min) / (max - min) * (height - 2) - 1));
                var line = new Polyline { Points = pts, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
                line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, brushKey);
                var fillPts = new PointCollection(pts) { new WpfPoint(w, height), new WpfPoint(0, height) };
                // S141: a fill that fades downwards, like the RAM and Dashboard charts (a flat 18 % block looked heavy in Light)
                var fill = new Polygon { Points = fillPts };
                if (TryFindResource(brushKey) is SolidColorBrush fb)
                {
                    var c0 = fb.Color;
                    fill.Fill = new LinearGradientBrush(System.Windows.Media.Color.FromArgb(70, c0.R, c0.G, c0.B),
                                                        System.Windows.Media.Color.FromArgb(0, c0.R, c0.G, c0.B), 90);
                }
                else { fill.Opacity = 0.18; fill.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, brushKey); }
                if (MiniLineChart.Bars && TryFindResource(brushKey) is System.Windows.Media.Brush bb)
                {
                    // Settings › Bar charts (19.12): thin bars on a fixed 10-minute window, one per 10 seconds — the chart fills from
                    // the right as the readings come (three wide blocks after a minute looked wrong). The scale stays at the right,
                    // outside the bars.
                    const int Slots = 60; const double SlotSec = 10;
                    double plotW = Math.Max(10, w - 34);
                    double slotW = plotW / Slots, bw = Math.Max(2, slotW * 0.6);
                    var brush = MiniLineChart.BarBrush(bb);
                    var peak = new double[Slots];
                    for (int k = 0; k < Slots; k++) peak[k] = double.NaN;
                    var now = DateTime.Now;
                    for (int i = 0; i < values.Count; i++)
                    {
                        // without times, each value is taken as one 10-second step back from the newest
                        double ago = times != null && i < times.Count ? (now - times[i]).TotalSeconds : (values.Count - 1 - i) * SlotSec;
                        int k = Slots - 1 - (int)Math.Floor(ago / SlotSec);
                        if (k < 0 || k >= Slots) continue;
                        peak[k] = double.IsNaN(peak[k]) ? values[i] : Math.Max(peak[k], values[i]);
                    }
                    for (int k = 0; k < Slots; k++)
                    {
                        if (double.IsNaN(peak[k])) continue;
                        double y = height - (peak[k] - min) / (max - min) * (height - 2) - 1;
                        var rect = new System.Windows.Shapes.Rectangle { Width = bw, Height = Math.Max(1, height - y), RadiusX = Math.Min(1.5, bw / 2), RadiusY = Math.Min(1.5, bw / 2), Fill = brush };
                        Canvas.SetLeft(rect, k * slotW + (slotW - bw) / 2); Canvas.SetTop(rect, y);
                        canvas.Children.Add(rect);
                    }
                }
                else
                {
                    canvas.Children.Add(fill);
                    canvas.Children.Add(line);
                }
                foreach (var (val, y) in new[] { (max, 0.0), (min, height - 12) })
                {
                    var lb = new TextBlock { Text = $"{val:0} W", FontSize = Ui.FontXS - 1, Opacity = 0.75 };
                    lb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    Canvas.SetRight(lb, 0); Canvas.SetTop(lb, y);
                    canvas.Children.Add(lb);
                    var gl = new System.Windows.Shapes.Line { X1 = 0, X2 = w, Y1 = y == 0 ? 0.5 : height - 0.5, Y2 = y == 0 ? 0.5 : height - 0.5, StrokeThickness = 1, Opacity = 0.35 };
                    gl.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "CardFootLineBrush");
                    canvas.Children.Add(gl);
                }
            }
            canvas.SizeChanged += (_, _) => Draw();
            canvas.Loaded += (_, _) => Draw();
            if (values.Count < 2)
                return new Grid { Children = { canvas, new TextBlock { Text = PSim("Collecting", "Collecting data…"), FontSize = Ui.FontXS, VerticalAlignment = VAlign.Center, HorizontalAlignment = HAlign.Center, Opacity = 0.7 } } };
            return canvas;
        }

        // ════════════════════════════════════════════════════════════════════════════════════════
        //  Battery tab
        // ════════════════════════════════════════════════════════════════════════════════════════

        private LevelRing? _prChargeRing;
        private TextBlock? _prChargeState;
        private StackPanel? _prBatChartHost;

        private void RenderBattery(SMDWin.Models.BatteryInfo info)
        {
            if (!_prInit || _prBatBody == null || _prHealthBody == null) return;
            try
            {
                RenderBatteryCard(info);
                RenderHealthCard(info);
                UpdatePowerTabs();
            }
            catch (Exception ex) { AppLogger.Debug($"RenderBattery: {ex.Message}"); }
        }

        private void RenderBatteryCard(SMDWin.Models.BatteryInfo info)
        {
            _prBatBody!.Children.Clear();
            // the battery name next to the title
            if (_prBatCard?.Child is Grid root && root.Children[0] is DockPanel head)
            {
                var old = head.Children.OfType<TextBlock>().FirstOrDefault(t => (t.Tag as string) == "name");
                if (old != null) head.Children.Remove(old);
                // generic names say nothing ("Primary", "Battery", "Default")
                string bn = info.Name?.Trim() ?? "";
                if (bn.Length > 0 && bn.ToLowerInvariant() is not ("primary" or "battery" or "default" or "internal battery" or "system battery"))
                {
                    var n = PrText(bn, "TextSecondaryBrush", Ui.FontXS);
                    n.Tag = "name"; n.Margin = new Thickness(10, 0, 0, 0);
                    DockPanel.SetDock(n, Dock.Right);
                    head.Children.Insert(head.Children.Count - 1, n);
                    n.HorizontalAlignment = HAlign.Left;
                }
            }

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // the charge ring; what the battery does now is written large next to it
            _prChargeRing ??= new LevelRing();
            Detach(_prChargeRing);
            _prChargeRing.Width = _prChargeRing.Height = _prBig ? 122 : 96;
            _prChargeRing.Margin = new Thickness(0, 0, 22, 0);
            _prChargeRing.VerticalAlignment = VAlign.Center;
            bool notCharging = info.ReadIssue is "dead" or "nocharge" or "stuck";
            string zone = BatteryLevel.ZoneOf(info.ChargePercent) switch { BatteryZone.Crit => "StatusProblemBrush", BatteryZone.Warn => "StatusCheckBrush", _ => "StatusGoodBrush" };
            _prChargeRing.Show(info.ChargePercent, zone);
            g.Children.Add(_prChargeRing);

            var right = new StackPanel { VerticalAlignment = VAlign.Center };
            _prChargeState = PrText(info.IsCharging ? PSim("StateCharging", "Charging")
                                    : info.IsFull ? PSim("StateFull", "Full")
                                    : info.IsAC ? PSim("StatePlugged", "Plugged in, not charging")
                                    : PSim("StateOnBattery", "On battery"),
                                    notCharging ? "StatusCheckBrush" : info.IsCharging || info.IsFull ? "StatusGoodBrush" : "TextPrimaryBrush", _prBig ? 21 : 18, bold: true, wrap: true);
            right.Children.Add(_prChargeState);
            if (FindName("BatVerdictBox") is FrameworkElement verdict)
            {
                Detach(verdict);
                verdict.Margin = new Thickness(0, 3, 0, 0);
                right.Children.Add(verdict);
            }

            // the figures: only the ones the battery really gives
            var tiles = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            void Tile(string label, string value, string sub)
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                var sp = new StackPanel { Margin = new Thickness(0, 0, 30, 2) };
                if (sub.Length > 0) { sp.ToolTip = sub; sp.Background = System.Windows.Media.Brushes.Transparent; }
                sp.Children.Add(PrText(label, "TextSecondaryBrush", Ui.FontS));
                var v = PrText(value, "TextPrimaryBrush", Ui.FontXL, bold: true);
                if (TryFindResource("NumFont") is System.Windows.Media.FontFamily nf) v.FontFamily = nf;
                sp.Children.Add(v);
                tiles.Children.Add(sp);
            }
            string Legacy(string name) => FindName(name) is TextBlock t ? t.Text.Trim() : "";
            if (info.IsCharging && info.ChargePowerW > 0) Tile(PSim("TChargingAt", "Charging at"), $"{info.ChargePowerW:F0} W", PSim("TFromCharger", "from the charger"));
            else if (!info.IsAC && info.DischargePowerW > 0) Tile(PSim("TUsingNow", "Using now"), $"{info.DischargePowerW:F1} W", PSim("TWholeLaptop", "the whole laptop"));
            else if (!info.IsAC && PowerFromChargeDrop(info) is double wd)
                Tile(PSim("TUsingNow", "Using now"), $"≈ {wd:F1} W", PSim("TFromDrop", "from the charge drop"));
            else if (!info.IsAC)
                Tile(PSim("TUsingNow", "Using now"), "…", PSim("TWaitDrop", "the battery reports no power; worked out in a few minutes"));
            if (info.IsCharging) Tile(PSim("TTimeToFull", "Time to full"), Legacy("TxtBatTimeToFull"), PSim("TAtThisRate", "at this rate"));
            else if (!info.IsAC)
            {
                // the battery's estimate, else Windows' own, else the older page's text
                string timeLeft = info.EstimatedRuntime is > 0 and < 999 ? FmtHours(info.EstimatedRuntime / 60.0)
                                : PowerAdvancedService.GetBatteryLifeSeconds() is int sec ? FmtHours(sec / 3600.0)
                                : Legacy("TxtBatRuntime");
                Tile(PSim("TTimeLeft", "Time left"), timeLeft.Length > 0 ? timeLeft : "…", PSim("TAtThisRate", "at this rate"));
            }
            if (info.CycleCount > 0) Tile(PSim("TCycles", "Charge cycles"), info.CycleCount.ToString(), PSim("TCyclesSub", "usually 500–1000"));
            if (info.VoltageV > 0) Tile(PSim("TVoltage", "Voltage"), $"{info.VoltageV:F1} V", info.Chemistry ?? "");
            if (tiles.Children.Count > 0) right.Children.Add(tiles);
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
            _prBatBody.Children.Add(g);

            // the battery's power over the last half hour, only where the power-use card next to it has nothing to show
            _prBatChartHost = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Visibility = _prBig && _prNoUse ? Visibility.Visible : Visibility.Collapsed };
            _prBatBody.Children.Add(_prBatChartHost);
            RenderBatteryChartOnly();
        }

        private void RenderBatteryChartOnly()
        {
            if (_prBatChartHost == null || !_prBig || !_prNoUse) return;
            _prBatChartHost.Children.Clear();
            var head = new DockPanel { LastChildFill = true };
            if (_batDrawHist.Count >= 2)
            {
                var stats = PrText(string.Format(PSim("DrawStats", "min {0:F0} W · avg {1:F0} W · max {2:F0} W"),
                    _batDrawHist.Min(p => p.W), _batDrawHist.Average(p => p.W), _batDrawHist.Max(p => p.W)), "TextSecondaryBrush", Ui.FontXS);
                DockPanel.SetDock(stats, Dock.Right);
                head.Children.Add(stats);
            }
            head.Children.Add(PrText(_lastBatteryInfo?.IsCharging == true ? PSim("DrawTitleCharge", "Charging power · last 30 min") : PSim("DrawTitle", "Power draw · last 30 min"), "TextPrimaryBrush", Ui.FontS, bold: true));
            _prBatChartHost.Children.Add(head);
            _prBatChartHost.Children.Add(PrSparkline(_batDrawHist.Select(p => p.W).ToList(), 54, "DataBrush", _batDrawHist.Select(p => p.T).ToList()));
        }

        private DateTime _prHealthGrowUntil;
        private bool _prHealthGrow;
        private Border? _prHealthFill;

        /// <summary>The bar fills up to its value once, when the page is opened. The card is written again at every reading: one that comes while the bar
        /// still fills goes on from where it is, a later one shows it full.</summary>
        private void GrowHealthBar(Border fill)
        {
            double from = _prHealthFill?.ActualWidth ?? 0;
            _prHealthFill = fill;
            const int fullMs = 750;
            if (!SMDWin.Services.SettingsService.Current.EnableAnimations) return;
            if (_prHealthGrow) { _prHealthGrow = false; from = 0; _prHealthGrowUntil = DateTime.UtcNow.AddMilliseconds(fullMs + 250); }
            double left = (_prHealthGrowUntil - DateTime.UtcNow).TotalMilliseconds;
            if (left < 50) return;
            fill.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            fill.Width = from;
            RoutedEventHandler? start = null;
            start = (_, _) =>
            {
                fill.Loaded -= start;
                double to = fill.Parent is Grid g && g.ColumnDefinitions.Count > 0 ? g.ColumnDefinitions[0].ActualWidth : 0;
                void Done() { fill.BeginAnimation(FrameworkElement.WidthProperty, null); fill.Width = double.NaN; fill.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch; }
                if (to <= from) { Done(); return; }
                var a = new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(Math.Min(left, fullMs)))
                { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
                a.Completed += (_, _) => Done();   // from now on the width follows the window again
                // one gleam over the bar, just before it is full (Paul, 28.12: variant B, quick)
                const double gleamWidth = 70;
                var light = new System.Windows.Media.LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0), EndPoint = new System.Windows.Point(1, 0) };
                light.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 0));
                light.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(170, 255, 255, 255), 0.5));
                light.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 1));
                var move = new System.Windows.Media.TranslateTransform(-gleamWidth, 0);
                var gleam = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
                gleam.Children.Add(new System.Windows.Shapes.Rectangle { Width = gleamWidth, Height = 6, Fill = light, RenderTransform = move });
                fill.Child = gleam;
                var pass = new System.Windows.Media.Animation.DoubleAnimation(-gleamWidth, to, TimeSpan.FromMilliseconds(420))
                { BeginTime = TimeSpan.FromMilliseconds(Math.Max(0, Math.Min(left, fullMs) - 250)) };
                pass.Completed += (_, _) => fill.Child = null;
                move.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, pass);
                fill.BeginAnimation(FrameworkElement.WidthProperty, a);
            };
            fill.Loaded += start;
        }

        private void RenderHealthCard(SMDWin.Models.BatteryInfo info)
        {
            _prHealthBody!.Children.Clear();
            int? health = info.HealthPercent; bool suspect = info.ReadIssue is "dead" or "nocharge", stuck = info.ReadIssue == "stuck";
            string key = health is int hh ? StatusRules.BatteryBrush(hh) : "TextSecondaryBrush";
            if (_prHealthChip != null)
            {
                _prHealthChip.Child = suspect || stuck ? DiagChip(PT("Suspect"), "StatusCheckBrush") : health is null ? null
                    : DiagChip(health >= StatusRules.BatteryGoodPct ? PSim("HealthGood", "Good")
                             : health >= StatusRules.BatteryWornPct ? PT("Normal wear")
                             : health >= StatusRules.BatteryReplacePct ? PSim("HealthWorn", "Worn") : PSim("HealthReplace", "Replace soon"), key);
            }
            // one bar: a new battery is full, a worn one ends where its capacity ends, in the colour of its state
            double fullWh = info.FullCapacityMWh / 1000.0, designWh = info.DesignCapacityMWh / 1000.0;
            var value = PrText(health is int hv ? $"{hv} %" : PT("Cannot be measured now"), "TextPrimaryBrush", health is int ? (_prBig ? 26 : 22) : Ui.FontL, bold: true, wrap: true);
            if (health is int && TryFindResource("NumFont") is System.Windows.Media.FontFamily numFont) value.FontFamily = numFont;
            _prHealthBody.Children.Add(value);
            var bar = new Grid { Height = 6, Margin = new Thickness(0, 8, 0, 10) };
            if (health is int hp)
            {
                double f = hp / 100.0;
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(f, GridUnitType.Star) });
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - f, GridUnitType.Star) });
                var bg = new Border { CornerRadius = new CornerRadius(3) }; bg.SetResourceReference(Border.BackgroundProperty, "GaugeTrackBrush"); Grid.SetColumnSpan(bg, 2); bar.Children.Add(bg);
                var fg = new Border { CornerRadius = new CornerRadius(3) }; fg.SetResourceReference(Border.BackgroundProperty, StatusRules.BatteryBarBrush(hp)); bar.Children.Add(fg);
                GrowHealthBar(fg);
            }
            else
            {
                var empty = new System.Windows.Shapes.Rectangle { RadiusX = 3, RadiusY = 3, StrokeThickness = 1, StrokeDashArray = new System.Windows.Media.DoubleCollection { 4, 3 } };
                empty.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TextSecondaryBrush");
                bar.Children.Add(empty);
            }
            _prHealthBody.Children.Add(bar);
            string line = stuck ? PT("Power goes in, but the percentage hardly goes up. The figure above is only what the battery reports — check it again after an hour on the charger.")
                : suspect ? PT("The battery takes no charge, so the capacity it reports does not show its health.")
                : health is int && fullWh > 0 && designWh > 0 ? PT("Holds {0} Wh of the {1} Wh it held when new", fullWh.ToString("F1"), designWh.ToString("F1"))
                : health is int ? ""
                : designWh <= 0 && fullWh > 0 ? PSim("NoDesign", "The battery does not report its capacity when new, so its wear cannot be worked out.")
                : PSim("NoWear", "The battery does not report its capacity, so its health cannot be worked out.");
            if (line.Length > 0) _prHealthBody.Children.Add(PrText(line, "TextSecondaryBrush", Ui.FontS, wrap: true));

            if (info.Parts.Count > 1)
                for (int i = 0; i < info.Parts.Count; i++)
                {
                    var p = info.Parts[i];
                    string text = PT("Battery {0}", i + 1) + (p.Name.Length > 0 ? $" ({p.Name})" : "") + ": " + (p.Health is int h ? $"{h} %" : "—")
                                + (p.FullMWh > 0 && p.DesignMWh > 0 ? " · " + PT("{0} of {1} Wh", (p.FullMWh / 1000.0).ToString("F1"), (p.DesignMWh / 1000.0).ToString("F1")) : "")
                                + (p.Cycles > 0 ? " · " + PT("{0} cycles", p.Cycles) : "");
                    var row = PrText(text, p.Health is int ph ? StatusRules.BatteryBrush(ph) : "TextSecondaryBrush", Ui.FontS, bold: true, wrap: true);
                    row.Margin = new Thickness(0, i == 0 ? 6 : 2, 0, 0);
                    _prHealthBody.Children.Add(row);
                }

            // the details, side by side
            var rows = new List<(string K, string V)>
            {
                (PSim("TCycles", "Charge cycles"), info.CycleCount > 0 ? info.CycleCount.ToString() : ""),
                (PSim("DMaker", "Maker"), info.Manufacturer?.Trim() ?? ""),
                (PSim("DMade", "Made"), info.ManufactureDate?.Trim() ?? ""),
                (PSim("DChemistry", "Chemistry"), info.Chemistry?.Trim() ?? ""),
                (PSim("DSerial", "Serial"), info.SerialNumber?.Trim() ?? ""),
            };
            var details = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var (k, v) in rows.Where(r => r.V.Length > 0))
            {
                var d = new StackPanel { Margin = new Thickness(0, 0, 26, 4) };
                d.Children.Add(PrText(k, "TextSecondaryBrush", Ui.FontS));
                d.Children.Add(PrText(v, "TextPrimaryBrush", Ui.FontS, bold: true));
                details.Children.Add(d);
            }
            if (details.Children.Count > 0) _prHealthBody.Children.Add(details);
        }

        private void RenderSaverCard()
        {
            if (_prSaverBody == null) return;
            _prSync = true;
            try
            {
                _prSaverBody.Children.Clear();
                bool? on = PowerAdvancedService.IsBatterySaverOn();
                if (_prSaverChip != null) _prSaverChip.Child = on is null ? null : DiagChip(on.Value ? PSim("SaverOnNow", "On now") : PSim("SaverOffNow", "Off now"), on.Value ? "StatusGoodBrush" : "TextSecondaryBrush");
                if (_bsThreshold is not int thr)
                {
                    _prSaverBody.Children.Add(PrText(PSim("SaverUnread", "The battery saver setting could not be read on this laptop."), "TextSecondaryBrush", Ui.FontS, wrap: true));
                    return;
                }
                var sentence = new TextBlock { FontSize = Ui.FontS, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
                sentence.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                void Sentence(int t)
                {
                    sentence.Inlines.Clear();
                    if (t <= 0) { sentence.Inlines.Add(new Run(PSim("SaverNever", "Never turns on by itself — only from the Windows quick settings."))); return; }
                    sentence.Inlines.Add(new Run(PSim("SaverAt1", "Turns on by itself when the battery drops to ")));
                    var b = new Run($"{t} %") { FontWeight = FontWeights.SemiBold };
                    b.SetResourceReference(TextElement.ForegroundProperty, "TextPrimaryBrush");
                    sentence.Inlines.Add(b);
                    sentence.Inlines.Add(new Run(_bsDims == true ? PSim("SaverAt2Dim", ": less background activity, lower brightness.") : PSim("SaverAt2", ": less background activity.")));
                }
                Sentence(thr);
                _prSaverBody.Children.Add(sentence);

                // S172: the threshold as buttons only (the slider was a second control for the same thing)
                var presets = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (int p in new[] { 10, 20, 30, 50, 0 })
                {
                    int val = p;
                    presets.Children.Add(PrSeg(p == 0 ? PSim("Never", "Never") : $"{p} %", thr == p, async () =>
                    {
                        if (_prSync || val == _bsThreshold) return;
                        Sentence(val);
                        try
                        {
                            await Task.Run(() => PowerAdvancedService.SetBatterySaverThreshold(val));
                            _bsThreshold = val;
                            ToolActivityLog.Add("Power", $"Battery saver turns on at {val} %", "info");
                            ShowToastSuccess(val == 0 ? PSim("SaverSavedNever", "Battery saver: never by itself") : string.Format(PSim("SaverSaved", "Battery saver turns on at {0} %"), val));
                        }
                        catch (Exception ex) { AppDialog.Show(string.Format(LanguageService.S("Msg", "AdminRequiredFmt"), ex.Message), "SMD Win"); }
                        RenderSaverCard();
                    }));
                }
                var track = PrTrack(presets);
                track.Margin = new Thickness(0, 0, 0, 12);
                _prSaverBody.Children.Add(track);

                if (_bsDims is bool dims)
                {
                    var row = new DockPanel();
                    var tg = Toggle(dims, async d =>
                    {
                        try { await Task.Run(() => PowerAdvancedService.SetBatterySaverDims(d)); _bsDims = d; ToolActivityLog.Add("Power", $"Battery saver lowers brightness: {(d ? "yes" : "no")}", "info"); }
                        catch (Exception ex) { AppDialog.Show(string.Format(LanguageService.S("Msg", "AdminRequiredFmt"), ex.Message), "SMD Win"); }
                        RenderSaverCard();
                    });
                    DockPanel.SetDock(tg, Dock.Right);
                    row.Children.Add(tg);
                    row.Children.Add(PrText(PSim("SaverDim", "Lower the brightness on battery saver"), "TextPrimaryBrush", Ui.FontS));
                    _prSaverBody.Children.Add(row);
                }

                // what battery saver does, in one short line (S172: the five-row list left a tall card)
                var what = PrText(PSim("SaverWhatLine", "When it is on: background apps are slowed down · sync happens less often · some updates wait · it turns off by itself on the charger."),
                                  "TextSecondaryBrush", Ui.FontXS, wrap: true);
                what.Margin = new Thickness(0, 12, 0, 0);
                _prSaverBody.Children.Add(what);
            }
            catch (Exception ex) { AppLogger.Debug($"RenderSaverCard: {ex.Message}"); }
            finally { _prSync = false; }
        }

        // ════════════════════════════════════════════════════════════════════════════════════════
        //  Reset to defaults
        // ════════════════════════════════════════════════════════════════════════════════════════

        private async Task ResetPowerDefaultsAsync()
        {
            bool lap = _psLaptop;
            string msg = lap
                ? PSim("DefaultsConfirmLaptop", "Go back to the recommended settings?\n\n• Balanced plan, processor Normal (plugged in and on battery)\n• Screen off after 10 min plugged in / 5 min on battery\n• Sleep after 30 min / 15 min, hibernate after 3 h on battery\n• Power button and lid: Sleep\n• Battery saver at 20 %")
                : PSim("DefaultsConfirm", "Go back to the recommended settings?\n\n• Balanced plan, processor Normal\n• Screen off after 10 min, sleep after 30 min\n• Hard disks stop after 20 min\n• Power button: Shut down");
            if (!AppDialog.Confirm(msg, PSim("Defaults", "Reset to defaults"))) return;
            bool canSleep = _pdStates == null || _pdStates.HasS3 || _pdStates.HasModernStandby;
            bool hib = _pdStates?.HasHibernate == true;
            try
            {
                await Task.Run(() =>
                {
                    void Try(string what, Action a) { try { a(); } catch (Exception ex) { AppLogger.Debug($"Power defaults {what}: {ex.Message}"); } }
                    Try("plan", () => PowerAdvancedService.SetActivePlan(PlanBalancedGuid));
                    Try("cpu", () =>
                    {
                        PowerAdvancedService.SetBoostMode(PowerAdvancedService.BoostMode.Enabled, applyToAc: true, applyToDc: true);
                        PowerAdvancedService.SetMinProcessorState(5, applyToAc: true, applyToDc: true);
                        PowerAdvancedService.SetMaxProcessorState(100, applyToAc: true, applyToDc: true);
                    });
                    Try("screen", () => { PowerAdvancedService.SetIdleMinutes("screen", 10, true); if (lap) PowerAdvancedService.SetIdleMinutes("screen", 5, false); });
                    if (canSleep) Try("sleep", () => { PowerAdvancedService.SetIdleMinutes("sleep", 30, true); if (lap) PowerAdvancedService.SetIdleMinutes("sleep", 15, false); });
                    Try("disk", () => { PowerAdvancedService.SetIdleMinutes("disk", 20, true); if (lap) PowerAdvancedService.SetIdleMinutes("disk", 10, false); });
                    if (lap && hib) Try("hib", () => { PowerAdvancedService.SetIdleMinutes("hib", 0, true); PowerAdvancedService.SetIdleMinutes("hib", 180, false); });
                    int btn = lap && canSleep ? 1 : 3;
                    Try("button", () => { PowerAdvancedService.SetButtonAction("button", btn, true); if (lap) PowerAdvancedService.SetButtonAction("button", btn, false); });
                    if (lap)
                    {
                        Try("lid", () => { PowerAdvancedService.SetButtonAction("lid", canSleep ? 1 : 0, true); PowerAdvancedService.SetButtonAction("lid", canSleep ? 1 : 0, false); });
                        Try("saver", () => { PowerAdvancedService.SetBatterySaverThreshold(20); PowerAdvancedService.SetBatterySaverDims(true); });
                    }
                });
                SettingsService.Current.PowerPlanAc = null;
                SettingsService.Current.PowerPlanDc = null;
                SettingsService.Save();
                ToolActivityLog.Add("Power", "Power settings reset to the recommended defaults", "info");
                ShowToastSuccess(PSim("DefaultsDone", "Back to the recommended settings"));
            }
            catch (Exception ex) { AppDialog.Show(string.Format(LanguageService.S("Msg", "AdminRequiredFmt"), ex.Message), "SMD Win"); }
            LoadActivePowerPlan();
            LoadAdvancedPowerSection();
            await RefreshPowerSimpleAsync();
        }
    }
}
