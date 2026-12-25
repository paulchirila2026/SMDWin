using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SMDWin.Models;
using SMDWin.Services;

using Orientation = System.Windows.Controls.Orientation;
using TextBox     = System.Windows.Controls.TextBox;
using Button               = System.Windows.Controls.Button;

namespace SMDWin.Views.Net
{
    public class NetPortScanPage : NetToolPage
    {
        private TextBox   _txtHost      = null!;
        private TextBox   _txtPortStart = null!;
        private TextBox   _txtPortStop  = null!;
        private TextBlock _txtStatus    = null!;
        private DataGrid  _grid         = null!;
        private Button    _btnScan      = null!;
        private Button    _btnStop      = null!;
        private CancellationTokenSource? _cts;
        // a generation number, as in the LAN scan — a Stop quickly followed by a new Scan does not let the old scan's
        // state/text overwrite the new scan.
        private int _scanGeneration;

        public NetPortScanPage()
        {
            NetWindowHelper.SetupWindow(this, "Port Scanner — SMDWin", 740, 560);
            Content = BuildUI();
                        Closed += (_, _) => _cts?.Cancel();
        }

        private UIElement BuildUI()
        {
            var root = NetWindowHelper.BuildWindowRoot(
                "Port Scanner",
                MainWindow.PT("TCP port scan on any host (max 5 000 ports per scan)"),
                out var header);

            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var actions = NetWindowHelper.GetActionPanel(header);
            // the fields in the header (the same position as in the other tools), then Scan / Stop
            void Lbl(string t) => actions.Children.Add(NetWindowHelper.HeaderLabel(t));
            TextBox Box(string v, double w)
            {
                var tb = NetWindowHelper.HeaderBox(v, w);
                actions.Children.Add(tb); return tb;
            }
            Lbl("Host:"); _txtHost = Box("127.0.0.1", 130);
            Lbl("Ports:"); _txtPortStart = Box("1", 56);
            Lbl("–"); _txtPortStop  = Box("1024", 56);
            _btnScan = NetWindowHelper.PrimaryButton("▶ Scan", MainWindow.PT("Start TCP port scan on the specified host"));
            _btnStop = NetWindowHelper.DangerButton("■ Stop", MainWindow.PT("Stop the current port scan"));
            _btnScan.Click += ScanRun_Click;
            _btnStop.Click += ScanStop_Click;
            _btnStop.IsEnabled = false;   // the toggle shows Scan until a scan runs
            actions.Children.Add(NetWindowHelper.MakeStartStopToggle(_btnScan, _btnStop));
            NetWindowHelper.AddCloseButton(this, actions);
            Grid.SetRow(header, 0); root.Children.Add(header);
            NetWindowHelper.MakeDraggable(header, this);

            // quick choices: who to scan and which ports, without typing ranges
            var presets = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            presets.Children.Add(NetWindowHelper.HeaderLabel(MainWindow.PT("Quick:")));
            void Preset(string label, Func<string?> host, int a, int b, int[]? list)
            {
                var btn = NetWindowHelper.SecondaryButton(label);
                btn.Margin = new Thickness(0, 0, 6, 0);
                btn.Click += (_, _) =>
                {
                    if (host() is { } h) _txtHost.Text = h;
                    _txtPortStart.Text = a.ToString(); _txtPortStop.Text = b.ToString();
                    _presetPorts = list;
                    ScanRun_Click(btn, new RoutedEventArgs());
                };
                presets.Children.Add(btn);
            }
            Preset(MainWindow.PT("This PC · common ports"), () => "127.0.0.1", 1, 65535, PortKnowledge.Common);
            Preset(MainWindow.PT("Router · common ports"), DefaultGateway, 1, 65535, PortKnowledge.Common);
            Preset(MainWindow.PT("Printer / camera"), () => null, 1, 65535, PortKnowledge.PrinterCamera);
            Preset(MainWindow.PT("Ports 1–1024"), () => null, 1, 1024, null);
            Grid.SetRow(presets, 1); root.Children.Add(presets);

            var statusRow = new DockPanel();
            _bar = new System.Windows.Controls.ProgressBar { Width = 180, Height = 4, Minimum = 0, Maximum = 1, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            DockPanel.SetDock(_bar, Dock.Right); statusRow.Children.Add(_bar);
            _txtStatus = NetWindowHelper.StatusText(MainWindow.PT("Choose a quick option, or type a host and a port range and press Scan."));
            statusRow.Children.Add(_txtStatus);
            Grid.SetRow(statusRow, 2); root.Children.Add(statusRow);

            var gridBorder = NetWindowHelper.ContentCard(null!);
            _grid = NetWindowHelper.StandardDataGrid();
            _grid.Columns.Add(new DataGridTextColumn { Header = "Port",     Binding = new System.Windows.Data.Binding("PortDisplay"), Width = new DataGridLength(65) });

            var riskCol = new DataGridTemplateColumn { Header = MainWindow.PT("Attention"), Width = new DataGridLength(110) };
            var riskTpl = new DataTemplate();
            var rf = new FrameworkElementFactory(typeof(TextBlock));
            rf.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("RiskText"));
            rf.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("RiskHex") { Converter = new NetStringToBrushConverter() });
            rf.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            rf.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            riskTpl.VisualTree = rf; riskCol.CellTemplate = riskTpl;
            _grid.Columns.Add(riskCol);
            var meaningCol = new DataGridTextColumn { Header = MainWindow.PT("What it is"), Binding = new System.Windows.Data.Binding("Meaning"), Width = new DataGridLength(2, DataGridLengthUnitType.Star) };
            var wrap = new Style(typeof(TextBlock));
            wrap.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            wrap.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("Meaning")));
            wrap.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
            meaningCol.ElementStyle = wrap;
            _grid.Columns.Add(meaningCol);
            _grid.Columns.Add(new DataGridTextColumn { Header = MainWindow.PT("Program"), Binding = new System.Windows.Data.Binding("Program"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            // a button on the rows that can be closed from here (the old "Simple TCP/IP Services": ports 7, 9, 13, 17, 19)
            var actCol = new DataGridTemplateColumn { Header = "", Width = new DataGridLength(110) };
            var actTpl = new DataTemplate();
            var bf = new FrameworkElementFactory(typeof(Button));
            bf.SetValue(Button.ContentProperty, MainWindow.PT("Turn off…"));
            bf.SetValue(Button.PaddingProperty, new Thickness(10, 2, 10, 2));
            bf.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bf.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonStyle");
            bf.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("CanTurnOff") { Converter = new System.Windows.Controls.BooleanToVisibilityConverter() });
            bf.AddHandler(Button.ClickEvent, new RoutedEventHandler(TurnOffSimpleTcp_Click));
            actTpl.VisualTree = bf; actCol.CellTemplate = actTpl;
            _grid.Columns.Add(actCol);
            var _ph = new NetIntroCard("\uE72E", MainWindow.PT("Open ports"),
                MainWindow.PT("Checks which TCP ports of a device answer — each open port is a door a program keeps open. For each one: what it usually is, whether it deserves attention and, on this PC, which program opened it."),
                MainWindow.PT("Common ports: a few seconds"), MainWindow.PT("1–1024: under a minute"));
            NetWindowHelper.ShowWhenEmpty(_grid, _ph);
            var _gridWrap = new Grid();
            _gridWrap.Children.Add(_grid);
            _gridWrap.Children.Add(_ph);
            {
                var withHead = new Grid();
                withHead.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                withHead.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                withHead.Children.Add(NetWindowHelper.CardHead("Open ports", MainWindow.PT("TCP ports that answered"), "M6 11h12v10H6z M9 11V7a3 3 0 0 1 6 0v4"));
                Grid.SetRow(_gridWrap, 1); withHead.Children.Add(_gridWrap);
                gridBorder.Child = withHead;
            }
            Grid.SetRow(gridBorder, 3); root.Children.Add(gridBorder);
            return root;
        }

        public override bool SelfTestStart() { ScanRun_Click(this, new RoutedEventArgs()); return true; }
        public override void SelfTestStop() { if (_cts != null && !_cts.IsCancellationRequested) ScanStop_Click(this, new RoutedEventArgs()); }

        private async void ScanRun_Click(object s, RoutedEventArgs e)
        {
            var oldCts = _cts;
            oldCts?.Cancel();
            int myGen = ++_scanGeneration;
            var cts = new CancellationTokenSource();
            _cts = cts;
            if (oldCts != null)
                _ = Task.Run(async () => { try { await Task.Delay(500); } catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); } oldCts.Dispose(); });
            string host = _txtHost.Text.Trim();
            if (!int.TryParse(_txtPortStart.Text, out int pStart)) pStart = 1;
            if (!int.TryParse(_txtPortStop.Text,  out int pStop))  pStop  = 1024;
            pStart = Math.Max(1, Math.Min(65535, pStart));
            pStop  = Math.Max(pStart, Math.Min(65535, pStop));
            var list = _presetPorts; _presetPorts = null;
            if (list == null && pStop - pStart > 5000) { NetWindowHelper.ShowInfo(MainWindow.PT("Max 5 000 ports per scan."), "SMD Win", this); return; }
            var listeners = IsThisPc(host) ? ListeningPrograms() : new System.Collections.Generic.Dictionary<int, string>();

            _btnScan.IsEnabled = false; _btnStop.IsEnabled = true;
            int total = list?.Length ?? pStop - pStart + 1;
            _txtStatus.Text = list != null ? MainWindow.PT("Checking {0} common ports of {1}…", total, host) : MainWindow.PTF($"Scanning {host} ports {pStart}–{pStop}…");
            var results = new ObservableCollection<PortScanResult>();
            _grid.ItemsSource = results;
            int scanned = 0;
            _bar.Value = 0; _bar.Visibility = Visibility.Visible;
            var progress = new Progress<PortScanResult>(r => {
                if (myGen != _scanGeneration) return;   // an older scan — ignored
                if (r.IsOpen)
                {
                    Describe(r, listeners);
                    int i = 0; while (i < results.Count && results[i].Port < r.Port) i++;
                    results.Insert(i, r);
                }
                scanned++;
                _bar.Value = (double)scanned / Math.Max(1, total);
                if (scanned % 25 == 0 || scanned == total)
                    _txtStatus.Text = MainWindow.PTF($"Scanned {scanned}/{total} — {results.Count} open");
            });
            try
            {
                await new NetworkTrafficService().ScanPortsAsync(host, pStart, pStop, progress, cts.Token, list);
                if (myGen != _scanGeneration) return;    // a new scan started in the meantime
                _txtStatus.Text = Summary(results, total);
            }
            catch (OperationCanceledException)
            {
                if (myGen == _scanGeneration) _txtStatus.Text = LanguageService.S("Network", "ScanStopped");
            }
            finally
            {
                if (myGen == _scanGeneration) { _btnScan.IsEnabled = true; _btnStop.IsEnabled = false; _bar.Visibility = Visibility.Collapsed; }
            }
        }

        private System.Windows.Controls.ProgressBar _bar = null!;
        private int[]? _presetPorts;

        /// <summary>Stops the "Simple TCP/IP Services" Windows service (simptcp) and sets it to Disabled; then scans again.</summary>
        private async void TurnOffSimpleTcp_Click(object sender, RoutedEventArgs e)
        {
            var owner = Window.GetWindow(this);
            string text = MainWindow.PT("Ports 7, 9, 13, 17 and 19 come from \"Simple TCP/IP Services\", an old Windows feature that nothing uses today. Stop it and keep it off? (It can be turned on again from Windows Services.)");
            var ok = owner != null
                ? System.Windows.MessageBox.Show(owner, text, "SMD Win", MessageBoxButton.YesNo, MessageBoxImage.Question)
                : System.Windows.MessageBox.Show(text, "SMD Win", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ok != MessageBoxResult.Yes) return;
            try
            {
                await Task.Run(() =>
                {
                    foreach (var args in new[] { "stop simptcp", "config simptcp start= disabled" })
                    {
                        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SMDWin.Services.WinTool.Exe("sc.exe"), args) { CreateNoWindow = true, UseShellExecute = false });
                        p?.WaitForExit(15000);
                    }
                });
                AppLogger.Info("Ports: Simple TCP/IP Services (simptcp) stopped and disabled by the user");
            }
            catch (Exception ex) { AppLogger.Warning(ex, "Ports: turn off simptcp"); }
            ScanRun_Click(this, new RoutedEventArgs());
        }

        private static string? DefaultGateway()
        {
            try
            {
                return System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address)
                    .FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !a.Equals(System.Net.IPAddress.Any))?.ToString();
            }
            catch (Exception ex) { AppLogger.Debug($"Ports gateway: {ex.Message}"); return null; }
        }

        private static bool IsThisPc(string host)
        {
            if (host is "127.0.0.1" or "localhost" or "::1") return true;
            try
            {
                return System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses).Any(u => u.Address.ToString() == host);
            }
            catch { return false; }
        }

        /// <summary>Port → the program listening on it (this PC only), from the Windows connection table.</summary>
        private static System.Collections.Generic.Dictionary<int, string> ListeningPrograms()
        {
            var map = new System.Collections.Generic.Dictionary<int, string>();
            try
            {
                foreach (var c in TcpEStatsService.GetTcpConnectionsWithPid())
                {
                    if (!c.State.StartsWith("Listen", StringComparison.OrdinalIgnoreCase)) continue;
                    int colon = c.Local.LastIndexOf(':');
                    if (colon < 0 || !int.TryParse(c.Local[(colon + 1)..], out int port) || map.ContainsKey(port)) continue;
                    string name;
                    try { using var p = System.Diagnostics.Process.GetProcessById(c.Pid); name = c.Pid == 4 ? "System (Windows)" : p.ProcessName; }
                    catch { name = $"PID {c.Pid}"; }
                    map[port] = name;
                }
            }
            catch (Exception ex) { AppLogger.Debug($"Ports listeners: {ex.Message}"); }
            return map;
        }

        private static void Describe(PortScanResult r, System.Collections.Generic.Dictionary<int, string> listeners)
        {
            var info = PortKnowledge.Lookup(r.Port);
            r.Meaning = info is { } i ? MainWindow.PT(i.Meaning) : MainWindow.PT("Not a well-known port — the program column (this PC) or the device's manual tells what it is");
            int level = info?.Level ?? 1;
            r.RiskText = level switch { 2 => MainWindow.PT("Risky"), 1 => MainWindow.PT("Check"), _ => MainWindow.PT("Normal") };
            r.RiskHex = Hex(level switch { 2 => "StatusCritBrush", 1 => "StatusWarnBrush", _ => "StatusOkBrush" });
            if (listeners.TryGetValue(r.Port, out var prog)) r.Program = prog;
            r.CanTurnOff = (r.Port is 7 or 9 or 13 or 17 or 19) && string.Equals(r.Program, "TCPSVCS", StringComparison.OrdinalIgnoreCase);
        }

        private static string Hex(string key) => NetWindowHelper.Res(key) is SolidColorBrush b ? b.Color.ToString() : "";

        /// <summary>"Complete — 6 open: 1 risky, 2 to check, 3 normal."</summary>
        private static string Summary(System.Collections.Generic.IList<PortScanResult> open, int total)
        {
            if (open.Count == 0) return MainWindow.PT("Complete — no open ports out of {0}. Nothing answers from outside on these ports.", total);
            int risky = open.Count(r => r.RiskText == MainWindow.PT("Risky")), check = open.Count(r => r.RiskText == MainWindow.PT("Check"));
            return MainWindow.PT("Complete — {0} open out of {1}: {2} risky, {3} to check, {4} normal.", open.Count, total, risky, check, open.Count - risky - check);
        }

        private void ScanStop_Click(object s, RoutedEventArgs e)
        {
            if (!_btnStop.IsEnabled) return;   // the scan is over: "Stopping…" stayed under a finished result
            _cts?.Cancel(); _txtStatus.Text = LanguageService.S("Smart", "Stopping");
        }
    }
}
