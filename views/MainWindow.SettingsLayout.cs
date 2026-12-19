using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SMDWin.Services;
using Border      = System.Windows.Controls.Border;
using Panel       = System.Windows.Controls.Panel;
using Brushes     = System.Windows.Media.Brushes;
using Cursors     = System.Windows.Input.Cursors;
using Orientation = System.Windows.Controls.Orientation;
using Path        = System.Windows.Shapes.Path;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment   = System.Windows.VerticalAlignment;

namespace SMDWin.Views
{
    /// <summary>
    /// Settings as categories (mockup 19.12, like Windows 11 Settings): the list of categories on the left, one category at a
    /// time on the right, in a single column. Each category has a heading with "Reset this section"; a changed option says
    /// "Changed" next to its title, and the category shows how many it has. The rows and their handlers stay in
    /// SettingsPage.xaml: this file only moves the existing cards.
    /// </summary>
    public partial class MainWindow
    {
        private sealed record SetCategory(string Tag, string Label, string Desc, string Icon);

        private static SetCategory[] SetCategories() => new[]
        {
            new SetCategory("General", PT("General"), PT("Start-up, language and units"), "M4 6h16M4 12h16M4 18h10"),
            new SetCategory("Appearance", PT("Appearance"), PT("Theme, style, charts and motion"),
                "M12 3a9 9 0 1 0 0 18c1 0 1.5-.8 1.5-1.6 0-1.2-1-1.4-1-2.4 0-.8.7-1.5 1.5-1.5H16a5 5 0 0 0 5-5c0-4-4-7.5-9-7.5z"),
            new SetCategory("Alerts", PT("Alerts"), PT("When SMD Win should warn you"), "M6 16V11a6 6 0 1 1 12 0v5l2 2H4zM10 20a2 2 0 0 0 4 0"),
            new SetCategory("Widget", PT("Widget and tray"), PT("Live readings outside the main window"), "M3 5h18v11H3zM8 20h8M12 16v4"),
            new SetCategory("Advanced", PT("Advanced"), PT("For technicians · the defaults suit most PCs"), "M4 7h10M18 7h2M4 17h4M12 17h8M16 5v4M10 15v4"),
            new SetCategory("About", PT("About"), PT("Version, updates and source code"), "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM12 11v5M12 8h.01"),
        };

        private string _setCat = "General";
        private bool _setBuilt;
        private Panel? _setNav;
        private StackPanel? _setContent;
        private TextBlock? _setHeadTitle, _setHeadDesc;
        private Wpf.Ui.Controls.Button? _setResetBtn;
        private Border? _setPawnHost, _setAboutCard;
        private bool? _setNavVertical;
        private readonly Dictionary<string, (Border Btn, TextBlock Count)> _setNavItems = new();
        private readonly Dictionary<string, string> _settingsMarkTag = new();
        private bool _snapshotMovedToAdvanced;

        /// <summary>Builds the category layout once; later calls only switch the menu between a column (wide page) and a row on
        /// top (narrow page). Called on size / visibility, as the old two-column layout was.</summary>
        private void LayoutSettingsColumns()
        {
            try
            {
                if (FindName("SettingsPageContent") is not FrameworkElement content || content.ActualWidth <= 0) return;
                if (FindName("SetOverview") is not Grid ov) return;
                if (!_setBuilt) BuildSettingsCategories(ov);
                bool vertical = content.ActualWidth >= 760;
                if (_setNavVertical == vertical || _setNav == null || _setContent == null) return;
                _setNavVertical = vertical;
                // the menu: a column on the left, or a row on top on a narrow window
                ov.ColumnDefinitions[0].Width = vertical ? new GridLength(210) : new GridLength(0);
                ov.ColumnDefinitions[1].Width = vertical ? new GridLength(24) : new GridLength(0);
                var navHost = (FrameworkElement)_setNav.Parent;
                Grid.SetRow(navHost, 0); Grid.SetColumn(navHost, vertical ? 0 : 2);
                Grid.SetRow(_setContent, vertical ? 0 : 1); Grid.SetColumn(_setContent, 2);
                if (_setNav is WrapPanel wp) wp.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
                navHost.Margin = vertical ? new Thickness(0) : new Thickness(0, 0, 0, 12);
                foreach (var (btn, _) in _setNavItems.Values) btn.Width = vertical ? 210 : double.NaN;
            }
            catch (Exception ex) { AppLogger.Warning(ex, "LayoutSettingsColumns"); }
        }

        private void BuildSettingsCategories(Grid ov)
        {
            _setBuilt = true;
            foreach (var col in new[] { "SetColLeft", "SetColRight" })
                if (FindName(col) is Panel c) { c.Children.Clear(); c.Visibility = Visibility.Collapsed; }
            ov.RowDefinitions.Clear();
            ov.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ov.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ov.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
            // 19.12: the whole width of the window, like the other pages (a 920 px column left half the screen empty)
            ov.HorizontalAlignment = HorizontalAlignment.Stretch;
            if (FindName("SettingsPageContent") is FrameworkElement spcMax) spcMax.MaxWidth = double.PositiveInfinity;

            // ── the menu ──
            var nav = new WrapPanel { Orientation = Orientation.Vertical };
            _setNav = nav;
            var navHost = new StackPanel();
            navHost.Children.Add(nav);
            var ver = new TextBlock { Text = $"SMD Win · {PT("Build")} {AppVersionInfo.Build}", FontSize = Ui.FontXS, Margin = new Thickness(12, 18, 0, 0) };
            ver.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            navHost.Children.Add(ver);
            foreach (var c in SetCategories())
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var icon = new Path
                {
                    Data = Geometry.Parse(c.Icon), Width = 15, Height = 15, Stretch = Stretch.Uniform, StrokeThickness = 1.6,
                    StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                };
                icon.SetResourceReference(Shape.StrokeProperty, "TextSecondaryBrush");
                var label = new TextBlock { Text = c.Label, FontSize = Ui.FontM, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                label.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                var count = new TextBlock { FontSize = Ui.FontXS, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, ToolTip = PT("Options changed from the default") };
                count.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                Grid.SetColumn(label, 1); Grid.SetColumn(count, 2);
                g.Children.Add(icon); g.Children.Add(label); g.Children.Add(count);
                var btn = new Border { Child = g, Padding = new Thickness(12, 9, 12, 9), CornerRadius = new CornerRadius(4), Cursor = Cursors.Hand,
                                       Background = Brushes.Transparent, Margin = new Thickness(0, 0, 4, 2), Width = 210, Focusable = true };
                System.Windows.Automation.AutomationProperties.SetName(btn, c.Label);
                string tag = c.Tag;
                btn.MouseLeftButtonUp += (_, _) => SelectSettingsCategory(tag);
                btn.KeyDown += (_, e) => { if (e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space) SelectSettingsCategory(tag); };
                btn.MouseEnter += (_, _) => { if (_setCat != tag) btn.SetResourceReference(Border.BackgroundProperty, "BgHoverBrush"); };
                btn.MouseLeave += (_, _) => { if (_setCat != tag) btn.Background = Brushes.Transparent; };
                nav.Children.Add(btn);
                _setNavItems[tag] = (btn, count);
            }
            ov.Children.Add(navHost);

            // ── the content: heading + the category's card ──
            _setContent = new StackPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _setHeadTitle = new TextBlock { FontSize = Ui.FontXL, FontWeight = FontWeights.SemiBold };
            _setHeadTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            _setHeadDesc = new TextBlock { FontSize = Ui.FontS, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
            _setHeadDesc.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            titles.Children.Add(_setHeadTitle); titles.Children.Add(_setHeadDesc);
            _setResetBtn = new Wpf.Ui.Controls.Button { Content = PT("Reset this section"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary,
                                                        Padding = new Thickness(12, 5, 12, 5), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            _setResetBtn.Click += (_, _) => ResetSettingsSection(_setCat);
            Grid.SetColumn(_setResetBtn, 1);
            head.Children.Add(titles); head.Children.Add(_setResetBtn);
            _setContent.Children.Add(head);

            // the sensor driver, when it is missing: on top of General, outside Advanced (otherwise it stays in Advanced, hidden)
            if (FindName("SetRowSensorDriver") is Border pawnRow && pawnRow.Parent is Panel pawnParent)
            {
                pawnParent.Children.Remove(pawnRow);
                _setPawnHost = new Border { Child = pawnRow };
                _setPawnHost.SetResourceReference(StyleProperty, "SetCard");
                _setPawnHost.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(Visibility)) { Source = pawnRow });
                _setContent.Children.Add(_setPawnHost);
            }

            foreach (var c in SetCategories())
            {
                if (c.Tag == "About")
                {
                    var host = new Border();
                    host.SetResourceReference(StyleProperty, "SetCard");
                    _setAboutCard = host;
                    _setContent.Children.Add(host);
                    continue;
                }
                if (FindName("SetPanel" + c.Tag) is not FrameworkElement panel) continue;
                if (panel.Parent is Panel old) old.Children.Remove(panel);
                // the card's own title line is replaced by the heading above it
                if (panel is Panel pp && pp.Children.OfType<Border>().FirstOrDefault()?.Child is StackPanel inner
                    && inner.Children.OfType<StackPanel>().FirstOrDefault() is StackPanel titleLine
                    && titleLine.Children.OfType<TextBlock>().Any(t => t.Style == TryFindResource("SetCardTitle") as Style))
                {
                    titleLine.Visibility = Visibility.Collapsed;
                    // without the title the first row's top line sat right under the card edge (19.12): no line on the first row
                    var rowStyle = TryFindResource("SetRow") as Style;
                    if (inner.Children.OfType<Border>().FirstOrDefault(r => r.Style == rowStyle) is Border firstRow)
                        firstRow.BorderThickness = new Thickness(0);
                }
                _setContent.Children.Add(panel);
            }
            ov.Children.Add(_setContent);

            // "Save a snapshot after the stress test" is a technician's option: from General to Advanced (item 104)
            if (FindName("ChkAutoSnapshotStress") is FrameworkElement snap && FindName("SetCardAdvanced") is Border adv && adv.Child is Panel advRows)
            {
                var rowStyle = TryFindResource("SetRow") as Style;
                DependencyObject? x = snap;
                while (x != null && !(x is Border b0 && b0.Style == rowStyle)) x = LogicalTreeHelper.GetParent(x);
                if (x is Border row && row.Parent is Panel from && !ReferenceEquals(from, advRows))
                {
                    from.Children.Remove(row);
                    advRows.Children.Add(row);
                    foreach (var (spec, _, _) in _settingsMarks)
                        if (spec.Control == "ChkAutoSnapshotStress") _settingsMarkTag[spec.Control] = "Advanced";
                    _snapshotMovedToAdvanced = true;
                }
            }
            Grid.SetColumn(navHost, 0); Grid.SetColumn(_setContent, 2);
            SelectSettingsCategory(_setCat);
        }

        /// <summary>Shows one category: its heading, its card, the menu item marked.</summary>
        private void SelectSettingsCategory(string tag)
        {
            if (!_setBuilt || _setContent == null) { _setCat = tag; return; }
            if (tag is "Sensors" or "Data") tag = "Advanced";
            if (!SetCategories().Any(c => c.Tag == tag)) tag = "General";
            _setCat = tag;
            var cat = SetCategories().First(c => c.Tag == tag);
            if (_setHeadTitle != null) _setHeadTitle.Text = cat.Label;
            if (_setHeadDesc != null) _setHeadDesc.Text = cat.Desc;
            foreach (var c in SetCategories())
            {
                if (c.Tag == "About") continue;
                if (FindName("SetPanel" + c.Tag) is FrameworkElement p) p.Visibility = c.Tag == tag ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_setPawnHost != null) _setPawnHost.Margin = new Thickness(0, 0, 0, tag == "General" ? 12 : 0);
            // the driver banner shows on General only
            if (_setPawnHost != null)
            {
                if (tag == "General") _setPawnHost.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(Visibility)) { Source = _setPawnHost.Child });
                else { System.Windows.Data.BindingOperations.ClearBinding(_setPawnHost, VisibilityProperty); _setPawnHost.Visibility = Visibility.Collapsed; }
            }
            if (_setAboutCard != null)
            {
                _setAboutCard.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;
                if (tag == "About" && _setAboutCard.Child == null) BuildSettingsAboutInto(_setAboutCard);
            }
            if (_setResetBtn != null) _setResetBtn.Visibility = tag == "About" ? Visibility.Collapsed : Visibility.Visible;
            foreach (var (t, (btn, _)) in _setNavItems)
            {
                bool on = t == tag;
                if (on) btn.Background = SummaryTint("AccentBrush", 30); else btn.Background = Brushes.Transparent;
                if (btn.Child is Grid g && g.Children.OfType<TextBlock>().FirstOrDefault() is TextBlock lbl) lbl.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            }
            UpdateSettingsCategoryCounts();
            if (FindName("PanelSettings") is ScrollViewer sv) sv.ScrollToTop();
        }

        /// <summary>How many options of each category differ from their default (next to its name in the menu), and whether
        /// "Reset this section" has anything to do.</summary>
        private void UpdateSettingsCategoryCounts()
        {
            var counts = new Dictionary<string, int>();
            foreach (var (spec, _, _) in _settingsMarks)
                if (!IsSettingAtDefault(spec) && _settingsMarkTag.TryGetValue(spec.Control, out var t))
                    counts[t] = counts.TryGetValue(t, out var n) ? n + 1 : 1;
            foreach (var (t, (_, count)) in _setNavItems)
                count.Text = counts.TryGetValue(t, out var n) && n > 0 ? n.ToString() : "";
            if (_setResetBtn != null) _setResetBtn.IsEnabled = counts.TryGetValue(_setCat, out var m) && m > 0;
        }

        private void ResetSettingsSection(string tag)
        {
            foreach (var (spec, _, _) in _settingsMarks.ToList())
                if (_settingsMarkTag.TryGetValue(spec.Control, out var t) && t == tag && !IsSettingAtDefault(spec))
                    ResetSettingToDefault(spec);
            RefreshSettingsMarks();
        }
    }
}
