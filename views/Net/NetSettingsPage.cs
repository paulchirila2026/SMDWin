using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using SMDWin.Services;

// WPF type aliases — resolve ambiguity with System.Drawing / System.Windows.Forms
using Brush               = System.Windows.Media.Brush;
using Brushes             = System.Windows.Media.Brushes;
using Button              = System.Windows.Controls.Button;
using ComboBox            = System.Windows.Controls.ComboBox;
using Control             = System.Windows.Controls.Control;
using Cursors             = System.Windows.Input.Cursors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation         = System.Windows.Controls.Orientation;
using TextBox             = System.Windows.Controls.TextBox;
using VerticalAlignment   = System.Windows.VerticalAlignment;

namespace SMDWin.Views.Net
{
    /// <summary>
    /// Network settings: the address, mask, gateway and DNS of each network card, with ready-made DNS choices (measured from
    /// this PC), a backup before every change, saved and imported backups, and an automatic undo after 30 seconds when the
    /// change is not confirmed (as Windows does for the screen resolution). Repairs (flush DNS, winsock) stay in Quick fixes,
    /// saved Wi-Fi passwords in Wi-Fi, the full DNS comparison in DNS.
    /// </summary>
    public sealed partial class NetSettingsPage : NetToolPage
    {
        private static string PT(string en, params object?[] a) => MainWindow.PT(en, a);

        private List<NetAdapterConfig> _adapters = new();
        private NetAdapterConfig? _orig, _want;
        private readonly Dictionary<string, int> _dnsMs = new();
        private int _routerDnsMs = -2;
        private bool _customDns;

        private readonly WrapPanel _adapterRow = new() { Margin = new Thickness(0, 0, 0, 12) };
        private readonly StackPanel _ipBody = new(), _dnsBody = new(), _backupList = new(), _advBody = new();
        private readonly Border _applyBar = new(), _revertBanner = new();
        private readonly TextBlock _applySummary = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _status = NetWindowHelper.StatusText();
        private TextBox? _txtIp, _txtGw, _txtDns1, _txtDns2, _txtBackupName;
        private ComboBox? _cmbPrefix;
        private TextBlock? _ipCheck;
        private CancellationTokenSource? _ipCheckCts;
        private bool _busy;

        // the undo after a change
        private DispatcherTimer? _revertTimer;
        private int _revertLeft;
        private NetBackup? _undoBackup;
        private TextBlock? _revertCount, _revertChecks;

        private readonly Action? _flushDns, _renewIp, _winsock, _mtu;
        private readonly TextBlock? _fixStatusSource, _mtuSource;

        public NetSettingsPage() : this(null, null, null, null, null, null) { }

        /// <summary>The repairs (flush DNS, renew, winsock, MTU) come from the Network page, which already does them.</summary>
        public NetSettingsPage(TextBlock? statusSource, TextBlock? mtuSource, Action? flushDns, Action? renewIp, Action? winsock, Action? mtu)
        {
            _fixStatusSource = statusSource; _mtuSource = mtuSource;
            _flushDns = flushDns; _renewIp = renewIp; _winsock = winsock; _mtu = mtu;
            Title = PT("Network settings");
            var root = new StackPanel { Margin = new Thickness(0) };
            var header = NetWindowHelper.ToolHeader(PT("Network settings"),
                PT("The address, DNS and other settings of each network card — with a backup and an automatic undo"), out var actions);
            var refresh = NetWindowHelper.SecondaryButton(PT("Refresh"));
            refresh.Click += (_, _) => Reload();
            actions.Children.Add(refresh);
            root.Children.Add(header);
            root.Children.Add(_adapterRow);

            // four cards in a 2 × 2 grid, two equal columns; the cards of a row are as tall as each other, so the edges
            // line up (the same look as Settings): 1 addresses · 2 DNS / 3 backup and advanced · 4 quick repairs
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            void Put(FrameworkElement card, int row, int col)
            {
                card.VerticalAlignment = VerticalAlignment.Stretch;
                card.Margin = new Thickness(0);
                Grid.SetRow(card, row); Grid.SetColumn(card, col);
                grid.Children.Add(card);
            }
            Put(NetWindowHelper.CardWithHead("1", PT("Addresses"), _ipBody), 0, 0);
            var dnsLink = LinkText(PT("Full comparison in DNS →"), () => OpenTool("Dns"));
            Put(NetWindowHelper.CardWithHead("2", PT("DNS servers"), _dnsBody, null, dnsLink), 0, 2);
            var backupAndAdvanced = new StackPanel();
            backupAndAdvanced.Children.Add(BuildBackupBody());
            var sep = new Border { Height = 1, Margin = new Thickness(0, 12, 0, 10) };
            sep.SetResourceReference(Border.BackgroundProperty, "RowSeparatorBrush");
            backupAndAdvanced.Children.Add(sep);
            backupAndAdvanced.Children.Add(_advBody);
            Put(NetWindowHelper.CardWithHead("3", PT("Backup and advanced"), backupAndAdvanced), 2, 0);
            Put(NetWindowHelper.CardWithHead("4", PT("Quick repairs"), BuildFixes()), 2, 2);
            root.Children.Add(grid);
            BuildAdvanced();

            BuildApplyBar();
            BuildRevertBanner();
            root.Children.Add(_status);

            var page = new Grid();
            page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root });
            Grid.SetRow(_revertBanner, 1); page.Children.Add(_revertBanner);
            Grid.SetRow(_applyBar, 2); page.Children.Add(_applyBar);
            Content = page;

            Loaded += (_, _) => { if (_adapters.Count == 0) Reload(); };
        }

        // ── small pieces ────────────────────────────────────────────────────────────────────────────────────────────

        private static TextBlock Txt(string text, string brush = "TextPrimaryBrush", double size = -1, bool bold = false, bool mono = false)
        {
            var t = new TextBlock { Text = text, FontSize = size > 0 ? size : Ui.FontM, TextWrapping = TextWrapping.Wrap };
            if (bold) t.FontWeight = FontWeights.SemiBold;
            if (mono) t.FontFamily = Ui.MonoFont;
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        private static TextBlock LinkText(string text, Action click)
        {
            var t = Txt(text, "AccentBrush", Ui.FontS);
            t.Cursor = Cursors.Hand; t.VerticalAlignment = VerticalAlignment.Center;
            t.MouseLeftButtonUp += (_, _) => click();
            return t;
        }

        private static TextBlock Label(string text) { var t = Txt(text, "TextSecondaryBrush", Ui.FontS); t.Margin = new Thickness(0, 10, 0, 4); return t; }

        private static TextBox Box(string text)
        {
            var b = new TextBox { Text = text, FontFamily = Ui.MonoFont, FontSize = Ui.FontM, MinWidth = 120 };
            return b;
        }

        private static Border Card(UIElement child, bool selected)
        {
            var b = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 9, 12, 9), Child = child, Cursor = Cursors.Hand,
                                 BorderThickness = new Thickness(selected ? 2 : 1) };
            b.SetResourceReference(Border.BackgroundProperty, "CardSurfaceBrush");
            b.SetResourceReference(Border.BorderBrushProperty, selected ? "AccentBrush" : "CardEdgeBrush");
            return b;
        }

        private static string Speed(long bps) =>
            bps <= 0 ? "" : bps >= 1_000_000_000 ? $"{bps / 1_000_000_000.0:0.#} Gb/s" : $"{bps / 1_000_000} Mb/s";

        private string DnsText(NetAdapterConfig a)
        {
            if (a.DnsAuto) return PT("DNS from the router");
            var p = NetConfigService.Presets.FirstOrDefault(x => a.Dns.Count > 0 && x.Primary == a.Dns[0]);
            return "DNS " + (p != null ? p.Name : string.Join(", ", a.Dns));
        }

        private string Summary(NetAdapterConfig a) =>
            $"{a.Name}: {(a.Dhcp ? PT("automatic address") : a.Ip + "/" + a.Prefix)} · {DnsText(a)}";

        // ── loading ─────────────────────────────────────────────────────────────────────────────────────────────────

        private async void Reload(string? keepId = null)
        {
            keepId ??= _orig?.Id;
            try { _adapters = await Task.Run(NetConfigService.ReadAll); }
            catch (Exception ex) { AppLogger.Swallowed(ex); _adapters = new(); }
            var sel = _adapters.FirstOrDefault(a => a.Id == keepId) ?? _adapters.FirstOrDefault(a => a.Up && !a.IsVirtual) ?? _adapters.FirstOrDefault();
            Select(sel);
            RenderBackups();
            _ = MeasureDnsAsync();
        }

        private void Select(NetAdapterConfig? a)
        {
            _orig = a; _want = a?.Clone();
            _customDns = _want != null && !_want.DnsAuto && !NetConfigService.Presets.Any(p => _want.Dns.Count > 0 && p.Primary == _want.Dns[0]);
            RenderAdapters(); RenderIp(); RenderDns(); UpdateApplyBar();
            _ = SafeAdvancedAsync();
        }

        private void RenderAdapters()
        {
            _adapterRow.Children.Clear();
            if (_adapters.Count == 0) { _adapterRow.Children.Add(Txt(PT("No network card found."), "TextSecondaryBrush")); return; }
            foreach (var a in _adapters)
            {
                bool on = a.Id == _orig?.Id;
                var g = new Grid { MinWidth = 230 };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var icon = new System.Windows.Shapes.Path { Width = 20, Height = 20, Stretch = System.Windows.Media.Stretch.Uniform, StrokeThickness = 1.7,
                    Data = System.Windows.Media.Geometry.Parse(a.IsVirtual ? "M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6z"
                        : a.IsWifi ? "M2 9a15 15 0 0 1 20 0M5 12.5a10 10 0 0 1 14 0M8.5 16a5 5 0 0 1 7 0M12 19.5h.01"
                        : "M4 4h16v10H4zM9 14v3H7v3h10v-3h-2v-3"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, on ? "AccentBrush" : "TextSecondaryBrush");
                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                texts.Children.Add(Txt(a.Name, bold: true));
                string sub = a.Description + (a.SpeedBps > 0 ? " · " + Speed(a.SpeedBps) : "");
                var st = Txt(sub, "TextSecondaryBrush", Ui.FontS); st.TextWrapping = TextWrapping.NoWrap; st.TextTrimming = TextTrimming.CharacterEllipsis; st.MaxWidth = 260;
                texts.Children.Add(st);
                var state = Txt(a.Up ? PT("Connected") : PT("Not connected"), a.Up ? "StatusOkBrush" : "TextSecondaryBrush", Ui.FontS);
                state.Margin = new Thickness(12, 0, 0, 0); state.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(texts, 1); Grid.SetColumn(state, 2);
                g.Children.Add(icon); g.Children.Add(texts); g.Children.Add(state);
                var card = Card(g, on);
                card.Margin = new Thickness(0, 0, 10, 10);
                var pick = a;
                card.MouseLeftButtonUp += (_, _) => { if (!_busy && pick.Id != _orig?.Id) Select(pick); };
                _adapterRow.Children.Add(card);
            }
        }

        // ── the address ─────────────────────────────────────────────────────────────────────────────────────────────

        private static readonly int[] Prefixes = { 8, 16, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30 };

        private void RenderIp()
        {
            _ipBody.Children.Clear();
            var w = _want;
            if (w == null) return;
            var seg = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            Button SegBtn(string text, bool on, Action click)
            {
                var b = on ? NetWindowHelper.PrimaryButton(text) : NetWindowHelper.SecondaryButton(text);
                b.Margin = new Thickness(0, 0, 6, 0);
                b.Click += (_, _) => click();
                return b;
            }
            seg.Children.Add(SegBtn(PT("Automatic (DHCP)"), w.Dhcp, () => { w.Dhcp = true; RenderIp(); UpdateApplyBar(); }));
            seg.Children.Add(SegBtn(PT("Manual"), !w.Dhcp, () =>
            {
                if (!w.Dhcp) return;
                w.Dhcp = false;
                if (_orig != null) { w.Ip = _orig.Ip; w.Prefix = _orig.Prefix; w.Gateway = _orig.Gateway; }
                RenderIp(); UpdateApplyBar();
            }));
            _ipBody.Children.Add(seg);

            if (w.Dhcp)
            {
                _ipBody.Children.Add(Label(PT("Now")));
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                int r = 0;
                void Row(string k, string v)
                {
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var a = Txt(k, "TextSecondaryBrush", Ui.FontS); a.Margin = new Thickness(0, 2, 14, 2);
                    var b = Txt(v, mono: true, size: Ui.FontS); b.Margin = new Thickness(0, 2, 0, 2);
                    Grid.SetRow(a, r); Grid.SetRow(b, r); Grid.SetColumn(b, 1);
                    grid.Children.Add(a); grid.Children.Add(b); r++;
                }
                Row(PT("Address"), _orig?.Ip is { Length: > 0 } ip ? ip : "—");
                Row(PT("Mask"), _orig != null ? NetConfigService.MaskOf(_orig.Prefix) + "  (/" + _orig.Prefix + ")" : "—");
                Row(PT("Gateway (router)"), _orig?.Gateway is { Length: > 0 } g ? g : "—");
                _ipBody.Children.Add(grid);
                _ipBody.Children.Add(NetWindowHelper.Hint(PT("The router gives this card its address. Choose Manual to set a fixed one — useful for a printer, a camera or a server.")));
            }
            else
            {
                _ipBody.Children.Add(Label(PT("IP address")));
                var ipRow = new DockPanel();
                var find = NetWindowHelper.SecondaryButton(PT("Find a free one"));
                find.Click += FindFree_Click;
                DockPanel.SetDock(find, Dock.Right);
                ipRow.Children.Add(find);
                _txtIp = Box(w.Ip);
                _txtIp.TextChanged += (_, _) => { w.Ip = _txtIp.Text.Trim(); UpdateApplyBar(); ScheduleIpCheck(); };
                ipRow.Children.Add(_txtIp);
                _ipBody.Children.Add(ipRow);
                _ipCheck = Txt("", "TextSecondaryBrush", Ui.FontS); _ipCheck.Margin = new Thickness(0, 4, 0, 0);
                _ipBody.Children.Add(_ipCheck);

                _ipBody.Children.Add(Label(PT("Subnet mask")));
                _cmbPrefix = new ComboBox { FontSize = Ui.FontM };
                foreach (int p in Prefixes)
                {
                    long hosts = p >= 31 ? 0 : (1L << (32 - p)) - 2;
                    _cmbPrefix.Items.Add(new ComboBoxItem { Content = $"{NetConfigService.MaskOf(p)}   /{p} · {PT("{0} devices", hosts.ToString("N0"))}", Tag = p });
                }
                _cmbPrefix.SelectedIndex = Math.Max(0, Array.IndexOf(Prefixes, w.Prefix));
                _cmbPrefix.SelectionChanged += (_, _) => { if (_cmbPrefix.SelectedItem is ComboBoxItem it && it.Tag is int p) { w.Prefix = p; UpdateApplyBar(); ScheduleIpCheck(); } };
                _ipBody.Children.Add(_cmbPrefix);

                _ipBody.Children.Add(Label(PT("Gateway (router)")));
                _txtGw = Box(w.Gateway);
                _txtGw.TextChanged += (_, _) => { w.Gateway = _txtGw.Text.Trim(); UpdateApplyBar(); ScheduleIpCheck(); };
                _ipBody.Children.Add(_txtGw);
                _ipBody.Children.Add(NetWindowHelper.Hint(PT("Routers usually give out the lower addresses automatically; a fixed address up high (.200 – .250) is less likely to be given to another device later.")));
                ScheduleIpCheck();
            }

            // facts about the card
            var facts = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            var line = new Border { Height = 1, Margin = new Thickness(0, 0, 0, 8) };
            line.SetResourceReference(Border.BackgroundProperty, "RowSeparatorBrush");
            facts.Children.Add(line);
            if (_orig != null)
            {
                facts.Children.Add(Txt("MAC  " + (_orig.Mac.Length > 0 ? _orig.Mac : "—"), "TextSecondaryBrush", Ui.FontS, mono: true));
                facts.Children.Add(Txt("IPv6  " + (_orig.Ipv6 ? PT("on · address from the router") : PT("no address")), "TextSecondaryBrush", Ui.FontS));
            }
            _ipBody.Children.Add(facts);
        }

        private void ScheduleIpCheck()
        {
            _ipCheckCts?.Cancel();
            if (_want == null || _want.Dhcp || _ipCheck == null) return;
            var cts = _ipCheckCts = new CancellationTokenSource();
            string ip = _want.Ip, gw = _want.Gateway; int prefix = _want.Prefix;
            var err = NetConfigService.CheckAddress(ip, prefix, gw);
            if (err != null) { SetCheck(PT(err), "StatusWarnBrush"); return; }
            if (_orig != null && ip == _orig.Ip) { SetCheck(PT("This card's address now."), "TextSecondaryBrush"); return; }
            SetCheck(PT("Checking whether another device uses it…"), "TextSecondaryBrush");
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(600, cts.Token);
                    bool free = await NetConfigService.IsAddressFreeAsync(ip, cts.Token);
                    if (cts.IsCancellationRequested) return;
                    Dispatcher.Invoke(() => SetCheck(free ? "✓ " + PT("Free — no other device uses it") : "⚠ " + PT("Another device already uses this address"),
                                                     free ? "StatusOkBrush" : "StatusWarnBrush"));
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { AppLogger.Swallowed(ex); }
            });
        }

        private void SetCheck(string text, string brush)
        {
            if (_ipCheck == null) return;
            _ipCheck.Text = text;
            _ipCheck.SetResourceReference(TextBlock.ForegroundProperty, brush);
        }

        private async void FindFree_Click(object sender, RoutedEventArgs e)
        {
            if (_orig == null || _want == null || sender is not Button b) return;
            b.IsEnabled = false;
            SetCheck(PT("Looking for a free address…"), "TextSecondaryBrush");
            try
            {
                string gw = NetConfigService.IsIPv4(_want.Gateway) ? _want.Gateway : _orig.Gateway;
                var ip = await NetConfigService.FindFreeAddressAsync(NetConfigService.IsIPv4(_want.Ip) ? _want.Ip : _orig.Ip, _want.Prefix, gw);
                if (ip != null && _txtIp != null) _txtIp.Text = ip;
                else SetCheck(PT("No free address found in this network."), "StatusWarnBrush");
            }
            catch (Exception ex) { AppLogger.Swallowed(ex); }
            finally { b.IsEnabled = true; }
        }

        // ── DNS ─────────────────────────────────────────────────────────────────────────────────────────────────────

        private void RenderDns()
        {
            _dnsBody.Children.Clear();
            var w = _want;
            if (w == null) return;

            // a compact list: one 30 px line per server (a round mark, the name, the time measured from this PC); the
            // addresses and what the server does are shown once, under the list, for the chosen one (and in the tooltip)
            UniformGrid Two() => new() { Columns = 2, Margin = new Thickness(-4, 2, -4, 0) };
            FrameworkElement Line(string name, string tip, int ms, bool on, Action pick)
            {
                var g = new Grid { Height = 30 };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var ring = new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1.5), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
                ring.SetResourceReference(Border.BorderBrushProperty, on ? "AccentBrush" : "TextSecondaryBrush");
                if (on)
                {
                    var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    dot.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                    ring.Child = dot;
                }
                var n = Txt(name, bold: on); n.TextWrapping = TextWrapping.NoWrap; n.TextTrimming = TextTrimming.CharacterEllipsis; n.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(n, 1);
                g.Children.Add(ring); g.Children.Add(n);
                if (ms != -2)
                {
                    var t = Txt(ms == -3 ? "…" : ms < 0 ? PT("no answer") : ms + " ms",
                                ms < 0 ? "TextSecondaryBrush" : ms < 25 ? "StatusOkBrush" : ms < 60 ? "TextSecondaryBrush" : "StatusWarnBrush", Ui.FontXS, mono: true);
                    t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(8, 0, 0, 0);
                    Grid.SetColumn(t, 2); g.Children.Add(t);
                }
                var c = new Border { Child = g, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(4, 1, 4, 1), CornerRadius = new CornerRadius(5), Cursor = Cursors.Hand, ToolTip = tip, Background = Brushes.Transparent };
                if (on) c.SetResourceReference(Border.BackgroundProperty, "RowSelectBrush");
                else
                {
                    c.MouseEnter += (_, _) => c.SetResourceReference(Border.BackgroundProperty, "BgHoverBrush");
                    c.MouseLeave += (_, _) => c.Background = Brushes.Transparent;
                }
                c.MouseLeftButtonUp += (_, _) => { pick(); RenderDns(); UpdateApplyBar(); };
                return c;
            }
            bool IsPreset(DnsPreset p) => !w.DnsAuto && !_customDns && w.Dns.Count > 0 && w.Dns[0] == p.Primary;
            int Ms(string ip) => _dnsMs.TryGetValue(ip, out var v) ? v : -3;
            string Tip(DnsPreset p) => p.Primary + " · " + p.Secondary + (p.Note.Length > 0 ? "\n" + PT(p.Note) : "");

            var lbl1 = Label(PT("General use")); lbl1.Margin = new Thickness(0, 0, 0, 2);
            _dnsBody.Children.Add(lbl1);
            var g1 = Two();
            string routerDns = _orig?.DnsAuto == true && _orig.Dns.Count > 0 ? _orig.Dns[0] : PT("automatic");
            g1.Children.Add(Line(PT("The router"), routerDns + "\n" + PT("what the provider gives"), _routerDnsMs == -2 ? -3 : _routerDnsMs, w.DnsAuto,
                                 () => { w.DnsAuto = true; _customDns = false; w.Dns = _orig?.DnsAuto == true ? new(_orig.Dns) : new(); }));
            foreach (var p in NetConfigService.Presets.Where(p => !p.Family))
                g1.Children.Add(Line(p.Name, Tip(p), Ms(p.Primary), IsPreset(p), () => { w.DnsAuto = false; _customDns = false; w.Dns = new() { p.Primary, p.Secondary }; }));
            _dnsBody.Children.Add(g1);

            _dnsBody.Children.Add(Label(PT("Protection for children")));
            var g2 = Two();
            foreach (var p in NetConfigService.Presets.Where(p => p.Family))
                g2.Children.Add(Line(PT(p.Name), Tip(p), Ms(p.Primary), IsPreset(p), () => { w.DnsAuto = false; _customDns = false; w.Dns = new() { p.Primary, p.Secondary }; }));
            g2.Children.Add(Line(PT("Custom…"), PT("your own addresses"), -2, !w.DnsAuto && _customDns, () => { w.DnsAuto = false; _customDns = true; }));
            _dnsBody.Children.Add(g2);

            if (!w.DnsAuto && _customDns)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
                _txtDns1 = Box(w.Dns.ElementAtOrDefault(0) ?? ""); _txtDns2 = Box(w.Dns.ElementAtOrDefault(1) ?? "");
                _txtDns1.Width = 150; _txtDns2.Width = 150; _txtDns2.Margin = new Thickness(8, 0, 0, 0);
                void Sync() { w.Dns = new[] { _txtDns1!.Text.Trim(), _txtDns2!.Text.Trim() }.Where(x => x.Length > 0).ToList(); UpdateApplyBar(); }
                _txtDns1.TextChanged += (_, _) => Sync(); _txtDns2.TextChanged += (_, _) => Sync();
                row.Children.Add(Txt(PT("Preferred"), "TextSecondaryBrush", Ui.FontS)); row.Children.Add(_txtDns1);
                var alt = Txt(PT("Alternate"), "TextSecondaryBrush", Ui.FontS); alt.Margin = new Thickness(12, 0, 0, 0);
                row.Children.Add(alt); row.Children.Add(_txtDns2);
                foreach (var t in row.Children.OfType<TextBlock>()) { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(t.Margin.Left, 0, 8, 0); }
                _dnsBody.Children.Add(row);
            }

            // the chosen server, once: its addresses and what it does
            var line = new Border { Height = 1, Margin = new Thickness(0, 10, 0, 8) };
            line.SetResourceReference(Border.BackgroundProperty, "RowSeparatorBrush");
            _dnsBody.Children.Add(line);
            var chosen = NetConfigService.Presets.FirstOrDefault(IsPreset);
            string pickedText = w.DnsAuto ? PT("The router") + " · " + routerDns
                              : chosen != null ? PT(chosen.Name) + " · " + chosen.Primary + " · " + chosen.Secondary + (chosen.Note.Length > 0 ? " — " + PT(chosen.Note) : "")
                              : PT("Custom…") + " · " + string.Join(" · ", w.Dns);
            var picked = Txt(PT("Chosen:") + " " + pickedText, "TextSecondaryBrush", Ui.FontS);
            _dnsBody.Children.Add(picked);
            _dnsBody.Children.Add(Txt(PT("The times are measured now, from this PC: lower is better."), "TextSecondaryBrush", Ui.FontXS));
        }

        private async Task MeasureDnsAsync()
        {
            var servers = NetConfigService.Presets.Select(p => p.Primary).ToList();
            string? router = _orig?.DnsAuto == true ? _orig.Dns.FirstOrDefault() : _orig?.Gateway;
            foreach (var s in servers) _dnsMs[s] = -3;
            _routerDnsMs = -3;
            RenderDns();
            var tasks = servers.Select(async s => { int ms = await NetConfigService.MeasureDnsAsync(s); _dnsMs[s] = ms; }).ToList();
            if (router != null && NetConfigService.IsIPv4(router)) tasks.Add(Task.Run(async () => _routerDnsMs = await NetConfigService.MeasureDnsAsync(router)));
            else _routerDnsMs = -1;
            try { await Task.WhenAll(tasks); } catch (Exception ex) { AppLogger.Swallowed(ex); }
            RenderDns();
        }

        // ── apply / undo ────────────────────────────────────────────────────────────────────────────────────────────

        private void BuildApplyBar()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var discard = NetWindowHelper.SecondaryButton(PT("Discard"));
            discard.Click += (_, _) => Select(_orig);
            var apply = NetWindowHelper.PrimaryButton(PT("Apply"));
            apply.Click += Apply_Click;
            Grid.SetColumn(discard, 1); Grid.SetColumn(apply, 2);
            g.Children.Add(_applySummary); g.Children.Add(discard); g.Children.Add(apply);
            _applyBar.Child = g;
            _applyBar.Padding = new Thickness(16, 10, 12, 10); _applyBar.Margin = new Thickness(0, 10, 0, 0);
            _applyBar.CornerRadius = new CornerRadius(6); _applyBar.BorderThickness = new Thickness(1);
            _applyBar.SetResourceReference(Border.BackgroundProperty, "CardSurfaceBrush");
            _applyBar.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            _applyBar.Visibility = Visibility.Collapsed;
        }

        private void UpdateApplyBar()
        {
            if (_orig == null || _want == null || _busy) { _applyBar.Visibility = Visibility.Collapsed; return; }
            bool changed = !_orig.SameSettings(_want);
            _applyBar.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
            if (!changed) return;
            var parts = new List<string>();
            if (_orig.Dhcp != _want.Dhcp || (!_want.Dhcp && (_orig.Ip != _want.Ip || _orig.Prefix != _want.Prefix || _orig.Gateway != _want.Gateway)))
                parts.Add(_want.Dhcp ? PT("automatic address") : PT("fixed address {0}", _want.Ip + "/" + _want.Prefix));
            if (_orig.DnsAuto != _want.DnsAuto || (!_want.DnsAuto && !_orig.Dns.SequenceEqual(_want.Dns))) parts.Add(DnsText(_want));
            _applySummary.Text = PT("Changes for {0}:", _want.Name) + " " + string.Join(" · ", parts);
            _applySummary.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        }

        private string? Validate(NetAdapterConfig w)
        {
            if (!w.Dhcp)
            {
                var err = NetConfigService.CheckAddress(w.Ip, w.Prefix, w.Gateway);
                if (err != null) return PT(err);
            }
            if (!w.DnsAuto && (w.Dns.Count == 0 || !w.Dns.All(NetConfigService.IsIPv4))) return PT("The DNS addresses are not valid.");
            return null;
        }

        private void Apply_Click(object? sender, RoutedEventArgs e) => Apply_ClickCore(sender, e).Watch("Apply_Click");
        private async Task Apply_ClickCore(object? sender, RoutedEventArgs e)
        {
            if (_orig == null || _want == null || _busy) return;
            var err = Validate(_want);
            if (err != null) { _status.Text = err; _status.SetResourceReference(TextBlock.ForegroundProperty, "StatusWarnBrush"); return; }
            var want = _want.Clone();
            await ChangeAsync(PT("Before changing {0}", want.Name), async () => await NetConfigService.ApplyAsync(want), want.Id);
        }

        /// <summary>A backup first, then the change, then the 30-second undo with the connection checks.</summary>
        private async Task ChangeAsync(string backupName, Func<Task<string?>> change, string? keepId)
        {
            _busy = true; _applyBar.Visibility = Visibility.Collapsed;
            _status.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            _status.Text = PT("Saving a backup and applying…");
            try
            {
                _undoBackup = await Task.Run(() => NetConfigService.Save(backupName, true, _adapters));
                var err = await change();
                if (err != null)
                {
                    _status.Text = PT("Windows refused part of the change:") + " " + err;
                    _status.SetResourceReference(TextBlock.ForegroundProperty, "StatusWarnBrush");
                }
                else _status.Text = "";
                lock (_pendingLock) _pendingUndo = _undoBackup;
                StartRevertCountdown();
            }
            catch (Exception ex) { _status.Text = ex.Message; AppLogger.Swallowed(ex); }
            finally { _busy = false; Reload(keepId); }
        }

        private void BuildRevertBanner()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ring = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), BorderThickness = new Thickness(3), Margin = new Thickness(0, 0, 14, 0) };
            ring.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            _revertCount = Txt("30", bold: true, size: Ui.FontXL);
            _revertCount.HorizontalAlignment = HorizontalAlignment.Center; _revertCount.VerticalAlignment = VerticalAlignment.Center;
            ring.Child = _revertCount;
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(Txt(PT("The new settings are on. Does the internet work?"), bold: true, size: Ui.FontL));
            _revertChecks = Txt("", "TextSecondaryBrush", Ui.FontS);
            texts.Children.Add(_revertChecks);
            texts.Children.Add(Txt(PT("Without a choice, the previous settings come back by themselves — as with the screen resolution."), "TextSecondaryBrush", Ui.FontS));
            var undo = NetWindowHelper.SecondaryButton(PT("Undo now"));
            undo.Click += async (_, _) => await RevertAsync();
            var keep = NetWindowHelper.PrimaryButton(PT("Keep"));
            keep.Click += (_, _) => StopRevert(PT("Kept. The previous settings stay in the backups."));
            Grid.SetColumn(texts, 1); Grid.SetColumn(undo, 2); Grid.SetColumn(keep, 3);
            undo.VerticalAlignment = keep.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(ring); g.Children.Add(texts); g.Children.Add(undo); g.Children.Add(keep);
            _revertBanner.Child = g;
            _revertBanner.Padding = new Thickness(16, 12, 12, 12); _revertBanner.Margin = new Thickness(0, 10, 0, 0);
            _revertBanner.CornerRadius = new CornerRadius(6); _revertBanner.BorderThickness = new Thickness(1);
            _revertBanner.SetResourceReference(Border.BackgroundProperty, "CardSurfaceBrush");
            _revertBanner.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            _revertBanner.Visibility = Visibility.Collapsed;
        }

        private async void StartRevertCountdown()
        {
            _revertLeft = 30;
            _revertCount!.Text = "30";
            _revertChecks!.Text = PT("Checking the connection…");
            _revertBanner.Visibility = Visibility.Visible;
            _revertTimer?.Stop();
            _revertTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _revertTimer.Tick += async (_, _) =>
            {
                _revertLeft--;
                _revertCount.Text = Math.Max(0, _revertLeft).ToString();
                if (_revertLeft <= 0) await RevertAsync();
            };
            _revertTimer.Start();
            await Task.Delay(2500);   // give the card a moment to come up with the new settings
            try
            {
                var now = await Task.Run(NetConfigService.ReadAll);
                var gw = now.FirstOrDefault(a => a.Id == _orig?.Id)?.Gateway ?? "";
                var r = await NetConfigService.CheckConnectionAsync(gw);
                if (_revertBanner.Visibility != Visibility.Visible) return;
                string Mark(bool? ok) => ok == null ? "–" : ok.Value ? "✓" : "✗";
                _revertChecks.Text = $"{Mark(r.Router)} {PT("the router answers")}   {Mark(r.Names)} {PT("site names are found")}   {Mark(r.Internet)} {PT("the internet answers")}";
                _revertChecks.SetResourceReference(TextBlock.ForegroundProperty, r.Internet == true && r.Names == true ? "StatusOkBrush" : "StatusWarnBrush");
            }
            catch (Exception ex) { AppLogger.Swallowed(ex); }
        }

        private static readonly object _pendingLock = new();
        private static NetBackup? _pendingUndo;

        /// <summary>
        /// The program is closing and nobody has said "Keep" yet: the previous settings come back now, as they would have after the 30 seconds
        /// (the clock ends with the program, and the PC would be left without a network).
        /// </summary>
        internal static void PutBackIfNotKept()
        {
            NetBackup? b;
            lock (_pendingLock) { b = _pendingUndo; _pendingUndo = null; }
            if (b == null) return;
            try
            {
                bool done = Task.Run(async () => await NetConfigService.RestoreAsync(b)).Wait(TimeSpan.FromSeconds(20));
                AppLogger.Info("Network settings: not confirmed before closing, the previous ones {0}", done ? "are back" : "did not come back in 20 s");
            }
            catch (Exception ex) { AppLogger.Warning(ex, "NetSettingsPage.PutBackIfNotKept"); }
        }

        private void StopRevert(string message)
        {
            lock (_pendingLock) _pendingUndo = null;
            _revertTimer?.Stop();
            _revertBanner.Visibility = Visibility.Collapsed;
            _status.Text = message;
            _status.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        }

        private async Task RevertAsync()
        {
            _revertTimer?.Stop();
            if (_revertBanner.Visibility != Visibility.Visible) return;
            _revertBanner.Visibility = Visibility.Collapsed;
            lock (_pendingLock) _pendingUndo = null;
            if (_undoBackup == null) return;
            _busy = true;
            _status.Text = PT("Putting back the previous settings…");
            try
            {
                var (_, err) = await NetConfigService.RestoreAsync(_undoBackup);
                _status.Text = err == null ? PT("The previous settings are back.") : PT("Windows refused part of the change:") + " " + err;
            }
            catch (Exception ex) { _status.Text = ex.Message; }
            finally { _busy = false; Reload(); }
        }

        // ── backups ─────────────────────────────────────────────────────────────────────────────────────────────────

        private UIElement BuildBackupBody()
        {
            var sp = new StackPanel();
            sp.Children.Add(Txt(PT("A backup is made by itself before every change. A backup can be exported to a file and used on another PC."), "TextSecondaryBrush", Ui.FontS));
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 6) };
            var save = NetWindowHelper.SecondaryButton(PT("Save now"));
            save.Click += (_, _) =>
            {
                string name = (_txtBackupName?.Text ?? "").Trim();
                NetConfigService.Save(name.Length > 0 ? name : PT("Saved by hand"), false, _adapters);
                if (_txtBackupName != null) _txtBackupName.Text = "";
                RenderBackups();
            };
            DockPanel.SetDock(save, Dock.Right);
            row.Children.Add(save);
            _txtBackupName = new Wpf.Ui.Controls.TextBox { FontSize = Ui.FontM, VerticalContentAlignment = VerticalAlignment.Center,
                                                           PlaceholderText = PT("Name (for example: the customer's settings)") };
            row.Children.Add(_txtBackupName);
            sp.Children.Add(row);
            sp.Children.Add(_backupList);
            var import = LinkText(PT("Import from a file…"), Import_Click);
            import.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(import);
            return sp;
        }

        private void RenderBackups()
        {
            _backupList.Children.Clear();
            var list = NetConfigService.Backups();
            if (list.Count == 0) { _backupList.Children.Add(NetWindowHelper.Hint(PT("No backup yet."))); return; }
            // the newest 3; the rest fold under "Show all", as the snapshots do
            foreach (var b in list.Take(_showAllBackups ? 50 : 3))
            {
                var g = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var texts = new StackPanel();
                texts.Children.Add(Txt(b.Auto ? PT("Automatic") + " · " + b.Name : b.Name, bold: !b.Auto));
                string what = string.Join(" · ", b.Adapters.Where(a => !a.IsVirtual).Take(2).Select(Summary));
                texts.Children.Add(Txt($"{b.When:dd.MM.yyyy HH:mm} · {what}", "TextSecondaryBrush", Ui.FontXS));
                var restore = NetWindowHelper.SecondaryButton(PT("Restore"));
                restore.Padding = new Thickness(10, 4, 10, 4); restore.VerticalAlignment = VerticalAlignment.Center;
                var bb = b;
                restore.Click += async (_, _) => { if (!_busy) await ChangeAsync(PT("Before restoring a backup"), async () => (await NetConfigService.RestoreAsync(bb)).Error, _orig?.Id); };
                var more = NetWindowHelper.SecondaryButton("⋯");
                more.Padding = new Thickness(8, 4, 8, 4); more.VerticalAlignment = VerticalAlignment.Center;
                var menu = new ContextMenu();
                var exp = new MenuItem { Header = PT("Export to a file…") };
                exp.Click += (_, _) => Export(bb);
                var del = new MenuItem { Header = PT("Delete") };
                del.Click += (_, _) => { NetConfigService.Delete(bb); RenderBackups(); };
                menu.Items.Add(exp); menu.Items.Add(del);
                more.Click += (_, _) => { menu.PlacementTarget = more; menu.IsOpen = true; };
                Grid.SetColumn(restore, 1); Grid.SetColumn(more, 2);
                g.Children.Add(texts); g.Children.Add(restore); g.Children.Add(more);
                _backupList.Children.Add(g);
            }
            if (list.Count > 3)
            {
                var more = LinkText(_showAllBackups ? PT("Show fewer") : PT("Show all ({0})", list.Count), () => { _showAllBackups = !_showAllBackups; RenderBackups(); });
                more.Margin = new Thickness(0, 6, 0, 0);
                _backupList.Children.Add(more);
            }
        }
        private bool _showAllBackups;

        private void Export(NetBackup b)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = $"network-{b.When:yyyyMMdd-HHmm}.json", Filter = "JSON|*.json" };
            if (dlg.ShowDialog() != true) return;
            try { NetConfigService.Export(b, dlg.FileName); _status.Text = PT("Saved to {0}", dlg.FileName); }
            catch (Exception ex) { _status.Text = ex.Message; }
        }

        private void Import_Click()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "JSON|*.json" };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var b = NetConfigService.Import(dlg.FileName);
                _status.Text = b == null ? PT("The file holds no network settings.") : PT("Imported. Press Restore next to it to use it.");
                RenderBackups();
            }
            catch (Exception ex) { _status.Text = PT("The file holds no network settings.") + " " + ex.Message; }
        }

        // ── quick repairs (moved here from the Quick fixes tab) ─────────────────────────────────────────────────────

        private UIElement BuildFixes()
        {
            var sp = new StackPanel();
            sp.Children.Add(Txt(PT("For a connection that misbehaves. A backup of the settings is made before a reset."), "TextSecondaryBrush", Ui.FontS));
            void Row(string name, string what, string button, Func<Task> act, bool warn = false)
            {
                var g = new Grid { Margin = new Thickness(0, 10, 0, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                texts.Children.Add(Txt(name, bold: true));
                texts.Children.Add(Txt(what, "TextSecondaryBrush", Ui.FontS));
                var b = NetWindowHelper.SecondaryButton(button);
                b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(10, 0, 0, 0);
                if (warn) b.SetResourceReference(Control.ForegroundProperty, "StatusWarnBrush");
                b.Click += async (_, _) =>
                {
                    if (_busy) return;
                    b.IsEnabled = false;
                    try { await act(); }
                    catch (Exception ex) { _status.Text = ex.Message; AppLogger.Swallowed(ex); }
                    finally { b.IsEnabled = true; }
                };
                Grid.SetColumn(b, 1);
                g.Children.Add(texts); g.Children.Add(b);
                var line = new Border { Height = 1, Margin = new Thickness(0, 10, 0, 0) };
                line.SetResourceReference(Border.BackgroundProperty, "RowSeparatorBrush");
                sp.Children.Add(line);
                sp.Children.Add(g);
            }
            Task Run(Action? a) { a?.Invoke(); return Task.CompletedTask; }
            Row(PT("Flush DNS"), PT("Clears the saved names. Helps when a site opens on one device but not on this one."), PT("Flush"), () => Run(_flushDns));
            Row(PT("Release / renew IP"), PT("Asks the router for a new address. The connection drops for a few seconds."), PT("Renew"), () => Run(_renewIp));
            Row(PT("MTU test"), PT("Finds the largest packet size the connection carries without splitting it."), PT("Test"), () => Run(_mtu));
            Row(PT("Winsock reset"), PT("Repairs the network stack. Needs a restart afterwards."), PT("Reset"), async () =>
            {
                await Task.Run(() => NetConfigService.Save(PT("Before a network reset"), true, _adapters));
                _winsock?.Invoke();
                RenderBackups();
            }, warn: true);
            Row(PT("Full network reset"), PT("Winsock, the IP settings, the DNS cache and the proxy, all at once — with a backup first. Needs a restart."), PT("Reset all"), async () =>
            {
                await Task.Run(() => NetConfigService.Save(PT("Before a network reset"), true, _adapters));
                var err = await NetAdvanced.FullResetAsync();
                RenderBackups();
                _status.Text = err == null ? PT("Network reset done. Restart the computer to finish.") : PT("Windows refused part of the change:") + " " + err;
                _status.SetResourceReference(TextBlock.ForegroundProperty, err == null ? "TextSecondaryBrush" : "StatusWarnBrush");
            }, warn: true);
            // the results of the repairs that the Network page runs (the same text it shows there)
            foreach (var src in new[] { _fixStatusSource, _mtuSource })
            {
                if (src == null) continue;
                var t = Txt("", "TextSecondaryBrush", Ui.FontS);
                t.Margin = new Thickness(0, 8, 0, 0);
                t.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(TextBlock.Text)) { Source = src });
                sp.Children.Add(t);
            }
            return sp;
        }

        // ── advanced ────────────────────────────────────────────────────────────────────────────────────────────────

        partial void BuildAdvancedMore();

        private async Task SafeAdvancedAsync()
        {
            try { await RenderAdvancedAsync(); }
            catch (Exception ex) { AppLogger.Swallowed(ex); }
        }

        private void BuildAdvanced()
        {
            _advBody.Children.Clear();
            BuildAdvancedMore();
            var note = Txt("", "TextSecondaryBrush", Ui.FontS);
            note.Inlines.Add(PT("Saved Wi-Fi passwords stay in") + " ");
            var wifi = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Wi-Fi →"));
            wifi.Click += (_, _) => OpenTool("Wifi");
            note.Inlines.Add(wifi);
            note.Inlines.Add(".");
            note.Margin = new Thickness(0, 4, 0, 0);
            _advBody.Children.Add(note);
        }
    }
}
