using System;
using SMDWin.Views;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using SMDWin;
using SMDWin.Models;
using SMDWin.Services;
using Forms = System.Windows.Forms;
using Application      = System.Windows.Application;
using MessageBox       = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage  = System.Windows.MessageBoxImage;
using MessageBoxResult = System.Windows.MessageBoxResult;
using SaveFileDialog   = Microsoft.Win32.SaveFileDialog;
using ToolTip          = System.Windows.Controls.ToolTip;
using OpenFileDialog   = Microsoft.Win32.OpenFileDialog;
using Button           = System.Windows.Controls.Button;
using Brush            = System.Windows.Media.Brush;
using WpfColor         = System.Windows.Media.Color;
using WpfColorConv     = System.Windows.Media.ColorConverter;

namespace SMDWin.Views
{
    public partial class MainWindow
    {
        // ══ Drivers B: the NEEDS ATTENTION card ═══════════════════════════════════════════
        // All devices without a driver, with an error or with an unsigned driver (from the whole list, not only the current
        // filter), as a table: device, maker, state, identifier, action. Only "Search all" is a blue button.
        private bool _driversAttnExpanded;
        private static readonly double[] AttnColumns = { 3.4, 1.3, 1.9, 2.1 };

        private void UpdateDriversAttention()
        {
            try
            {
                if (DriversAttentionList == null) return;
                DriversAttentionList.Children.Clear();

                var missing  = _allDevices.Where(d => d.IsMissing).ToList();
                var errors   = _allDevices.Where(d => !d.IsMissing && d.HasError).ToList();
                var unsigned = _allDevices.Where(d => !d.IsMissing && d.ErrorCode == 0 && !d.IsSigned).ToList();
                int total = missing.Count + errors.Count + unsigned.Count;
                int needDriver = missing.Count + errors.Count;

                DriversAttentionList.Columns = 1;
                if (BtnDriversAttnSearchAll != null)
                {
                    BtnDriversAttnSearchAll.Visibility = needDriver > 0 ? Visibility.Visible : Visibility.Collapsed;
                    if (TxtDriversAttnSearchAll != null)
                        TxtDriversAttnSearchAll.Text = needDriver > 1 ? PT("Search all {0} online", needDriver) : PT("Search online");
                }

                if (total == 0)
                {
                    TxtDriversAttnCaption.Text = MainWindow.PT("All good");
                    TxtDriversAttnCaption.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                    TxtDriversAttnSub.Text = _allDevices.Count == 0 ? PT("Scanning devices…") : PT("All {0} devices have a working, signed driver", _allDevices.Count);
                    DriversAttnIcon.Data = SMDWin.Services.FluentIcons.Get("checkmark_circle");
                    return;
                }
                TxtDriversAttnCaption.Text = needDriver == 1 ? PT("1 device without a working driver") : needDriver > 1 ? PT("{0} devices without a working driver", needDriver) : PT("Needs attention");
                TxtDriversAttnCaption.SetResourceReference(TextBlock.ForegroundProperty, needDriver > 0 ? "StatusProblemBrush" : "TextPrimaryBrush");
                var parts = new List<string> { PT("{0} of {1} devices", total, _allDevices.Count) };
                if (unsigned.Count > 0) parts.Add(PT("{0} not signed", unsigned.Count));
                TxtDriversAttnSub.Text = string.Join(" · ", parts);
                DriversAttnIcon.Data = SMDWin.Services.FluentIcons.Get("warning");

                // the graphics card first, then the network: without them the rest of the work is harder
                var rows = missing.Concat(errors).OrderBy(AttnRank).ThenBy(d => d.Name).Select(d => (d, search: true))
                                  .Concat(unsigned.OrderBy(d => d.Name).Select(d => (d, search: false))).ToList();
                const int Collapsed = 6;
                // one hidden row is not worth a "show" line
                bool tooMany = rows.Count > Collapsed + 1;
                DriversAttentionList.Children.Add(AttentionHead());
                foreach (var (d, search) in _driversAttnExpanded || !tooMany ? rows : rows.Take(Collapsed)) DriversAttentionList.Children.Add(AttentionRow(d, search));
                if (tooMany)
                {
                    var line = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontSize = Ui.FontS };
                    line.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    var link = new System.Windows.Documents.Run(_driversAttnExpanded ? PT("Show fewer") : PT("Show the other {0}", rows.Count - Collapsed)) { FontWeight = FontWeights.SemiBold };
                    link.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "AccentTextBrush");
                    line.Inlines.Add(link);
                    if (!_driversAttnExpanded)
                        line.Inlines.Add(new System.Windows.Documents.Run("   " + string.Join(", ", rows.Skip(Collapsed).Select(r => AttnName(r.d)).GroupBy(x => x).Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key))));
                    var more = new Border
                    {
                        BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 11, 0, 9), Cursor = System.Windows.Input.Cursors.Hand,
                        Background = System.Windows.Media.Brushes.Transparent, Child = line,
                    };
                    more.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
                    more.MouseLeftButtonUp += (_, _) => { _driversAttnExpanded = !_driversAttnExpanded; UpdateDriversAttention(); };
                    DriversAttentionList.Children.Add(more);
                }
            }
            catch (Exception ex) { AppLogger.Warning(ex, "UpdateDriversAttention"); }
        }

        private static bool IsDisplay(DeviceManagerEntry d) => (d.DeviceClass ?? "").Contains("Display", StringComparison.OrdinalIgnoreCase);
        private static int AttnRank(DeviceManagerEntry d) => IsDisplay(d) ? 0 : (d.DeviceClass ?? "").StartsWith("Net", StringComparison.OrdinalIgnoreCase) ? 1 : 2;

        /// <summary>The name in the table: two graphics cards on the Microsoft driver have the same name in Windows, so the maker is said.</summary>
        private static string AttnName(DeviceManagerEntry d)
        {
            string vendor = DeviceVendor.FromId(d.HardwareId);
            if (vendor.Length > 0 && GpuPackage.IsBasicDriver(d.Name)) return PT("{0} graphics card", vendor);
            return string.IsNullOrWhiteSpace(d.Name) ? PT("(unknown device)") : d.Name;
        }

        /// <summary>The columns are shares of the width, so the header and every row line up.</summary>
        private static Grid AttentionGrid()
        {
            var g = new Grid();
            foreach (double w in AttnColumns) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            return g;
        }

        private static TextBlock AttnText(string text, string brush, double size, string? tip = null)
        {
            var t = new TextBlock { Text = text, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), ToolTip = tip };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        private static FrameworkElement AttentionHead()
        {
            var g = AttentionGrid();
            g.Margin = new Thickness(0, 4, 0, 5);
            string[] heads = { PT("Device"), PT("Manufacturer"), PT("Status"), PT("Identifier") };
            for (int i = 0; i < heads.Length; i++) { var h = AttnText(heads[i], "TextSecondaryBrush", Ui.FontXS); Grid.SetColumn(h, i); g.Children.Add(h); }
            return g;
        }

        private FrameworkElement AttentionRow(DeviceManagerEntry d, bool searchAction)
        {
            var row = AttentionGrid();
            string shown = AttnName(d), vendor = DeviceVendor.FromId(d.HardwareId);
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = AttnText(shown, "TextPrimaryBrush", Ui.FontS, d.HardwareId);
            if (IsDisplay(d)) name.FontWeight = FontWeights.SemiBold;
            names.Children.Add(name);
            if (shown != d.Name && !string.IsNullOrWhiteSpace(d.Name)) names.Children.Add(AttnText(PT("in Windows: {0}", d.Name), "TextSecondaryBrush", Ui.FontXS));
            row.Children.Add(names);

            if (vendor.Length == 0 && !string.IsNullOrWhiteSpace(d.Manufacturer) && !d.Manufacturer.StartsWith("(")) vendor = d.Manufacturer;
            var made = AttnText(vendor.Length > 0 ? vendor : "—", "TextPrimaryBrush", Ui.FontS, vendor.Length > 0 ? vendor : null);
            Grid.SetColumn(made, 1); row.Children.Add(made);

            string why = !searchAction ? PT("Driver not signed — works, but Windows can't verify who made it") : d.IsMissing ? PT("No driver installed") : DriverProblemText(d);
            var state = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            var dot = new StatusMark { Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) };
            dot.SetResourceReference(StatusMark.FillProperty, searchAction && IsDisplay(d) ? "StatusCritBrush" : "StatusWarningBrush");
            DockPanel.SetDock(dot, Dock.Left); state.Children.Add(dot);
            state.Children.Add(AttnText(searchAction ? why : PT("Not signed"), "TextPrimaryBrush", Ui.FontS, why));
            Grid.SetColumn(state, 2); row.Children.Add(state);

            var id = AttnText(DeviceVendor.ShortId(d.HardwareId), "TextSecondaryBrush", Ui.FontS, d.HardwareId);
            Grid.SetColumn(id, 3); row.Children.Add(id);

            // a link, not a blue button: with ten of them no action stood out
            var btn = new Wpf.Ui.Controls.Button
            {
                Content = searchAction ? PT("Find driver") : PT("Details"), Appearance = Wpf.Ui.Controls.ControlAppearance.Transparent,
                FontWeight = FontWeights.SemiBold, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(-8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                ToolTip = searchAction ? PT("Search online") : null,
            };
            btn.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "AccentTextBrush");
            btn.Click += (_, _) =>
            {
                try { if (searchAction) SearchDriverOnline(d); else ShowDriverDetailCard(d); }
                catch (Exception ex) { AppLogger.Warning(ex, "AttentionRow action"); }
            };
            Grid.SetColumn(btn, 4); row.Children.Add(btn);

            var wrap = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 5, 0, 5), Child = row, Background = System.Windows.Media.Brushes.Transparent };
            wrap.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            wrap.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource is not System.Windows.Controls.Primitives.ButtonBase) ShowDriverDetailCard(d); };
            wrap.Cursor = System.Windows.Input.Cursors.Hand;
            return wrap;
        }
    }
}
