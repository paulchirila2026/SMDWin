using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SMDWin.Services;

using Button              = System.Windows.Controls.Button;
using Orientation         = System.Windows.Controls.Orientation;
using VerticalAlignment   = System.Windows.VerticalAlignment;

namespace SMDWin.Views.Net
{
    /// <summary>The Advanced card: adapter order, encrypted DNS, the hosts file, the proxy and the MAC address.</summary>
    public sealed partial class NetSettingsPage
    {
        private readonly StackPanel _advRows = new();

        partial void BuildAdvancedMore()
        {
            _advBody.Children.Add(_advRows);
        }

        /// <summary>One row: title, what it is, the current value and the actions.</summary>
        private void AdvRow(string title, string what, string value, string valueBrush, params Button[] actions)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var texts = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(Txt(title, bold: true));
            var v = Txt(value, valueBrush, Ui.FontS); v.Margin = new Thickness(10, 1, 0, 0);
            head.Children.Add(v);
            texts.Children.Add(head);
            texts.Children.Add(Txt(what, "TextSecondaryBrush", Ui.FontS));
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var b in actions) { b.Padding = new Thickness(10, 4, 10, 4); btns.Children.Add(b); }
            Grid.SetColumn(btns, 1);
            g.Children.Add(texts); g.Children.Add(btns);
            _advRows.Children.Add(g);
        }

        private Button Act(string text, Func<Task> run)
        {
            var b = NetWindowHelper.SecondaryButton(text);
            b.Click += async (_, _) =>
            {
                if (_busy) return;
                b.IsEnabled = false;
                try { await run(); }
                catch (Exception ex) { _status.Text = ex.Message; AppLogger.Swallowed(ex); }
                finally { b.IsEnabled = true; _ = RenderAdvancedAsync(); }
            };
            return b;
        }

        private void Report(string? err, string ok)
        {
            _status.Text = err == null ? ok : PT("Windows refused part of the change:") + " " + err;
            _status.SetResourceReference(TextBlock.ForegroundProperty, err == null ? "TextSecondaryBrush" : "StatusWarnBrush");
        }

        private async Task RenderAdvancedAsync()
        {
            var metrics = await NetAdvanced.MetricsAsync();
            var adapters = _adapters.Where(a => metrics.Any(m => m.Alias == a.Name)).ToList();
            var order = metrics.Where(m => adapters.Any(a => a.Name == m.Alias)).ToList();
            var sel = _orig;
            var mac = sel != null ? await Task.Run(() => NetAdvanced.MacInfo(sel.Id)) : (false, (string?)null);
            var hosts = await Task.Run(NetAdvanced.HostsCount);
            var proxy = await Task.Run(NetAdvanced.Proxy);
            var dohPreset = sel == null || sel.DnsAuto ? null : NetConfigService.Presets.FirstOrDefault(p => sel.Dns.Count > 0 && p.Primary == sel.Dns[0] && p.DohTemplate != null);
            bool dohOn = dohPreset != null && NetAdvanced.DohAvailable && await NetAdvanced.DohOnAsync(dohPreset.Primary);

            _advRows.Children.Clear();

            // the order of the adapters
            string orderText = order.Count == 0 ? "—" : string.Join(" › ", order.Select(m => m.Alias));
            bool auto = order.All(m => m.Auto);
            var first = sel != null && order.Count > 1 && order[0].Alias != sel.Name
                ? Act(PT("{0} first", sel.Name), async () =>
                  {
                      var names = new List<string> { sel.Name };
                      names.AddRange(order.Select(m => m.Alias).Where(a => a != sel.Name));
                      Report(await NetAdvanced.SetOrderAsync(names), PT("Windows now uses {0} first.", sel.Name));
                  })
                : null;
            var autoBtn = !auto ? Act(PT("Automatic"), async () => Report(await NetAdvanced.AutoOrderAsync(order.Select(m => m.Alias)), PT("Windows chooses the order again."))) : null;
            if (order.Count > 1)   // nothing to order with a single card
            AdvRow(PT("Order of the adapters"), PT("When several are connected, Windows uses the first one: the cable, the Wi-Fi or the VPN."),
                   orderText + (auto ? " · " + PT("automatic") : ""), "TextSecondaryBrush", new[] { first, autoBtn }.OfType<Button>().ToArray());

            // encrypted DNS: only when it can be used — Windows 11 and a chosen DNS server that supports it
            if (NetAdvanced.DohAvailable && dohPreset != null)
                AdvRow(PT("Encrypted DNS (DoH)"), PT("The provider no longer sees which sites are opened."), dohOn ? PT("turned on") : PT("turned off"), dohOn ? "StatusOkBrush" : "TextSecondaryBrush",
                       Act(dohOn ? PT("Turn off") : PT("Turn on"), async () =>
                           Report(await NetAdvanced.SetDohAsync(new[] { dohPreset.Primary, dohPreset.Secondary }, dohPreset.DohTemplate!, !dohOn),
                                  dohOn ? PT("Encrypted DNS is off.") : PT("Encrypted DNS is on."))));

            // hosts
            string hostsText = hosts.Entries < 0 ? PT("cannot be read") : hosts.Entries == 0 ? PT("empty") : PT("{0} entries, {1} blocked", hosts.Entries, hosts.Blocked);
            AdvRow(PT("The hosts file"), PT("Site names sent elsewhere or blocked on this PC. Unwanted programs sometimes write here."),
                   hostsText, hosts.Entries > 0 ? "StatusWarnBrush" : "TextSecondaryBrush",
                   Act(PT("Edit"), () => { NetAdvanced.EditHosts(); _status.Text = PT("A copy of the file was saved with the network backups."); return Task.CompletedTask; }));

            // proxy
            // proxy: kept as a check even when there is none (a quiet "none ✓"), with the button only when there is one
            if (proxy != null)
                AdvRow(PT("Proxy"), PT("Whether the traffic goes through another server first — often left behind by unwanted programs."),
                       proxy, "StatusWarnBrush",
                       Act(PT("Turn off"), () => { NetAdvanced.ProxyOff(); Report(null, PT("The proxy is off.")); return Task.CompletedTask; }));
            else
                AdvRow(PT("Proxy"), PT("The traffic goes straight out, through no other server."), PT("none") + " ✓", "StatusOkBrush");

            // MAC
            if (sel != null && mac.Item1)   // hidden when the card's driver does not allow a change
            {
                string macText = !mac.Item1 ? PT("the driver does not allow a change") : mac.Item2 != null ? PT("changed: {0}", mac.Item2) : PT("the card's own");
                var btns = new List<Button>();
                if (mac.Item1)
                {
                    btns.Add(Act(PT("Random"), async () => Report(await NetAdvanced.SetMacAsync(sel.Id, sel.Name, NetAdvanced.RandomMac()), PT("The card restarted with a new address."))));
                    if (mac.Item2 != null) btns.Add(Act(PT("Original"), async () => Report(await NetAdvanced.SetMacAsync(sel.Id, sel.Name, null), PT("The card restarted with its own address."))));
                }
                AdvRow(PT("MAC address of {0}", sel.Name), PT("The card restarts for a few seconds when it changes. The router may then give another address."),
                       macText, mac.Item2 != null ? "StatusWarnBrush" : "TextSecondaryBrush", btns.ToArray());
            }
        }
    }
}
