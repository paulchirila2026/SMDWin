using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SMDWin.Models;
using SMDWin.Services;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem    = System.Windows.Controls.MenuItem;
using Separator   = System.Windows.Controls.Separator;
using WpfColor = System.Windows.Media.Color;
using Button   = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Control  = System.Windows.Controls.Control;
using Brush    = System.Windows.Media.Brush;
using Brushes  = System.Windows.Media.Brushes;

namespace SMDWin.Views
{
    /// <summary>
    /// The Drivers page, simple view: what needs a driver first ("Needs attention", with a search per device and for all),
    /// then the real hardware of the PC ("Main components", one line each: version, date, age, wake), then everything else
    /// as a compact tree ("Other devices", virtual devices hidden by default). Every row has a context menu.
    /// </summary>
    public partial class MainWindow
    {
        private bool _driversHideVirtual = true;
        private bool _driversOthersOpen;

        private static bool DriverHasProblem(DeviceManagerEntry d) => d.IsMissing || d.ErrorCode != 0;

        // names of devices Windows creates by itself (network adapters for VPN / IPv6 tunnels, Bluetooth services, hubs, ...)
        private static readonly string[] _virtualMarks =
        {
            "WAN Miniport", "Virtual", "Kernel Debug", "Teredo", "ISATAP", "6to4", "IP-HTTPS", "Personal Area Network", "RFCOMM",
            "Generic Attribute", "Generic Access", "Bluetooth LE", "Enumerator", "Root Hub", "Composite", "HID-compliant", "Streaming",
            "Remote Desktop", "Hyper-V", "Volume", "Plug and Play Software", "Basic Render", "Basic Display", "System timer",
            "Programmable interrupt", "Direct memory access", "System CMOS", "Motherboard resources", "Numeric data processor",
            "PCI standard", "PCI Express Root", "PCI-to-PCI", "Legacy device", "UMBus", "Microsoft ACPI", "ACPI Fixed", "ACPI Sleep",
            "ACPI Lid", "ACPI Power", "ACPI Thermal", "ACPI Processor", "Composite Bus", "Device Association", "Print to PDF",
            "XPS Document", "OneNote", "Fax", "Send To", "Terminal Server", "Hub",
        };

        private static bool IsVirtualDevice(DeviceManagerEntry d)
            => _virtualMarks.Any(m => (d.Name ?? "").Contains(m, StringComparison.OrdinalIgnoreCase));

        /// <summary>A piece of hardware a person would name: graphics, network, sound, Bluetooth adapter, camera, touchpad,
        /// keyboard, storage controller, chipset — not one of the many devices Windows adds by itself.</summary>
        private bool IsMainComponent(DeviceManagerEntry d)
        {
            if (IsVirtualDevice(d)) return false;
            string cat = GetSimplifiedCategory(d);
            if (!_importantCategories.Contains(cat)) return false;
            // Bluetooth: only the adapter (the services under it share the class)
            if ((d.DeviceClass ?? "").Equals("Bluetooth", StringComparison.OrdinalIgnoreCase)
                && (d.Manufacturer ?? "").Equals("Microsoft", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        /// <summary>The Windows problem code in words.</summary>
        private static string DriverProblemText(DeviceManagerEntry d) => d.ErrorCode switch
        {
            28 => PT("No driver installed (code 28)"),
            1 or 18 => PT("The driver needs to be installed again (code {0})", d.ErrorCode),
            10 => PT("The device cannot start (code 10)"),
            22 => PT("Turned off in Device Manager (code 22)"),
            31 => PT("The driver does not work with this device (code 31)"),
            43 => PT("Windows stopped this device after a fault (code 43)"),
            45 => PT("Not connected now (code 45)"),
            52 => PT("The driver is not signed (code 52)"),
            0 when d.IsMissing => PT("No driver installed"),
            _ => PT("Not working properly (code {0})", d.ErrorCode),
        };

        private void RenderDriverSections(List<DeviceManagerEntry> filtered)
        {
            var problems = filtered.Where(DriverHasProblem).OrderBy(d => d.Name).ToList();
            var main = filtered.Where(d => !DriverHasProblem(d) && IsMainComponent(d))
                               .OrderBy(d => CategoryDisplay(GetSimplifiedCategory(d))).ThenBy(d => d.Name).ToList();
            var rest = filtered.Where(d => !DriverHasProblem(d) && !main.Contains(d)).ToList();
            int virtualCount = rest.Count(IsVirtualDevice);
            var others = _driversHideVirtual ? rest.Where(d => !IsVirtualDevice(d)).ToList() : rest;

            if (problems.Count > 0)
            {
                var card = SectionCard(PT("Needs attention"), problems.Count > 1 ? PT("Search all {0} online", problems.Count) : null,
                                       () => { foreach (var p in problems) SearchDriverOnline(p); });
                foreach (var d in problems) card.Rows.Children.Add(DeviceRow(d, problem: true));
                DriversBasicList.Children.Add(card.Root);
            }

            if (main.Count > 0)
            {
                var card = SectionCard(PT("Main components"), null, null);
                foreach (var d in main) card.Rows.Children.Add(DeviceRow(d, problem: false));
                DriversBasicList.Children.Add(card.Root);
            }

            // other devices: one collapsible card holding the compact category tree
            var oc = SectionCard(PT("Other devices"), null, null);
            var head = (Grid)oc.Header;
            var sub = new TextBlock
            {
                Text = _driversHideVirtual && virtualCount > 0 ? PT("{0} shown · {1} virtual hidden", others.Count, virtualCount) : PT("{0} devices", others.Count),
                FontSize = Ui.FontXS, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
            };
            sub.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            // next to the title, in the same line (not on top of it)
            if (head.Children.OfType<StackPanel>().FirstOrDefault() is StackPanel titleLine) titleLine.Children.Add(sub);
            else { Grid.SetColumn(sub, 2); head.Children.Add(sub); }
            var hide = new CheckBox
            {
                Content = PT("Hide virtual devices"), IsChecked = _driversHideVirtual, VerticalAlignment = VerticalAlignment.Center,
                FontSize = Ui.FontXS, Margin = new Thickness(0, 0, 8, 0),
            };
            hide.SetResourceReference(Control.ForegroundProperty, "TextSecondaryBrush");
            hide.Click += (_, _) => { _driversHideVirtual = hide.IsChecked == true; _driversOthersOpen = true; PopulateDriversBasicList(_driverBasicFilter); };
            Grid.SetColumn(hide, 3); head.Children.Add(hide);
            var chevron = new TextBlock { Text = _driversOthersOpen ? "⌄" : "›", FontSize = Ui.FontL, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            chevron.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            Grid.SetColumn(chevron, 0); head.Children.Add(chevron);
            oc.Rows.Visibility = _driversOthersOpen ? Visibility.Visible : Visibility.Collapsed;
            oc.HeaderBorder.Cursor = System.Windows.Input.Cursors.Hand;
            oc.HeaderBorder.MouseLeftButtonUp += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject src && IsInside(src, hide)) return;
                _driversOthersOpen = !_driversOthersOpen;
                oc.Rows.Visibility = _driversOthersOpen ? Visibility.Visible : Visibility.Collapsed;
                chevron.Text = _driversOthersOpen ? "⌄" : "›";
            };
            foreach (var grp in others.GroupBy(GetSimplifiedCategory).OrderBy(g => CategoryDisplay(g.Key)))
                oc.Rows.Children.Add(CategoryBranch(grp.Key, grp.OrderBy(d => d.Name).ToList()));
            DriversBasicList.Children.Add(oc.Root);
        }

        private static bool IsInside(DependencyObject src, DependencyObject target)
        {
            for (var x = src; x != null; x = VisualTreeHelper.GetParent(x))
                if (ReferenceEquals(x, target)) return true;
            return false;
        }

        private sealed record DriverSection(Border Root, Border HeaderBorder, FrameworkElement Header, StackPanel Rows);

        /// <summary>A card with a title row (title, an optional action on the right) and its rows under a fine line.</summary>
        private DriverSection SectionCard(string title, string? action, Action? onAction)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // chevron (other devices)
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // title + count
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new TextBlock { Text = title, FontSize = Ui.FontM, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            var titlePanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            titlePanel.Children.Add(t);
            Grid.SetColumn(titlePanel, 1); g.Children.Add(titlePanel);
            if (action != null && onAction != null)
            {
                var b = new Button { Content = action, Margin = new Thickness(8, 0, 0, 0) };
                b.Style = TryFindResource("SecondaryButtonStyle") as Style;
                b.Click += (_, _) => onAction();
                Grid.SetColumn(b, 3); g.Children.Add(b);
            }
            var hdr = new Border { Padding = new Thickness(14, 10, 12, 10), Child = g, Background = Brushes.Transparent };
            var rows = new StackPanel();
            var inner = new StackPanel();
            inner.Children.Add(hdr);
            inner.Children.Add(rows);
            var root = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 10), Child = inner };
            root.SetResourceReference(Border.BackgroundProperty, "CardSurfaceBrush");
            root.SetResourceReference(Border.BorderBrushProperty, "CardEdgeBrush");
            CardClipBehavior.SetRadii(inner, new CornerRadius(10));
            return new DriverSection(root, hdr, g, rows);
        }

        /// <summary>One device on one line: icon, name and category (or the problem in words), driver version, date and age,
        /// wake, state. Click: the details; right click or ⋯: every action.</summary>
        private FrameworkElement DeviceRow(DeviceManagerEntry d, bool problem)
        {
            var g = new Grid { MinHeight = 30 };
            foreach (var w in new[] { 26.0, -1, 170, 150, 120, 36 })
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });

            string cat = GetSimplifiedCategory(d);
            var icon = new System.Windows.Shapes.Path
            {
                Data = FluentIcons.Get(GetCategoryIconPath(cat)), Width = 15, Height = 15, Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            };
            icon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, problem ? "StatusCheckBrush" : "TextSecondaryBrush");
            g.Children.Add(icon);

            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var n = new TextBlock { Text = d.Name, FontSize = Ui.FontS, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            n.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            var s = new TextBlock { Text = problem ? DriverProblemText(d) : CategoryDisplay(cat), FontSize = Ui.FontXS, TextTrimming = TextTrimming.CharacterEllipsis };
            s.SetResourceReference(TextBlock.ForegroundProperty, problem ? "StatusCheckBrush" : "TextSecondaryBrush");
            names.Children.Add(n); names.Children.Add(s);
            Grid.SetColumn(names, 1); g.Children.Add(names);

            var ver = new TextBlock
            {
                Text = problem ? (d.HardwareId ?? "") : (string.IsNullOrWhiteSpace(d.Version) ? "—" : d.Version),
                FontSize = Ui.FontXS, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = problem ? d.HardwareId : PT("Driver version"),
            };
            ver.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            ver.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            Grid.SetColumn(ver, 2); g.Children.Add(ver);

            var datePanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!problem && !string.IsNullOrEmpty(d.Date) && d.Date != "n/a" && DateTime.TryParse(d.Date, out var dt))
            {
                var dtb = new TextBlock { Text = dt.ToString("MM.yyyy"), FontSize = Ui.FontXS, ToolTip = PT("Driver date: {0}", d.Date) };
                dtb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                datePanel.Children.Add(dtb);
                double years = (DateTime.Now - dt).TotalDays / 365.25;
                if (years >= 3)
                {
                    var age = new TextBlock { Text = "  " + PT("{0} years old", (int)years), FontSize = Ui.FontXS };
                    age.SetResourceReference(TextBlock.ForegroundProperty, years >= 6 ? "StatusProblemBrush" : "StatusCheckBrush");
                    datePanel.Children.Add(age);
                }
            }
            Grid.SetColumn(datePanel, 3); g.Children.Add(datePanel);

            var state = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            string stateKey = problem ? "StatusCheckBrush" : !d.IsSigned ? "StatusCheckBrush" : "StatusGoodBrush";
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, stateKey);
            var st = new TextBlock { Text = problem ? (d.IsMissing ? PT("No driver") : PT("Problem")) : !d.IsSigned ? PT("Unsigned") : "OK", FontSize = Ui.FontXS, FontWeight = FontWeights.SemiBold };
            st.SetResourceReference(TextBlock.ForegroundProperty, stateKey);
            state.Children.Add(dot); state.Children.Add(st);
            if (!problem && DeviceWake.WakeArmed(d.Name))
            {
                var wake = new TextBlock { Text = "  ⏻", FontSize = Ui.FontXS, ToolTip = PT("Can wake the PC from sleep") };
                wake.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                state.Children.Add(wake);
            }
            Grid.SetColumn(state, 4); g.Children.Add(state);

            var more = new Button { Content = "⋯", Padding = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = PT("More actions") };
            more.Style = TryFindResource("GhostButtonStyle") as Style;
            System.Windows.Automation.AutomationProperties.SetName(more, PT("More actions"));
            Grid.SetColumn(more, 5); g.Children.Add(more);

            var row = new Border { Padding = new Thickness(14, 5, 8, 5), BorderThickness = new Thickness(0, 1, 0, 0), Child = g, Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent, Tag = d };
            row.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            // the details open right under the row as a tinted panel with an accent edge, joined to the row, which stays
            // marked while open — so it is clear which device they belong to (no panel on the side that stays on screen)
            var details = new Border
            {
                Visibility = Visibility.Collapsed, Padding = new Thickness(40, 10, 14, 12), Margin = new Thickness(10, 0, 10, 8),
                BorderThickness = new Thickness(3, 0, 0, 0), CornerRadius = new CornerRadius(0, 0, 8, 8),
            };
            details.SetResourceReference(Border.BackgroundProperty, "DataSoftBrush");
            details.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            bool open = false;
            row.MouseEnter += (_, _) => { if (!open) row.SetResourceReference(Border.BackgroundProperty, "BgHoverBrush"); };
            row.MouseLeave += (_, _) => { if (!open) row.Background = Brushes.Transparent; };
            void Toggle()
            {
                if (details.Child == null) details.Child = DriverDetails(d, problem);
                open = details.Visibility != Visibility.Visible;
                details.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                if (open) row.SetResourceReference(Border.BackgroundProperty, "RowSelectBrush");
                else row.Background = Brushes.Transparent;
                row.Margin = open ? new Thickness(10, 4, 10, 0) : new Thickness(0);
                row.Padding = open ? new Thickness(4, 5, 0, 5) : new Thickness(14, 5, 8, 5);   // the content stays where it was
                row.CornerRadius = open ? new CornerRadius(8, 8, 0, 0) : new CornerRadius(0);
            }
            row.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource is DependencyObject o && IsInside(o, more)) return; Toggle(); };
            row.ContextMenu = DriverContextMenu(d, problem, Toggle);
            more.Click += (_, _) => { row.ContextMenu.PlacementTarget = more; row.ContextMenu.IsOpen = true; };
            var wrap = new StackPanel();
            wrap.Children.Add(row); wrap.Children.Add(details);
            return wrap;
        }

        /// <summary>The facts of one driver (only the ones Windows knows — no "n/a") and the main actions.</summary>
        private FrameworkElement DriverDetails(DeviceManagerEntry d, bool problem)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var facts = new Grid();
            facts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            facts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int r = 0;
            void Fact(string label, string? value, bool mono = false)
            {
                if (string.IsNullOrWhiteSpace(value) || value == "n/a") return;
                facts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var l = new TextBlock { Text = label, FontSize = Ui.FontXS, Margin = new Thickness(0, 2, 8, 2) };
                l.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                var v = new TextBlock { Text = value, FontSize = Ui.FontXS, Margin = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap };
                v.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                if (mono) v.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
                Grid.SetRow(l, r); Grid.SetRow(v, r); Grid.SetColumn(v, 1);
                facts.Children.Add(l); facts.Children.Add(v); r++;
            }
            if (problem) Fact(PT("Problem"), DriverProblemText(d));
            Fact(PT("Driver version"), d.Version, mono: true);
            Fact(PT("Provider"), d.Manufacturer);
            Fact(PT("Driver date"), d.Date);
            Fact(PT("Signed"), problem ? null : d.IsSigned ? PT("Yes") : PT("No"));
            Fact(PT("Hardware ID"), string.IsNullOrWhiteSpace(d.HardwareId) ? d.DeviceId : d.HardwareId, mono: true);
            if (DeviceWake.CanWake(d.Name)) Fact(PT("Power"), DeviceWake.WakeArmed(d.Name) ? PT("Can wake the PC from sleep") : PT("Cannot wake the PC"));
            if (DeviceWake.PowerSaveAllowed(d.DeviceId) is bool psv)
                Fact(PT("Power saving"), psv ? PT("Windows may turn it off to save power") : PT("Always kept on"));
            g.Children.Add(facts);
            var actions = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            Button Act(string text, Action a)
            {
                var b = new Button { Content = text, Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch };
                b.Style = TryFindResource("SecondaryButtonStyle") as Style;
                b.Click += (_, _) => { try { a(); } catch (Exception ex) { AppLogger.Warning(ex, $"Drivers details: {text}"); } };
                actions.Children.Add(b);
                return b;
            }
            Act(problem ? PT("Search the driver online") : PT("Search newer driver online"), () => SearchDriverOnline(d));
            if (!problem) Act(PT("Back up this driver"), () => { _selectedDriverEntry = d; DetailBackup_Click(this, new RoutedEventArgs()); });
            Act(PT("Open in Device Manager"), () => _driverService.OpenDeviceManager());
            Grid.SetColumn(actions, 1); g.Children.Add(actions);
            return g;
        }

        /// <summary>A category of "Other devices": a 28 px line that opens to its devices.</summary>
        private FrameworkElement CategoryBranch(string cat, List<DeviceManagerEntry> devices)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var chev = new TextBlock { Text = "›", FontSize = Ui.FontM, VerticalAlignment = VerticalAlignment.Center };
            chev.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            g.Children.Add(chev);
            var icon = new System.Windows.Shapes.Path { Data = FluentIcons.Get(GetCategoryIconPath(cat)), Width = 14, Height = 14, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
            icon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TextSecondaryBrush");
            Grid.SetColumn(icon, 1); g.Children.Add(icon);
            var name = new TextBlock { FontSize = Ui.FontS, VerticalAlignment = VerticalAlignment.Center };
            name.Inlines.Add(new System.Windows.Documents.Run(CategoryDisplay(cat)) { FontWeight = FontWeights.SemiBold });
            name.Inlines.Add(new System.Windows.Documents.Run("  " + devices.Count) { Foreground = (Brush?)TryFindResource("TextSecondaryBrush") });
            name.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            Grid.SetColumn(name, 2); g.Children.Add(name);
            var line = new Border { Padding = new Thickness(14, 5, 12, 5), Child = g, Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent, MinHeight = 28 };
            line.MouseEnter += (_, _) => line.SetResourceReference(Border.BackgroundProperty, "BgHoverBrush");
            line.MouseLeave += (_, _) => line.Background = Brushes.Transparent;
            var kids = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(30, 0, 0, 0) };
            line.MouseLeftButtonUp += (_, _) =>
            {
                if (kids.Children.Count == 0) foreach (var d in devices) kids.Children.Add(DeviceRow(d, problem: false));
                bool open = kids.Visibility == Visibility.Visible;
                kids.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
                chev.Text = open ? "›" : "⌄";
            };
            var sp = new StackPanel();
            sp.Children.Add(line); sp.Children.Add(kids);
            return sp;
        }

        private ContextMenu DriverContextMenu(DeviceManagerEntry d, bool problem, Action toggleDetails)
        {
            var m = new ContextMenu();
            MenuItem Item(string text, Action a)
            {
                var mi = new MenuItem { Header = text };
                mi.Click += (_, _) => { try { a(); } catch (Exception ex) { AppLogger.Warning(ex, $"Drivers menu: {text}"); } };
                m.Items.Add(mi);
                return mi;
            }
            Item(problem ? PT("Search the driver online") : PT("Search newer driver online"), () => SearchDriverOnline(d));
            Item(PT("Details"), toggleDetails);
            m.Items.Add(new Separator());
            if (!problem)
            {
                Item(PT("Back up this driver"), () => { _selectedDriverEntry = d; DetailBackup_Click(this, new RoutedEventArgs()); });
                Item(PT("Block automatic updates"), () => { ShowDriverDetailCard(d); HideDriverDetailCard(); DetailBlockDriver_Click(this, new RoutedEventArgs()); });
                m.Items.Add(new Separator());
                if (DeviceWake.CanWake(d.Name))
                {
                    var wake = Item(PT("Can wake the PC from sleep"), () => { });
                    wake.IsCheckable = true;
                    wake.IsChecked = DeviceWake.WakeArmed(d.Name);
                    wake.Click += async (_, _) =>
                    {
                        bool ok = await DeviceWake.SetAsync(d.Name, wake.IsChecked);
                        if (ok) ShowToastSuccess(wake.IsChecked ? PT("{0} can wake the PC", d.Name) : PT("{0} can no longer wake the PC", d.Name));
                        else ShowToastWarning(PT("Windows did not allow the change (administrator rights are needed)."));
                        PopulateDriversBasicList(_driverBasicFilter);
                    };
                    m.Items.Add(new Separator());
                }
                if (DeviceWake.PowerSaveAllowed(d.DeviceId) is bool allowed)
                {
                    var ps = Item(PT("Windows may turn it off to save power"), () => { });
                    ps.IsCheckable = true;
                    ps.IsChecked = allowed;
                    ps.Click += async (_, _) =>
                    {
                        bool ok = await DeviceWake.SetPowerSaveAsync(d.DeviceId, ps.IsChecked);
                        if (!ok) ShowToastWarning(PT("Windows did not allow the change (administrator rights are needed)."));
                        PopulateDriversBasicList(_driverBasicFilter);
                    };
                    m.Items.Add(new Separator());
                }
            }
            Item(PT("Copy hardware ID"), () =>
            {
                string id = string.IsNullOrWhiteSpace(d.HardwareId) ? d.DeviceId : d.HardwareId;
                if (!string.IsNullOrWhiteSpace(id)) { System.Windows.Clipboard.SetText(id); ShowToastSuccess(_LS("Drivers", "DeviceIdCopied")); }
            });
            Item(PT("Open in Device Manager"), () => _driverService.OpenDeviceManager());
            return m;
        }
    }
}
