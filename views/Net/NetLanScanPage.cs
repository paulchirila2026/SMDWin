using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SMDWin.Models;
using SMDWin.Services;

// WPF type aliases — resolve ambiguity with System.Drawing / System.Windows.Forms
using Application          = System.Windows.Application;
using Brush                = System.Windows.Media.Brush;
using Brushes              = System.Windows.Media.Brushes;
using Button               = System.Windows.Controls.Button;
using Canvas               = System.Windows.Controls.Canvas;
using CheckBox             = System.Windows.Controls.CheckBox;
using ColorConverter       = System.Windows.Media.ColorConverter;
using ComboBox             = System.Windows.Controls.ComboBox;
using Cursors              = System.Windows.Input.Cursors;
using FontFamily           = System.Windows.Media.FontFamily;
using HorizontalAlignment  = System.Windows.HorizontalAlignment;
using MessageBox           = System.Windows.MessageBox;
using Orientation          = System.Windows.Controls.Orientation;
using Panel                = System.Windows.Controls.Panel;
using Point                = System.Windows.Point;
using TextBox              = System.Windows.Controls.TextBox;
using VerticalAlignment    = System.Windows.VerticalAlignment;

namespace SMDWin.Views.Net
{
    public class NetLanScanPage : NetToolPage
    {
        private readonly NetworkService _netSvc = new();
        private CancellationTokenSource? _cts;
        // each scan has a generation number. A completion (or an error) of an older scan, arriving after a new scan has already
        // started, is ignored — it does not overwrite the grid or the button state of the current scan.
        private int _scanGeneration;
        private TextBlock  _txtStatus  = null!;
        private DataGrid   _grid       = null!;
        private Button     _btnScan    = null!;
        private Button     _btnStop    = null!;

        // Detail panel elements
        private Border     _detailPanel = null!;
        private TextBlock  _detailTitle = null!;
        private ItemsControl _detailItems = null!;
        private SMDWin.Models.LocalNetworkDevice? _selectedDevice;

        public NetLanScanPage()
        {
            NetWindowHelper.SetupWindow(this, "LAN Scanner — SMDWin", 780, 560);
            Content = BuildUI();
            Closed += (_, _) => _cts?.Cancel();
            // the first scan starts when the page is first shown; later Loaded events (theme change, layout) do not scan again
            bool scannedOnce = false;
            Loaded += (s, e) => { if (scannedOnce) return; scannedOnce = true; LanScanStart_Click(s, e); };
        }

        private UIElement BuildUI()
        {
            var root = new Grid { Margin = new Thickness(20, 16, 20, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var hdrLan = new Grid { Margin = new Thickness(0,0,0,12) };
            hdrLan.ColumnDefinitions.Add(new ColumnDefinition());
            hdrLan.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock { Text = LanguageService.S("NetTools", "LanScannerTitle"), FontSize = Ui.FontXL, FontWeight = FontWeights.Bold,
                Foreground = NetWindowHelper.Res("TextPrimaryBrush") });
            titleStack.Children.Add(new TextBlock { Text = LanguageService.S("NetTools", "LanScannerSubtitle"),
                FontSize = Ui.FontS, Foreground = NetWindowHelper.Res("TextSecondaryBrush"), Margin = new Thickness(0,2,0,0) });
            Grid.SetColumn(titleStack, 0); hdrLan.Children.Add(titleStack);
            var lanActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Tag = "ActionPanel" };
            _btnScan = NetWindowHelper.PrimaryButton("▶ Scan", MainWindow.PT("Scan your local network for active devices"));
            _btnStop = NetWindowHelper.DangerButton("■ Stop", MainWindow.PT("Stop the current scan"));
            _btnStop.IsEnabled = false;
            _btnScan.Click += LanScanStart_Click;
            _btnStop.Click += LanScanStop_Click;
            lanActions.Children.Add(NetWindowHelper.MakeStartStopToggle(_btnScan, _btnStop));
            NetWindowHelper.AddCloseButton(this, lanActions);
            Grid.SetColumn(lanActions, 1); hdrLan.Children.Add(lanActions);
            Grid.SetRow(hdrLan, 0); root.Children.Add(hdrLan);
            NetWindowHelper.MakeDraggable(hdrLan, this);

            _txtStatus = new TextBlock { Text = MainWindow.PT("Press Scan to discover devices on the local network."),
                FontSize = Ui.FontS, Foreground = NetWindowHelper.Res("TextSecondaryBrush"), Margin = new Thickness(0,0,0,8) };
            Grid.SetRow(_txtStatus, 1); root.Children.Add(_txtStatus);

            // Grid + overlay in same row
            var gridHost = new Grid();
            _grid = new DataGrid
            { Style = (Style)System.Windows.Application.Current.Resources["VanillaDataGridStyle"],
                AutoGenerateColumns = false, IsReadOnly = true,
                Background = NetWindowHelper.Res("CardSurfaceBrush"),
                Foreground = NetWindowHelper.Res("TextPrimaryBrush"),
                BorderThickness = new Thickness(0), GridLinesVisibility = DataGridGridLinesVisibility.None,
                // S170: rows size to their text (at least 38 px): at a fixed 34 px "ping" and "Technology" lost the bottom
                // of their letters, which read as blurred text
                MinRowHeight = 38, ColumnHeaderHeight = 38, SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow
            };
            var rowStyle = NetWindowHelper.DefaultRowStyle();
            var routerTrigger = new DataTrigger { Binding = new System.Windows.Data.Binding("IsRouter"), Value = true };
            routerTrigger.Setters.Add(new Setter(DataGridRow.FontWeightProperty, FontWeights.Bold));
            routerTrigger.Setters.Add(new Setter(DataGridRow.BackgroundProperty,
                new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(28, 96, 175, 255))));
            routerTrigger.Setters.Add(new Setter(DataGridRow.ToolTipProperty,
                MainWindow.PT("This is your router (default gateway)")));
            rowStyle.Triggers.Add(routerTrigger);
            _grid.RowStyle = rowStyle;
            _grid.Columns.Add(new DataGridTextColumn { Header = "IP",        Binding = new System.Windows.Data.Binding("IpAddress"),  Width = new DataGridLength(1, DataGridLengthUnitType.SizeToCells), MinWidth = 130 });
            // the type, and a separate "NEW" label (accent, small, bold) for a device seen for the first time — as in Process Monitor
            var typeCell = new FrameworkElementFactory(typeof(StackPanel));
            typeCell.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            typeCell.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var typeText = new FrameworkElementFactory(typeof(TextBlock));
            typeText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("DeviceType"));
            typeCell.AppendChild(typeText);
            var newText = new FrameworkElementFactory(typeof(TextBlock));
            newText.SetValue(TextBlock.TextProperty, MainWindow.PT("NEW"));
            newText.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            newText.SetValue(TextBlock.FontSizeProperty, Ui.FontXS);
            newText.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 0, 0, 0));
            newText.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            newText.SetValue(FrameworkElement.ToolTipProperty, MainWindow.PT("First time seen on this network"));
            newText.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
            newText.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("IsNew") { Converter = new BooleanToVisibilityConverter() });
            typeCell.AppendChild(newText);
            _grid.Columns.Add(new DataGridTemplateColumn
            {
                Header = MainWindow.PT("Type"), SortMemberPath = "DeviceType", CellTemplate = new DataTemplate { VisualTree = typeCell },
                Width = new DataGridLength(1, DataGridLengthUnitType.SizeToCells), MinWidth = 140,
            });
            _grid.Columns.Add(new DataGridTextColumn { Header = "Hostname",  Binding = new System.Windows.Data.Binding("Hostname"),   Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            _grid.Columns.Add(new DataGridTextColumn { Header = "MAC",       Binding = new System.Windows.Data.Binding("MacAddress"), Width = new DataGridLength(1, DataGridLengthUnitType.SizeToCells), MinWidth = 160 });
            var vendorCol = new DataGridTextColumn { Header = "Vendor", Binding = new System.Windows.Data.Binding("Vendor"),
                Width = new DataGridLength(1.4, DataGridLengthUnitType.Star) };
            var vendorStyle = new System.Windows.Style(typeof(TextBlock));
            vendorStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, System.Windows.TextTrimming.CharacterEllipsis));
            vendorStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("Vendor")));
            vendorCol.ElementStyle = vendorStyle;
            _grid.Columns.Add(vendorCol);
            _grid.Columns.Add(new DataGridTextColumn { Header = MainWindow.PT("Ping"), Binding = new System.Windows.Data.Binding("PingDisplay"),Width = new DataGridLength(1, DataGridLengthUnitType.SizeToHeader), MinWidth = 120 });
            _grid.Columns.Add(new DataGridTextColumn { Header = "Status",    Binding = new System.Windows.Data.Binding("StatusDisplay"),     Width = new DataGridLength(1, DataGridLengthUnitType.SizeToHeader), MinWidth = 90 });
            foreach (var col in _grid.Columns.OfType<DataGridTextColumn>())
            {
                var st = new System.Windows.Style(typeof(TextBlock), col.ElementStyle);
                st.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
                st.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, System.Windows.TextTrimming.CharacterEllipsis));
                col.ElementStyle = st;
            }
            _grid.MouseDoubleClick += LanDeviceGrid_DoubleClick;

            NetWindowHelper.EnableRightClickSelect(_grid);
            var ctx = new ContextMenu();
            string? SelIp() => (_grid.SelectedItem as SMDWin.Models.LocalNetworkDevice)?.IpAddress;
            string? SelMac() => (_grid.SelectedItem as SMDWin.Models.LocalNetworkDevice)?.MacAddress;
            var miIp = new MenuItem { Header = MainWindow.PT("Copy IP address") };
            miIp.Click += (_, _) => { if (SelIp() is { Length: > 0 } ip) System.Windows.Clipboard.SetText(ip); };
            var miMac = new MenuItem { Header = MainWindow.PT("Copy MAC address") };
            miMac.Click += (_, _) => { if (SelMac() is { Length: > 0 } m && m != "—") System.Windows.Clipboard.SetText(m); };
            var miPing = new MenuItem { Header = MainWindow.PT("Ping this device") };
            miPing.Click += (_, _) => { if (SelIp() is { Length: > 0 } ip) NetToolPage.OpenTool("Ping", ip); };
            var miWeb = new MenuItem { Header = MainWindow.PT("Open in browser") };
            miWeb.Click += (_, _) =>
            {
                if (SelIp() is not { Length: > 0 } ip) return;
                OpenIpInBrowser(ip);
            };
            ctx.Items.Add(miIp); ctx.Items.Add(miMac); ctx.Items.Add(new Separator()); ctx.Items.Add(miPing); ctx.Items.Add(miWeb);
            _grid.ContextMenu = ctx;
            var _phLan = NetWindowHelper.MakePlaceholder(MainWindow.PT("No devices found — run a scan"), "🖥");
            _grid.Tag = null; // ensure no conflict
            gridHost.Children.Add(_grid);
            gridHost.Children.Add(_phLan);
            // before the first device: what the scan does (then, while it runs, what it is doing) instead of an empty table
            _intro = new NetIntroCard("\uE968", MainWindow.PT("Devices on your network"),
                MainWindow.PT("Finds every device connected to the same network as this PC — router, computers, phones, printers, cameras, TVs — with its address, maker and probable type."),
                MainWindow.PT("about 40 seconds"), MainWindow.PT("devices appear as they answer"));
            gridHost.Children.Add(_intro);

            // Detail overlay
            // S171: the shadow sits on a separate border behind the panel. A DropShadowEffect on the panel itself makes WPF draw
            // the whole panel (text included) as a soft bitmap — the text was blurred, and redrawing it every 2 s (ping
            // refresh) cost 0.6–0.9 s of UI time on the E14.
            var detailCard = new Border
            {
                Background = NetWindowHelper.Res("BgCardBrush"),
                CornerRadius = new CornerRadius(8),
                BorderBrush = NetWindowHelper.Res("ControlStrokeBrush"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(20,16,20,16),
            };
            var detailShadow = new Border
            {
                Background = NetWindowHelper.Res("BgCardBrush"),
                CornerRadius = new CornerRadius(8),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Direction = 270, Opacity = 0.30, Color = System.Windows.Media.Colors.Black, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance },
            };
            var detailStack = new Grid();
            detailStack.Children.Add(detailShadow);
            detailStack.Children.Add(detailCard);
            _detailPanel = new Border
            {
                Child = detailStack,
                Margin = new Thickness(16, 10, 16, 16),
                // S170: at the right edge, so the IP / type / name columns stay visible
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right,
                MinWidth = 340, MaxWidth = 440,
                Visibility = Visibility.Collapsed
            };
            var detailRoot = new StackPanel();
            var detailHeader = new Grid { Margin = new Thickness(0,0,0,12) };
            detailHeader.ColumnDefinitions.Add(new ColumnDefinition());
            detailHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _detailTitle = new TextBlock { FontSize = Ui.FontXL, FontWeight = FontWeights.Bold,
                Foreground = NetWindowHelper.Res("TextPrimaryBrush"),
                Cursor = Cursors.Hand,
                ToolTip = MainWindow.PT("Click to open this IP in your browser (useful for printers, routers, and other devices with a web interface)") };
            // the address shown in the title is the one opened (it does not depend on the table selection, which changes on rescan)
            _detailTitle.PreviewMouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                OpenIpInBrowser(_detailTitle.Text);
            };
            Grid.SetColumn(_detailTitle, 0); detailHeader.Children.Add(_detailTitle);
            var closeBtn = new Button { Content = "✕", Width = 28, Height = 28,
                Background = System.Windows.Media.Brushes.Transparent,
                Foreground = NetWindowHelper.Res("TextSecondaryBrush"),
                BorderThickness = new Thickness(0), FontSize = Ui.FontXL,
                Cursor = System.Windows.Input.Cursors.Hand };
            closeBtn.Click += (_, _) => _detailPanel.Visibility = Visibility.Collapsed;
            Grid.SetColumn(closeBtn, 1); detailHeader.Children.Add(closeBtn);
            detailRoot.Children.Add(detailHeader);

            _detailItems = new ItemsControl();
            var itemTemplate = new DataTemplate();
            var itemPanel = new FrameworkElementFactory(typeof(StackPanel));
            itemPanel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            itemPanel.SetValue(FrameworkElement.MarginProperty, new Thickness(0,3,0,3));
            var lblFef = new FrameworkElementFactory(typeof(TextBlock));
            lblFef.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Label"));
            lblFef.SetValue(TextBlock.FontSizeProperty, 11.0);
            lblFef.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            lblFef.SetValue(TextBlock.ForegroundProperty, NetWindowHelper.Res("TextSecondaryBrush"));
            lblFef.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Top);
            lblFef.SetValue(FrameworkElement.WidthProperty, 130.0);
            var valFef = new FrameworkElementFactory(typeof(TextBlock));
            valFef.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Value"));
            valFef.SetValue(TextBlock.FontSizeProperty, 12.0);
            valFef.SetValue(TextBlock.ForegroundProperty, NetWindowHelper.Res("TextPrimaryBrush"));
            valFef.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            valFef.SetValue(FrameworkElement.WidthProperty, 300.0);
            itemPanel.AppendChild(lblFef);
            itemPanel.AppendChild(valFef);
            itemTemplate.VisualTree = itemPanel;
            _detailItems.ItemTemplate = itemTemplate;
            detailRoot.Children.Add(_detailItems);

            var actionRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,12,0,0) };
            var btnPing = NetWindowHelper.SecondaryButton(MainWindow.PT("📡 Ping Again"));
            btnPing.Padding = new Thickness(10,5,10,5);
            btnPing.Click += async (_, _) => { if (_selectedDevice != null) await ShowDeviceDetailAsync(_selectedDevice); };
            var btnPS = NetWindowHelper.SecondaryButton(MainWindow.PT("Port Scan"), MainWindow.PT("Run a port scan on the selected device"));
            btnPS.Padding = new Thickness(10,5,10,5);
            btnPS.Margin = new Thickness(8,0,0,0);
            btnPS.Click += (_, _) =>
            {
                if (_selectedDevice == null) return;
                _detailPanel.Visibility = Visibility.Collapsed;
                OpenTool("Ports");
            };
            actionRow.Children.Add(btnPing);
            actionRow.Children.Add(btnPS);
            detailRoot.Children.Add(actionRow);
            detailCard.Child = detailRoot;
            gridHost.Children.Add(_detailPanel);
            System.Windows.Controls.Panel.SetZIndex(_detailPanel, 10);

            Grid.SetRow(gridHost, 2); root.Children.Add(gridHost);
            return root;
        }

        public override bool SelfTestStart() { LanScanStart_Click(this, new RoutedEventArgs()); return true; }
        public override void SelfTestStop() { if (_cts != null && !_cts.IsCancellationRequested) LanScanStop_Click(this, new RoutedEventArgs()); }

        private async void LanScanStart_Click(object s, RoutedEventArgs e)
        {
            var oldCts = _cts;
            oldCts?.Cancel();
            int myGen = ++_scanGeneration;
            var cts = new CancellationTokenSource();
            _cts = cts;
            if (oldCts != null)
            {
                // The old CancellationTokenSource is released after a short delay (the in-flight tasks of the old scan may still
                // briefly read IsCancellationRequested from it).
                _ = Task.Run(async () => { try { await Task.Delay(500); } catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); } oldCts.Dispose(); });
            }

            _btnScan.IsEnabled = false; _btnStop.IsEnabled = true;
            var live = new System.Collections.ObjectModel.ObservableCollection<LocalNetworkDevice>();
            _grid.ItemsSource = live;
            _intro.SetText(MainWindow.PT("Scanning the network…"), MainWindow.PT("Each device appears in the table as soon as it answers; names and makers are filled in at the end."),
                MainWindow.PT("about 40 seconds"));
            _intro.Visibility = Visibility.Visible;
            _txtStatus.Text = LanguageService.S("Network", "ScanningLocalNetwork");
            try
            {
                var progress = new Progress<string>(msg =>
                {
                    if (myGen != _scanGeneration) return; // an older scan — ignored
                    Dispatcher.Invoke(() => _txtStatus.Text = msg);
                });
                var thisPc = LocalAddresses();
                void OnFound(LocalNetworkDevice d) => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (myGen != _scanGeneration) return;
                    Classify(d, thisPc, null);
                    // kept in address order while it fills
                    int i = 0;
                    while (i < live.Count && IpSortKey(live[i].IpAddress) < IpSortKey(d.IpAddress)) i++;
                    live.Insert(i, d);
                    _intro.Visibility = Visibility.Collapsed;
                }));
                var devices = await _netSvc.ScanLocalNetworkAsync(progress, OnFound, cts.Token);
                if (myGen != _scanGeneration) return; // a new scan started in the meantime
                // the broadcast address (.255, FF:FF:FF:FF:FF:FF) and multicast entries from the ARP table are not devices
                devices = devices.Where(d => !d.IpAddress.EndsWith(".255", StringComparison.Ordinal)
                                             && !d.MacAddress.StartsWith("FF:FF:FF", StringComparison.OrdinalIgnoreCase)
                                             && !d.MacAddress.StartsWith("01:00:5E", StringComparison.OrdinalIgnoreCase)).ToList();
                // this PC: its own MAC and maker (the ARP table never lists the PC itself)
                foreach (var d in devices.Where(d => thisPc.Contains(d.IpAddress) && (d.MacAddress == "—" || string.IsNullOrEmpty(d.MacAddress))))
                    if (OwnMac(d.IpAddress) is { } mac) { d.MacAddress = mac; d.Vendor = NetworkService.LookupVendor(mac); }

                // new since the previous scan of this network (the network is known by its router's MAC)
                var router = devices.FirstOrDefault(d => d.IsRouter);
                string netKey = router != null ? LanKnownDevices.KeyOf(router.IpAddress, router.MacAddress) : "subnet:" + string.Join(".", (devices.FirstOrDefault()?.IpAddress ?? "").Split('.').Take(3));
                var previous = LanKnownDevices.Previous(netKey);
                foreach (var d in devices) Classify(d, thisPc, previous);
                LanKnownDevices.Save(netKey, devices.Select(d => LanKnownDevices.KeyOf(d.IpAddress, d.MacAddress)));

                _grid.ItemsSource = devices.OrderBy(d => IpSortKey(d.IpAddress)).ToList();

                // a closer look at the unclear ones: a camera answers on 554, a printer on 9100 / 631 / 515
                var unclear = devices.Where(d => LanDeviceInfo.Guess(d.Vendor, d.Hostname, d.IsRouter, thisPc.Contains(d.IpAddress))
                                                 is LanDeviceKind.Unknown or LanDeviceKind.NetworkDevice or LanDeviceKind.SmartDevice or LanDeviceKind.Apple or LanDeviceKind.Computer).ToList();
                var refined = await Task.WhenAll(unclear.Select(async d => (d, k: await LanDeviceProbe.RefineAsync(d.IpAddress, cts.Token))));
                if (myGen != _scanGeneration) return;
                bool changed = false;
                foreach (var (d, k) in refined)
                    if (k is { } kind)
                    {
                        d.DeviceType = KindText(kind);
                        d.TypeDisplay = d.DeviceType;
                        changed = true;
                    }
                if (changed) _grid.Items.Refresh();
                _intro.Visibility = devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (devices.Count == 0)
                    _intro.SetText(MainWindow.PT("No devices answered"), MainWindow.PT("Check that this PC is connected to a network (not only to a VPN) and try again."));
                _txtStatus.Text = LanSummary(devices);
            }
            catch (OperationCanceledException)
            {
                if (myGen == _scanGeneration) _txtStatus.Text = LanguageService.S("Network", "ScanStopped");
            }
            catch (Exception ex)
            {
                if (myGen == _scanGeneration) _txtStatus.Text = MainWindow.PT("Scan error: {0}", ex.Message);
            }
            finally
            {
                if (myGen == _scanGeneration) { _btnScan.IsEnabled = true; _btnStop.IsEnabled = false; }
            }
        }

        private NetIntroCard _intro = null!;

        private static string KindText(LanDeviceKind k) => k switch
        {
            LanDeviceKind.Router        => MainWindow.PT("Router"),
            LanDeviceKind.ThisPc        => MainWindow.PT("This PC"),
            LanDeviceKind.Computer      => MainWindow.PT("Computer"),
            LanDeviceKind.Phone         => MainWindow.PT("Phone"),
            LanDeviceKind.Printer       => MainWindow.PT("Printer"),
            LanDeviceKind.Camera        => MainWindow.PT("Camera"),
            LanDeviceKind.Tv            => MainWindow.PT("TV / media"),
            LanDeviceKind.Console       => MainWindow.PT("Game console"),
            LanDeviceKind.NetworkDevice => MainWindow.PT("Network device"),
            LanDeviceKind.SmartDevice   => MainWindow.PT("Smart device"),
            LanDeviceKind.Apple         => MainWindow.PT("Apple device"),
            LanDeviceKind.Pos           => MainWindow.PT("Cash register / POS"),
            _                           => MainWindow.PT("Unknown"),
        };

        /// <summary>Sets the probable type (and "new" when the previous scan of this network did not have it).</summary>
        private static void Classify(LocalNetworkDevice d, HashSet<string> thisPc, HashSet<string>? previous)
        {
            var kind = LanDeviceInfo.Guess(d.Vendor, d.Hostname, d.IsRouter, thisPc.Contains(d.IpAddress));
            d.DeviceType = KindText(kind);
            d.IsNew = previous != null && !previous.Contains(LanKnownDevices.KeyOf(d.IpAddress, d.MacAddress));
            d.TypeDisplay = d.DeviceType;
        }

        /// <summary>"7 devices · Computer 2 · Phone 3 · Router 1 · 1 new since the last scan".</summary>
        private static string LanSummary(List<LocalNetworkDevice> devices)
        {
            var parts = new List<string> { MainWindow.PT("{0} devices", devices.Count) };
            parts.AddRange(devices.GroupBy(d => d.DeviceType).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"));
            int fresh = devices.Count(d => d.IsNew);
            if (fresh > 0) parts.Add(MainWindow.PT("{0} new since the last scan", fresh));
            return string.Join("  ·  ", parts);
        }

        private static HashSet<string> LocalAddresses()
        {
            var set = new HashSet<string>();
            try
            {
                foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                        if (ua.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) set.Add(ua.Address.ToString());
            }
            catch (Exception ex) { AppLogger.Debug($"LAN local addresses: {ex.Message}"); }
            return set;
        }

        private static string? OwnMac(string ip)
        {
            try
            {
                foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                    if (ni.GetIPProperties().UnicastAddresses.Any(u => u.Address.ToString() == ip))
                    {
                        var b = ni.GetPhysicalAddress().GetAddressBytes();
                        return b.Length == 6 ? string.Join(":", b.Select(x => x.ToString("X2"))) : null;
                    }
            }
            catch (Exception ex) { AppLogger.Debug($"LAN own MAC: {ex.Message}"); }
            return null;
        }

        private static uint IpSortKey(string ip)
        {
            var p = ip.Split('.');
            if (p.Length != 4) return uint.MaxValue;
            uint k = 0;
            foreach (var x in p) k = (k << 8) | (uint)(byte.TryParse(x, out var b) ? b : 0);
            return k;
        }

        private void LanScanStop_Click(object s, RoutedEventArgs e)
        {
            _cts?.Cancel();
            _btnScan.IsEnabled = true; _btnStop.IsEnabled = false;
        }

        private static void OpenIpInBrowser(string? ip)
        {
            if (string.IsNullOrWhiteSpace(ip) || !System.Net.IPAddress.TryParse(ip.Trim(), out var addr)) return;
            string url = "http://" + addr;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex)
            {
                AppLogger.Warning(ex, "LAN open in browser (shell)");
                // plan B: the same address through explorer, when the default association for http does not respond
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SMDWin.Services.WinTool.Exe("explorer.exe"), url) { UseShellExecute = true }); }
                catch (Exception ex2) { AppLogger.Warning(ex2, "LAN open in browser (explorer)"); }
            }
        }

        private void LanDeviceGrid_DoubleClick(object s, System.Windows.Input.MouseButtonEventArgs e) => LanDeviceGrid_DoubleClickCore(s, e).Watch("LanDeviceGrid_DoubleClick");
        private async Task LanDeviceGrid_DoubleClickCore(object s, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_grid.SelectedItem is not SMDWin.Models.LocalNetworkDevice dev) return;
            _selectedDevice = dev;
            await ShowDeviceDetailAsync(dev);
        }

        private async System.Threading.Tasks.Task ShowDeviceDetailAsync(SMDWin.Models.LocalNetworkDevice dev)
        {
            _detailPanel.Visibility = Visibility.Collapsed;
            var items = new List<DeviceDetailRow>
            {
                new("IP Address",   dev.IpAddress),
                new("Hostname",     dev.Hostname != "—" ? dev.Hostname : "Resolving…"),
                new(MainWindow.PT("MAC Address"),  dev.MacAddress),
                new(MainWindow.PT("Vendor / OUI"), dev.Vendor),
                new("Ping",         dev.PingDisplay),
                new("Status",       dev.Status),
                new(MainWindow.PT("Common ports"), "Checking…"),
            };
            _detailItems.ItemsSource = items;
            _detailTitle.Text = dev.IpAddress;
            _detailPanel.Visibility = Visibility.Visible;

            await System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    using var ping = new System.Net.NetworkInformation.Ping();
                    var r = await ping.SendPingAsync(dev.IpAddress, 1500);
                    if (r.Status == System.Net.NetworkInformation.IPStatus.Success) dev.PingMs = r.RoundtripTime.ToString();
                }
                catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); }
                string hostname = dev.Hostname;
                if (hostname == "—")
                {
                    try { hostname = (await SMDWin.Services.NetworkService.GetHostEntryObserved(dev.IpAddress).WaitAsync(TimeSpan.FromSeconds(2))).HostName; dev.Hostname = hostname; }
                    catch { hostname = "—"; }
                }

                var commonPorts = new (int Port, string Label)[]
                {
                    (80, "HTTP"), (443, "HTTPS"), (22, "SSH"), (445, "SMB/File sharing"),
                    (3389, "RDP"), (8080, "HTTP-alt"), (21, "FTP"), (23, "Telnet"),
                };
                var openPorts = new List<string>();
                var portTasks = commonPorts.Select(async cp =>
                {
                    try
                    {
                        using var client = new System.Net.Sockets.TcpClient();
                        var connectTask = client.ConnectAsync(dev.IpAddress, cp.Port);
                        var timeoutTask = System.Threading.Tasks.Task.Delay(400);
                        if (await System.Threading.Tasks.Task.WhenAny(connectTask, timeoutTask) == connectTask && client.Connected)
                            lock (openPorts) openPorts.Add($"{cp.Port} ({cp.Label})");
                    }
                    catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); }
                }).ToArray();
                await System.Threading.Tasks.Task.WhenAll(portTasks);
                string portsText = openPorts.Count > 0 ? string.Join(", ", openPorts.OrderBy(p => p)) : MainWindow.PT("None of the common ports respond");

                Dispatcher.Invoke(() => _detailItems.ItemsSource = new List<DeviceDetailRow>
                {
                    new("IP Address",   dev.IpAddress),
                    new("Hostname",     hostname),
                    new(MainWindow.PT("MAC Address"),  dev.MacAddress),
                    new(MainWindow.PT("Vendor / OUI"), dev.Vendor),
                    new("Ping",         dev.PingDisplay),
                    new("Status",       dev.Status),
                    new(MainWindow.PT("Common ports"), portsText),
                });
            });
        }
    }

    internal record DeviceDetailRow(string Label, string Value);
}
