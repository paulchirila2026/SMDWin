using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SMDWin.Models;
using SMDWin.Services;
using Button = System.Windows.Controls.Button;
using ComboBox = System.Windows.Controls.ComboBox;
using Panel = System.Windows.Controls.Panel;
using TextBlock = System.Windows.Controls.TextBlock;
using VerticalAlignment = System.Windows.VerticalAlignment;
using Brush = System.Windows.Media.Brush;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace SMDWin.Views
{
    /// <summary>
    /// The drive picker of SMART, Surface Scan and Benchmark as a row of buttons (one per drive, with a picture of its kind and
    /// the state dot) instead of a drop-down list. The list stays (hidden) as the data behind the buttons; choosing a drive on
    /// one page chooses it on the others too. Up to 4 drives: large buttons (picture, letter, model, size); 5 or more: small
    /// buttons (picture, letter, dot), the rest in the tooltip.
    /// </summary>
    public partial class MainWindow
    {
        private readonly Dictionary<ComboBox, WrapPanel> _diskBars = new();
        private string? _sharedDiskName;

        /// <summary>Puts the button row in front of the list (once per list) and keeps it in step with the list.</summary>
        private void HookDiskButtons(ComboBox? combo)
        {
            if (combo == null || _diskBars.ContainsKey(combo) || combo.Parent is not Panel host) return;
            var bar = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            host.Children.Insert(host.Children.IndexOf(combo), bar);
            combo.Visibility = Visibility.Collapsed;
            _diskBars[combo] = bar;
            bool pending = false;
            void Queue()
            {
                if (pending) return;
                pending = true;
                Dispatcher.BeginInvoke(new Action(() => { pending = false; RebuildDiskBar(combo, bar); }), System.Windows.Threading.DispatcherPriority.Background);
            }
            ((INotifyCollectionChanged)combo.Items).CollectionChanged += (_, _) => Queue();
            combo.SelectionChanged += (_, _) => PaintDiskBar(combo, bar);
            combo.IsEnabledChanged += (_, _) => PaintDiskBar(combo, bar);
            Queue();
        }

        private DiskHealthEntry? DiskForComboItem(object? item)
        {
            string s = item as string ?? "";
            return _allDisks?.FirstOrDefault(d => DiskComboName(d) == s);
        }

        private void RebuildDiskBar(ComboBox combo, WrapPanel bar)
        {
            try
            {
                bar.Children.Clear();
                int n = combo.Items.Count;
                bool small = n >= 5;
                for (int i = 0; i < n; i++)
                {
                    int index = i;
                    object? item = combo.Items[i];
                    var d = DiskForComboItem(item);
                    bar.Children.Add(MakeDiskButton(combo, index, item as string ?? "", d, small));
                }
                // the drive chosen on another page, when this one has it and nothing is running
                if (_sharedDiskName != null && !DiskPickerBusy(combo))
                    for (int i = 0; i < n; i++)
                        if (Equals(combo.Items[i], _sharedDiskName) && combo.SelectedIndex != i) { combo.SelectedIndex = i; break; }
                PaintDiskBar(combo, bar);
            }
            catch (Exception ex) { AppLogger.Debug($"RebuildDiskBar: {ex.Message}"); }
        }

        /// <summary>A scan or a benchmark running on that page keeps its drive.</summary>
        private bool DiskPickerBusy(ComboBox combo)
            => (ReferenceEquals(combo, CbSurfaceDisk) && _surfaceScanCts != null) || !combo.IsEnabled;

        private Button MakeDiskButton(ComboBox combo, int index, string name, DiskHealthEntry? d, bool small)
        {
            string letter = d?.Partitions.Select(p => (p.Letter ?? "").TrimEnd('\\')).FirstOrDefault(l => l.Length > 0) ?? "";
            if (letter.Length == 0 && name.Length >= 2 && name[1] == ':') letter = name.Substring(0, 2);
            var dv = d != null ? DriveVerdict.Of(d) : null;
            string model = (d?.Model ?? name).Trim();
            string shortModel = model.Length > 20 ? model.Substring(0, 19) + "…" : model;

            var icon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(DiskIconData(d)), StrokeThickness = 1.5, Stretch = Stretch.Uniform,
                Width = small ? 20 : 26, Height = small ? 20 : 26, StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center,
            };
            icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TextPrimaryBrush");
            var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, dv?.BrushKey ?? "TextSecondaryBrush");

            FrameworkElement content;
            if (small)
            {
                var g = new Grid { Width = 48, Height = 42 };
                var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                icon.HorizontalAlignment = HorizontalAlignment.Center;
                sp.Children.Add(icon);
                var lt = new TextBlock { Text = letter.Length > 0 ? letter : "—", FontSize = Ui.FontS, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
                lt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                sp.Children.Add(lt);
                g.Children.Add(sp);
                dot.HorizontalAlignment = HorizontalAlignment.Right; dot.VerticalAlignment = VerticalAlignment.Top; dot.Margin = new Thickness(0, 2, 2, 0);
                g.Children.Add(dot);
                content = g;
            }
            else
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                icon.Margin = new Thickness(0, 0, 10, 0);
                row.Children.Add(icon);
                var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var t1 = new TextBlock { Text = (letter.Length > 0 ? letter + "  " : "") + shortModel, FontSize = Ui.FontM, FontWeight = FontWeights.SemiBold };
                t1.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                lines.Children.Add(t1);
                var l2 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
                dot.Margin = new Thickness(0, 0, 6, 0);
                l2.Children.Add(dot);
                var t2 = new TextBlock { Text = (d?.Size ?? "") + (dv != null && dv.HasData ? " · " + PT(dv.Word) : ""), FontSize = Ui.FontS };
                t2.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                l2.Children.Add(t2);
                lines.Children.Add(l2);
                row.Children.Add(lines);
                content = row;
            }

            var b = new Button
            {
                Content = content, Margin = new Thickness(0, 2, 6, 2), Cursor = System.Windows.Input.Cursors.Hand,
                Padding = small ? new Thickness(2) : new Thickness(10, 5, 14, 5), MinHeight = small ? 46 : 46,
                HorizontalContentAlignment = HorizontalAlignment.Left, Tag = index,
                ToolTip = model + (d != null ? $"\n{KindLabel(d)} · {d.Size}" : "") + (dv != null && dv.HasData ? $"\n{PT(dv.Word)} · {dv.PercentText}" : ""),
            };
            b.SetResourceReference(Button.StyleProperty, "SecondaryButtonStyle");
            System.Windows.Automation.AutomationProperties.SetName(b, model);
            b.Click += (_, _) => ChooseDiskEverywhere(combo, index);
            return b;
        }

        /// <summary>The chosen drive on this page, and the same drive on the other pages (when they have it and are not busy).</summary>
        private void ChooseDiskEverywhere(ComboBox combo, int index)
        {
            if (DiskPickerBusy(combo) || index < 0 || index >= combo.Items.Count) return;
            combo.SelectedIndex = index;
            _sharedDiskName = combo.Items[index] as string;
            foreach (var other in _diskBars.Keys)
            {
                if (ReferenceEquals(other, combo) || DiskPickerBusy(other)) continue;
                for (int i = 0; i < other.Items.Count; i++)
                    if (Equals(other.Items[i], _sharedDiskName)) { if (other.SelectedIndex != i) other.SelectedIndex = i; break; }
            }
        }

        private void PaintDiskBar(ComboBox combo, WrapPanel bar)
        {
            foreach (var b in bar.Children.OfType<Button>())
            {
                bool on = b.Tag is int i && i == combo.SelectedIndex;
                b.BorderThickness = new Thickness(on ? 2 : 1);
                if (on) { b.SetResourceReference(Button.BorderBrushProperty, "AccentBrush"); b.SetResourceReference(Button.BackgroundProperty, "BgHoverBrush"); }
                else { b.ClearValue(Button.BorderBrushProperty); b.ClearValue(Button.BackgroundProperty); }
                b.IsEnabled = on || !DiskPickerBusy(combo);
            }
        }

        /// <summary>A small outline picture by kind: M.2 / SATA SSD, HDD, external HDD / SSD, USB stick, memory card.</summary>
        private static string DiskIconData(DiskHealthEntry? d)
        {
            const string m2 = "M3,8 L21,8 L21,16 L3,16 Z M6.5,8 L6.5,16 M17,12 L17.01,12";
            const string sata = "M5,4 L19,4 L19,20 L5,20 Z M8,16 L16,16 M8,8 L13,8";
            const string hdd = "M4,5 L20,5 L20,19 L4,19 Z M9,12 A3,3 0 1 0 15,12 A3,3 0 1 0 9,12 M17,16 L17.01,16";
            const string hddx = "M4,4 L20,4 L20,15 L4,15 Z M9,9.5 A2.2,2.2 0 1 0 13.4,9.5 A2.2,2.2 0 1 0 9,9.5 M17,12 L17.01,12 M12,15 L12,21 M8,21 L16,21";
            const string ssdx = "M5,3 L19,3 L19,15 L5,15 Z M8,11 L16,11 M8,7 L12,7 M12,15 L12,21 M8,21 L16,21";
            const string usb = "M8,3 L16,3 L16,8 L8,8 Z M7,8 L17,8 L17,21 L7,21 Z M10,5.5 L10.01,5.5 M14,5.5 L14.01,5.5";
            const string card = "M7,3 L15,3 L18,6 L18,21 L7,21 Z M10,6 L10,9 M13,6 L13,9";
            if (d == null) return sata;
            string kind = d.Kind ?? "", bus = d.Bus ?? "";
            if (kind.Contains("SD card", StringComparison.OrdinalIgnoreCase) || kind.Contains("card", StringComparison.OrdinalIgnoreCase)) return card;
            if (kind.Contains("stick", StringComparison.OrdinalIgnoreCase)) return usb;
            if (kind.Contains("External HDD", StringComparison.OrdinalIgnoreCase)) return hddx;
            if (kind.StartsWith("External", StringComparison.OrdinalIgnoreCase)) return d.RotationRpm > 0 ? hddx : ssdx;
            if (d.RotationRpm > 0 || kind.Contains("HDD", StringComparison.OrdinalIgnoreCase)) return hdd;
            if (bus.Contains("NVMe", StringComparison.OrdinalIgnoreCase) || kind.Contains("NVMe", StringComparison.OrdinalIgnoreCase)) return m2;
            return sata;
        }
    }
}
