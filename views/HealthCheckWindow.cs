using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SMDWin.Services;

using Color       = System.Windows.Media.Color;
using Brush       = System.Windows.Media.Brush;
using Brushes     = System.Windows.Media.Brushes;
using Button      = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using HAlign      = System.Windows.HorizontalAlignment;
using VAlign      = System.Windows.VerticalAlignment;
// the state dots are Windows-style marks (tick / ! / i in a filled circle)
using Ellipse     = SMDWin.Views.StatusMark;
using WPath       = System.Windows.Shapes.Path;
using Phase       = SMDWin.Services.DiagnosticPhase;
using Sev         = SMDWin.Services.DiagnosticSeverity;
using HS          = SMDWin.Services.HealthSummary;

namespace SMDWin.Views
{
    /// <summary>
    /// System Health Check: the verdict on top (an "x of y" dial) and "Needs attention" with what to do, the 4 groups as
    /// cards below. All checks finish within a few seconds: the processor, graphics, throttling and memory are not tested
    /// here — the latest tests from Temp &amp; Stress / RAM are read (TestResultStore). A test that has not run has a
    /// "Run test" button leading to its page.
    /// </summary>
    /// <summary>
    /// System Health Check (S168, mockup E2): two halves, Hardware and Software. Each half has a small dial with its conclusion
    /// and a strip of its categories; under it one card per category (processor, battery, storage… / security, updates…) with
    /// its state, the main finding, a short value and the page it opens. All checks finish within a few seconds: the processor,
    /// graphics and memory tests are not run here — the latest tests from Temp &amp; Stress / RAM are read (TestResultStore).
    /// </summary>
    public class HealthCheckWindow : Window
    {
        /// <summary>One card: a category of checks, the page it leads to.</summary>
        private sealed record Category(string Key, string Title, string Icon, Phase[] Phases, string PageLabel, bool Hardware);

        private static readonly Category[] Categories =
        {
            new("cpu",  "Processor",     "developer_board", new[] { Phase.Cpu, Phase.Throttling }, "Temp & Stress", true),
            new("bat",  "Battery",       "battery_5",       new[] { Phase.BatteryHealth }, "Power", true),
            new("disk", "Storage",       "hard_drive",      new[] { Phase.StorageHealth, Phase.FreeSpace, Phase.DiskTemperature }, "Storage", true),
            new("ram",  "Memory",        "memory",          new[] { Phase.Ram, Phase.RamDiagnosticHistory }, "RAM", true),
            new("gpu",  "Graphics card", "gpu",             new[] { Phase.Gpu }, "Temp & Stress", true),
            new("sec",  "Security",      "shield_checkmark", new[] { Phase.WindowsActivation, Phase.Security, Phase.Firewall, Phase.Antivirus }, "Windows Security", false),
            new("upd",  "Updates and recovery", "arrow_sync", new[] { Phase.WindowsUpdate, Phase.RestorePoints, Phase.ClockSync }, "Windows Update", false),
            new("stab", "Stability",     "pulse",           new[] { Phase.BsodHistory, Phase.HardwareErrors, Phase.CriticalServices, Phase.Uptime }, "BSOD / Crash", false),
            new("evt",  "Event log",     "document_text",   new[] { Phase.EventLogErrors, Phase.NetworkDriverErrors }, "Event Viewer", false),
            new("drv",  "Drivers",       "puzzle_piece",    new[] { Phase.MissingDrivers }, "Drivers", false),
        };

        private static readonly Dictionary<Phase, string> Names = new()
        {
            [Phase.WindowsActivation] = "Windows activation", [Phase.Security] = "Secure Boot & TPM", [Phase.Firewall] = "Firewall",
            [Phase.Antivirus] = "Antivirus", [Phase.WindowsUpdate] = "Windows Update",
            [Phase.StorageHealth] = "Drive health", [Phase.FreeSpace] = "Free space", [Phase.DiskTemperature] = "Drive temperature",
            [Phase.RestorePoints] = "Restore points",
            [Phase.MissingDrivers] = "Drivers", [Phase.Cpu] = "Processor under load", [Phase.Throttling] = "Processor slowdown",
            [Phase.Gpu] = "Graphics under load", [Phase.Ram] = "Memory test", [Phase.RamDiagnosticHistory] = "Windows Memory Diagnostic",
            [Phase.BatteryHealth] = "Battery",
            [Phase.CriticalServices] = "Core services", [Phase.Uptime] = "Uptime", [Phase.EventLogErrors] = "Event log",
            [Phase.BsodHistory] = "Blue screens", [Phase.NetworkDriverErrors] = "Network adapter", [Phase.ClockSync] = "Time sync",
            [Phase.HardwareErrors] = "Hardware errors (WHEA)",
        };

        /// <summary>What the problem means and what to do — the row in "Needs attention".</summary>
        private static readonly Dictionary<Phase, string> Advice = new()
        {
            [Phase.WindowsActivation] = "Windows is not activated, so some settings stay locked.",
            [Phase.Security] = "Secure Boot or TPM is off. The PC works normally — only Windows 11 upgrades and some games need them (turned on in the BIOS).",
            [Phase.Firewall] = "The firewall is off, so the PC accepts connections it should block.",
            [Phase.Antivirus] = "No active antivirus. Turning Microsoft Defender back on is enough.",
            [Phase.WindowsUpdate] = "Updates are waiting. Install them and restart when convenient.",
            [Phase.StorageHealth] = "A drive reports problems. Back up important files soon.",
            [Phase.FreeSpace] = "The system drive is almost full — Windows slows down and updates can fail.",
            [Phase.DiskTemperature] = "A drive runs hot. Check the airflow around it.",
            [Phase.RestorePoints] = "System Restore is off, so there is no way back after a bad update or driver.",
            [Phase.MissingDrivers] = "A device has no working driver.",
            [Phase.Cpu] = "The processor got too hot or made errors under load. Clean the cooler, renew the thermal paste.",
            [Phase.Throttling] = "The processor slows itself down — usually heat or a power limit.",
            [Phase.Gpu] = "The graphics card got too hot or gave wrong results under load.",
            [Phase.Ram] = "The memory test found errors. Test each module on its own to find the bad one.",
            [Phase.RamDiagnosticHistory] = "Windows Memory Diagnostic found errors.",
            [Phase.BatteryHealth] = "The battery has lost a large part of its capacity.",
            [Phase.CriticalServices] = "An important Windows service is stopped.",
            [Phase.Uptime] = "The PC hasn't restarted in a long time. A restart finishes updates and frees memory.",
            [Phase.EventLogErrors] = "Windows logged serious errors recently.",
            [Phase.BsodHistory] = "The PC crashed with a blue screen recently.",
            [Phase.NetworkDriverErrors] = "The network adapter's driver reported errors.",
            [Phase.ClockSync] = "The clock is not synced — websites and updates can fail.",
            [Phase.HardwareErrors] = "The processor, the memory or a PCIe device reported hardware errors. Check the temperatures, remove any overclock and update the BIOS.",
        };

        /// <summary>The result of one check (kept for the cards, the copy and the cache).</summary>
        private sealed class Row
        {
            public Phase Phase;
            public string Name = "";
            public Sev? Severity;
            public bool Skip, NotTested, Info, Stale, CannotTest;
            public string Summary = "", Tip = "";
        }

        private sealed class CatCard
        {
            public Category Cat = null!;
            public Border Card = null!, IconTile = null!;
            public WPath IconPath = null!;
            public TextBlock Headline = null!, Value = null!, Page = null!;
            public Button Test = null!;
            /// <summary>One line per check (S170: what was only in the tooltip is shown in the card).</summary>
            public StackPanel Lines = null!;
            public List<Row> Rows = new();
        }

        private sealed class Half
        {
            public bool Hardware;
            public TextBlock Summary = null!;
            public List<CatCard> Cards = new();
        }

        private readonly Dictionary<Phase, Row> _rows = new();
        private readonly List<CatCard> _cards = new();
        private readonly Half[] _halves = { new() { Hardware = true }, new() { Hardware = false } };
        private readonly DiagnosticOrchestrator _orchestrator = new();
        private readonly MainWindow? _owner;
        private readonly string _driveLetter;
        private CancellationTokenSource? _cts;
        private bool _running;
        /// <summary>The check is still running (the self-test waits for it before the screenshot).</summary>
        internal bool IsRunning => _running;
        private readonly Stopwatch _sw = new();

        private TextBlock _txtStatus = null!;
        private Button _btnRerun = null!, _btnRerun2 = null!, _btnCopy = null!, _btnMissing = null!, _btnPdf = null!;
        private TextBlock _txtVerdictName = null!;   // kept for the copied report: the overall conclusion

        public HealthCheckWindow(string driveLetter, MainWindow? owner = null)
        {
            PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
            _owner = owner;
            _driveLetter = driveLetter;
            double h = Math.Clamp(SystemParameters.WorkArea.Height - 40, 640, 860);
            double w = Math.Clamp(SystemParameters.WorkArea.Width - 40, 980, 1180);
            Net.NetWindowHelper.SetupWindow(this, P("System Health Check") + " — SMD Win", w, h);
            Content = Net.NetWindowHelper.WindowShell(BuildUI());
            Wpf.Ui.Appearance.ApplicationThemeManager.Apply(this); Ui.UseAppScrollBars(this);
            Ui.FixOwnedWindowMinimize(this, _owner);

            _orchestrator.PhaseCompleted += r => Dispatcher.Invoke(() => OnPhaseCompleted(r));
            Loaded += (_, _) => SMDWin.Services.Tx.Tree(this);
            Loaded += async (_, _) => await RunAsync(force: false);
            Closing += (_, _) => { if (_running) _cts?.Cancel(); };
        }

        // ══ Interface pieces ════════════════════════════════════════════════════════
        private static TextBlock Txt(string text, string brush, double size, FontWeight? weight = null)
        {
            var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        private static WPath IconPath(string name, string brush)
        {
            var p = new WPath { Width = 24, Height = 24 };
            SMDWin.Services.FluentIcons.SetIcon(p, name, brush);
            return p;
        }

        private static Border Card(UIElement child, Thickness pad)
        {
            var b = new Border { Child = child, Padding = pad };
            b.SetResourceReference(StyleProperty, "CompCardStyle");
            return b;
        }

        // the window's texts in the user's language (PageText keys, like the rest of the app)
        private static string P(string en) => SMDWin.Views.MainWindow.PT(en);
        private static string P(string en, params object?[] args) => SMDWin.Views.MainWindow.PT(en, args);

        private static string BrushOf(Sev s) => s switch { Sev.Critical => "StatusCritBrush", Sev.Warning => "StatusWarnBrush", _ => "StatusOkBrush" };

        private UIElement BuildUI()
        {
            var root = new Grid { Margin = new Thickness(22, 16, 22, 18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // ── header: title + state · Run missing tests · Copy report · Re-run · close ──
            var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 12), Background = Brushes.Transparent, LastChildFill = true };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VAlign.Center };
            _btnMissing = Net.NetWindowHelper.PrimaryButton(P("Run missing tests"), P("Opens the page of the first test that has not been run yet"));
            _btnMissing.Visibility = Visibility.Collapsed;
            _btnMissing.Margin = new Thickness(8, 0, 0, 0);
            _btnMissing.Click += (_, _) => { if (_btnMissing.Tag is Phase ph) Open(ph); };
            _btnCopy = Net.NetWindowHelper.SecondaryButton(P("Copy report"), P("Copies every check and its result as text"));
            _btnCopy.Click += (_, _) => CopyReport();
            _btnRerun = Net.NetWindowHelper.PrimaryButton(P("Re-run"), P("Run all the checks again"));
            _btnRerun.Margin = new Thickness(8, 0, 0, 0);
            _btnRerun.Click += (_, _) => { if (!_running) _ = RunAsync(force: true); };
            // with tests missing, those are the main action: "Re-run" gives up the blue
            _btnRerun2 = Net.NetWindowHelper.SecondaryButton(P("Re-run"), P("Run all the checks again"));
            _btnRerun2.Margin = new Thickness(8, 0, 0, 0); _btnRerun2.Visibility = Visibility.Collapsed;
            _btnRerun2.Click += (_, _) => { if (!_running) _ = RunAsync(force: true); };
            var close = Net.NetWindowHelper.CloseIconButton(32);
            close.Margin = new Thickness(8, 0, 0, 0);
            close.Click += (_, _) => Close();
            _btnPdf = Net.NetWindowHelper.SecondaryButton(P("Client report"), P("One page in PDF with the state of the computer, in plain words — for the client"));
            _btnPdf.Margin = new Thickness(0, 0, 8, 0);
            _btnPdf.Click += (_, _) => SaveClientReport();
            btns.Children.Add(_btnPdf); btns.Children.Add(_btnCopy); btns.Children.Add(_btnRerun2); btns.Children.Add(_btnMissing); btns.Children.Add(_btnRerun); btns.Children.Add(close);
            DockPanel.SetDock(btns, Dock.Right); hdr.Children.Add(btns);
            var shield = new Viewbox { Width = 24, Height = 24, Child = IconPath("shield_checkmark", "TextPrimaryBrush"), VerticalAlignment = VAlign.Center, Margin = new Thickness(0, 0, 11, 0) };
            DockPanel.SetDock(shield, Dock.Left); hdr.Children.Add(shield);
            var titles = new StackPanel { VerticalAlignment = VAlign.Center };
            var title = Txt(P("System Health Check"), "TextPrimaryBrush", 24, FontWeights.SemiBold);
            title.SetResourceReference(TextBlock.FontFamilyProperty, "NumFont");
            titles.Children.Add(title);
            _txtVerdictName = Txt("", "TextPrimaryBrush", Ui.FontS);
            _txtStatus = Txt(P("Starting…"), "TextSecondaryBrush", Ui.FontS);
            titles.Children.Add(_txtStatus);
            hdr.Children.Add(titles);
            Net.NetWindowHelper.MakeDraggable(hdr, this);
            root.Children.Add(hdr);

            // ── the result: what needs attention, in words, and one bar with the three counts (no percentage) ──
            var res = new Grid();
            res.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            res.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            res.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var said = new StackPanel { VerticalAlignment = VAlign.Center };
            _resTitle = Txt(P("Checking…"), "TextPrimaryBrush", 22, FontWeights.SemiBold);
            _resTitle.TextTrimming = TextTrimming.None; _resTitle.TextWrapping = TextWrapping.Wrap;
            said.Children.Add(_resTitle);
            _resNote = Txt(P("Reading the drives, the battery and the last test results."), "TextPrimaryBrush", Ui.FontM);
            _resNote.TextTrimming = TextTrimming.None; _resNote.TextWrapping = TextWrapping.Wrap; _resNote.Margin = new Thickness(0, 2, 0, 0);
            said.Children.Add(_resNote);
            res.Children.Add(said);
            var counts = new StackPanel { VerticalAlignment = VAlign.Center };
            _resTrack = new Border { Height = 10, CornerRadius = new CornerRadius(5) };
            _resTrack.SetResourceReference(Border.BackgroundProperty, "GaugeTrackBrush");
            var trackGrid = new Grid();
            trackGrid.ColumnDefinitions.Add(_scoreFillCol); trackGrid.ColumnDefinitions.Add(_scoreRestCol);
            _scoreFill = new Border { CornerRadius = new CornerRadius(5) };
            _scoreFill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            trackGrid.Children.Add(_scoreFill);
            _resTrack.Child = trackGrid;
            counts.Children.Add(_resTrack);
            _resBar = new Grid { Height = 10, Visibility = Visibility.Collapsed };
            counts.Children.Add(_resBar);
            _resLegend = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
            counts.Children.Add(_resLegend);
            Grid.SetColumn(counts, 2); res.Children.Add(counts);
            var resCard = Card(res, new Thickness(18, 12, 20, 12));
            resCard.Margin = new Thickness(0, 0, 0, 10);
            Grid.SetRow(resCard, 1); root.Children.Add(resCard);

            // ── the two halves, card by card in shared rows (S171: a card on the left and its neighbour on the right have the
            //    same height — they were out of line, one higher, one lower) ──
            var halves = new Grid();
            halves.ColumnDefinitions.Add(new ColumnDefinition());
            halves.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            halves.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 2; i++)
            {
                var items = BuildHalf(_halves[i]);
                for (int k = 0; k < items.Count; k++)
                {
                    while (halves.RowDefinitions.Count <= k) halves.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var el = items[k];
                    el.VerticalAlignment = VAlign.Stretch;
                    Grid.SetRow(el, k); Grid.SetColumn(el, i * 2);
                    halves.Children.Add(el);
                }
            }
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = halves };
            Grid.SetRow(sv, 2); root.Children.Add(sv);
            return root;
        }

        private readonly ColumnDefinition _scoreFillCol = new() { Width = new GridLength(0, GridUnitType.Star) };
        private readonly ColumnDefinition _scoreRestCol = new() { Width = new GridLength(1, GridUnitType.Star) };
        private Border _scoreFill = null!;
        private TextBlock _resTitle = null!, _resNote = null!;
        private Border _resTrack = null!;
        private Grid _resBar = null!;
        private WrapPanel _resLegend = null!;
        private double _scoreShown, _scoreTarget;
        private System.Windows.Threading.DispatcherTimer? _scoreTimer;

        /// <summary>S173: the bar glides to the new value (it jumped in steps as each category finished).</summary>
        private void AnimateScoreTo(double pct)
        {
            _scoreTarget = Math.Clamp(pct, 0, 100);
            if (_scoreTimer == null)
            {
                _scoreTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render, Dispatcher) { Interval = TimeSpan.FromMilliseconds(16) };
                _scoreTimer.Tick += (_, _) =>
                {
                    double d = _scoreTarget - _scoreShown;
                    if (Math.Abs(d) < 0.3) { _scoreShown = _scoreTarget; _scoreTimer!.Stop(); }
                    else _scoreShown += d * 0.12;   // ease out: fast at first, slowing down near the value
                    _scoreFillCol.Width = new GridLength(Math.Max(0.5, _scoreShown), GridUnitType.Star);
                    _scoreRestCol.Width = new GridLength(Math.Max(0, 100 - _scoreShown), GridUnitType.Star);
                };
                Closed += (_, _) => _scoreTimer?.Stop();
            }
            if (!_scoreTimer.IsEnabled) _scoreTimer.Start();
        }

        private static HS.State CheckState(Row r) =>
            r.Skip || r.Info || r.Severity == null ? HS.State.Ignored
            : r.NotTested ? HS.State.NotTested
            : r.Severity == Sev.Critical ? HS.State.Problem : r.Severity == Sev.Warning ? HS.State.Check : HS.State.Fine;

        /// <summary>
        /// While checking: the share of categories done. At the end: "6 things to check", the first of them in a sentence, and a
        /// bar with what is to be checked, what was not tested and what is fine.
        /// </summary>
        private void PaintResult()
        {
            var cards = _cards.Where(c => StateOf(c) != "skip").ToList();
            if (cards.Count == 0) return;
            int busy = cards.Count(c => StateOf(c) == "busy");
            bool working = _running || busy > 0;
            _resTrack.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
            _resBar.Visibility = working ? Visibility.Collapsed : Visibility.Visible;
            _resLegend.Children.Clear();
            if (working)
            {
                AnimateScoreTo(100.0 * (cards.Count - busy) / cards.Count);
                _resTitle.Text = P("Checking… {0} of {1}", cards.Count - busy, cards.Count);
                _resTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                _resNote.Text = P("Reading the drives, the battery and the last test results.");
                return;
            }
            var t = HS.Count(cards.SelectMany(c => c.Rows).Select(CheckState));
            int n = t.NeedAttention;
            _resTitle.Text = t.Problems + t.ToCheck + t.Fine == 0 ? P("Nothing could be checked")
                : n == 0 ? P("Everything checked is fine")
                : t.Problems > 0 ? (t.Problems == 1 ? P("1 problem") : P("{0} problems", t.Problems)) + (t.ToCheck > 0 ? " · " + P("{0} to check", t.ToCheck) : "")
                : n == 1 ? P("1 thing to check") : P("{0} things to check", n);
            _resTitle.SetResourceReference(TextBlock.ForegroundProperty, t.Problems > 0 ? "StatusCritBrush" : t.ToCheck > 0 ? "StatusWarnBrush" : "TextPrimaryBrush");

            // the first thing to do: the most serious finding, the hardware before Windows
            var first = _cards.SelectMany(c => c.Rows.Select(r => (c, r))).Where(x => CheckState(x.r) is HS.State.Problem or HS.State.Check)
                              .OrderBy(x => CheckState(x.r) == HS.State.Problem ? 0 : 1).ThenBy(x => x.c.Cat.Hardware ? 0 : 1).FirstOrDefault();
            _resNote.Text = first.r != null
                ? P("First: {0}", $"{P(first.c.Cat.Title)} — {(first.r.Tip.Length > 0 ? first.r.Tip : Advice.TryGetValue(first.r.Phase, out var a) ? P(a) : first.r.Summary)}")
                : t.NotTested > 0 ? P("Run the missing tests for a complete picture.") : P("Nothing needs to be done — the computer is in good order.");

            _resBar.Children.Clear(); _resBar.ColumnDefinitions.Clear();
            var parts = new[] { (t.Problems, "StatusCritBrush", t.Problems == 1 ? P("critical problem") : P("critical problems")), (t.ToCheck, "StatusWarnBrush", P("to check")),
                                (t.NotTested, "TextSecondaryBrush", P("not tested")), (t.Fine, "StatusOkBrush", P("fine")) }.Where(p => p.Item1 > 0).ToList();
            for (int i = 0; i < parts.Count; i++)
            {
                var (count, brush, label) = parts[i];
                bool untested = brush == "TextSecondaryBrush";
                _resBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(count, GridUnitType.Star) });
                var seg = new Border
                {
                    CornerRadius = new CornerRadius(i == 0 ? 5 : 0, i == parts.Count - 1 ? 5 : 0, i == parts.Count - 1 ? 5 : 0, i == 0 ? 5 : 0),
                    Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0), Opacity = untested ? 0.45 : 1,
                };
                seg.SetResourceReference(Border.BackgroundProperty, brush);
                Grid.SetColumn(seg, i); _resBar.Children.Add(seg);
                var key = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 22, 0) };
                var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), VerticalAlignment = VAlign.Center, Margin = new Thickness(0, 1, 7, 0), Opacity = untested ? 0.6 : 1 };
                dot.SetResourceReference(Border.BackgroundProperty, brush);
                key.Children.Add(dot);
                var num = Txt(count.ToString(), "TextPrimaryBrush", Ui.FontS, FontWeights.SemiBold); num.Margin = new Thickness(0, 0, 4, 0);
                key.Children.Add(num);
                key.Children.Add(Txt(label, "TextPrimaryBrush", Ui.FontS));
                _resLegend.Children.Add(key);
            }
        }

        /// <summary>The problems go to the top of each column; the cards keep the shared rows, so the two columns stay in line.</summary>
        private void OrderCards()
        {
            if (_running || _cards.Any(c => StateOf(c) == "busy")) return;
            foreach (var h in _halves)
            {
                int row = 1;
                foreach (var c in h.Cards.OrderBy(c => HS.Rank(c.Rows.Select(CheckState)))) Grid.SetRow(c.Card, row++);
            }
        }

        private List<FrameworkElement> BuildHalf(Half half)
        {
            var col = new List<FrameworkElement>();
            // ── the head: the name of the half and its counts ──
            var right = new StackPanel();
            var tl = new DockPanel();
            var ic = new Viewbox { Width = 20, Height = 20, Child = IconPath(half.Hardware ? "desktop" : "windows", "TextPrimaryBrush"), Margin = new Thickness(0, 0, 8, 0) };
            DockPanel.SetDock(ic, Dock.Left); tl.Children.Add(ic);
            half.Summary = Txt("", "TextSecondaryBrush", Ui.FontS);
            half.Summary.VerticalAlignment = VAlign.Center;
            DockPanel.SetDock(half.Summary, Dock.Right); tl.Children.Add(half.Summary);
            tl.Children.Add(Txt(half.Hardware ? P("Hardware") : P("Software"), "TextPrimaryBrush", Ui.FontL, FontWeights.SemiBold));
            right.Children.Add(tl);
            col.Add(Card(right, new Thickness(16, 9, 18, 9)));

            // ── one card per category ──
            foreach (var cat in Categories.Where(c => c.Hardware == half.Hardware))
            {
                var cc = BuildCatCard(cat);
                cc.Card.Margin = new Thickness(0, 8, 0, 0);
                half.Cards.Add(cc); _cards.Add(cc);
                col.Add(cc.Card);
            }
            return col;
        }

        private CatCard BuildCatCard(Category cat)
        {
            var cc = new CatCard { Cat = cat };
            foreach (var ph in cat.Phases)
            {
                var row = new Row { Phase = ph, Name = Names.TryGetValue(ph, out var n) ? P(n) : ph.ToString() };
                _rows[ph] = row; cc.Rows.Add(row);
            }
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // the icon on a soft tile in the colour of the state
            cc.IconPath = IconPath(cat.Icon, "TextSecondaryBrush");
            cc.IconTile = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VAlign.Center,
                                       Child = new Viewbox { Width = 19, Height = 19, Child = cc.IconPath } };
            g.Children.Add(cc.IconTile);

            var mid = new StackPanel { VerticalAlignment = VAlign.Center, Margin = new Thickness(0, 0, 10, 0) };
            // 20.12 (report): "Actualizări și recuperare" needs 126 px and had 99 — the title and the line under it wrap to a
            // second line instead of being cut (the font is not made smaller)
            var tl = new Grid();
            tl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tl.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = Txt(P(cat.Title), "TextPrimaryBrush", Ui.FontM, FontWeights.SemiBold);
            title.TextTrimming = TextTrimming.None; title.TextWrapping = TextWrapping.Wrap;
            tl.Children.Add(title);
            mid.Children.Add(tl);
            cc.Headline = Txt(P("Waiting…"), "TextSecondaryBrush", Ui.FontS);
            cc.Headline.TextTrimming = TextTrimming.None; cc.Headline.TextWrapping = TextWrapping.Wrap;
            cc.Headline.Margin = new Thickness(0, 2, 0, 0);
            mid.Children.Add(cc.Headline);
            cc.Lines = new StackPanel { Margin = new Thickness(0, 3, 0, 0) };
            mid.Children.Add(cc.Lines);
            Grid.SetColumn(mid, 1); g.Children.Add(mid);
            cc.IconTile.VerticalAlignment = VAlign.Center;   // S173: centred on the card height

            var right = new StackPanel { VerticalAlignment = VAlign.Center, HorizontalAlignment = HAlign.Right };
            cc.Value = Txt("", "TextSecondaryBrush", Ui.FontS);
            cc.Value.HorizontalAlignment = HAlign.Right;
            right.Children.Add(cc.Value);
            cc.Test = Net.NetWindowHelper.SecondaryButton(P("Run test"), P("Opens the page with this test"));
            cc.Test.Margin = new Thickness(0); cc.Test.HorizontalAlignment = HAlign.Right; cc.Test.Visibility = Visibility.Collapsed;
            cc.Test.Click += (_, e) => { e.Handled = true; if (cc.Test.Tag is Phase ph) Open(ph); };
            right.Children.Add(cc.Test);
            cc.Page = Txt(P(cat.PageLabel) + " →", "AccentTextBrush", Ui.FontS);
            cc.Page.HorizontalAlignment = HAlign.Right;
            right.Children.Add(cc.Page);
            Grid.SetColumn(right, 2); g.Children.Add(right);

            cc.Card = Card(g, new Thickness(12, 10, 14, 10));
            cc.Card.Cursor = System.Windows.Input.Cursors.Hand;
            cc.Card.MouseEnter += (_, _) => cc.Card.SetResourceReference(Border.BackgroundProperty, "BgHoverBrush");
            cc.Card.MouseLeave += (_, _) => cc.Card.ClearValue(Border.BackgroundProperty);
            cc.Card.MouseLeftButtonUp += (_, _) => OpenCategory(cc);
            cc.Card.MouseRightButtonUp += (_, _) => CopyCategory(cc);
            PaintCard(cc);
            return cc;
        }

        // ══ Where each category leads ═══════════════════════════════════════════════
        private Action? NavAction(Phase ph) => ph switch
        {
            Phase.WindowsActivation => () => _ = _owner?.ShowWindowsInfoDialogPublic(),
            Phase.Firewall => () => _owner?.OpenFirewallPublic(),
            Phase.Antivirus or Phase.Security => () => Shell("windowsdefender:"),
            Phase.WindowsUpdate or Phase.ClockSync => () => Shell("ms-settings:windowsupdate"),
            Phase.RestorePoints => () => Shell("SystemPropertiesProtection.exe"),
            Phase.StorageHealth or Phase.FreeSpace or Phase.DiskTemperature => () => _ = _owner?.NavigateToPublic("Disk"),
            Phase.BatteryHealth => () => _ = _owner?.NavigateToPublic("Battery"),
            Phase.MissingDrivers => () => _ = _owner?.NavigateToPublic("Drivers"),
            Phase.CriticalServices => () => _ = _owner?.NavigateToPublic("Services"),
            Phase.EventLogErrors or Phase.NetworkDriverErrors or Phase.HardwareErrors => () => _ = _owner?.NavigateToPublic("Events"),
            Phase.BsodHistory or Phase.Uptime => () => _ = _owner?.NavigateToPublic("Crash"),
            Phase.Gpu when _rows.TryGetValue(Phase.Gpu, out var g) && g.CannotTest => () => _ = _owner?.NavigateToPublic("Drivers"),
            Phase.Cpu or Phase.Gpu or Phase.Throttling => () => _ = _owner?.NavigateToPublic("Stress"),
            Phase.Ram or Phase.RamDiagnosticHistory => () => _ = _owner?.NavigateToPublic("Ram"),
            _ => null,
        };

        /// <summary>A card opens the page of its worst check (the security card with an inactive firewall opens the firewall), or
        /// of its first check when all are fine.</summary>
        private void OpenCategory(CatCard cc)
        {
            var target = cc.Rows.Where(r => !r.Skip && r.Severity != null && !r.NotTested && r.Severity != Sev.Ok)
                                .OrderByDescending(r => r.Severity == Sev.Critical).FirstOrDefault()
                         ?? cc.Rows.FirstOrDefault(r => !r.Skip && r.NotTested)
                         ?? cc.Rows.FirstOrDefault(r => !r.Skip) ?? cc.Rows[0];
            Open(target.Phase);
        }

        private void Open(Phase ph)
        {
            var a = NavAction(ph);
            if (a == null) return;
            bool page = ph is not (Phase.Antivirus or Phase.Security or Phase.WindowsUpdate or Phase.ClockSync or Phase.RestorePoints);
            if (page) Close();
            try { a(); } catch (Exception ex) { AppLogger.Warning(ex, $"HealthCheckWindow.Open({ph})"); }
        }

        private static void Shell(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { AppLogger.Warning(ex, $"HealthCheckWindow.Shell({target})"); }
        }

        // ══ Running ════════════════════════════════════════════════════════════════════
        // The last check is kept for a few minutes: reopening the window shows those results without running again (the WMI /
        // log / update reads take time). "Re-run" bypasses the memory. It is invalidated when the drive changes or when another
        // check (e.g. the background one) wrote a newer result.
        private static List<DiagnosticPhaseResult>? _cachedResults;
        private static DateTime _cachedAt;
        private static int _cachedSeconds;
        private static string _cachedDrive = "";
        private static string _cachedTestStamp = "";
        private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(10);
        private DateTime _shownRunAt = DateTime.Now;
        private int _shownRunSeconds;

        private static string TestStamp() => SettingsService.Current.HealthCheckLastRunUtc?.ToString("o") ?? "";

        private async Task RunAsync(bool force)
        {
            if (!force && _cachedResults != null && _cachedDrive == _driveLetter
                && DateTime.Now - _cachedAt < CacheLifetime && _cachedTestStamp == TestStamp())
            {
                foreach (var r in _rows.Values) ResetRow(r);
                _shownRunAt = _cachedAt; _shownRunSeconds = _cachedSeconds;
                foreach (var r in _cachedResults) OnPhaseCompleted(r);
                _txtStatus.Text = P("{0} checks · result from {1} · run the check again for fresh values", _cachedResults.Count(r => !r.Skip), _cachedAt.ToString("HH:mm"));
                RefreshSummary();
                return;
            }
            _running = true;
            _btnRerun.IsEnabled = _btnRerun2.IsEnabled = false;
            _btnCopy.IsEnabled = false;
            _btnPdf.IsEnabled = false;
            _cts = new CancellationTokenSource();
            foreach (var r in _rows.Values) ResetRow(r);
            _txtStatus.Text = P("Checking… this takes a few seconds");
            _sw.Restart();
            RefreshSummary();
            try
            {
                var results = await _orchestrator.RunHealthCheckAsync(_driveLetter, _cts.Token,
                    getThrottleSnapshot: () => _owner?.LastThrottleSnapshotPublic);
                _sw.Stop();
                var counted = results.Where(r => !r.Skip).ToList();
                int critical = counted.Count(r => r.Severity == Sev.Critical);
                int warning = counted.Count(r => r.Severity == Sev.Warning);
                var s = SettingsService.Current;
                s.HealthCheckLastSeverity = critical > 0 ? "Critical" : warning > 0 ? "Warning" : "Ok";
                s.HealthCheckLastCritical = critical;
                s.HealthCheckLastDanger = counted.Any(DiagnosticOrchestrator.IsPhysicalDanger);
                s.HealthCheckLastWarning = warning;
                s.HealthCheckLastRunUtc = DateTime.UtcNow;
                SettingsService.Save();
                _owner?.RefreshHealthCheckBadgePublic();
                _cachedResults = results; _cachedAt = DateTime.Now; _cachedDrive = _driveLetter;
                _cachedSeconds = Math.Max(1, (int)Math.Round(_sw.Elapsed.TotalSeconds));
                _cachedTestStamp = TestStamp();
                _shownRunAt = _cachedAt; _shownRunSeconds = _cachedSeconds;
                _txtStatus.Text = MainWindow.PTF($"{counted.Count} checks · read-only");
                _txtStatus.ToolTip = P("Nothing is changed on the PC. Right-click a row to copy it.");
            }
            catch (OperationCanceledException) { _txtStatus.Text = P("Cancelled."); }
            catch (Exception ex)
            {
                AppLogger.Warning(ex, "HealthCheckWindow.RunAsync");
                _txtStatus.Text = P("Something went wrong: {0}", ex.Message);
            }
            finally
            {
                _running = false;
                _btnRerun.IsEnabled = _btnRerun2.IsEnabled = true;
                _btnCopy.IsEnabled = true;
                _btnPdf.IsEnabled = true;
                _sw.Stop();
                RefreshSummary();
            }
        }

        private static void ResetRow(Row r) { r.Severity = null; r.Skip = false; r.NotTested = false; r.Info = false; r.Stale = false; r.CannotTest = false; r.Summary = ""; r.Tip = ""; }

        private void OnPhaseCompleted(DiagnosticPhaseResult r)
        {
            if (!_rows.TryGetValue(r.Phase, out var row)) return;
            if (r.Skip) { row.Skip = true; RefreshSummary(); return; }
            row.Severity = r.Severity;
            row.NotTested = r.Details.ContainsKey("NotTested") && r.Phase != Phase.Throttling;
            row.CannotTest = row.NotTested && r.Details.ContainsKey("CannotTest");
            row.Summary = r.Summary;
            row.Tip = r.Details.TryGetValue("Tip", out var tip) ? tip : "";
            row.Info = !row.NotTested && r.Severity == Sev.Ok && r.Details.ContainsKey("Info");
            row.Stale = !row.NotTested && r.Details.ContainsKey("Stale");
            RefreshSummary();
        }

        // ══ The cards, the halves ═══════════════════════════════════════════════════════
        private void RefreshSummary()
        {
            try { RefreshSummaryCore(); } finally { SMDWin.Services.Tx.Tree(this); }
        }

        /// <summary>The state of a category: "bad" (a warning), "warn" (to check), "ok", "none" (not tested), "busy", "skip".</summary>
        private static string StateOf(CatCard cc)
        {
            var vis = cc.Rows.Where(r => !r.Skip).ToList();
            if (vis.Count == 0) return "skip";
            if (vis.Any(r => r.Severity == null)) return "busy";
            var judged = vis.Where(r => !r.NotTested).ToList();
            if (judged.Any(r => r.Severity == Sev.Critical)) return "bad";
            if (judged.Any(r => r.Severity == Sev.Warning)) return "warn";
            if (judged.Count == 0) return "none";
            return "ok";
        }

        private static string StateBrush(string st) => st switch
        {
            "bad" => "StatusCritBrush", "warn" => "StatusWarnBrush", "ok" => "StatusOkBrush", _ => "TextSecondaryBrush",
        };

        private void PaintCard(CatCard cc)
        {
            string st = StateOf(cc);
            cc.Card.Visibility = st == "skip" ? Visibility.Collapsed : Visibility.Visible;
            // a card with a missing test is not green yet, even when the rest is fine
            bool grey = st is "busy" or "none" || st == "ok" && cc.Rows.Any(r => CheckState(r) == HS.State.NotTested);
            string brush = StateBrush(st);
            cc.IconPath.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, grey ? "TextSecondaryBrush" : brush);
            // the tile: the state colour, very light (the cards stay like the rest of the app: no coloured border)
            if (TryFindResource(grey ? "TextSecondaryBrush" : brush) is SolidColorBrush sb)
            {
                var c = sb.Color; c.A = (byte)(grey ? 22 : 34);
                cc.IconTile.Background = new SolidColorBrush(c);
            }

            var vis = cc.Rows.Where(r => !r.Skip && r.Severity != null).ToList();
            var judged = vis.Where(r => !r.NotTested && !r.Info).ToList();
            var worst = vis.Where(r => !r.NotTested && r.Severity != Sev.Ok).OrderByDescending(r => r.Severity == Sev.Critical).FirstOrDefault();
            string headline = st switch
            {
                "busy" => P("Checking…"),
                "none" => vis.FirstOrDefault(r => r.NotTested)?.Summary ?? P("Not tested"),
                _ => worst?.Summary ?? vis.FirstOrDefault(r => !r.NotTested)?.Summary ?? "",
            };
            // the battery: a connection that flickered this session (MainWindow.DiagChecks) is worth saying here too
            if (cc.Cat.Key == "bat" && _owner?._diagPowerUnstable == true && st != "busy")
                headline = P("The charger connection is unstable") + (headline.Length > 0 ? " · " + headline : "");
            cc.Headline.Text = headline;
            cc.Headline.SetResourceReference(TextBlock.ForegroundProperty, st is "bad" or "warn" ? brush : "TextSecondaryBrush");
            // the checks, one per line, each with its own mark; the headline stays only while checking / for a not-tested
            // card / for the charger note (the lines say the rest)
            cc.Lines.Children.Clear();
            bool unstable = cc.Cat.Key == "bat" && _owner?._diagPowerUnstable == true;
            if (st is not ("busy" or "skip"))
            {
                if (unstable) cc.Lines.Children.Add(CheckLine(Sev.Warning, false, P("The charger connection is unstable")));
                foreach (var r in cc.Rows.Where(r => !r.Skip && r.Severity != null).OrderBy(r => HS.Rank(new[] { CheckState(r) })))
                    cc.Lines.Children.Add(CheckLine(r.Severity!.Value, r.NotTested, r.Summary.Length > 0 ? r.Summary : r.Name));
            }
            cc.Headline.Visibility = cc.Lines.Children.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            // 20.12 (report): a category with nothing judged says why
            cc.Value.Text = judged.Count == 0 && st is not ("busy" or "none") ? P("Unavailable") : "";
            cc.Value.Visibility = cc.Value.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            // a missing test has its button here; a card that also has something to check opens that page first
            var toRun = st is "bad" or "warn" ? null : cc.Rows.FirstOrDefault(r => CheckState(r) == HS.State.NotTested && !r.CannotTest);
            cc.Test.Tag = toRun?.Phase;
            cc.Test.Visibility = toRun != null && !_running ? Visibility.Visible : Visibility.Collapsed;
            cc.Page.Visibility = cc.Test.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            cc.Page.Text = P(st == "none" && cc.Rows.Any(r => r.CannotTest) ? "Drivers" : cc.Cat.PageLabel) + " →";

            // the tooltip: every check of the card, with what to do for the ones that are not fine
            var tipSp = new StackPanel { MaxWidth = 420 };
            foreach (var r in cc.Rows.Where(r => !r.Skip))
            {
                string state = r.Severity == null ? "…" : r.NotTested ? P("not tested") : r.Severity == Sev.Critical ? P("warning") : r.Severity == Sev.Warning ? P("to check") : "OK";
                tipSp.Children.Add(new TextBlock { Text = $"{r.Name}: {(r.Summary.Length > 0 ? r.Summary : "…")}  [{state}]", FontSize = Ui.FontS, TextWrapping = TextWrapping.Wrap, FontWeight = r.Severity is Sev.Critical or Sev.Warning && !r.NotTested ? FontWeights.SemiBold : FontWeights.Normal });
                if (r.Severity is Sev.Critical or Sev.Warning && !r.NotTested)
                {
                    string why = r.Tip.Length > 0 ? r.Tip : Advice.TryGetValue(r.Phase, out var a) ? P(a) : "";
                    if (why.Length > 0) tipSp.Children.Add(new TextBlock { Text = why, FontSize = Ui.FontXS, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 0, 0, 4), Opacity = 0.85 });
                }
                if (r.Stale) tipSp.Children.Add(new TextBlock { Text = P("Old test") + " — " + P("run it again for a fresh result"), FontSize = Ui.FontXS, Margin = new Thickness(10, 0, 0, 4), Opacity = 0.85 });
            }
            cc.Card.ToolTip = tipSp;
        }

        private static FrameworkElement CheckLine(Sev sev, bool notTested, string text)
        {
            var sp = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var m = new StatusMark { Width = 10, Height = 10, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VAlign.Center };
            string brush = notTested ? "TextSecondaryBrush" : BrushOf(sev);
            m.SetResourceReference(StatusMark.FillProperty, brush);
            if (notTested) m.Opacity = 0.5;
            DockPanel.SetDock(m, Dock.Left); sp.Children.Add(m);
            var t = Txt(text, sev is Sev.Critical or Sev.Warning && !notTested ? brush : notTested ? "TextSecondaryBrush" : "TextPrimaryBrush", Ui.FontS);
            t.ToolTip = text;
            t.TextWrapping = TextWrapping.Wrap; t.MaxHeight = Ui.FontS * 2.9;   // a long line continues on a second one
            sp.Children.Add(t);
            return sp;
        }

        private void PaintHalf(Half half)
        {
            var t = HS.Count(half.Cards.SelectMany(c => c.Rows).Select(CheckState));
            var parts = new List<string>();
            if (t.Problems > 0) parts.Add(t.Problems == 1 ? P("1 problem") : P("{0} problems", t.Problems));
            if (t.ToCheck > 0) parts.Add(P("{0} to check", t.ToCheck));
            if (t.NotTested > 0) parts.Add(P("{0} not tested", t.NotTested));
            if (t.Fine > 0) parts.Add(P("{0} fine", t.Fine));
            half.Summary.Text = _running ? P("Checking…") : string.Join(" · ", parts);
        }

        private void RefreshSummaryCore()
        {
            foreach (var cc in _cards) PaintCard(cc);
            foreach (var h in _halves) PaintHalf(h);
            PaintResult();
            OrderCards();

            var done = _rows.Values.Where(r => r.Severity != null && !r.Skip).ToList();
            var judged = done.Where(r => !r.NotTested && !r.Info).ToList();
            int warn = judged.Count(r => r.Severity == Sev.Warning), crit = judged.Count(r => r.Severity == Sev.Critical);
            _txtVerdictName.Text = _running ? P("Checking…")
                : crit + warn == 0 ? P("Healthy · nothing to fix")
                : crit > 0 ? (crit + warn == 1 ? P("1 thing to fix") : P("{0} things to fix", crit + warn))
                : warn == 1 ? P("Mostly healthy · 1 thing to check") : P("Mostly healthy · {0} things to check", warn);
            var missing = done.Where(r => CheckState(r) == HS.State.NotTested && !r.CannotTest).ToList();
            var firstMissing = missing.FirstOrDefault();
            _btnMissing.Visibility = !_running && firstMissing != null ? Visibility.Visible : Visibility.Collapsed;
            _btnMissing.Tag = firstMissing?.Phase;
            _btnMissing.Content = missing.Count == 1 ? P("Run the missing test") : P("Run missing tests") + $" ({missing.Count})";
            _btnRerun.Visibility = firstMissing != null ? Visibility.Collapsed : Visibility.Visible;
            _btnRerun2.Visibility = firstMissing != null ? Visibility.Visible : Visibility.Collapsed;
            if (!_running && done.Count > 0 && _txtStatus.Tag as string != "custom")
                _txtStatus.Text = P("Last run {0:HH:mm} · Took {1} s", _shownRunAt, Math.Max(1, _shownRunSeconds));
        }

        // ══ Copiere ════════════════════════════════════════════════════════════════════
        private static string Label(Row r) => (r.NotTested ? P("Not tested") : r.Info ? P("Info") : r.Severity switch
        {
            Sev.Critical => P("Warning"), Sev.Warning => P("Check"), Sev.Ok => "OK", _ => "",
        }).ToUpper(System.Globalization.CultureInfo.CurrentUICulture);

        private void CopyCategory(CatCard cc)
        {
            try
            {
                var lines = cc.Rows.Where(r => !r.Skip && r.Severity != null).Select(r => $"{r.Name}: {r.Summary} [{Label(r)}]");
                System.Windows.Clipboard.SetText(P(cc.Cat.Title) + "\n" + string.Join("\n", lines));
                _txtStatus.Text = P("Copied: {0}", P(cc.Cat.Title));
            }
            catch (Exception ex) { AppLogger.Debug($"HealthCheckWindow.CopyCategory: {ex.Message}"); }
        }

        private void CopyReport()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"SMD Win — {P("System Health Check")} — {DateTime.Now:dd.MM.yyyy HH:mm}");
                if (SMDWin.Services.ReportBranding.Workshop.Length > 0) sb.AppendLine(SMDWin.Services.ReportBranding.TextBlock);
                sb.AppendLine($"{_txtVerdictName.Text}");
                foreach (var gc in _cards)
                {
                    if (gc.Rows.All(r => r.Skip)) continue;
                    sb.AppendLine();
                    sb.AppendLine((gc.Cat.Hardware ? P("Hardware") : P("Software")) + " · " + P(gc.Cat.Title).ToUpper(System.Globalization.CultureInfo.CurrentUICulture));
                    foreach (var r in gc.Rows.Where(r => !r.Skip && r.Severity != null))
                        sb.AppendLine($"  [{Label(r)}] {r.Name}: {r.Summary}");
                }
                System.Windows.Clipboard.SetText(sb.ToString());
                Fx.Copied(_btnCopy);
                _txtStatus.Text = P("Report copied — paste it into an e-mail or a document.");
            }
            catch (Exception ex) { AppLogger.Warning(ex, "HealthCheckWindow.CopyReport"); }
        }

        // ══ The client report (item 47): one page, plain words, in the app language ══════════════════════════════════
        private void SaveClientReport()
        {
            try
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "PDF|*.pdf",
                    FileName = $"{P("Health report")} {Environment.MachineName} {DateTime.Now:yyyy-MM-dd}.pdf".Replace(' ', '_'),
                    InitialDirectory = SettingsService.GetEffectiveReportFolder(),
                };
                if (dlg.ShowDialog(this) != true) return;
                BuildClientReport(dlg.FileName);
                _txtStatus.Text = P("Client report saved: {0}", System.IO.Path.GetFileName(dlg.FileName));
                try { Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); } catch (Exception ex) { AppLogger.Debug(ex.Message); }
            }
            catch (Exception ex)
            {
                AppLogger.Warning(ex, "HealthCheckWindow.SaveClientReport");
                _txtStatus.Text = P("Something went wrong: {0}", ex.Message);
            }
        }

        private static (string Maker, string Model) ComputerName()
        {
            try
            {
                using var q = WmiHelper.Searcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem", TimeSpan.FromSeconds(5));
                foreach (System.Management.ManagementObject o in q.Get())
                    using (o) return ((o["Manufacturer"]?.ToString() ?? "").Trim(), (o["Model"]?.ToString() ?? "").Trim());
            }
            catch (Exception ex) { AppLogger.Debug($"ComputerName: {ex.Message}"); }
            return ("", "");
        }

        private void BuildClientReport(string path)
        {
            PdfKit.EnsureFontResolver();
            var doc = new PdfSharp.Pdf.PdfDocument();
            doc.Info.Title = P("Health report");
            doc.Info.Creator = "SMD Win";
            const double W = 595, H = 842, M = 40;
            var page = doc.AddPage();
            page.Width = PdfSharp.Drawing.XUnitPt.FromPoint(W);
            page.Height = PdfSharp.Drawing.XUnitPt.FromPoint(H);
            var g = PdfSharp.Drawing.XGraphics.FromPdfPage(page);
            g.DrawRectangle(PdfSharp.Drawing.XBrushes.White, 0, 0, W, H);

            var (maker, model) = ComputerName();
            string device = string.Join(" ", new[] { maker, model }.Where(x => x.Length > 0 && !x.Contains("To be filled", StringComparison.OrdinalIgnoreCase)));
            if (device.Length == 0) device = Environment.MachineName;
            var right = new List<string> { DateTime.Now.ToString("dd.MM.yyyy HH:mm") };
            if (ReportBranding.NameAndPhone.Length > 0) right.Add(ReportBranding.NameAndPhone);
            double y = PdfKit.Header(g, W, M, 34, P("Health report"), device, _txtVerdictName.Text, right);

            // the two halves, one row per category: state badge · name · what was found
            var fName = PdfKit.F(10.5, true); var fText = PdfKit.F(9);
            double colW = (W - 2 * M - 14) / 2;
            double yEnd = y;
            for (int hi = 0; hi < 2; hi++)
            {
                var half = _halves[hi];
                double x = M + hi * (colW + 14), cy = y;
                g.DrawString((half.Hardware ? P("Hardware") : P("Software")).ToUpperInvariant(), PdfKit.F(8, true), PdfKit.B(PdfKit.Ink3), x, cy + 8);
                cy += 16;
                foreach (var cc in half.Cards)
                {
                    string st = StateOf(cc);
                    if (st == "skip") continue;
                    var (fg, bg, kind) = st switch
                    {
                        "bad"  => (PdfKit.Problem, PdfKit.ProblemSoft, "x"),
                        "warn" => (PdfKit.Check, PdfKit.CheckSoft, "!"),
                        "ok"   => (PdfKit.Good, PdfKit.GoodSoft, "ok"),
                        _      => (PdfKit.Unknown, PdfKit.UnknownSoft, "!"),
                    };
                    string text = cc.Headline.Text;
                    var lines = PdfKit.Wrap(g, text, fText, colW - 44).Take(3).ToList();
                    double h = 24 + lines.Count * 11.5;
                    PdfKit.Card(g, x, cy, colW, h);
                    PdfKit.CheckBadge(g, x + 17, cy + 17, 8, fg, bg, kind);
                    g.DrawString(P(cc.Cat.Title), fName, PdfKit.B(PdfKit.Ink), x + 32, cy + 20);
                    double ly = cy + 33;
                    foreach (var l in lines) { g.DrawString(l, fText, PdfKit.B(st is "bad" or "warn" ? fg : PdfKit.Ink2), x + 32, ly); ly += 11.5; }
                    cy += h + 6;
                }
                yEnd = Math.Max(yEnd, cy);
            }

            // what to do: the advice for every check that is not fine, most serious first
            y = yEnd + 10;
            var todo = _rows.Values.Where(r => !r.Skip && r.Severity is Sev.Critical or Sev.Warning && !r.NotTested)
                                   .OrderByDescending(r => r.Severity == Sev.Critical).ToList();
            g.DrawString(P("Recommendations").ToUpperInvariant(), PdfKit.F(8, true), PdfKit.B(PdfKit.Ink3), M, y + 8);
            y += 18;
            if (todo.Count == 0)
                g.DrawString(P("Nothing needs to be done — the computer is in good order."), PdfKit.F(10), PdfKit.B(PdfKit.Good), M, y + 10);
            int n = 1;
            foreach (var r in todo)
            {
                string why = r.Tip.Length > 0 ? r.Tip : Advice.TryGetValue(r.Phase, out var a) ? P(a) : r.Summary;
                var lines = PdfKit.Wrap(g, $"{r.Name}: {why}", PdfKit.F(9.5), W - 2 * M - 22);
                if (y + lines.Count * 12.5 > H - 60) break;
                PdfKit.Dot(g, M + 6, y + 6.5, 3.2, r.Severity == Sev.Critical ? PdfKit.Problem : PdfKit.Check);
                foreach (var l in lines) { g.DrawString(l, PdfKit.F(9.5), PdfKit.B(PdfKit.Ink), M + 18, y + 10); y += 12.5; }
                y += 4; n++;
            }
            string footL = ReportBranding.Workshop.Length > 0 ? $"{ReportBranding.Workshop} · {P("made with SMD Win")}" : P("Generated by SMD Win");
            PdfKit.Footer(g, W, H, M, footL, P("Nothing was changed on the computer during the check."));
            doc.Save(path);
        }
    }
}