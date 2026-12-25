using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
using Control              = System.Windows.Controls.Control;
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
    public class NetFirewallPage : NetToolPage
    {
        private readonly FirewallService _firewallSvc = new();
        private List<FirewallRule>? _allRules;

        private TextBox   _txtFilter = null!;
        private TextBlock _txtStatus = null!;
        private DataGrid  _grid      = null!;
        private Button    _btnLoad   = null!;
        private Button    _btnDupes  = null!;
        private Button    _btnGroup  = null!;
        private int       _actionFilter;   // 0 all · 1 allowed · 2 blocked · 3 only the rules that are on
        private bool      _grouped   = true;   // one row per program by default (dozens of identical rules for one program)
        private List<FirewallRule> _dupesToRemove = new();
        private StackPanel   _groupsHost = null!;
        private ScrollViewer _groupsScroll = null!;

        public NetFirewallPage()
        {
            NetWindowHelper.SetupWindow(this, "Firewall Rules — SMDWin", 1180, 620);
            Content = BuildUI();
            Loaded += OnFirstLoaded;
            // the Allow / Block colours are converted for the current theme: converted again after a theme change
            // (the Light green stayed on the Dark background)
            void OnTheme() { try { _grid?.Items.Refresh(); } catch (Exception ex) { AppLogger.Debug($"Firewall theme refresh: {ex.Message}"); } }
            ThemeManager.ThemeChanged += OnTheme;
            Unloaded += (_, _) => ThemeManager.ThemeChanged -= OnTheme;
            Loaded += (_, _) => { ThemeManager.ThemeChanged -= OnTheme; ThemeManager.ThemeChanged += OnTheme; };
        }

        private UIElement BuildUI()
        {
            var root = new Grid { Margin = new Thickness(20, 16, 20, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Unified header
            var hdr = new Grid { Margin = new Thickness(0,0,0,10) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition());
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            hdr.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var hdrSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hdrSp.Children.Add(new TextBlock { Text = MainWindow.PT("Firewall Rules"), FontSize = Ui.FontXL, FontWeight = FontWeights.Bold,
                Foreground = NetWindowHelper.Res("TextPrimaryBrush") });
            hdrSp.Children.Add(new TextBlock { Text = MainWindow.PT("Windows Defender Firewall — inbound & outbound"),
                FontSize = Ui.FontS, Foreground = NetWindowHelper.Res("TextSecondaryBrush"), Margin = new Thickness(0,2,0,0) });
            Grid.SetColumn(hdrSp, 0); hdr.Children.Add(hdrSp);
            var hdrRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            // the filter and its choices on their own line: next to the title they left 170 px for it on small screens
            // ("Windows Defender Firewall — trafic c")
            var hdrFilter = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
            _txtFilter = new TextBox { Style = (Style)System.Windows.Application.Current.Resources["VanillaTextBoxStyle"], Width = 240, Margin = new Thickness(0,0,10,0), ToolTip = MainWindow.PT("Filter by name, direction, action…") };
            _txtFilter.TextChanged += (_, _) => ApplyFilter();
            hdrFilter.Children.Add(_txtFilter);
            SearchFieldKit.Wrap(_txtFilter);
            var seg = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            var segBtns = new List<Wpf.Ui.Controls.Button>();
            string[] segNames = { MainWindow.PT("All"), MainWindow.PT("Allowed"), MainWindow.PT("Blocked"), MainWindow.PT("Only active") };
            for (int k = 0; k < segNames.Length; k++)
            {
                int idx = k;
                var b = new Wpf.Ui.Controls.Button { Content = segNames[k], Padding = new Thickness(10, 4, 10, 6), MinHeight = 28, Margin = new Thickness(0, 0, 2, 0), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary };
                b.Click += (_, _) => { _actionFilter = idx; for (int q = 0; q < segBtns.Count; q++) MainWindow.SetTabButtonActive(segBtns[q], q == idx); ApplyFilter(); };
                segBtns.Add(b); seg.Children.Add(b);
            }
            MainWindow.SetTabButtonActive(segBtns[0], true);
            hdrFilter.Children.Add(seg);
            // exact duplicates (same name, program, direction, action, protocol, ports, profile): one copy of each stays
            _btnDupes = NetWindowHelper.SecondaryButton(MainWindow.PT("Delete duplicates"), MainWindow.PT("Removes the identical copies of a rule; one copy of each rule stays."));
            _btnDupes.Visibility = Visibility.Collapsed;
            _btnDupes.Margin = new Thickness(0, 0, 8, 0);
            _btnDupes.Click += DeleteDuplicates_Click;
            hdrRight.Children.Add(_btnDupes);
            _btnGroup = NetWindowHelper.SecondaryButton(MainWindow.PT("All rules"), MainWindow.PT("Switch between one row per program and the full list of rules"));
            _btnGroup.Margin = new Thickness(0, 0, 8, 0);
            _btnGroup.Click += (_, _) => { _grouped = !_grouped; ApplyFilter(); };
            hdrRight.Children.Add(_btnGroup);
            _btnLoad = NetWindowHelper.SecondaryButton("↻ Refresh", MainWindow.PT("Reload current Windows Firewall rules"));
            _btnLoad.Click += LoadFirewallRules_Click;
            hdrRight.Children.Add(_btnLoad);
            NetWindowHelper.AddCloseButton(this, hdrRight);
            Grid.SetColumn(hdrRight, 1); hdr.Children.Add(hdrRight);
            Grid.SetRow(hdrFilter, 1); Grid.SetColumnSpan(hdrFilter, 2); hdr.Children.Add(hdrFilter);
            Grid.SetRow(hdr, 0); root.Children.Add(hdr);
            NetWindowHelper.MakeDraggable(hdr, this);

            _txtStatus = new TextBlock { Text = MainWindow.PT("Loading firewall rules…"),
                FontSize = Ui.FontS, Foreground = NetWindowHelper.Res("TextSecondaryBrush"), Margin = new Thickness(0,0,0,8) };
            Grid.SetRow(_txtStatus, 1); root.Children.Add(_txtStatus);

            // DataGrid
            _grid = NetWindowHelper.StandardDataGrid();
            _grid.RowHeight = 34;
            VirtualizingPanel.SetIsVirtualizingWhenGrouping(_grid, false);   // S170: the opened groups were empty
            _grid.GroupStyle.Add(new GroupStyle { ContainerStyle = ProgramGroupStyle() });
            NetWindowHelper.EnableRightClickSelect(_grid);

            // Context menu
            var ctxMenu = new ContextMenu();
            var miAllow = new MenuItem { Header = MainWindow.PT("Allow this rule") };
            miAllow.Click += FirewallAllow_ContextClick;
            var miDeny  = new MenuItem { Header = MainWindow.PT("Block this rule") };
            miDeny.Click += FirewallDeny_ContextClick;
            var miReload = new MenuItem { Header = MainWindow.PT("Reload rules") };
            miReload.Click += LoadFirewallRules_Click;
            ctxMenu.Items.Add(miAllow); ctxMenu.Items.Add(miDeny);
            ctxMenu.Items.Add(new Separator()); ctxMenu.Items.Add(miReload);
            _grid.ContextMenu = ctxMenu;

            // Direction col
            var dirCol = new DataGridTemplateColumn { Header = MainWindow.PT("Dir."), Width = new DataGridLength(56) };
            var dirTpl = new DataTemplate();
            var dirFef = new FrameworkElementFactory(typeof(TextBlock));
            dirFef.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("DirectionIcon"));
            dirFef.SetValue(TextBlock.FontSizeProperty, 14.0);
            dirFef.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            dirFef.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            dirTpl.VisualTree = dirFef; dirCol.CellTemplate = dirTpl;
            _grid.Columns.Add(dirCol);

            var nameCol = new DataGridTextColumn { Header = MainWindow.PT("Rule Name"), Binding = new System.Windows.Data.Binding("DisplayName"), Width = new DataGridLength(1.4, DataGridLengthUnitType.Star) };
            nameCol.ElementStyle = new Style(typeof(TextBlock));
            nameCol.ElementStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            nameCol.ElementStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("Name")));
            _grid.Columns.Add(nameCol);

            var appCol = new DataGridTextColumn { Header = MainWindow.PT("Program"), Binding = new System.Windows.Data.Binding("AppDisplayName"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) };
            appCol.ElementStyle = new Style(typeof(TextBlock));
            appCol.ElementStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            appCol.ElementStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("AppDisplayName")));
            _grid.Columns.Add(appCol);
            _grid.Columns.Add(new DataGridTextColumn { Header = MainWindow.PT("Protocol"), Binding = new System.Windows.Data.Binding("Protocol"), Width = new DataGridLength(90) });
            _grid.Columns.Add(new DataGridTextColumn { Header = MainWindow.PT("Port"), Binding = new System.Windows.Data.Binding("LocalPorts"), Width = new DataGridLength(90) });
            _grid.Columns.Add(new DataGridTextColumn { Header = MainWindow.PT("Profile"), Binding = new System.Windows.Data.Binding("Profile"), Width = new DataGridLength(150) });

            var statusCol = new DataGridTemplateColumn { Header = MainWindow.PT("Action"), Width = new DataGridLength(120) };
            var statusTpl = new DataTemplate();
            var statusFef = new FrameworkElementFactory(typeof(Button));
            // a flat status chip (rounded, tinted, a coloured dot and the word) instead of the stock button with a coloured
            // border — that one looked like a square outlined box with an emoji
            statusFef.SetValue(Button.TemplateProperty, StatusChipTemplate());
            statusFef.SetBinding(Button.ContentProperty, new System.Windows.Data.Binding("ActionText"));
            statusFef.SetBinding(Button.ToolTipProperty, new System.Windows.Data.Binding("ActionTip"));
            statusFef.SetBinding(Button.TagProperty, new System.Windows.Data.Binding("."));
            statusFef.SetBinding(Button.OpacityProperty, new System.Windows.Data.Binding("Enabled") { Converter = new NetBoolToOpacityConverter() });
            statusFef.SetValue(Button.PaddingProperty, new Thickness(9,0,11,0));
            statusFef.SetValue(Button.FontSizeProperty, 11.5);
            statusFef.SetValue(Button.FontWeightProperty, FontWeights.SemiBold);
            statusFef.SetValue(Button.HeightProperty, 22.0);
            statusFef.SetValue(Button.MinWidthProperty, 72.0);
            statusFef.SetValue(Button.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            statusFef.SetValue(Button.CursorProperty, System.Windows.Input.Cursors.Hand);
            statusFef.SetBinding(Button.ForegroundProperty, new System.Windows.Data.Binding("ActionColor") { Converter = new NetStringToBrushConverter() });
            // coloured background (green = allowed, red = blocked), so the state shows at a glance
            statusFef.SetBinding(Button.BackgroundProperty, new System.Windows.Data.Binding("ActionColor") { Converter = new NetStringToBrushConverter(), ConverterParameter = "tint" });
            statusFef.AddHandler(Button.ClickEvent, new RoutedEventHandler(FirewallStatus_Click));
            statusTpl.VisualTree = statusFef; statusCol.CellTemplate = statusTpl;
            _grid.Columns.Add(statusCol);

            var _phFw = NetWindowHelper.MakePlaceholder(MainWindow.PT("No firewall rules found"), "🛡");
            var _fwWrap = new Grid();
            _fwWrap.Children.Add(_grid);
            // S171: the grouped view is a list of program cards of its own (the DataGrid groups showed no rows when
            // opened and had no Block / Allow buttons)
            _groupsHost = new StackPanel();
            _groupsScroll = new ScrollViewer { Content = _groupsHost, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
            _fwWrap.Children.Add(_groupsScroll);
            _fwWrap.Children.Add(_phFw);
            Grid.SetRow(_fwWrap, 2); root.Children.Add(_fwWrap);
            return root;
        }

        private bool _autoLoadDone;
        private void OnFirstLoaded(object sender, RoutedEventArgs e)
        {
            if (_autoLoadDone) return;
            _autoLoadDone = true;
            LoadFirewallRules_Click(this, new RoutedEventArgs());
        }

        private async void LoadFirewallRules_Click(object s, RoutedEventArgs e)
        {
            _txtStatus.Text = LanguageService.S("Network", "LoadingFirewallRules");
            _btnLoad.IsEnabled = false;
            try
            {
                var rules = await _firewallSvc.GetRulesAsync("");
                _allRules = rules;
                ApplyFilter();
            }
            catch (Exception ex) { _txtStatus.Text = LanguageService.S("Common", "ErrorPrefix") + ex.Message; }
            finally { _btnLoad.IsEnabled = true; }
        }

        private void ApplyFilter()
        {
            if (_allRules == null) return;
            string filter = _txtFilter.Text.Trim();
            var filtered = string.IsNullOrEmpty(filter)
                ? _allRules
                : _allRules.Where(r =>
                    (r.Name?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true) ||
                    (r.Direction?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true) ||
                    (r.Action?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true) ||
                    (r.Profile?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true)).ToList();
            FillGroups(filtered);
            // S170: the action filter (All / Allowed / Blocked / Only active)
            filtered = _actionFilter switch
            {
                1 => filtered.Where(r => r.Action == "Allow").ToList(),
                2 => filtered.Where(r => r.Action != "Allow").ToList(),
                3 => filtered.Where(r => r.Enabled).ToList(),
                _ => filtered,
            };
            if (_grouped)
            {
                _grid.Visibility = Visibility.Collapsed;
                _groupsScroll.Visibility = Visibility.Visible;
                BuildGroupCards(filtered);
            }
            else
            {
                _groupsScroll.Visibility = Visibility.Collapsed;
                _grid.Visibility = Visibility.Visible;
                _grid.ItemsSource = new System.Windows.Data.ListCollectionView(filtered);
            }
            if (_btnGroup.Content is not null) _btnGroup.Content = _grouped ? MainWindow.PT("All rules") : MainWindow.PT("Group by program");
            int programs = filtered.Select(r => r.GroupKey).Distinct().Count();
            _dupesToRemove = FindDuplicates(_allRules);
            _btnDupes.Visibility = _dupesToRemove.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _btnDupes.Content = MainWindow.PT("Delete duplicates ({0})", _dupesToRemove.Count);
            string dupNote = _dupesToRemove.Count > 0 ? " · " + MainWindow.PT("{0} duplicates", _dupesToRemove.Count) : "";
            _txtStatus.Text = (string.IsNullOrEmpty(filter)
                ? MainWindow.PT("{0} rules · {1} programs", _allRules.Count, programs)
                : MainWindow.PT("{0} / {1} rules (filter: \"{2}\")", filtered.Count, _allRules.Count, filter)) + dupNote;
        }

        /// <summary>The copies to remove: in each set of identical rules all but the first.</summary>
        private static List<FirewallRule> FindDuplicates(IEnumerable<FirewallRule> rules) =>
            rules.Where(r => !string.IsNullOrEmpty(r.Id) && r.FullyRead)   // 21.12: a rule not read in full is never a duplicate
                 .GroupBy(r => r.DuplicateKey)
                 .Where(g => g.Count() > 1)
                 .SelectMany(g => g.Skip(1))
                 .ToList();

        /// <summary>The header of each program: name, number of rules (and duplicates) and a summary — allow/block, directions,
        /// protocols, profiles.</summary>
        private static readonly Dictionary<string, string> _descCache = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>"%systemroot%\system32\services.exe" → "Services and Controller app" (the file's own description), cached.</summary>
        private static string FriendlyProgram(string path, out string expanded)
        {
            expanded = Environment.ExpandEnvironmentVariables(path ?? "");
            if (_descCache.TryGetValue(expanded, out var d)) return d;
            string name = System.IO.Path.GetFileName(expanded);
            try
            {
                if (System.IO.File.Exists(expanded))
                {
                    var vi = System.Diagnostics.FileVersionInfo.GetVersionInfo(expanded);
                    string desc = (vi.FileDescription ?? "").Trim();
                    if (desc.Length > 2 && !desc.Equals(name, StringComparison.OrdinalIgnoreCase)) name = $"{desc} ({name})";
                }
            }
            catch (Exception ex) { AppLogger.Debug($"Firewall FriendlyProgram: {ex.Message}"); }
            _descCache[expanded] = name;
            return name;
        }

        private static readonly string _winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        /// <summary>The header of each group: a readable name (the program's description, never a "~" or a raw
        /// %systemroot% path), a second line (the path), how many rules allow and block, directions, protocols, profiles.</summary>
        private static void FillGroups(List<FirewallRule> rules)
        {
            foreach (var g in rules.GroupBy(r => r.GroupKey))
            {
                var first = g.First();
                bool hasApp = !g.Key.StartsWith("~");
                int versions = hasApp ? g.Select(r => r.AppPath.ToLowerInvariant()).Distinct().Count() : 1;
                string title, sub; int order;
                if (hasApp)
                {
                    title = FriendlyProgram(first.AppPath, out var full);
                    sub = versions > 1 ? MainWindow.PT("{0} · {1} versions", System.Text.RegularExpressions.Regex.Replace(full, @"\\\d+(\.\d+)+\\", @"\…\"), versions) : full;
                    order = full.StartsWith(_winDir, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                }
                else
                {
                    title = first.DisplayName;
                    sub = MainWindow.PT("Windows rule without a program (a service or a port)");
                    order = 2;
                }
                int n = g.Count();
                int dup = n - g.Select(r => r.DuplicateKey).Distinct().Count();
                int allow = g.Count(r => r.Action == "Allow"), block = n - allow;
                string dirs = string.Join(" · ", g.Select(r => r.Direction == "Inbound" ? MainWindow.PT("in") : MainWindow.PT("out")).Distinct().OrderBy(x => x));
                string prots = string.Join("/", g.Select(r => string.IsNullOrEmpty(r.Protocol) || r.Protocol == "Any" ? MainWindow.PT("any") : r.Protocol).Distinct().Take(3));
                string count = n == 1 ? MainWindow.PT("1 rule") : MainWindow.PT("{0} rules", n);
                if (dup > 0) count += " · " + MainWindow.PT("{0} duplicates", dup);
                string summary = $"{count}  ·  {dirs}  ·  {prots}";
                foreach (var r in g)
                {
                    r.GroupTitle = title;
                    r.GroupSub = sub;
                    r.GroupSummary = summary;
                    r.GroupTip = hasApp ? sub : first.Name;
                    r.GroupOrder = order;
                    r.GroupAllow = allow; r.GroupBlock = block;
                    r.GroupAllowText = allow > 0 ? MainWindow.PT("{0} allow", allow) : "";
                    r.GroupBlockText = block > 0 ? MainWindow.PT("{0} block", block) : "";
                }
            }
        }

        /// <summary>A group: our own header (the WPF-UI Expander ignored the header template — it showed the raw key
        /// "~Remote Service…" — and, with virtualization, showed an empty body when opened). Click the header to open it.</summary>
        private static Style ProgramGroupStyle()
        {
            var tpl = new ControlTemplate(typeof(GroupItem));
            var root = new FrameworkElementFactory(typeof(Border));
            root.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            root.SetValue(Border.MarginProperty, new Thickness(0, 0, 0, 4));
            root.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            root.SetResourceReference(Border.BorderBrushProperty, "CardEdgeBrush");
            root.SetResourceReference(Border.BackgroundProperty, "CardSurfaceBrush");
            var dock = new FrameworkElementFactory(typeof(DockPanel));
            root.AppendChild(dock);

            var tg = new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.ToggleButton));
            tg.Name = "Tg";
            tg.SetValue(DockPanel.DockProperty, Dock.Top);
            tg.SetValue(FrameworkElement.CursorProperty, System.Windows.Input.Cursors.Hand);
            tg.SetValue(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch);
            var tgTpl = new ControlTemplate(typeof(System.Windows.Controls.Primitives.ToggleButton));
            var cp = new FrameworkElementFactory(typeof(Border));
            cp.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            cp.SetValue(Border.PaddingProperty, new Thickness(12, 8, 12, 8));
            cp.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            tgTpl.VisualTree = cp;
            tg.SetValue(Control.TemplateProperty, tgTpl);

            var head = new FrameworkElementFactory(typeof(Grid));
            void Col(GridLength w) { var c = new FrameworkElementFactory(typeof(ColumnDefinition)); c.SetValue(ColumnDefinition.WidthProperty, w); head.AppendChild(c); }
            Col(new GridLength(1, GridUnitType.Star)); Col(GridLength.Auto); Col(GridLength.Auto); Col(GridLength.Auto); Col(GridLength.Auto);
            var titles = new FrameworkElementFactory(typeof(StackPanel));
            var t1 = new FrameworkElementFactory(typeof(TextBlock));
            t1.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Items[0].GroupTitle"));
            t1.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            t1.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            t1.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            var t1b = new FrameworkElementFactory(typeof(TextBlock));
            t1b.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Items[0].GroupSub"));
            t1b.SetValue(TextBlock.FontSizeProperty, Ui.FontXS);
            t1b.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            t1b.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            titles.AppendChild(t1); titles.AppendChild(t1b);
            titles.SetBinding(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("Items[0].GroupTip"));
            head.AppendChild(titles);
            FrameworkElementFactory Chip(string path, string brush, int col)
            {
                var b = new FrameworkElementFactory(typeof(Border));
                b.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
                b.SetValue(Border.PaddingProperty, new Thickness(8, 1, 8, 2));
                b.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
                b.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                b.SetValue(Grid.ColumnProperty, col);
                b.SetResourceReference(Border.BackgroundProperty, "BgHoverBrush");
                var t = new FrameworkElementFactory(typeof(TextBlock));
                t.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(path));
                t.SetValue(TextBlock.FontSizeProperty, Ui.FontXS);
                t.SetResourceReference(TextBlock.ForegroundProperty, brush);
                b.AppendChild(t);
                return b;
            }
            var sum = new FrameworkElementFactory(typeof(TextBlock));
            sum.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Items[0].GroupSummary"));
            sum.SetValue(TextBlock.FontSizeProperty, Ui.FontXS);
            sum.SetValue(FrameworkElement.MarginProperty, new Thickness(12, 0, 0, 0));
            sum.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            sum.SetValue(Grid.ColumnProperty, 1);
            sum.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            head.AppendChild(sum);
            var allowChip = Chip("Items[0].GroupAllowText", "StatusOkBrush", 2);
            head.AppendChild(allowChip);
            var blockChip = Chip("Items[0].GroupBlockText", "StatusCritBrush", 3);
            head.AppendChild(blockChip);
            var chev = new FrameworkElementFactory(typeof(TextBlock));
            chev.SetValue(TextBlock.TextProperty, "");
            chev.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"));
            chev.SetValue(TextBlock.FontSizeProperty, 11.0);
            chev.SetValue(FrameworkElement.MarginProperty, new Thickness(12, 0, 0, 0));
            chev.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            chev.SetValue(Grid.ColumnProperty, 4);
            chev.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            head.AppendChild(chev);
            tg.AppendChild(head);
            dock.AppendChild(tg);

            var items = new FrameworkElementFactory(typeof(ItemsPresenter));
            items.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("IsChecked")
            { ElementName = "Tg", Converter = new BooleanToVisibilityConverter() });
            dock.AppendChild(items);
            tpl.VisualTree = root;
            var style = new Style(typeof(GroupItem));
            style.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            return style;
        }

        private readonly HashSet<string> _openGroups = new(StringComparer.OrdinalIgnoreCase);

        private void BuildGroupCards(List<FirewallRule> rules)
        {
            _groupsHost.Children.Clear();
            foreach (var g in rules.GroupBy(r => r.GroupKey).OrderBy(g => g.First().GroupOrder).ThenBy(g => g.First().GroupTitle, StringComparer.OrdinalIgnoreCase))
                _groupsHost.Children.Add(GroupCard(g.Key, g.ToList()));
        }

        private static TextBlock T(string text, double size, string brush, FontWeight? w = null)
        {
            var t = new TextBlock { Text = text, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            if (w is FontWeight fw) t.FontWeight = fw;
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        private static Border Pill(string text, string brush)
        {
            var b = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.SetResourceReference(Border.BackgroundProperty, "BgHoverBrush");
            b.Child = T(text, Ui.FontXS, brush);
            return b;
        }

        private FrameworkElement GroupCard(string key, List<FirewallRule> rules)
        {
            var first = rules[0];
            var card = new Border { CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 0, 4), BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BorderBrushProperty, "CardEdgeBrush");
            card.SetResourceReference(Border.BackgroundProperty, "CardSurfaceBrush");
            var dock = new DockPanel();
            card.Child = dock;

            var head = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            foreach (var w in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto })
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            var titles = new StackPanel { Margin = new Thickness(12, 8, 12, 8), ToolTip = first.GroupTip };
            titles.Children.Add(T(first.GroupTitle, Ui.FontM, "TextPrimaryBrush", FontWeights.SemiBold));
            titles.Children.Add(T(first.GroupSub, Ui.FontXS, "TextSecondaryBrush"));
            head.Children.Add(titles);
            var sum = T(first.GroupSummary, Ui.FontXS, "TextSecondaryBrush"); sum.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(sum, 1); head.Children.Add(sum);
            if (first.GroupAllowText.Length > 0) { var p = Pill(first.GroupAllowText, "StatusOkBrush"); Grid.SetColumn(p, 2); head.Children.Add(p); }
            if (first.GroupBlockText.Length > 0) { var p = Pill(first.GroupBlockText, "StatusCritBrush"); Grid.SetColumn(p, 3); head.Children.Add(p); }
            // one click for the whole program: block it (or allow it again when everything is blocked)
            // what was changed from here goes back to what it was, rule by rule: "allow everything" would also open what was blocked before
            var before = _before ??= FirewallService.ActionsBefore();
            bool allBlocked = rules.All(r => r.Action != "Allow");
            bool putBack = allBlocked && rules.Any(r => before.ContainsKey(r.Id));
            var all = NetWindowHelper.SecondaryButton(putBack ? MainWindow.PT("Put back") : allBlocked ? MainWindow.PT("Allow all") : MainWindow.PT("Block all"),
                putBack ? MainWindow.PT("Every rule of this program goes back to what it was before") : "");
            all.Padding = new Thickness(10, 2, 10, 3); all.Margin = new Thickness(10, 0, 0, 0); all.VerticalAlignment = VerticalAlignment.Center;
            all.Click += async (_, e) =>
            {
                e.Handled = true;
                all.IsEnabled = false;
                var want = putBack ? rules.Where(r => before.ContainsKey(r.Id)).ToDictionary(r => r, r => before[r.Id] == "Allow")
                                   : rules.Where(r => (r.Action == "Allow") != allBlocked).ToDictionary(r => r, _ => allBlocked);
                await ChangeAsync(want);
            };
            Grid.SetColumn(all, 4); head.Children.Add(all);
            var chev = new TextBlock { Text = "\uE70D", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            chev.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            Grid.SetColumn(chev, 5); head.Children.Add(chev);
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Add(head);

            var body = new StackPanel { Margin = new Thickness(12, 0, 12, 8), Visibility = Visibility.Collapsed };
            dock.Children.Add(body);
            void Open(bool open)
            {
                body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                chev.Text = open ? "\uE70E" : "\uE70D";
                if (open && body.Children.Count == 0) foreach (var r in rules) body.Children.Add(RuleRow(r));
                if (open) _openGroups.Add(key); else _openGroups.Remove(key);
            }
            head.MouseLeftButtonUp += (_, _) => Open(body.Visibility != Visibility.Visible);
            if (_openGroups.Contains(key)) Open(true);
            return card;
        }

        private FrameworkElement RuleRow(FirewallRule r)
        {
            var g = new Grid { Height = 32, Opacity = r.Enabled ? 1 : 0.55 };
            foreach (var w in new[] { 28.0, -1, 90, 110, 150, 110 })
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            var line = new Border { BorderThickness = new Thickness(0, 1, 0, 0) };
            line.SetResourceReference(Border.BorderBrushProperty, "CardEdgeBrush");
            Grid.SetColumnSpan(line, 6); g.Children.Add(line);
            void Add(UIElement e, int c) { Grid.SetColumn(e, c); g.Children.Add(e); }
            Add(T(r.Direction == "Inbound" ? "↓" : "↑", Ui.FontM, "TextSecondaryBrush"), 0);
            var name = T(r.DisplayName + (r.Enabled ? "" : "  · " + MainWindow.PT("off")), Ui.FontS, "TextPrimaryBrush"); name.ToolTip = r.Name;
            Add(name, 1);
            Add(T(string.IsNullOrEmpty(r.Protocol) || r.Protocol == "Any" ? MainWindow.PT("any") : r.Protocol, Ui.FontXS, "TextSecondaryBrush"), 2);
            Add(T(string.IsNullOrEmpty(r.LocalPorts) || r.LocalPorts == "Any" ? "—" : MainWindow.PT("port {0}", r.LocalPorts), Ui.FontXS, "TextSecondaryBrush"), 3);
            Add(T(r.Profile, Ui.FontXS, "TextSecondaryBrush"), 4);
            bool allow = r.Action == "Allow";
            var act = new Button { Content = allow ? MainWindow.PT("Allowed · block") : MainWindow.PT("Blocked · allow"), FontSize = Ui.FontXS, Padding = new Thickness(8, 1, 8, 2), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand,
                ToolTip = allow ? MainWindow.PT("Allowed now — click to block this rule") : MainWindow.PT("Blocked now — click to allow this rule") };
            act.Style = TryFindResource("SecondaryButtonStyle") as Style;
            act.SetResourceReference(Control.ForegroundProperty, allow ? "StatusOkBrush" : "StatusCritBrush");
            act.Click += async (_, _) =>
            {
                act.IsEnabled = false;
                await ChangeAsync(new Dictionary<FirewallRule, bool> { [r] = !allow });
            };
            Add(act, 5);
            return g;
        }

        private async void DeleteDuplicates_Click(object sender, RoutedEventArgs e)
        {
            var list = _dupesToRemove;
            if (list.Count == 0) return;
            int programs = list.Select(r => r.GroupKey).Distinct().Count();
            string msg = MainWindow.PT("{0} rules are exact copies of other rules ({1} programs). The copies will be deleted; one copy of each rule stays, so nothing changes in what is allowed or blocked.", list.Count, programs);
            if (!AppDialog.ConfirmDanger(msg, MainWindow.PT("Delete duplicates"), MainWindow.PT("Delete"), MainWindow.PT("Cancel"), Window.GetWindow(this))) return;
            _btnDupes.IsEnabled = false;
            _txtStatus.Text = MainWindow.PT("Deleting {0} duplicate rules…", list.Count);
            try
            {
                int removed = await _firewallSvc.RemoveRulesByIdAsync(list.Select(r => r.Id).ToList());
                if (removed == 0)
                    NetWindowHelper.ShowInfo(FirewallService.LastBackupPath.Length == 0
                        ? MainWindow.PT("No rule was deleted: the firewall backup could not be made first (administrator rights are needed).")
                        : MainWindow.PT("The duplicates could not be deleted — administrator rights are needed."), "Firewall", this);
                else
                    NetWindowHelper.ShowInfo(MainWindow.PT("{0} duplicate rules deleted. A backup of the whole firewall was saved first: {1} — it can be restored with: netsh advfirewall import \"{1}\"",
                        removed, FirewallService.LastBackupPath), "Firewall", this);
                LoadFirewallRules_Click(this, new RoutedEventArgs());
            }
            finally { _btnDupes.IsEnabled = true; }
        }

        private void FirewallStatus_Click(object sender, RoutedEventArgs e) => FirewallStatus_ClickCore(sender, e).Watch("FirewallStatus_Click");
        private async Task FirewallStatus_ClickCore(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not FirewallRule rule) return;
            await ChangeAsync(new Dictionary<FirewallRule, bool> { [rule] = rule.Action != "Allow" });
        }

        private Dictionary<string, string>? _before;   // read once for the whole list

        /// <summary>Changes exactly these rules and shows what Windows really accepted.</summary>
        private async Task ChangeAsync(Dictionary<FirewallRule, bool> want)
        {
            foreach (var r in want.Keys.Where(r => r.Id.Length == 0).ToList()) want.Remove(r);
            if (want.Count == 0) return;
            try
            {
                var done = await _firewallSvc.SetActionsAsync(want.ToDictionary(w => w.Key.Id, w => w.Value), want.ToDictionary(w => w.Key.Id, w => w.Key.Action));
                foreach (var (r, allow) in want) if (done.Contains(r.Id)) r.Action = allow ? "Allow" : "Block";
                if (done.Count < want.Count)
                    NetWindowHelper.ShowInfo(MainWindow.PT("{0} of {1} rules were changed. The others are set by a policy of this PC, or administrator rights are missing.", done.Count, want.Count), "Firewall", this);
            }
            catch (Exception ex) { SMDWin.Services.AppLogger.Warning(ex, "Firewall rules"); }
            _before = null;
            _grid.Items.Refresh();
            ApplyFilter();
        }

        /// <summary>Rounded tinted chip: a dot in the text colour, then the word; slightly dimmer on hover, dimmer still when pressed.</summary>
        private static ControlTemplate StatusChipTemplate()
        {
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border), "Bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var sp = new FrameworkElementFactory(typeof(StackPanel));
            sp.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            sp.SetValue(StackPanel.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            sp.SetValue(StackPanel.VerticalAlignmentProperty, VerticalAlignment.Center);
            var dot = new FrameworkElementFactory(typeof(System.Windows.Shapes.Ellipse));
            dot.SetValue(FrameworkElement.WidthProperty, 6.0);
            dot.SetValue(FrameworkElement.HeightProperty, 6.0);
            dot.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 6, 0));
            dot.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            dot.SetValue(System.Windows.Shapes.Shape.FillProperty, new TemplateBindingExtension(Button.ForegroundProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            sp.AppendChild(dot); sp.AppendChild(cp);
            bd.AppendChild(sp);
            tpl.VisualTree = bd;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.82, "Bd"));
            var press = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
            press.Setters.Add(new Setter(UIElement.OpacityProperty, 0.65, "Bd"));
            tpl.Triggers.Add(hover); tpl.Triggers.Add(press);
            return tpl;
        }

        private void FirewallAllow_ContextClick(object sender, RoutedEventArgs e) => FirewallAllow_ContextClickCore(sender, e).Watch("FirewallAllow_ContextClick");
        private async Task FirewallAllow_ContextClickCore(object sender, RoutedEventArgs e)
        {
            if (_grid.SelectedItem is not FirewallRule rule) return;
            await ChangeAsync(new Dictionary<FirewallRule, bool> { [rule] = true });
        }

        private void FirewallDeny_ContextClick(object sender, RoutedEventArgs e) => FirewallDeny_ContextClickCore(sender, e).Watch("FirewallDeny_ContextClick");
        private async Task FirewallDeny_ContextClickCore(object sender, RoutedEventArgs e)
        {
            if (_grid.SelectedItem is not FirewallRule rule) return;
            await ChangeAsync(new Dictionary<FirewallRule, bool> { [rule] = false });
        }
    }
}
