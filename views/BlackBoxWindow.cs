using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using SMDWin.Services;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using V = SMDWin.Services.BlackBoxVerdict;

namespace SMDWin.Views
{
    /// <summary>
    /// What happened to a test that never got to its end: when the PC stopped, in which stage, which part stopped answering first,
    /// the last values, what changed on the PC and what is worth trying next.
    /// </summary>
    internal sealed class BlackBoxWindow : PageWindow
    {
        private readonly StringBuilder _text = new(); private readonly V.Seen _seen; private readonly Action<V.Seen>? _answer;

        public BlackBoxWindow(BlackBox.Session s, V.Result r, V.Windows w, IReadOnlyList<BlackBox.Session> earlier, Action? repeat, V.Seen seen = V.Seen.Unknown, Action<V.Seen>? answer = null, Action<string, double>? stage = null)
            : base(Headline(r), 1160, 860)
        {
            var h = s.Info;
            SubtitleText.Text = string.Join(" · ", new[] { PT("Read from the black box"), h.Started.ToString("d", CultureInfo.CurrentCulture), PT(h.Test), h.Detail }.Where(x => x.Length > 0));
            _text.AppendLine(TitleText.Text).AppendLine(SubtitleText.Text).AppendLine();
            TopButtons.Children.Add(Btn(PT("Save the report"), false, Save));
            if (stage != null && s.Last is { } end && Array.IndexOf(Services.Scene.GameTest.StageNames, end.Stage) >= 0) TopButtons.Children.Add(Btn(PT("Repeat only this stage"), false, () => { Close(); stage(end.Stage, end.Flight); }));
            if (repeat != null) TopButtons.Children.Add(Btn(PT("Repeat the test"), true, () => { Close(); repeat(); }));

            _seen = seen; _answer = answer; var col = new Grid();
            for (int i = 0; i < 3; i++) col.RowDefinitions.Add(new RowDefinition { Height = i == 0 ? GridLength.Auto : new GridLength(1, GridUnitType.Star), MinHeight = i == 0 ? 0 : 200 });
            col.ColumnDefinitions.Add(new ColumnDefinition()); col.ColumnDefinitions.Add(new ColumnDefinition());
            void Put(Border b, int row, int c, int span = 1)
            {
                b.Margin = new Thickness(0, 0, span == 1 && c == 0 ? 12 : 0, row < 2 ? 12 : 0);
                Grid.SetRow(b, row); Grid.SetColumn(b, c); Grid.SetColumnSpan(b, span); col.Children.Add(b);
            }
            Put(Card(null, TopCard(s, r, w)), 0, 0, 2);
            Put(Card(PT("Who stopped first · last 10 seconds"), Parts(r)), 1, 0);
            Put(Card(PT("Last values read"), Values(s)), 1, 1);
            Put(Card(PT("What changed on the PC"), Changes(s, earlier, w)), 2, 0);
            Put(Card(PT("What to try next"), Next(r)), 2, 1);

            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = col };
            sv.SizeChanged += (_, _) => col.MinHeight = sv.ViewportHeight;
            Body.Children.Add(sv);
        }

        /// <summary>Shows a recording: the events are read off the UI thread, then the window opens.</summary>
        public static async System.Threading.Tasks.Task ShowAsync(BlackBox.Session s, Window owner, Action? repeat, Action<string, double>? stage = null)
        {
            var (win, all) = await System.Threading.Tasks.Task.Run(() =>
                (V.ReadWindows(s.Last?.Time ?? s.Info.Started), BlackBox.All().Where(x => V.SameMachine(x.Info)).ToList()));
            var earlier = all.Where(x => x.Path != s.Path && x.Info.Started < s.Info.Started).ToList();
            // what the person answered the last time is kept beside the recording
            var seen = BlackBox.SeenAnswer(s) switch { "froze" => V.Seen.Froze, "restarted" => V.Seen.Restarted, _ => V.Seen.Unknown };
            BlackBox.MarkSeen(s, BlackBox.SeenAnswer(s));
            void Show(V.Seen a)
            {
                BlackBoxWindow? w = null;
                w = new BlackBoxWindow(s, V.Judge(s, win, earlier, a), win, earlier, repeat, a, b => { BlackBox.MarkSeen(s, b == V.Seen.Froze ? "froze" : "restarted"); var old = w!; Show(b); old.Close(); }, stage) { Owner = owner };
                w.Show();
            }
            Show(seen);
        }

        private static string Headline(V.Result r) => r.How switch
        {
            V.How.Stopped => PT("The PC stopped during the test"),
            V.How.Freeze => PT("The PC froze during the test"),
            V.How.Restart => PT("The PC restarted by itself during the test"),
            V.How.BlueScreen => PT("Blue screen during the test"),
            _ => PT("The program closed during the test"),
        };

        internal static string PartName(V.Part p) => p switch
        {
            V.Part.Gpu => PT("Graphics card"), V.Part.Image => PT("Picture"), V.Part.Cpu => PT("Processor"), V.Part.Ram => PT("Memory"), V.Part.Disk => PT("Disk"), V.Part.Window => PT("Window of the program"), _ => "",
        };

        internal static (string Title, string Why) Likely(V.Result r) => r.Suspect switch
        {
            V.Suspect.VideoMemory => (PT("Video memory"), PT("The card's memory gave back wrong values before the stop.")),
            V.Suspect.Memory => (PT("RAM"), r.First == V.Part.Ram ? PT("The memory test stopped answering before the other parts.") : PT("The memory gave back wrong values before the stop.")),
            V.Suspect.Processor => (PT("Processor or its settings"), r.First == V.Part.Cpu ? PT("The processor test stopped answering before the other parts.") : PT("The processor calculated wrong before the stop.")),
            V.Suspect.GraphicsCard => (PT("Graphics card or its driver"), r.First is V.Part.Gpu or V.Part.Image
                ? PT("The graphics card stopped answering first, {0} seconds before the rest.", r.FirstBeforeSeconds.ToString("0.0")) + (r.Step.Length > 0 ? " " + PT("It was busy with: {0}.", PT(r.Step)) : "")
                : PT("The graphics card made mistakes or its driver was restarted by Windows.")),
            V.Suspect.Disk => (PT("Disk or its connection"), PT("The disk stopped answering, became very slow or gave back other data than was written.")),
            V.Suspect.Program => (PT("SMD Win itself"), PT("The window of the program stopped answering, while Windows went on working.")),
            V.Suspect.Heat => (PT("Overheating"), PT("The temperature was at the limit in the last seconds.")),
            V.Suspect.PowerSupply => (PT("Power supply or mains"), PT("Everything stopped at the same moment and the PC started again by itself, or the 12 V line had dropped. A processor or a board can do the same: only another power supply tells for sure.")),
            V.Suspect.HardwareReported => (PT("A hardware fault reported by Windows"), PT("Windows noted hardware errors (WHEA) around the stop: usually processor, memory or a card in a PCIe slot.")),
            _ => (PT("Not clear from one test"), r.How == V.How.ProgramClosed
                ? PT("Windows kept running; only the program ended. This is not a freeze of the PC.")
                : PT("Everything stopped at the same moment, with no sign before. The board, the power supply, the memory or a driver can do this.")),
        };

        private UIElement TopCard(BlackBox.Session s, V.Result r, V.Windows w)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var (title, why) = Likely(r);
            var left = new StackPanel { Margin = new Thickness(0, 0, 24, 0), VerticalAlignment = VerticalAlignment.Center };
            var tag = DialogKit.Text(r.Sure switch { V.Sure.High => PT("Very likely"), V.Sure.Medium => PT("Most likely"), _ => PT("Possible") }, Ui.FontS, semibold: true);
            tag.SetResourceReference(TextBlock.ForegroundProperty, "StatusCheckBrush");
            left.Children.Add(tag);
            var tt = DialogKit.Text(title, 20, semibold: true); tt.Margin = new Thickness(0, 2, 0, 4); left.Children.Add(tt);
            string more = r.SameStage > 1 ? " " + PT("It stopped in the same stage {0} times out of {1}.", r.SameStage, r.Freezes) : "";
            left.Children.Add(DialogKit.Text(why + more + " " + PT("This is an indication, not a proof."), Ui.FontM, secondary: true));
            if (_answer != null && r.How is V.How.Stopped or V.How.Freeze or V.How.Restart)
            {
                var ask = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; var qn = DialogKit.Text(PT("What was seen?"), Ui.FontM, semibold: true); qn.VerticalAlignment = VerticalAlignment.Center; qn.Margin = new Thickness(0, 0, 12, 0); ask.Children.Add(qn);
                foreach (var (t, v) in new[] { (PT("The picture froze"), V.Seen.Froze), (PT("It restarted by itself"), V.Seen.Restarted) }) { var b = Btn(t, _seen == v, () => _answer!(v)); b.Margin = new Thickness(0, 0, 8, 0); ask.Children.Add(b); }
                left.Children.Add(ask);
            }
            g.Children.Add(left);
            _text.AppendLine(tag.Text + ": " + title).AppendLine(why + more).AppendLine();

            void Fact(int c, string big, string small)
            {
                var p = new StackPanel { Margin = new Thickness(c == 1 ? 0 : 28, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                var b = DialogKit.Text(big, 24, semibold: true); b.TextWrapping = TextWrapping.NoWrap;
                if (System.Windows.Application.Current.Resources["NumFont"] is System.Windows.Media.FontFamily nf) b.FontFamily = nf;
                var t = DialogKit.Text(small, Ui.FontS, secondary: true); t.MaxWidth = 230;
                p.Children.Add(b); p.Children.Add(t); Grid.SetColumn(p, c); g.Children.Add(p);
                _text.AppendLine(big + " — " + small);
            }
            Fact(1, r.StoppedAt.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture).Replace('.', ','), PT("time of the stop, after {0}", Span(r.Ran)));
            Fact(2, r.Stage.Length > 0 ? PT(r.Stage) : "—", PT("test stage"));
            Fact(3, w.StopCode ?? (w.HardwareErrors > 0 ? "WHEA" : PT("No message")), w.StopCode != null ? PT("blue screen code") : w.HardwareErrors > 0 ? PT("{0} hardware errors in the log", w.HardwareErrors) : PT("no blue screen, no error in the log"));
            _text.AppendLine();
            return g;
        }

        private static string Span(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : t.TotalMinutes >= 1 ? $"{t.Minutes} min {t.Seconds} s" : $"{t.Seconds} s";

        private UIElement Parts(V.Result r)
        {
            var p = new StackPanel();
            foreach (var (part, before) in r.Parts)
            {
                var g = new Grid { Height = 32 };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
                var n = DialogKit.Text(PartName(part), Ui.FontM); n.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(n);
                bool late = before > 1.5;
                double part10 = Math.Clamp(1 - before / 10, 0.02, 1);
                var track = new Border { Height = 8, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center }; track.SetResourceReference(Border.BackgroundProperty, "GaugeTrackBrush");
                var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part10, GridUnitType.Star) }); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part10, GridUnitType.Star) });
                var bar = new Border { CornerRadius = new CornerRadius(2) }; bar.SetResourceReference(Border.BackgroundProperty, late ? "StatusCheckBrush" : "AccentBrush"); row.Children.Add(bar); track.Child = row;
                Grid.SetColumn(track, 1); g.Children.Add(track);
                string t = before < 0.6 ? PT("up to the end") : PT("{0} s before", before.ToString("0.0"));
                var e = DialogKit.Text(t, Ui.FontM, secondary: !late, semibold: late); e.VerticalAlignment = VerticalAlignment.Center; e.Margin = new Thickness(14, 0, 0, 0);
                Grid.SetColumn(e, 2); g.Children.Add(e);
                p.Children.Add(g);
                _text.AppendLine($"{PartName(part)}: {t}");
            }
            var foot = DialogKit.Text(r.Parts.Count == 0 ? PT("No part was being tested at that moment.") : PT("The bar shows how long each tested part still answered. A stop of less than 0,2 s cannot be told apart."), Ui.FontS, secondary: true);
            foot.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(foot);
            _text.AppendLine();
            return p;
        }

        private UIElement Values(BlackBox.Session s)
        {
            var rows = new List<(string, string, string)>();
            var last = s.Last; var all = s.Samples;
            void Row(string name, Func<BlackBox.Sample, float?> f, string unit, string fmt = "0")
            {
                if (last == null || all.Select(f).LastOrDefault(v => v != null) is not float now) return;
                var vals = all.Select(f).Where(v => v is > 0).Select(v => v!.Value).ToList();
                if (vals.Count == 0) return;
                float lo = vals.Min(), hi = vals.Max();
                rows.Add((name, now.ToString(fmt) + " " + unit, lo.ToString(fmt) == hi.ToString(fmt) ? hi.ToString(fmt) + " " + unit : $"{lo.ToString(fmt)}–{hi.ToString(fmt)} {unit}"));
            }
            Row(PT("Processor"), x => x.CpuTemp, "°C"); Row(PT("Graphics card"), x => x.GpuTemp, "°C"); Row(PT("Graphics card, hottest spot"), x => x.GpuHot, "°C");
            Row(PT("Processor power"), x => x.CpuW, "W"); Row(PT("Graphics card power"), x => x.GpuW, "W");
            Row(PT("12 V line"), x => x.V12, "V", "0.00"); Row(PT("Video memory used"), x => x.VramMB > 0 ? x.VramMB : null, "MB"); Row(PT("Frames per second"), x => x.Fps, "fps");
            if (last != null)
            {
                int err = s.Errors(x => x.ErrCpu) + s.Errors(x => x.ErrGpu) + s.Errors(x => x.ErrRam) + s.Errors(x => x.ErrVram) + s.Errors(x => x.ErrDisk);
                rows.Add((PT("Calculation and memory errors"), err.ToString(), ""));
            }
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition());
            void Line(int i, string a, string b, string c, bool head)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                string[] t = { a, b, c };
                for (int k = 0; k < 3; k++)
                {
                    var x = DialogKit.Text(t[k], head ? Ui.FontS : Ui.FontM, secondary: head || k == 2, semibold: !head && k == 1); x.Margin = new Thickness(0, 4, 8, 4);
                    Grid.SetRow(x, i); Grid.SetColumn(x, k); g.Children.Add(x);
                }
            }
            Line(0, "", PT("At the stop"), PT("During the test"), true);
            int n = 1;
            foreach (var (a, b, c) in rows) { Line(n++, a, b, c, false); _text.AppendLine($"{a}: {b} ({c})"); }
            _text.AppendLine();
            return g;
        }

        private UIElement Changes(BlackBox.Session s, IReadOnlyList<BlackBox.Session> earlier, V.Windows w)
        {
            var p = new StackPanel(); var h = s.Info;
            void L(string name, string value, bool warn = false)
            {
                if (value.Length == 0) return;
                var g = new Grid { Margin = new Thickness(0, 3, 0, 3) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) }); g.ColumnDefinitions.Add(new ColumnDefinition());
                g.Children.Add(DialogKit.Text(name, Ui.FontM, secondary: true));
                var v = DialogKit.Text(value, Ui.FontM, semibold: warn); if (warn) v.SetResourceReference(TextBlock.ForegroundProperty, "StatusCheckBrush");
                Grid.SetColumn(v, 1); g.Children.Add(v); p.Children.Add(g); _text.AppendLine(name + ": " + value);
            }
            string Ago(string iso) => DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? " · " + d.ToString("d", CultureInfo.CurrentCulture) : "";
            bool Recent(string iso) => DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && (h.Started - d).TotalDays is >= 0 and < 21;
            var ok = earlier.FirstOrDefault(x => x.End is "finished" or "stopped" && x.Info.GpuDriver.Length > 0);
            L(PT("Graphics driver"), h.GpuDriver.Length > 0 ? h.GpuDriver + Ago(h.GpuDriverDate) + (ok != null && ok.Info.GpuDriver != h.GpuDriver ? " · " + PT("changed since the last good test") : "") : "", ok != null && ok.Info.GpuDriver != h.GpuDriver);
            L(PT("Last Windows update"), h.LastUpdate.Length > 0 ? h.LastUpdate + Ago(h.LastUpdateDate) : "", Recent(h.LastUpdateDate));
            L(PT("Windows"), h.Windows); L(PT("Processor"), h.Cpu); L(PT("Graphics card"), h.Gpu);
            L(PT("Display driver restart"), w.DisplayDriverReset ? PT("yes, noted by Windows") : PT("no"), w.DisplayDriverReset);
            foreach (string n in w.Notes) L(PT("Noted by Windows"), n, !n.Contains("Kernel-Power"));
            L(PT("Started again"), w.NextStart is DateTime up && s.Last is BlackBox.Sample l && up > l.Time ? PT("{0} after the stop", Span(up - l.Time)) : "");
            if (earlier.Count > 0)
            {
                var t = DialogKit.Text(PT("Earlier tests on this PC"), Ui.FontS, semibold: true); t.Margin = new Thickness(0, 10, 0, 2); p.Children.Add(t);
                foreach (var e in earlier.Take(4))
                    L(e.Info.Started.ToString("d", CultureInfo.CurrentCulture) + " " + e.Info.Started.ToString("HH:mm"), PT(e.Info.Test) + " · " + (e.End != null ? PT("finished normally") : PT("stopped in “{0}”", e.Last?.Stage is { Length: > 0 } st ? PT(st) : "—")), e.End == null);
            }
            _text.AppendLine();
            return p;
        }

        internal static IEnumerable<string> Steps(V.Suspect s) => s switch
        {
            V.Suspect.GraphicsCard => new[] { PT("Remove the graphics driver completely and install an older or newer version"), PT("Repeat with another graphics card, or with the one in the processor"), PT("Clean the card, check its power plug and that it sits well in its slot"), PT("Turn off any overclocking of the card") },
            V.Suspect.VideoMemory => new[] { PT("Run the video memory test alone, twice"), PT("Turn off any overclocking of the card"), PT("Repeat with another graphics card — wrong values in the video memory usually mean a faulty card") },
            V.Suspect.Program => new[] { PT("Repeat the test; if it happens again, report it from Settings › About"), PT("Check that no other program was using the processor or the disk fully") },
            V.Suspect.Memory => new[] { PT("Test the memory modules one at a time"), PT("Turn off XMP / EXPO in the BIOS and repeat"), PT("Try the other memory slot") },
            V.Suspect.Processor => new[] { PT("Turn off overclocking and undervolting in the BIOS"), PT("Update the BIOS"), PT("Check the cooler and the thermal paste") },
            V.Suspect.Disk => new[] { PT("Check the SMART values on the Storage page"), PT("Change the SATA cable or reseat the M.2 drive"), PT("Repeat with Windows started from another disk") },
            V.Suspect.Heat => new[] { PT("Clean the coolers and the filters"), PT("Change the thermal paste and check that the fans turn"), PT("Repeat the test with the case open") },
            V.Suspect.PowerSupply => new[] { PT("Repeat with another power supply"), PT("Check the plugs of the board, the processor and the graphics card"), PT("Repeat with “Power jumps” alone — if it stops there again, the power supply is the main suspect") },
            V.Suspect.HardwareReported => new[] { PT("Look at the WHEA events on the Events page"), PT("Turn off overclocking and XMP / EXPO"), PT("Test the memory modules one at a time") },
            _ => new[] { PT("Repeat the test twice more: the same stage each time points to the part"), PT("Then test one part at a time"), PT("Turn off overclocking and XMP / EXPO before repeating") },
        };

        private UIElement Next(V.Result r)
        {
            var p = new StackPanel(); int i = 1;
            foreach (string t in Steps(r.Suspect))
            {
                var g = new Grid { Margin = new Thickness(0, 5, 0, 5) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) }); g.ColumnDefinitions.Add(new ColumnDefinition());
                g.Children.Add(DialogKit.Text(i++ + ".", Ui.FontM, secondary: true)); var x = DialogKit.Text(t, Ui.FontM); Grid.SetColumn(x, 1); g.Children.Add(x);
                p.Children.Add(g); _text.AppendLine("- " + t);
            }
            var f = DialogKit.Text(PT("One change at a time, then the test again — otherwise it is not known what helped."), Ui.FontS, secondary: true); f.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(f);
            return p;
        }

        private void Save()
        {
            string path = System.IO.Path.Combine(AppPaths.ReportsDirectory, $"SMDWin-test-stop-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            System.IO.Directory.CreateDirectory(AppPaths.ReportsDirectory);
            System.IO.File.WriteAllText(path, _text.ToString(), new UTF8Encoding(true));
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SMDWin.Services.WinTool.Exe("explorer.exe"), $"/select,\"{path}\"") { UseShellExecute = true });
        }
    }
}
