using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SMDWin.Models;
using SMDWin.Services;
using Button = System.Windows.Controls.Button;
using ColorConverter = System.Windows.Media.ColorConverter;
using Orientation = System.Windows.Controls.Orientation;
using HAlign = System.Windows.HorizontalAlignment;
using VAlign = System.Windows.VerticalAlignment;

namespace SMDWin.Views
{
    /// <summary>
    /// S171 — Process Monitor redesign (mockup "Process Monitor — a more finished interface"): the totals in the column headers,
    /// and the panel beside the table — the PC's configuration when nothing is chosen, the chosen process otherwise (its
    /// figures, file, start, signature, parent, and the actions), without opening a separate window.
    /// </summary>
    public partial class MainWindow
    {
        /// <summary>A column header with the total on top and the name under it ("41 %" / "CPU").</summary>
        private static void SetProcHeader(DataGridColumn? col, string total, string label, bool left = false)
        {
            if (col == null) return;
            if (col.Header is StackPanel sp && sp.Children.Count == 2 && sp.Children[0] is TextBlock t0 && sp.Children[1] is TextBlock t1)
            {
                if (t0.Text != total) t0.Text = total;
                if (t1.Text != label) t1.Text = label;
                return;
            }
            var a = new TextBlock { Text = total, FontWeight = FontWeights.SemiBold, FontSize = Ui.FontM, HorizontalAlignment = left ? HAlign.Left : HAlign.Right };
            a.SetResourceReference(TextBlock.FontFamilyProperty, "NumFont");
            a.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            var b = new TextBlock { Text = label, FontSize = Ui.FontXS, HorizontalAlignment = left ? HAlign.Left : HAlign.Right };
            b.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            col.Header = new StackPanel { Children = { a, b }, HorizontalAlignment = left ? HAlign.Left : HAlign.Stretch, Margin = new Thickness(0, 0, left ? 0 : 10, 0) };
        }

        private TextBlock SideText(string text, string brush = "TextPrimaryBrush", double? size = null, bool bold = false, bool wrap = false)
        {
            var t = new TextBlock { Text = text, FontSize = size ?? Ui.FontS, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                                    TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        private FrameworkElement SideTile(string hex, string glyph, string caption, string title, string sub)
        {
            var g = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var c = (System.Windows.Media.Color)ColorConverter.ConvertFromString(hex);
            var tile = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VAlign.Top,
                                    Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x2A, c.R, c.G, c.B)) };
            // 20.12 (report): the light tints (sky, yellow, violet, pink) on their own soft tile read 1.4–1.8 : 1 on the light
            // theme — there the icon is the same colour, darkened to about 3 : 1 against the tile
            var ic = IsLightThemeActive()
                ? System.Windows.Media.Color.FromRgb((byte)(c.R * 0.55), (byte)(c.G * 0.55), (byte)(c.B * 0.55))
                : c;
            tile.Child = new TextBlock { Text = glyph, FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14,
                                         Foreground = new SolidColorBrush(ic), HorizontalAlignment = HAlign.Center, VerticalAlignment = VAlign.Center };
            g.Children.Add(tile);
            var st = new StackPanel();
            st.Children.Add(SideText(caption, "TextSecondaryBrush", Ui.FontXS));
            // 20.12 (report): long processor names ("11th Gen Intel(R) Core(TM) i5-1135G7 @ 2.40GHz") wrap to a second line
            var tt = SideText(title, "TextPrimaryBrush", Ui.FontS, bold: true, wrap: true); tt.ToolTip = title;
            st.Children.Add(tt);
            if (sub.Length > 0) { var s2 = SideText(sub, "TextSecondaryBrush", Ui.FontXS); s2.ToolTip = sub; st.Children.Add(s2); }
            Grid.SetColumn(st, 1); g.Children.Add(st);
            return g;
        }

        private ProcessEntry? _procSideShown;

        private void RenderProcSide()
        {
            try
            {
                if (ProcSideHost == null) return;
                var p = ProcessesGrid.SelectedItem as ProcessEntry;
                if (p == null) { if (_procSideShown != null || ProcSideHost.Children.Count == 0) RenderProcConfig(); _procSideShown = null; return; }
                RenderProcDetails(p);
                _procSideShown = p;
            }
            catch (Exception ex) { AppLogger.Debug($"RenderProcSide: {ex.Message}"); }
        }

        private bool _procSideThemed;

        /// <summary>The icon colours are chosen for the current theme (darker on Light); after a change of theme they stayed the
        /// dark ones on a dark tile, 1.5 : 1 (ST-010).</summary>
        private void HookProcSideTheme()
        {
            if (_procSideThemed) return;
            _procSideThemed = true;
            SMDWin.Services.ThemeManager.ThemeChanged += () =>   // [app-lifetime]
                Dispatcher.BeginInvoke(new Action(() => { if (_procSideShown == null && ProcSideHost != null && ProcSideHost.Children.Count > 0) RenderProcConfig(); }),
                    System.Windows.Threading.DispatcherPriority.Background);
        }

        private void RenderProcConfig()
        {
            HookProcSideTheme();
            ProcSideHost.Children.Clear();
            var s = _summary;
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            head.Children.Add(SideText(PT("This PC"), "TextPrimaryBrush", Ui.FontM, bold: true));
            ProcSideHost.Children.Add(head);
            if (s == null) { ProcSideHost.Children.Add(SideText(PT("Reading…"), "TextSecondaryBrush")); return; }
            string model = PcModelName.Of(s.Manufacturer, s.Model);
            ProcSideHost.Children.Add(SideText(string.Join(" · ", new[] { model, s.OsName }.Where(x => !string.IsNullOrWhiteSpace(x))), "TextSecondaryBrush", Ui.FontXS, wrap: true));
            ProcSideHost.Children.Add(SideTile("#38BDF8", "", PT("Processor"), s.Cpu, string.Join(" · ", new[] { s.CpuCores, CpuPackage.BaseTurboText(s.Cpu, s.CpuMaxMHz) }.Where(x => !string.IsNullOrWhiteSpace(x) && x != "—"))));
            ProcSideHost.Children.Add(SideTile("#A78BFA", "", PT("Memory"), s.TotalRam, s.RamType));
            foreach (var d in _allDisks.Take(2))
            {
                string life = DriveVerdict.Of(d) is { HasData: true } v ? $"{v.PercentText} {(v.IsLifeLeft ? PT("life left") : PT("health"))}" : "";
                ProcSideHost.Children.Add(SideTile("#FACC15", "", PT("Disk"), d.Model, string.Join(" · ", new[] { d.Kind, d.Size, life }.Where(x => !string.IsNullOrWhiteSpace(x)))));
            }
            if (!string.IsNullOrWhiteSpace(s.GpuName))
                ProcSideHost.Children.Add(SideTile("#F472B6", "", PT("Graphics card"), s.GpuName, string.IsNullOrWhiteSpace(s.GpuDriverVersion) ? "" : PT("driver {0}", s.GpuDriverVersion)));
            if (s.BatteryChargeInt > 0 && s.BatteryStatus != "N/A")
                ProcSideHost.Children.Add(SideTile("#94A3B8", "", PT("Battery"), $"{s.BatteryChargeInt}%", s.BatteryStatus));
            var hint = SideText(PT("Click a process: its details show here"), "TextSecondaryBrush", Ui.FontXS, wrap: true);
            hint.Margin = new Thickness(0, 10, 0, 0);
            ProcSideHost.Children.Add(hint);
        }

        private void RenderProcDetails(ProcessEntry p)
        {
            ProcSideHost.Children.Clear();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            // S173: the glyph in its own TextBlock — the button style's font replaced the icon font (a square showed instead of ✕)
            var closeGlyph = new TextBlock { Text = "\uE711", FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11 };
            var close = new Button { Content = closeGlyph, Padding = new Thickness(6, 3, 6, 3), ToolTip = PT("Close"), VerticalAlignment = VerticalAlignment.Top };
            close.Style = TryFindResource("GhostButtonStyle") as Style;
            close.Click += (_, _) => { ProcessesGrid.SelectedItem = null; RenderProcConfig(); _procSideShown = null; };
            DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
            var titles = new StackPanel();
            titles.Children.Add(SideText(p.DisplayTitle, "TextPrimaryBrush", Ui.FontM, bold: true));
            titles.Children.Add(SideText(p.GroupCount > 1 ? $"{p.Name} · {PT("{0} processes", p.GroupCount)}" : $"{p.Name} · PID {p.Pid}", "TextSecondaryBrush", Ui.FontXS));
            head.Children.Add(titles);
            ProcSideHost.Children.Add(head);

            // the four figures, in the card colours
            var figs = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 8) };
            void Fig(string cap, string val, string hex)
            {
                var b = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 6), Margin = new Thickness(0, 0, 6, 6) };
                b.SetResourceReference(Border.BorderBrushProperty, "CardEdgeBrush");
                var st = new StackPanel();
                var cp = new StackPanel { Orientation = Orientation.Horizontal };
                cp.Children.Add(new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(hex)), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VAlign.Center });
                cp.Children.Add(SideText(cap, "TextSecondaryBrush", Ui.FontXS));
                st.Children.Add(cp);
                var v = SideText(val, "TextPrimaryBrush", Ui.FontL, bold: true);
                v.SetResourceReference(TextBlock.FontFamilyProperty, "NumFont");
                st.Children.Add(v);
                b.Child = st;
                figs.Children.Add(b);
            }
            Fig("CPU", p.CpuDisplay, "#38BDF8");
            Fig(PT("Memory"), p.RamDisplay, "#A78BFA");
            Fig(PT("I/O"), p.DiskTotalDisplay, "#FACC15");
            Fig(PT("Network"), p.NetTotalDisplay, "#4ADE80");
            ProcSideHost.Children.Add(figs);

            void Fact(string k, string? v)
            {
                if (string.IsNullOrWhiteSpace(v) || v == "—") return;
                var st = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
                st.Children.Add(SideText(k, "TextSecondaryBrush", Ui.FontXS));
                var t = SideText(v, "TextPrimaryBrush", Ui.FontS, wrap: true); t.ToolTip = v;
                st.Children.Add(t);
                ProcSideHost.Children.Add(st);
            }
            string? path = null, started = null;
            try
            {
                using var proc = System.Diagnostics.Process.GetProcessById(p.Pid);
                try { path = proc.MainModule?.FileName; } catch { }
                try { var age = DateTime.Now - proc.StartTime; started = $"{proc.StartTime:dd.MM HH:mm} · " + (age.TotalHours >= 1 ? PT("{0} h {1} min ago", (int)age.TotalHours, age.Minutes) : PT("{0} min ago", (int)age.TotalMinutes)); } catch { }
            }
            catch (Exception ex) { AppLogger.Swallowed(ex); }
            Fact(PT("File"), path);
            Fact(PT("Started"), started);
            Fact(PT("Signature"), p.SignTooltip);
            Fact(PT("Publisher"), p.Publisher);
            Fact(PT("Started by"), p.ParentDisplay);
            Fact(PT("Threads · handles"), $"{p.Threads} · {p.Handles:N0}");

            // the actions
            var acts = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            Button Act(string text, RoutedEventHandler h, bool danger = false)
            {
                var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 4, 10, 5) };
                b.Style = TryFindResource(danger ? "DangerButtonStyle" : "SecondaryButtonStyle") as Style ?? TryFindResource("SecondaryButtonStyle") as Style;
                b.Click += h;
                acts.Children.Add(b);
                return b;
            }
            Act(PT("Analyze"), AnalyzeProcess_Click);
            Act(PT("Open file location"), OpenProcessLocation_Click);
            Act(PT("Kill process"), KillProcess_Click, danger: true);
            ProcSideHost.Children.Add(acts);
        }
    }
}
