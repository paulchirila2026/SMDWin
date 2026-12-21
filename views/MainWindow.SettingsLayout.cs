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
                // full width up to 1050, on the left (Stretch with a MaxWidth would centre it)
                // 21.12 (Paul, screenshot): the whole width, like the other pages — the 1050 column left a third of the window empty
                double w = Math.Max(320, content.ActualWidth - ov.Margin.Left - ov.Margin.Right);
                if (Math.Abs(ov.Width - w) > 0.5 || double.IsNaN(ov.Width)) ov.Width = w;
                // 21.12 (Modern Studio): the categories are a tab strip on top at every width (no second vertical menu)
                bool vertical = false;
                if (_setNavVertical == vertical || _setNav == null || _setContent == null) return;
                _setNavVertical = vertical;
                // the menu: a column on the left, or a row on top on a narrow window
                ov.ColumnDefinitions[0].Width = vertical ? new GridLength(210) : new GridLength(0);
                ov.ColumnDefinitions[1].Width = vertical ? new GridLength(24) : new GridLength(0);
                var navHost = (FrameworkElement)_setNav.Parent;
                Grid.SetRow(navHost, 0); Grid.SetColumn(navHost, vertical ? 0 : 2);
                Grid.SetRow(_setContent, vertical ? 0 : 1); Grid.SetColumn(_setContent, 2);
                if (_setNav is WrapPanel wp) wp.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
                navHost.Margin = new Thickness(0, 0, 0, 20);
                foreach (var (btn, _) in _setNavItems.Values) btn.Width = double.NaN;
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
            // 21.12 (Modern Studio): one column of at most 1050, on the left — rows of a 1900 px window kept the control far
            // from its label
            ov.HorizontalAlignment = HorizontalAlignment.Left;
            ov.MaxWidth = double.PositiveInfinity;
            if (FindName("SettingsPageContent") is FrameworkElement spcMax) spcMax.MaxWidth = double.PositiveInfinity;

            // ── the menu ──
            var nav = new WrapPanel { Orientation = Orientation.Horizontal };
            _setNav = nav;
            var navHost = new Grid();
            navHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            navHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var navLine = new Border { BorderThickness = new Thickness(0, 0, 0, 1), VerticalAlignment = VerticalAlignment.Bottom, Height = 1 };
            navLine.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            Grid.SetColumnSpan(navLine, 2);
            navHost.Children.Add(navLine);
            navHost.Children.Add(nav);
            // the settings are written as they change (SettingsService): said once, plainly — no Save button
            var saved = new TextBlock { Text = PT("Changes are saved automatically"), FontSize = Ui.FontS, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 2) };
            saved.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            Grid.SetColumn(saved, 1);
            saved.Visibility = Visibility.Collapsed;   // the page header already says it (21.12, screenshots)
            // the version is in About (19.12), not under the categories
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
                icon.Visibility = Visibility.Collapsed;   // tabs: text only
                g.ColumnDefinitions[0].Width = new GridLength(0);
                var label = new TextBlock { Text = c.Label, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center };
                label.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                var count = new TextBlock { FontSize = Ui.FontXS, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, ToolTip = PT("Options changed from the default"), Visibility = Visibility.Collapsed };
                count.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
                Grid.SetColumn(label, 1); Grid.SetColumn(count, 2);
                g.Children.Add(icon); g.Children.Add(label); g.Children.Add(count);
                var btn = new Border { Child = g, Padding = new Thickness(14, 0, 14, 0), Height = 40, CornerRadius = new CornerRadius(4, 4, 0, 0), Cursor = Cursors.Hand,
                                       Background = Brushes.Transparent, Margin = new Thickness(0, 0, 2, 0), Focusable = true,
                                       BorderThickness = new Thickness(0, 0, 0, 2), BorderBrush = Brushes.Transparent };
                System.Windows.Automation.AutomationProperties.SetAutomationId(btn, "SettingsTab" + c.Tag);
                System.Windows.Automation.AutomationProperties.SetName(btn, c.Label);
                string tag = c.Tag;
                btn.MouseLeftButtonUp += (_, _) => SelectSettingsCategory(tag);
                btn.KeyDown += (_, e) =>
                {
                    if (e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space) SelectSettingsCategory(tag);
                    // arrows move between the tabs, as in any tab strip
                    else if (e.Key is System.Windows.Input.Key.Left or System.Windows.Input.Key.Right)
                    {
                        var cats = SetCategories().Select(x => x.Tag).ToList();
                        int k = cats.IndexOf(tag) + (e.Key == System.Windows.Input.Key.Right ? 1 : -1);
                        if (k >= 0 && k < cats.Count && _setNavItems.TryGetValue(cats[k], out var nb)) { SelectSettingsCategory(cats[k]); nb.Btn.Focus(); }
                        e.Handled = true;
                    }
                };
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
            _setHeadTitle = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold };
            _setHeadTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            _setHeadDesc = new TextBlock { FontSize = Ui.FontS, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
            _setHeadDesc.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            _setHeadTitle.Visibility = Visibility.Collapsed;   // the active tab already names the section (21.12, screenshots)
            _setHeadDesc.Margin = new Thickness(0);
            titles.Children.Add(_setHeadTitle); titles.Children.Add(_setHeadDesc);
            // 21.12: a discreet text button; disabled (with a reason) when nothing differs from the defaults
            _setResetBtn = new Wpf.Ui.Controls.Button { Content = PT("Reset this section"), Appearance = Wpf.Ui.Controls.ControlAppearance.Transparent,
                                                        Padding = new Thickness(10, 4, 10, 4), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0),
                                                        ToolTip = PT("Puts this section's options back to their defaults") };
            ToolTipService.SetShowOnDisabled(_setResetBtn, true);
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
                btn.Background = Brushes.Transparent;
                if (on) btn.SetResourceReference(Border.BorderBrushProperty, "AccentBrush"); else btn.BorderBrush = Brushes.Transparent;
                if (btn.Child is Grid g && g.Children.OfType<TextBlock>().FirstOrDefault() is TextBlock lbl)
                {
                    lbl.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                    lbl.SetResourceReference(TextBlock.ForegroundProperty, on ? "TextPrimaryBrush" : "TextSecondaryBrush");
                }
                System.Windows.Automation.AutomationProperties.SetItemStatus(btn, on ? "selected" : "");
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
            if (_setResetBtn != null)
            {
                _setResetBtn.IsEnabled = counts.TryGetValue(_setCat, out var m) && m > 0;
                _setResetBtn.ToolTip = _setResetBtn.IsEnabled ? PT("Puts this section's options back to their defaults") : PT("Nothing here differs from the defaults");
            }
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
