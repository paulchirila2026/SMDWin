using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SMDWin.Services;

using Button            = System.Windows.Controls.Button;
using FontFamily        = System.Windows.Media.FontFamily;
using Orientation       = System.Windows.Controls.Orientation;
using TextBox           = System.Windows.Controls.TextBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace SMDWin.Views.Net
{
    /// <summary>
    /// DNS lookup: the host addresses, how long the resolution took, 4 pings with bars and the computer's DNS servers,
    /// on cards (not console text).
    /// </summary>
    public class NetDnsPage : NetToolPage
    {
        private const int PingCount = 4;

        private TextBox   _txtHost = null!;
        private Button    _btnLookup = null!;
        private TextBlock _tileName = null!, _tileResolve = null!, _tilePing = null!;
        private TextBlock _status = null!;
        private StackPanel _addresses = null!, _pings = null!, _resolvers = null!, _records = null!;
        private WorldMapView _map = null!;
        private Button _btnOnline = null!;
        private readonly List<(IPAddress Ip, TextBlock Owner)> _addrRows = new();
        private bool _busy;

        public NetDnsPage()
        {
            NetWindowHelper.SetupWindow(this, "DNS Lookup — SMDWin", 620, 500);
            Content = BuildUI();
            ShowResolvers();
        }

        private static string T(string key, string fallback) => LanguageService.S("NetTools", key, fallback);

        private static FontFamily Mono => System.Windows.Application.Current.TryFindResource("MonoFont") as FontFamily ?? new FontFamily("Consolas");

        private UIElement BuildUI()
        {
            var root = new Grid { Margin = new Thickness(20, 16, 20, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // antet
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // placute
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // stare

            var header = NetWindowHelper.ToolHeader(T("DnsLookupTitle", "DNS Lookup"),
                T("DnsLookupDesc", "DNS record lookup + ping for any domain or IP"), out var actions);
            actions.Children.Add(NetWindowHelper.HeaderLabel(T("HostIpLabel", "Host / IP:")));
            _txtHost = NetWindowHelper.HeaderBox("google.com", 190);
            _txtHost.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) Lookup_Click(s, new RoutedEventArgs()); };
            actions.Children.Add(_txtHost);
            _btnLookup = NetWindowHelper.PrimaryButton("🔍 " + T("LookupButton", "Lookup"), MainWindow.PT("Resolve DNS records and ping this host"));
            _btnLookup.Click += Lookup_Click;
            actions.Children.Add(_btnLookup);
            Grid.SetRow(header, 0); root.Children.Add(header);
            NetWindowHelper.MakeDraggable(header, this);

            // three tiles: name, resolve time, average ping
            var tiles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 10) };
            tiles.Children.Add(Tile(MainWindow.PT("Name"), out _tileName));
            tiles.Children.Add(Tile(MainWindow.PT("Resolved in"), out _tileResolve));
            tiles.Children.Add(Tile(MainWindow.PT("Average ping"), out _tilePing));
            Grid.SetRow(tiles, 1); root.Children.Add(tiles);

            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // left: where the name points (with owner and country), the other records, the map of the addresses
            var left = new Grid();
            _addresses = new StackPanel();
            _addresses.Children.Add(NetWindowHelper.Hint(MainWindow.PT("Type a site name (google.com) or an address and press Lookup: the addresses it points to, who owns them, the mail and name servers, how fast each DNS server answers and where the servers are.")));
            _btnOnline = NetWindowHelper.SecondaryButton(MainWindow.PT("Owners and cities (online)"));
            _btnOnline.Click += async (_, _) => { if (NetConsent.AskOnlineLookup(this)) await ShowOwnersAsync(); };
            _records = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            var addrBody = new StackPanel(); addrBody.Children.Add(_addresses); addrBody.Children.Add(_records);
            var addressCard = NetWindowHelper.CardWithHead(T("DnsAddressesCaption", "Addresses"), T("DnsAddressesName", "Where this name points"),
                new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = addrBody },
                "M12 2a10 10 0 1 0 0 20a10 10 0 0 0 0-20 M2 12h20 M12 2c3 3 3 17 0 20 M12 2c-3 3-3 17 0 20", _btnOnline);
            left.Children.Add(addressCard);
            _map = new WorldMapView { ConnectPoints = false, WholeWorld = true, EmptyText = MainWindow.PT("The servers' places appear here after Lookup (approximate).") };
            var mapCard = NetWindowHelper.CardWithHead("Map", MainWindow.PT("Where the servers are (approximate)"), _map, "M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20z M2 12h20");
            mapCard.MinHeight = 200;
            Grid.SetColumn(left, 0); body.Children.Add(left);

            // S170: the replies and the DNS servers side by side (narrower), the map below at a fixed share of the height —
            // the left card no longer pushes them around, and the map is always the whole world
            body.ColumnDefinitions[0].Width = new GridLength(0.9, GridUnitType.Star);
            body.ColumnDefinitions[2].Width = new GridLength(1.1, GridUnitType.Star);
            var right = new Grid();
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 200 });
            var pair = new Grid();
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            _pings = new StackPanel();
            _pings.Children.Add(NetWindowHelper.Hint(T("DnsPingHint", "After Lookup, each reply appears here with its time.")));
            var pingCard = NetWindowHelper.CardWithHead(T("DnsPingCaption", "Ping test"), string.Format(T("DnsPingNameFmt", "{0} replies, one after another"), PingCount),
                _pings, "M3 12h4l3-8 4 16 3-8h4");
            Grid.SetColumn(pingCard, 0); pair.Children.Add(pingCard);
            _resolvers = new StackPanel();
            var resolverCard = NetWindowHelper.CardWithHead(T("DnsResolverCaption", "Your DNS servers"), MainWindow.PT("DNS servers compared"),
                new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _resolvers }, "M4 6h16 M4 12h16 M4 18h10");
            Grid.SetColumn(resolverCard, 2); pair.Children.Add(resolverCard);
            pingCard.VerticalAlignment = VerticalAlignment.Stretch; resolverCard.VerticalAlignment = VerticalAlignment.Stretch;
            Grid.SetRow(pair, 0); right.Children.Add(pair);
            Grid.SetRow(mapCard, 2); right.Children.Add(mapCard);
            Grid.SetColumn(right, 2); body.Children.Add(right);
            Grid.SetRow(body, 2); root.Children.Add(body);

            _status = NetWindowHelper.StatusText(T("DnsEnterHostHint", "Enter a domain or IP and press Lookup…"));
            _status.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(_status, 3); root.Children.Add(_status);
            return root;
        }

        private static Border Tile(string caption, out TextBlock value)
        {
            var sp = new StackPanel();
            var cap = new TextBlock { Text = caption, FontSize = Ui.FontXS };
            cap.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            value = new TextBlock { Text = "—", FontSize = Ui.FontXXL, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) };
            value.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            sp.Children.Add(cap); sp.Children.Add(value);
            var card = NetWindowHelper.ContentCard(sp);
            card.Margin = new Thickness(0, 0, 10, 0);
            return card;
        }

        private static TextBlock Line(string text, string brushKey, double size, bool semibold = false, bool mono = false)
        {
            var tb = new TextBlock { Text = text, FontSize = size, FontWeight = semibold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
            if (mono) tb.FontFamily = Mono;
            tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            return tb;
        }

        private static Border Pill(string text, string brushKey)
        {
            var label = Line(text, brushKey, 10, semibold: true);
            var pill = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 0, 10, 0),
                Child = label, VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(1) };
            pill.SetResourceReference(Border.BorderBrushProperty, brushKey);
            return pill;
        }

        // The DNS servers of the active adapters (they do not depend on the host searched)
        private void ShowResolvers()
        {
            _resolvers.Children.Clear();
            try
            {
                var servers = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                                && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                    .SelectMany(n => n.GetIPProperties().DnsAddresses.Select(a => (Adapter: n.Name, Address: a)))
                    .Where(x => x.Address.AddressFamily == AddressFamily.InterNetwork || !x.Address.IsIPv6LinkLocal)
                    .Distinct().Take(4).ToList();
                if (servers.Count == 0)
                    _resolvers.Children.Add(Line(T("DnsNoResolvers", "No DNS server found."), "TextSecondaryBrush", Ui.FontS));
                foreach (var (adapter, address) in servers)
                {
                    var row = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
                    row.Children.Add(Line(address.ToString(), "TextPrimaryBrush", Ui.FontM, semibold: true, mono: true));
                    row.Children.Add(Line(adapter, "TextSecondaryBrush", Ui.FontXS));
                    _resolvers.Children.Add(row);
                }
            }
            catch (Exception ex) when (ex is NetworkInformationException or InvalidOperationException)
            {
                AppLogger.Debug($"DNS page resolvers: {ex.Message}");
                _resolvers.Children.Add(Line(T("DnsNoResolvers", "No DNS server found."), "TextSecondaryBrush", Ui.FontS));
            }
        }

        public override bool SelfTestStart() { Lookup_Click(this, new RoutedEventArgs()); return true; }

        private async void Lookup_Click(object s, RoutedEventArgs e)
        {
            string host = _txtHost.Text.Trim();
            if (string.IsNullOrEmpty(host) || _busy) return;
            _busy = true; _btnLookup.IsEnabled = false;
            _addresses.Children.Clear(); _pings.Children.Clear(); _records.Children.Clear(); _map.SetPoints(Array.Empty<WorldMapView.MapPoint>());
            _tileName.Text = "…"; _tileResolve.Text = "…"; _tilePing.Text = "…";
            _status.Text = string.Format(T("DnsResolvingFmt", "Resolving {0}…"), host);
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var entry = await Dns.GetHostEntryAsync(host);
                    sw.Stop();
                    _tileName.Text = entry.HostName;
                    _tileName.ToolTip = entry.Aliases.Length > 0 ? string.Join("\n", entry.Aliases) : entry.HostName;
                    _tileResolve.Text = sw.ElapsedMilliseconds < 1 ? "< 1 ms" : $"{sw.ElapsedMilliseconds} ms";
                    _addrRows.Clear();
                    foreach (var ip in entry.AddressList.OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1))
                    {
                        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
                        bool v4 = ip.AddressFamily == AddressFamily.InterNetwork;
                        row.Children.Add(Pill(v4 ? "IPv4" : "IPv6", v4 ? "AccentBrush" : "TextSecondaryBrush"));
                        row.Children.Add(Line(ip.ToString(), "TextPrimaryBrush", Ui.FontM, semibold: true, mono: true));
                        var owner = Line(OfflineOwner(ip), "TextSecondaryBrush", Ui.FontS);
                        owner.Margin = new Thickness(12, 0, 0, 0); owner.VerticalAlignment = VerticalAlignment.Center;
                        row.Children.Add(owner);
                        _addrRows.Add((ip, owner));
                        _addresses.Children.Add(row);
                    }
                    ShowMap(entry.HostName);
                    if (entry.AddressList.Length == 0)
                        _addresses.Children.Add(Line(T("DnsNoAddresses", "The name has no address."), "TextSecondaryBrush", Ui.FontS));
                }
                catch (SocketException ex)
                {
                    sw.Stop();
                    _tileName.Text = "—"; _tileResolve.Text = "—"; _tilePing.Text = "—";
                    _addresses.Children.Add(Line(string.Format(T("DnsResolutionFailedFmt", "Resolution failed: {0}"), ex.Message), "StatusCritBrush", Ui.FontS));
                    _status.Text = T("DnsFailedStatus", "The name could not be resolved.");
                    return;
                }

                await RunPingsAsync(host);
                _status.Text = string.Format(T("DnsDoneFmt", "Done · {0}"), host);
                await ShowRecordsAsync(host);
                string verdict = await CompareServersAsync(host);
                if (verdict.Length > 0) _status.Text += "   " + verdict;
                if (SettingsService.Current.NetOnlineIpInfo) await ShowOwnersAsync();
            }
            catch (Exception ex)
            {
                AppLogger.Warning(ex, "DNS lookup " + host);
                _status.Text = string.Format(LanguageService.S("Common", "ErrorFmt", "Error: {0}"), ex.Message);
            }
            finally { _busy = false; _btnLookup.IsEnabled = true; }
        }

        private static string OfflineOwner(IPAddress ip)
        {
            if (NetRouteInfo.WellKnown(ip.ToString()) is { } wk) return wk;
            if (NetRouteInfo.IsPrivate(ip)) return MainWindow.PT("address in your own network");
            return GeoIpService.CountryDisplay(ip.ToString());
        }

        private void ShowMap(string? hostName)
        {
            var pts = new List<WorldMapView.MapPoint>();
            foreach (var (ip, _) in _addrRows)
                if (NetRouteInfo.Locate(ip.ToString(), hostName) is { } p)
                    pts.Add(new WorldMapView.MapPoint(p.Lat, p.Lon, p.Label, p.Precise));
            _map.SetPoints(pts);
        }

        private async Task ShowOwnersAsync()
        {
            if (_addrRows.Count == 0) return;
            _btnOnline.IsEnabled = false;
            try
            {
                await NetRouteInfo.LookupOnlineAsync(_addrRows.Select(r => r.Ip.ToString()), System.Threading.CancellationToken.None);
                foreach (var (ip, tb) in _addrRows)
                    if (NetRouteInfo.Online(ip.ToString()) is { } o)
                        tb.Text = string.Join(" · ", new[] { o.Org, string.IsNullOrEmpty(o.City) ? o.Country : $"{o.City}, {o.Country}" }.Where(x => !string.IsNullOrEmpty(x)));
                ShowMap(_tileName.Text);
            }
            catch (Exception ex) { AppLogger.Debug($"DNS owners: {ex.Message}"); }
            finally { _btnOnline.IsEnabled = true; }
        }

        /// <summary>The DNS server to ask for the extra records: the PC's own first one, else Cloudflare.</summary>
        private static List<IPAddress> SystemResolvers()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                                && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                    .SelectMany(n => n.GetIPProperties().DnsAddresses)
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork).Distinct().Take(2).ToList();
            }
            catch (Exception ex) { AppLogger.Debug($"DNS resolvers: {ex.Message}"); return new List<IPAddress>(); }
        }

        /// <summary>Mail servers, name servers, alias, text records (with SPF / DMARC), IPv6 — or the reverse name for an address.</summary>
        private async Task ShowRecordsAsync(string host)
        {
            var server = SystemResolvers().FirstOrDefault() ?? IPAddress.Parse("1.1.1.1");
            void Section(string title, IEnumerable<string> values, string? note = null)
            {
                var list = values.ToList();
                if (list.Count == 0) return;
                var head = Line(title, "TextPrimaryBrush", Ui.FontS, semibold: true);
                head.Margin = new Thickness(0, 8, 0, 2);
                _records.Children.Add(head);
                if (note != null) { var n = Line(note, "TextSecondaryBrush", Ui.FontXS); n.TextWrapping = TextWrapping.Wrap; n.TextTrimming = TextTrimming.None; _records.Children.Add(n); }
                foreach (var v in list.Take(8))
                {
                    var t = Line(v, "TextSecondaryBrush", Ui.FontS, mono: true); t.ToolTip = v; t.Margin = new Thickness(0, 1, 0, 1);
                    _records.Children.Add(t);
                }
            }
            try
            {
                if (IPAddress.TryParse(host, out var ipIn))
                {
                    if (ipIn.AddressFamily == AddressFamily.InterNetwork)
                    {
                        var ptr = await MiniDns.QueryAsync(MiniDns.ReverseName(ipIn), MiniDns.RType.PTR, server);
                        Section(MainWindow.PT("Reverse name (PTR)"), ptr.Answers.Select(a => a.Value), MainWindow.PT("The name the owner of the address gave it."));
                    }
                    return;
                }
                var cname = await MiniDns.QueryAsync(host, MiniDns.RType.CNAME, server);
                Section(MainWindow.PT("Alias of (CNAME)"), cname.Answers.Where(a => a.Type == MiniDns.RType.CNAME).Select(a => a.Value));
                var aaaa = await MiniDns.QueryAsync(host, MiniDns.RType.AAAA, server);
                if (aaaa.Answers.All(a => a.Type != MiniDns.RType.AAAA))
                    Section(MainWindow.PT("IPv6"), new[] { MainWindow.PT("no IPv6 address — the site works over IPv4 only") });
                var mx = await MiniDns.QueryAsync(host, MiniDns.RType.MX, server);
                Section(MainWindow.PT("Mail servers (MX)"), mx.Answers.Where(a => a.Type == MiniDns.RType.MX).OrderBy(a => int.TryParse(a.Value.Split(' ')[0], out var pr) ? pr : 0).Select(a => a.Value.Split(' ', 2).Last()),
                        MainWindow.PT("Where e-mail for this domain is delivered."));
                var ns = await MiniDns.QueryAsync(host, MiniDns.RType.NS, server);
                Section(MainWindow.PT("Name servers (NS)"), ns.Answers.Where(a => a.Type == MiniDns.RType.NS).Select(a => a.Value), MainWindow.PT("The servers that hold this domain's records."));
                var txt = await MiniDns.QueryAsync(host, MiniDns.RType.TXT, server);
                var txts = txt.Answers.Where(a => a.Type == MiniDns.RType.TXT).Select(a => a.Value).ToList();
                bool spf = txts.Any(t => t.StartsWith("v=spf1", StringComparison.OrdinalIgnoreCase));
                var dmarc = await MiniDns.QueryAsync("_dmarc." + host, MiniDns.RType.TXT, server);
                bool hasDmarc = dmarc.Answers.Any(a => a.Value.StartsWith("v=DMARC1", StringComparison.OrdinalIgnoreCase));
                if (mx.Answers.Count > 0 || txts.Count > 0)
                    Section(MainWindow.PT("E-mail protection"), new[]
                    {
                        spf ? MainWindow.PT("SPF: yes — says which servers may send mail for this domain") : MainWindow.PT("SPF: missing — anyone can pretend to send from it"),
                        hasDmarc ? MainWindow.PT("DMARC: yes — fake mail is rejected or reported") : MainWindow.PT("DMARC: missing"),
                    });
                Section(MainWindow.PT("Text records (TXT)"), txts.Where(t => !t.StartsWith("v=spf1", StringComparison.OrdinalIgnoreCase)), MainWindow.PT("Mostly site ownership checks for Google, Microsoft and other services."));
            }
            catch (Exception ex) { AppLogger.Debug($"DNS records {host}: {ex.Message}"); }
        }

        /// <summary>
        /// The same question asked to the PC's DNS servers and to three public ones, with the answer time; returns a sentence
        /// when a public server is much faster or when the PC's server blocks / redirects the name.
        /// </summary>
        private async Task<string> CompareServersAsync(string host)
        {
            _resolvers.Children.Clear();
            if (IPAddress.TryParse(host, out _)) { ShowResolvers(); return ""; }
            var servers = SystemResolvers().Select(ip => (Name: NetRouteInfo.IsPrivate(ip) ? MainWindow.PT("Your router / network") : (NetRouteInfo.WellKnown(ip.ToString()) ?? MainWindow.PT("Your DNS server")), Ip: ip, Mine: true)).ToList();
            foreach (var (n, ip) in new[] { ("Cloudflare", "1.1.1.1"), ("Google", "8.8.8.8"), ("Quad9", "9.9.9.9") })
                if (servers.All(x => x.Ip.ToString() != ip)) servers.Add((n, IPAddress.Parse(ip), false));
            // twice each: the first answer may still be cold; the better of the two is shown
            var results = new List<(string Name, IPAddress Ip, bool Mine, MiniDns.Result R)>();
            foreach (var sv in servers)
            {
                var r1 = await MiniDns.QueryAsync(host, MiniDns.RType.A, sv.Ip);
                var r2 = await MiniDns.QueryAsync(host, MiniDns.RType.A, sv.Ip);
                results.Add((sv.Name, sv.Ip, sv.Mine, r2.Ok && (!r1.Ok || r2.Ms < r1.Ms) ? r2 : r1));
            }
            double max = Math.Max(1, results.Where(r => r.R.Ok).Select(r => r.R.Ms).DefaultIfEmpty(1).Max());
            foreach (var (name, ip, mine, r) in results)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 110 });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
                row.ColumnDefinitions[0].MinWidth = 120;
                var who = new StackPanel();
                // S171: "used now" on the second line, next to the address ("Your router / network · used…" was cut)
                var nm = Line(name, "TextPrimaryBrush", Ui.FontS, semibold: mine); nm.ToolTip = name;
                who.Children.Add(nm);
                who.Children.Add(Line(ip.ToString() + (mine ? "  ·  " + MainWindow.PT("used now") : ""), "TextSecondaryBrush", Ui.FontXS, mono: true));
                row.Children.Add(who);
                var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                track.SetResourceReference(Border.BackgroundProperty, "BgHoverBrush");
                var bar = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left,
                                       Width = r.Ok ? Math.Max(4, 100 * r.Ms / max) : 100 };
                bar.SetResourceReference(Border.BackgroundProperty, r.Ok ? (mine ? "AccentBrush" : "DataBrush") : "StatusCritBrush");
                track.Child = bar;
                Grid.SetColumn(track, 1); row.Children.Add(track);
                var t = Line(r.Ok ? $"{r.Ms:0} ms" : MainWindow.PT("no answer"), r.Ok ? "TextPrimaryBrush" : "StatusCritBrush", Ui.FontS, semibold: true);
                t.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(t, 2); row.Children.Add(t);
                _resolvers.Children.Add(row);
            }

            // blocked or redirected: the PC's server gives nothing / a private address while the public ones give public addresses
            var mineR = results.FirstOrDefault(x => x.Mine);
            var pub = results.Where(x => !x.Mine && x.R.Ok && x.R.Answers.Any(a => a.Type == MiniDns.RType.A)).ToList();
            if (mineR.Name != null && pub.Count > 0)
            {
                var mineA = mineR.R.Answers.Where(a => a.Type == MiniDns.RType.A).Select(a => IPAddress.Parse(a.Value)).ToList();
                if ((!mineR.R.Ok && mineR.R.Rcode == 3) || (mineA.Count > 0 && mineA.All(a => NetRouteInfo.IsPrivate(a) || a.Equals(IPAddress.Any))))
                    return MainWindow.PT("Your DNS server blocks or redirects this name (public servers give a normal answer) — a filter, parental control or the provider may do this.");
            }
            var mineOk = results.Where(x => x.Mine && x.R.Ok).Select(x => x.R.Ms).DefaultIfEmpty(double.NaN).Min();
            var best = results.Where(x => !x.Mine && x.R.Ok).OrderBy(x => x.R.Ms).FirstOrDefault();
            if (best.Name != null && !double.IsNaN(mineOk) && mineOk > 20 && best.R.Ms < mineOk / 2)
                return MainWindow.PT("{0} answers {1}× faster than the DNS server used now.", best.Name, (mineOk / Math.Max(1, best.R.Ms)).ToString("0.#"));
            return "";
        }

        private async Task RunPingsAsync(string host)
        {
            var times = new List<long>();
            var rows = new List<(ColumnDefinition BarCol, ColumnDefinition RestCol, long Ms)>();
            using var ping = new Ping();
            for (int i = 0; i < PingCount; i++)
            {
                long ms = -1; string failure = "";
                try
                {
                    var reply = await ping.SendPingAsync(host, 2000);
                    if (reply.Status == IPStatus.Success) ms = reply.RoundtripTime; else failure = reply.Status.ToString();
                }
                catch (PingException ex) { failure = ex.InnerException?.Message ?? ex.Message; }

                var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
                row.Children.Add(Line("#" + (i + 1), "TextSecondaryBrush", Ui.FontS));
                var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
                track.SetResourceReference(Border.BackgroundProperty, "BgHoverBrush");
                var bar = new Border { Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
                bar.SetResourceReference(Border.BackgroundProperty, ms >= 0 ? "AccentBrush" : "StatusCritBrush");
                // the bar and the rest of the track are two "star" columns: the base width matches the given space by itself
                var barHost = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                var barCol = new ColumnDefinition(); var restCol = new ColumnDefinition();
                barHost.ColumnDefinitions.Add(barCol); barHost.ColumnDefinitions.Add(restCol);
                Grid.SetColumnSpan(track, 2);
                barHost.Children.Add(track); barHost.Children.Add(bar);
                Grid.SetColumn(barHost, 1); row.Children.Add(barHost);
                var text = Line(ms >= 0 ? $"{ms} ms" : failure, ms >= 0 ? "TextPrimaryBrush" : "StatusCritBrush", Ui.FontS, semibold: true);
                text.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(text, 2); row.Children.Add(text);
                _pings.Children.Add(row);

                if (ms >= 0) times.Add(ms);
                rows.Add((barCol, restCol, ms));
                // bars proportional to the slowest reply so far
                long max = Math.Max(1, times.Count > 0 ? times.Max() : 1);
                foreach (var (barColumn, restColumn, value) in rows)
                {
                    long shown = value >= 0 ? Math.Max(value, 1) : 0;
                    barColumn.Width = new GridLength(shown, GridUnitType.Star);
                    restColumn.Width = new GridLength(Math.Max(0, max - shown) + 0.0001, GridUnitType.Star);
                }
                _tilePing.Text = times.Count > 0 ? $"{times.Average():0} ms" : "—";
                if (i < PingCount - 1) await Task.Delay(300);
            }
            int lost = PingCount - times.Count;
            if (lost > 0) _tilePing.ToolTip = string.Format(T("DnsPingLostFmt", "{0} of {1} lost"), lost, PingCount);
        }
    }
}
