using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using SMDWin.Services;

using Brushes     = System.Windows.Media.Brushes;
using Orientation = System.Windows.Controls.Orientation;
using TextBox     = System.Windows.Controls.TextBox;
using Button      = System.Windows.Controls.Button;

namespace SMDWin.Views.Net
{
    public class NetTraceroutePage : NetToolPage
    {
        private const int ProbesPerHop = 3;
        private const int MaxHops = 30;

        private TextBox   _txtHost   = null!;
        private TextBlock _txtStatus = null!;
        private DataGrid  _grid      = null!;
        private Button    _btnStart  = null!;
        private Button    _btnStop   = null!;
        private CancellationTokenSource? _traceCts;

        private sealed class TraceHop : INotifyPropertyChanged
        {
            private string _host = "", _role = "", _owner = "";
            public string Role     { get => _role;  set { _role = value;  PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Role))); } }
            public string Owner    { get => _owner; set { _owner = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Owner))); } }
            public double? Ms      { get; set; }
            public bool   IsTarget { get; set; }
            public int    Hop      { get; set; }
            public string Ip       { get; set; } = "";
            public string Host     { get => _host; set { _host = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Host))); } }
            public string Loss     { get; set; } = "";
            public string Rtt      { get; set; } = "";
            public string RttColor { get; set; } = "";
            public event PropertyChangedEventHandler? PropertyChanged;
        }

        public NetTraceroutePage()
        {
            NetWindowHelper.SetupWindow(this, "Traceroute — SMDWin", 720, 560);
            Content = BuildUI();
            Closed += (_, _) => { _traceCts?.Cancel(); };
        }

        // the colour of a state from the theme, as hex text for the column converter
        private static string StatusHex(string brushKey)
            => NetWindowHelper.Res(brushKey) is System.Windows.Media.SolidColorBrush b ? b.Color.ToString() : "";

        private UIElement BuildUI()
        {
            var root = new Grid { Margin = new Thickness(20, 16, 20, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                       // antet
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                       // stare
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                       // chart + map
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });   // tabel

            var header = NetWindowHelper.ToolHeader(
                LanguageService.S("NetTools", "TracerouteTitle", "Traceroute"),
                LanguageService.S("NetTools", "TracerouteDesc", "Trace the network path to a host, hop by hop"),
                out var actions);
            actions.Children.Add(NetWindowHelper.HeaderLabel(LanguageService.S("NetTools", "HostIpLabel", "Host / IP:")));
            _txtHost = NetWindowHelper.HeaderBox("8.8.8.8", 190);
            _txtHost.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) StartTrace_Click(s, new RoutedEventArgs()); };
            actions.Children.Add(_txtHost);
            _btnStart = NetWindowHelper.PrimaryButton("▶ " + LanguageService.S("NetTools", "TraceButton", "Trace"));
            _btnStop  = NetWindowHelper.DangerButton("■ " + LanguageService.S("Common", "Stop", "Stop"));
            _btnStop.IsEnabled = false;
            _btnStart.Click += StartTrace_Click;
            _btnStop.Click  += StopTrace_Click;
            actions.Children.Add(NetWindowHelper.MakeStartStopToggle(_btnStart, _btnStop));
            Grid.SetRow(header, 0); root.Children.Add(header);
            NetWindowHelper.MakeDraggable(header, this);

            _txtStatus = NetWindowHelper.StatusText(LanguageService.S("NetTools", "EnterHostTraceHint", "Enter a host and press Trace."));
            Grid.SetRow(_txtStatus, 1); root.Children.Add(_txtStatus);

            var gridBorder = NetWindowHelper.ContentCard(null!);
            _grid = NetWindowHelper.StandardDataGrid();
            _grid.Columns.Add(new DataGridTextColumn { Header = "#",        Binding = new System.Windows.Data.Binding("Hop"),  Width = new DataGridLength(40) });
            _grid.Columns.Add(new DataGridTextColumn { Header = "IP",       Binding = new System.Windows.Data.Binding("Ip"),   Width = new DataGridLength(130) });
            _grid.Columns.Add(new DataGridTextColumn { Header = "Hostname", Binding = new System.Windows.Data.Binding("Host"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            _grid.Columns.Add(new DataGridTextColumn { Header = MainWindow.PT("What it is"), Binding = new System.Windows.Data.Binding("Role"), Width = new DataGridLength(1, DataGridLengthUnitType.Star), FontWeight = FontWeights.SemiBold });
            _grid.Columns.Add(new DataGridTextColumn { Header = MainWindow.PT("Owner · place"), Binding = new System.Windows.Data.Binding("Owner"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            _grid.Columns.Add(new DataGridTextColumn { Header = LanguageService.S("NetTools", "TraceLossColumn", "Loss"), Binding = new System.Windows.Data.Binding("Loss"), Width = new DataGridLength(70) });

            var rttCol = new DataGridTemplateColumn { Header = LanguageService.S("NetTools", "TraceRttColumn", "Time (avg)"), Width = new DataGridLength(110) };
            var rttTpl = new DataTemplate();
            var rttFef = new FrameworkElementFactory(typeof(TextBlock));
            rttFef.SetBinding(TextBlock.TextProperty,       new System.Windows.Data.Binding("Rtt"));
            rttFef.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("RttColor") { Converter = new NetStringToBrushConverter() });
            rttFef.SetValue(TextBlock.FontWeightProperty,  FontWeights.SemiBold);
            rttFef.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            rttFef.SetValue(TextBlock.MarginProperty, new Thickness(4, 0, 0, 0));
            rttTpl.VisualTree = rttFef; rttCol.CellTemplate = rttTpl;
            _grid.Columns.Add(rttCol);
            var placeholder = NetWindowHelper.MakePlaceholder(MainWindow.PT("Type a site or an address and press Trace — every router on the way appears here, with what it is (your router, your provider, the internet) and where it is."), "🌐");
            NetWindowHelper.ShowWhenEmpty(_grid, placeholder);
            var gridWrap = new Grid();
            gridWrap.Children.Add(_grid);
            gridWrap.Children.Add(placeholder);
            var withHead = new Grid();
            withHead.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            withHead.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            withHead.Children.Add(NetWindowHelper.CardHead("Route", MainWindow.PT("Every router on the way, in order"), "M4 6h16 M4 12h16 M4 18h10"));
            Grid.SetRow(gridWrap, 1); withHead.Children.Add(gridWrap);
            gridBorder.Child = withHead;
            Grid.SetRow(gridBorder, 3); root.Children.Add(gridBorder);

            // the time to each hop (where the delay comes from) and the map of the route, side by side
            var visuals = new Grid { Height = 240, Margin = new Thickness(0, 0, 0, 12) };
            visuals.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            visuals.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            visuals.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
            _chart = new HopChart();
            var chartCard = NetWindowHelper.CardWithHead("Delay", MainWindow.PT("Time to each hop"), _chart, "M3 17l6-6 4 4 8-8");
            visuals.Children.Add(chartCard);
            _map = new WorldMapView { EmptyText = MainWindow.PT("The places of the route appear here — private addresses (your router, your provider's network) have no place.") };
            _btnOnline = NetWindowHelper.SecondaryButton(MainWindow.PT("Owners and cities (online)"));
            _btnOnline.Click += async (_, _) => await OnlineLookupAsync(askFirst: true);
            var mapCard = NetWindowHelper.CardWithHead("Map", MainWindow.PT("Where the route goes (approximate)"), _map, "M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20z M2 12h20", _btnOnline);
            Grid.SetColumn(mapCard, 2); visuals.Children.Add(mapCard);
            Grid.SetRow(visuals, 2); root.Children.Add(visuals);
            return root;
        }

        private static string FormatMs(double ms) => ms < 10 ? $"{ms:0.0} ms" : $"{ms:0} ms";

        public override bool SelfTestStart() { StartTrace_Click(this, new RoutedEventArgs()); return true; }
        public override void SelfTestStop() => StopTrace_Click(this, new RoutedEventArgs());

        private async void StartTrace_Click(object s, RoutedEventArgs e)
        {
            _traceCts?.Cancel();
            _traceCts = new CancellationTokenSource();
            var ct = _traceCts.Token;
            string host = _txtHost.Text.Trim();
            if (string.IsNullOrEmpty(host)) return;

            _btnStart.IsEnabled = false; _btnStop.IsEnabled = true;
            _txtStatus.Text = string.Format(LanguageService.S("NetTools", "TracingHostFmt", "Tracing {0}…"), host);
            var hops = new ObservableCollection<TraceHop>();
            _grid.ItemsSource = hops;
            string okHex = StatusHex("StatusOkBrush"), warnHex = StatusHex("StatusWarnBrush"), critHex = StatusHex("StatusCritBrush"), naHex = StatusHex("StatusNaBrush");
            bool reached = false;
            double lastRtt = 0;
            string? gateway = DefaultGateway();
            bool sawPublic = false;
            _hops = hops;
            RefreshVisuals(hops);

            try
            {
                await System.Threading.Tasks.Task.Run(async () =>
                {
                    int silent = 0;
                    for (int ttl = 1; ttl <= MaxHops && !ct.IsCancellationRequested; ttl++)
                    {
                        // each hop is measured several times; RoundtripTime is 0 for "TTL expired" replies, so an own clock is used
                        var times = new List<double>();
                        string ip = "*";
                        bool done = false;
                        for (int probe = 0; probe < ProbesPerHop && !ct.IsCancellationRequested; probe++)
                        {
                            using var ping = new Ping();
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            PingReply? reply = null;
                            try { reply = await ping.SendPingAsync(host, 2500, new byte[32], new PingOptions(ttl, true)); }
                            catch (Exception ex) when (ex is PingException or System.Net.Sockets.SocketException or InvalidOperationException)
                            {
                                AppLogger.Debug($"Traceroute {host} ttl {ttl}: {ex.Message}");
                            }
                            sw.Stop();
                            if (reply != null && reply.Status is IPStatus.Success or IPStatus.TtlExpired)
                            {
                                if (reply.Address != null) ip = reply.Address.ToString();
                                times.Add(reply.RoundtripTime > 0 ? reply.RoundtripTime : sw.Elapsed.TotalMilliseconds);
                                if (reply.Status == IPStatus.Success) done = true;
                            }
                        }
                        if (ct.IsCancellationRequested) break;

                        double avg = times.Count > 0 ? times.Average() : 0;
                        int lossPct = (int)Math.Round((ProbesPerHop - times.Count) * 100.0 / ProbesPerHop);
                        var hop = new TraceHop
                        {
                            Hop = ttl, Ip = ip, Host = ip == "*" ? "" : "—",   // the name replaces the dash when it arrives
                            Loss = $"{lossPct}%",
                            Rtt = times.Count > 0 ? FormatMs(avg) : "*",
                            RttColor = times.Count == 0 ? naHex : avg > 150 ? critHex : avg > 60 ? warnHex : okHex,
                            Ms = times.Count > 0 ? avg : null,
                            IsTarget = done,
                        };
                        hop.Role = RoleOf(hop, gateway, ref sawPublic);
                        if (ip == "*") hop.Host = MainWindow.PT("no answer to this test — normal when the next hops answer");
                        hop.Owner = OfflineOwner(ip);
                        await Dispatcher.InvokeAsync(() => { hops.Add(hop); RefreshVisuals(hops); });
                        silent = times.Count == 0 ? silent + 1 : 0;
                        if (times.Count > 0) lastRtt = avg;
                        if (ip != "*") _ = ResolveHostAsync(hop, ip, ct);   // the names are filled in as they arrive, without stopping the trace
                        if (done) { reached = true; break; }
                        if (silent >= 8) break;
                    }
                }, ct);
            }
            catch (OperationCanceledException) { AppLogger.Debug("Traceroute: stopped"); }
            catch (Exception ex) { AppLogger.Warning(ex, "Traceroute " + host); }

            _txtStatus.Text = ct.IsCancellationRequested
                ? LanguageService.S("NetTools", "TraceStopped", "Stopped.")
                : reached
                    ? string.Format(LanguageService.S("NetTools", "TraceCompleteFmt", "Complete — {0} hops."), hops.Count) + $"  ·  {FormatMs(lastRtt)}"
                    : string.Format(LanguageService.S("NetTools", "TraceNotReachedFmt", "Stopped after {0} hops — the host did not answer."), hops.Count);
            if (!ct.IsCancellationRequested && Conclusion(hops, reached) is { Length: > 0 } verdict)
                _txtStatus.Text += "   " + verdict;
            _btnStart.IsEnabled = true; _btnStop.IsEnabled = false;
            if (SettingsService.Current.NetOnlineIpInfo && !ct.IsCancellationRequested) await OnlineLookupAsync(askFirst: false);
        }

        // ── what each hop is, the chart, the map ────────────────────────────────────────────────────────────────

        private HopChart _chart = null!;
        private WorldMapView _map = null!;
        private Button _btnOnline = null!;
        private ObservableCollection<TraceHop>? _hops;

        private static string? DefaultGateway()
        {
            try
            {
                return System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().GatewayAddresses)
                    .Select(g => g.Address)
                    .FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !a.Equals(System.Net.IPAddress.Any))?.ToString();
            }
            catch (Exception ex) { AppLogger.Debug($"Traceroute gateway: {ex.Message}"); return null; }
        }

        /// <summary>Which part of the path a hop belongs to, in plain words.</summary>
        private static string RoleOf(TraceHop hop, string? gateway, ref bool sawPublic)
        {
            if (hop.Ip == "*") return MainWindow.PT("No answer");
            if (!System.Net.IPAddress.TryParse(hop.Ip, out var a)) return "";
            if (hop.Ip == gateway || (hop.Hop == 1 && NetRouteInfo.IsPrivate(a))) return MainWindow.PT("Your router");
            if (hop.IsTarget)
                return NetRouteInfo.WellKnown(hop.Ip) is { } wk ? MainWindow.PT("Destination") + " — " + wk : MainWindow.PT("Destination");
            if (NetRouteInfo.IsPrivate(a) || NetRouteInfo.IsCarrierNat(a))
                return sawPublic ? MainWindow.PT("Private network on the way") : MainWindow.PT("Your provider's network (ISP)");
            if (!sawPublic) { sawPublic = true; return MainWindow.PT("Provider's exit to the internet"); }
            return MainWindow.PT("Internet");
        }

        private static string OfflineOwner(string ip)
        {
            if (ip == "*" || !System.Net.IPAddress.TryParse(ip, out var a)) return "";
            if (NetRouteInfo.IsPrivate(a) || NetRouteInfo.IsCarrierNat(a))
                return MainWindow.PT("private address (not on the internet)");
            return GeoIpService.CountryDisplay(ip);
        }

        /// <summary>
        /// Hops whose looked-up city cannot be true: the time says the server is close, the place says it is far (a company
        /// that answers from many cities under one address — "anycast" — is listed at its head office, e.g. Cloudflare in
        /// San Francisco while it answers from Bucharest in 16 ms). Light in fibre covers about 100 km per ms of round trip.
        /// </summary>
        private readonly HashSet<int> _nearbyHops = new();

        private static double Km(double lat1, double lon1, double lat2, double lon2)
        {
            double r = Math.PI / 180, dLat = (lat2 - lat1) * r, dLon = (lon2 - lon1) * r;
            double h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(lat1 * r) * Math.Cos(lat2 * r) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 6371 * 2 * Math.Asin(Math.Min(1, Math.Sqrt(h)));
        }

        private void RefreshVisuals(IEnumerable<TraceHop> hops)
        {
            var list = hops.ToList();
            _chart.SetHops(list.Select(h => (h.Hop, h.Ms)));
            var pts = new List<WorldMapView.MapPoint>();
            _nearbyHops.Clear();
            (NetRouteInfo.Place P, double Ms)? anchor = null;   // the first located hop: where the route leaves the provider
            foreach (var h in list)
            {
                if (h.Ip == "*") continue;
                if (NetRouteInfo.Locate(h.Ip, h.Host) is not { } place) continue;
                if (anchor is { } an && h.Ms is double ms)
                {
                    double reach = Math.Max(0, ms - an.Ms) * 100 + 300;
                    if (Km(an.P.Lat, an.P.Lon, place.Lat, place.Lon) > Math.Max(1000, reach * 1.5))
                    {
                        _nearbyHops.Add(h.Hop);
                        place = new NetRouteInfo.Place(an.P.Lat, an.P.Lon, an.P.Label, an.P.Precise);
                    }
                }
                anchor ??= h.Ms is double m0 ? (place, m0) : null;
                pts.Add(new WorldMapView.MapPoint(place.Lat, place.Lon, $"{h.Hop} · {place.Label}", place.Precise, h.IsTarget));
            }
            _map.SetPoints(pts);
        }

        /// <summary>One sentence about the route: is it fine, and where does most of the delay come from.</summary>
        private static string Conclusion(IList<TraceHop> hops, bool reached)
        {
            if (!reached) return MainWindow.PT("The destination did not answer — it may block this test (many servers do), or the route stops at the last hop that answered.");
            var jump = HopChart.BiggestJump(hops.Select(h => (h.Hop, h.Ms)).ToList());
            var last = hops.LastOrDefault();
            string verdict = last?.Ms is double ms && ms > 150 ? MainWindow.PT("The route is slow.") : MainWindow.PT("The route is fine.");
            if (jump is { } j && j.Delta >= 15)
            {
                // 21.12: a jump counts only when it PERSISTS to the destination. A router that answers this test slowly but passes
                // traffic on fast (its later hops and the destination are quicker) is just slow to reply, not a delay on the route.
                var to = hops.FirstOrDefault(h => h.Hop == j.To);
                double destMs = last?.Ms ?? 0;
                var after = hops.Where(h => h.Hop > j.To && h.Ms is double).Select(h => h.Ms!.Value).ToList();
                bool persists = to?.Ms is double atJump && destMs >= atJump * 0.8 && (after.Count == 0 || after.Min() >= atJump * 0.7);
                if (persists)
                    verdict += " " + MainWindow.PT("Most of the delay is added at hop {0} ({1}, +{2} ms).", j.To, to?.Role ?? "", j.Delta.ToString("0"));
                else
                    verdict += " " + MainWindow.PT("Hop {0} answers slowly, but the hops after it are faster — that router only replies slowly to this test; it does not slow the route.", j.To);
            }
            return verdict;
        }

        /// <summary>The owner and city of each public hop from ipinfo.io — asked once, then remembered in Settings.</summary>
        private async System.Threading.Tasks.Task OnlineLookupAsync(bool askFirst)
        {
            if (_hops == null || _hops.Count == 0) return;
            if (!SettingsService.Current.NetOnlineIpInfo)
            {
                if (!askFirst) return;
                if (!NetConsent.AskOnlineLookup(this)) return;
            }
            _btnOnline.IsEnabled = false;
            try
            {
                var hops = _hops.ToList();
                await NetRouteInfo.LookupOnlineAsync(hops.Select(h => h.Ip), CancellationToken.None);
                RefreshVisuals(hops);   // first: it finds the hops whose looked-up city is too far for their time
                string? provider = null;
                foreach (var h in hops)
                    if (NetRouteInfo.Online(h.Ip) is { } o)
                    {
                        provider ??= o.Org;
                        string where = _nearbyHops.Contains(h.Hop) ? MainWindow.PT("a server near you (the company answers from many cities)")
                                     : string.IsNullOrEmpty(o.City) ? "" : $"{o.City}, {o.Country}";
                        h.Owner = string.Join(" · ", new[] { o.Org, where }.Where(x => x.Length > 0));
                    }
                // the private hops after your router belong to the provider that owns the first public hop
                if (provider != null)
                    foreach (var h in hops.Where(h => h.Role == MainWindow.PT("Your provider's network (ISP)")))
                        h.Owner = MainWindow.PT("{0} · internal network", provider);
            }
            catch (Exception ex) { AppLogger.Debug($"Traceroute online lookup: {ex.Message}"); }
            finally { _btnOnline.IsEnabled = true; }
        }


        private async System.Threading.Tasks.Task ResolveHostAsync(TraceHop hop, string ip, CancellationToken ct)
        {
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(3000);
                var entry = await System.Net.Dns.GetHostEntryAsync(ip, limit.Token);
                if (!string.IsNullOrWhiteSpace(entry.HostName) && entry.HostName != ip)
                    await Dispatcher.InvokeAsync(() => hop.Host = entry.HostName);
            }
            catch (Exception ex) when (ex is OperationCanceledException or System.Net.Sockets.SocketException)
            {
                AppLogger.Debug($"Traceroute: no name for {ip}");
            }
        }

        private void StopTrace_Click(object s, RoutedEventArgs e) => _traceCts?.Cancel();
    }
}
