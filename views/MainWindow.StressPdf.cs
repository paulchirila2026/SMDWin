using System;
using System.Collections.Generic;
using System.Linq;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// The stress test PDF report: a light header, the verdict at the top, four figures, processor / graphics card, then the
    /// temperature and load charts over the whole session, with the test period coloured. No dark backgrounds and no program
    /// version.
    /// </summary>
    public partial class MainWindow
    {
        /// <summary>Called on every read: opens / closes the period in which a stress test runs.</summary>
        private void TrackStressSpan(DateTime now)
        {
            bool cpu = _cpuStress.Running, gpu = _gpuStress.IsRunning, rd = _psuStress.IsRunning;
            lock (_stressSpans)
            {
                var open = _stressSpans.Count > 0 && _stressSpans[^1].End == null ? _stressSpans[^1] : null;
                if (cpu || gpu || rd)
                {
                    if (open == null) { open = new StressSpan { Start = now }; _stressSpans.Add(open); }
                    open.Cpu |= cpu; open.Gpu |= gpu; open.RamDisk |= rd;
                    if (_stressSpans.Count > 200) _stressSpans.RemoveAt(0);
                }
                else if (open != null) open.End = now;
            }
        }

        /// <summary>All the graphics cards of the PC: on a laptop with two, the header named only one of them.</summary>
        private string GpuNamesForPdf()
        {
            try
            {
                var names = GpuSuiteBenchmark.Adapters().Select(a => PdfKit.CleanName(a.Name)).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (names.Count > 1) return string.Join(" + ", names.Take(2));
            }
            catch (Exception ex) { AppLogger.Debug($"PDF graphics cards: {ex.Message}"); }
            return PdfKit.CleanName(_summary?.GpuName ?? "");
        }

        private void GenerateStressPdf(string path)
        {
            PdfKit.EnsureFontResolver();
            var doc = new PdfDocument();
            doc.Info.Title = "Stress Test Report";
            doc.Info.Author = string.IsNullOrEmpty(ReportBranding.Workshop) ? "SMD Win" : ReportBranding.Workshop;
            doc.Info.Creator = "SMD Win";

            const double W = 595, H = 842, M = 36;
            var page = doc.AddPage();
            page.Width = XUnitPt.FromPoint(W);
            page.Height = XUnitPt.FromPoint(H);
            var g = XGraphics.FromPdfPage(page);
            g.DrawRectangle(XBrushes.White, 0, 0, W, H);

            // ── the data ──
            List<(DateTime t, float cpuT, float gpuT, float cpuL, float gpuL)> hist;
            lock (_sessHist) hist = new(_sessHist);
            var pk = _stressPeaks.Copy();   // peaks over every test of the session — independent of the on-screen Min/Max
            List<StressSpan> spans;
            lock (_stressSpans) spans = _stressSpans.Select(s => new StressSpan { Start = s.Start, End = s.End ?? DateTime.Now, Cpu = s.Cpu, Gpu = s.Gpu, RamDisk = s.RamDisk }).ToList();

            double stressSec = spans.Sum(s => ((s.End ?? DateTime.Now) - s.Start).TotalSeconds);
            if (stressSec < 1)
            {
                var d = (_stressSessionLastSeen > _stressSessionStart ? _stressSessionLastSeen : DateTime.Now) - _stressSessionStart;
                if (_stressSessionLastSeen > DateTime.MinValue) stressSec = Math.Max(0, d.TotalSeconds);
            }
            bool anyStress = stressSec >= 1;
            string Dur(double sec) => sec < 60 ? $"{sec:F0} s" : sec < 3600 ? $"{(int)(sec / 60)} min {(int)sec % 60:D2} s" : $"{(int)(sec / 3600)} h {(int)(sec / 60) % 60:D2} min";
            var parts = new List<string>();
            if (spans.Any(s => s.Cpu)) parts.Add("CPU");
            if (spans.Any(s => s.Gpu)) parts.Add("GPU");
            if (spans.Any(s => s.RamDisk)) parts.Add("RAM + disk");
            string testKind = parts.Count > 0 ? string.Join(" + ", parts) : "—";

            float cpuWarn = SettingsService.Current.CpuTempAlertThreshold > 0 ? SettingsService.Current.CpuTempAlertThreshold : 90f;
            // a stress test pushes most laptops past 90 °C: the report uses the same limit as the alerts during a test (TjMax − 5)
            if (anyStress && _tempReader != null) cpuWarn = Math.Max(cpuWarn, Math.Clamp((float)_tempReader.EstimatedTjMaxC, 85f, 115f) - 5f);
            var board = _boardLimitSnap != null && _boardLimitSeenUtc.ToLocalTime() >= _stressSessionStart ? _boardLimitSnap : null;
            float gpuWarn = SettingsService.Current.GpuTempAlertThreshold > 0 ? SettingsService.Current.GpuTempAlertThreshold : 90f;
            int errors = CpuStressor.IntegrityErrorCount + GpuStressService.IntegrityErrorCount + PsuStressService.IntegrityErrorCount;
            bool hot = (pk.CpuMax.HasValue && pk.CpuMax.Value >= cpuWarn) || (pk.GpuMax.HasValue && pk.GpuMax.Value >= gpuWarn);
            int thrSec = _stThrottledSec;

            string Temp(float? v) => v.HasValue && v.Value > 0 ? TempUnit.Fmt(v.Value, 0, true) : "—";
            string Ghz(float mhz) => mhz > 0 && mhz < float.MaxValue ? $"{mhz / 1000f:F2}" : "—";

            // ── antet ──
            string model = PdfKit.CleanName(PcModelName.Of(_summary?.Manufacturer, _summary?.Model));
            if (string.IsNullOrWhiteSpace(model)) model = Environment.MachineName;
            string hw = string.Join(" · ", new[] { PdfKit.CleanName(_summary?.Cpu ?? ""), GpuNamesForPdf() }.Where(s => s.Length > 0));
            var right = new List<string> { $"{DateTime.Now:d MMM yyyy · HH:mm}" };
            if (anyStress) right.Add($"Test: {testKind} · {Dur(stressSec)}");
            if (ReportBranding.NameAndPhone.Length > 0) right.Add(ReportBranding.NameAndPhone);
            double y = PdfKit.Header(g, W, M, M - 4, "Stress test report", model, hw, right);

            // ── the verdict ──
            string vTitle, vText, vWord, vKind; XColor vCol, vSoft;
            string limitTxt = TempUnit.Fmt(Math.Min(cpuWarn, gpuWarn), 0, true);
            if (!anyStress)
            {
                (vTitle, vWord, vKind, vCol, vSoft) = ("No stress test in this session", "Not tested", "!", PdfKit.Unknown, PdfKit.UnknownSoft);
                vText = "The charts show the temperatures and load since SMD Win started.";
            }
            else if (errors > 0)
            {
                (vTitle, vWord, vKind, vCol, vSoft) = ("Errors during the test — the system may be unstable", "Problem", "x", PdfKit.Problem, PdfKit.ProblemSoft);
                vText = $"{errors} calculation error(s) found. Repeat the test; if they come back, check cooling, memory and overclock settings.";
            }
            else if (StressStopsForPdf() is { Length: > 0 } stops)
            {
                (vTitle, vWord, vKind, vCol, vSoft) = ("The test was stopped for safety", "Problem", "x", PdfKit.Problem, PdfKit.ProblemSoft);
                vText = stops + " Check the cooling, then test again.";
            }
            else if (spans.Any(s => s.Gpu) && pk.GpuLoadMax > 0 && pk.GpuLoadMax < 90)
            {
                // the GPU test ran but the card stayed far from full load (window behind others, the wrong card, a driver
                // problem): the figures say nothing about the card — "Stable" would be false
                (vTitle, vWord, vKind, vCol, vSoft) = ("The graphics test did not load the card", "Check", "!", PdfKit.Check, PdfKit.CheckSoft);
                vText = $"During the graphics test the card reached only {pk.GpuLoadMax:F0} % load, so these results do not show how it behaves under load. Run the test again with SMD Win in front.";
            }
            else if (board != null)
            {
                (vTitle, vWord, vKind, vCol, vSoft) = ("The processor is limited by the motherboard, not by the temperature", "Problem", "x", PdfKit.Problem, PdfKit.ProblemSoft);
                vText = board.OnlyOnCharger
                    ? $"Under load it stayed at about {board.FreqMHz:F0} MHz while cool, only on the charger. Likely cause: the charger is not recognised, the power jack or the charging circuit."
                    : $"Under load it stayed at about {board.FreqMHz:F0} MHz while cool ({(board.IsPluggedIn ? "on the charger" : "on battery")}). Likely cause: the charger, the power jack, the charging circuit or the battery.";
            }
            else if (hot)
            {
                (vTitle, vWord, vKind, vCol, vSoft) = ("Temperatures reached the warning limit", "Check", "!", PdfKit.Check, PdfKit.CheckSoft);
                vText = $"No calculation errors, but the warning limit ({limitTxt}) was reached. Cleaning the cooler or new thermal paste can help.";
            }
            else if (thrSec > 0)
            {
                (vTitle, vWord, vKind, vCol, vSoft) = ("Stable — the processor slowed down for a while", "Check", "!", PdfKit.Check, PdfKit.CheckSoft);
                vText = $"No calculation errors. Throttling for {Dur(thrSec)} — usually the power limit of the computer.";
            }
            else if (stressSec < 180)
            {
                // 6 seconds of load said "Stable" — too short: the temperature and the power limits settle after a few minutes
                (vTitle, vWord, vKind, vCol, vSoft) = ("The test was too short to judge stability", "Check", "!", PdfKit.Check, PdfKit.CheckSoft);
                vText = $"It ran {Dur(stressSec)}, without errors. For a verdict run it at least 3 minutes (10 minutes or more for cooling).";
            }
            else
            {
                (vTitle, vWord, vKind, vCol, vSoft) = ("Stable — no errors during the test", "OK", "ok", PdfKit.Good, PdfKit.GoodSoft);
                vText = $"Temperatures stayed below the warning limit ({limitTxt}). No throttling. Calculation checks: 0 errors.";
            }
            // the explanation under the verdict is written in full: wrapped over up to two lines
            var fVt = PdfKit.F(8.5);
            var vLines = new List<string>();
            {
                string cur = "";
                double maxW = W - 2 * M - 48 - g.MeasureString(vWord, PdfKit.F(8.5, true)).Width - 34;
                foreach (var word in vText.Split(' '))
                {
                    string next = cur.Length == 0 ? word : cur + " " + word;
                    if (cur.Length > 0 && g.MeasureString(next, fVt).Width > maxW) { vLines.Add(cur); cur = word; }
                    else cur = next;
                }
                if (cur.Length > 0) vLines.Add(cur);
                if (vLines.Count > 2) { vLines[1] = string.Join(" ", vLines.Skip(1)); vLines.RemoveRange(2, vLines.Count - 2); }
            }
            double vH = vLines.Count > 1 ? 60 : 48;
            PdfKit.Card(g, M, y, W - 2 * M, vH);
            PdfKit.CheckBadge(g, M + 25, y + vH / 2, 13, vCol, vSoft, vKind);
            var fVw = PdfKit.F(8.5, true);
            double vwW = g.MeasureString(vWord, fVw).Width;
            double textW = W - 2 * M - 48 - vwW - 34;
            double ty0 = vLines.Count > 1 ? y + 21 : y + 20;
            g.DrawString(PdfKit.Fit(g, vTitle, PdfKit.F(11.5, true), textW), PdfKit.F(11.5, true), PdfKit.B(PdfKit.Ink), M + 46, ty0);
            for (int li = 0; li < vLines.Count; li++)
                g.DrawString(PdfKit.Fit(g, vLines[li], fVt, textW), fVt, PdfKit.B(PdfKit.Ink2), M + 46, ty0 + 14 + li * 11);
            PdfKit.Dot(g, W - M - 14 - vwW - 8, y + vH / 2 - 0.5, 3.2, vCol);
            g.DrawString(vWord, fVw, PdfKit.B(vCol), W - M - 14 - vwW, y + vH / 2 + 3);
            y += vH + 10;

            // ── four figures ──
            double kGap = 8, kW = (W - 2 * M - 3 * kGap) / 4, kH = 58;
            void Kpi(int i, string label, string value, string unit, string? sub, double? bar, XColor barCol)
            {
                double x = M + i * (kW + kGap);
                PdfKit.Card(g, x, y, kW, kH);
                g.DrawString(label, PdfKit.F(7.5), PdfKit.B(PdfKit.Ink3), x + 11, y + 15);
                var fN = PdfKit.Num(20);
                g.DrawString(value, fN, PdfKit.B(PdfKit.Ink), x + 11, y + 38);
                if (value != "—" && unit.Length > 0)
                    g.DrawString(unit, PdfKit.F(10), PdfKit.B(PdfKit.Ink3), x + 13 + g.MeasureString(value, fN).Width, y + 38);
                if (bar.HasValue)
                {
                    g.DrawRoundedRectangle(PdfKit.B(PdfKit.Grid), x + 11, y + 46, kW - 22, 3.5, 2, 2);
                    double bw = Math.Clamp(bar.Value, 0, 1) * (kW - 22);
                    if (bw > 1) g.DrawRoundedRectangle(PdfKit.B(barCol), x + 11, y + 46, bw, 3.5, 2, 2);
                }
                else if (!string.IsNullOrEmpty(sub)) g.DrawString(sub, PdfKit.F(7.5), PdfKit.B(PdfKit.Ink3), x + 11, y + 50);
            }
            string tU = TempUnit.Symbol;
            string TNum(float? v) => v.HasValue && v.Value > 0 ? $"{TempUnit.Convert(v.Value):F0}" : "—";
            Kpi(0, "CPU max temperature", TNum(pk.CpuMax), tU, "over all tests of the session", pk.CpuMax.HasValue ? pk.CpuMax.Value / 100.0 : null, pk.CpuMax >= cpuWarn ? PdfKit.Problem : PdfKit.Accent);
            bool gpuIsCpu = _lastTempSnap?.GpuTempIsCpu == true;
            if (gpuIsCpu)   // an integrated GPU with no sensor of its own: its "temperature" is the processor's — not shown as a GPU reading
                Kpi(1, "GPU max temperature", "≈ CPU", "", "integrated, no own sensor", null, PdfKit.Orange);
            else
                Kpi(1, "GPU max temperature", TNum(pk.GpuMax), tU, "over all tests of the session", pk.GpuMax.HasValue ? pk.GpuMax.Value / 100.0 : null, pk.GpuMax >= gpuWarn ? PdfKit.Problem : PdfKit.Orange);
            Kpi(2, "CPU power (peak)", pk.CpuPowerMax > 0 ? $"{pk.CpuPowerMax:F1}" : "—", "W", "package power", null, PdfKit.Accent);
            if (IsLaptopChassisPublic())
            {
                // a laptop: what the battery measured during the test (on battery); on the charger nothing is measured, so the
                // estimate is not shown — the test length is
                var batPts = _batDrawHist.Where(bp => bp.T >= _stressSessionStart && bp.W > 0.5).ToList();
                if (batPts.Count >= 2)
                    Kpi(3, "System power (battery)", $"{batPts.Max(bp => bp.W):F0}", "W", "measured by the battery", null, PdfKit.Accent);
                else
                    Kpi(3, "Test length", anyStress ? Dur(stressSec) : "—", "", "laptop power is measured only on battery", null, PdfKit.Accent);
            }
            else
                Kpi(3, "System power (est.)", _sysPowerPeak.HasValue ? $"{_sysPowerPeak.Value:F0}" : "—", "W", "CPU + GPU + ~45 W", null, PdfKit.Accent);
            y += kH + 10;

            // ── processor / graphics card ──
            double cGap = 10, cW = (W - 2 * M - cGap) / 2;
            float cpuFreqAvg = pk.CpuFreqCnt > 0 ? (float)(pk.CpuFreqSum / pk.CpuFreqCnt) : 0f;
            string cpuBase = CpuPackage.BaseTurboText(_summary?.Cpu, _summary?.CpuMaxMHz);
            var cpuRows = new List<(string, string)>
            {
                ("Temperature", pk.CpuMin.HasValue && pk.CpuMax.HasValue ? $"{TNum(pk.CpuMin)} – {Temp(pk.CpuMax)}" : Temp(pk.CpuMax)),
                ("Load (peak)", pk.CpuLoadMax > 0 ? $"{pk.CpuLoadMax:F0} %" : "—"),
                // 21.12: why the peak is not 100 %: the test keeps a thread free so the readings stay live; Task Manager also
                // counts turbo clock in its figure, so it shows more than this busy-time percentage
                ("Test threads", CpuStressor.LastWorkers > 0
                    ? $"{CpuStressor.LastWorkers} of {Environment.ProcessorCount} · load as Task Manager shows it"
                    : "—"),
                ("Clock min · avg · max", pk.CpuFreqMax > 0 ? $"{Ghz(pk.CpuFreqMin)} · {Ghz(cpuFreqAvg)} · {Ghz(pk.CpuFreqMax)} GHz" : "—"),
                ("Base · turbo clock", cpuBase),
                ("Power (peak)", pk.CpuPowerMax > 0 ? $"{pk.CpuPowerMax:F1} W" : "not reported"),
            };
            // the processor's power limit (short boost, then a lower power held): normal, set by the manufacturer — said plainly,
            // so a client does not read the drop as overheating
            if (pk.PowerLimitStep() is { } pl)
                cpuRows.Add(("Power held", $"{pl.Held:F0} W after the {pl.Boost:F0} W boost · power limit, normal"));
            else cpuRows.Add(("Power held", "—"));
            var gpuRows = new List<(string, string)>
            {
                ("Temperature", _lastTempSnap?.GpuTempIsCpu == true ? "≈ CPU (integrated, no own sensor)" : pk.GpuMin.HasValue && pk.GpuMax.HasValue ? $"{TNum(pk.GpuMin)} – {Temp(pk.GpuMax)}" : Temp(pk.GpuMax)),
                ("Load (peak)", pk.GpuLoadMax > 0 ? $"{pk.GpuLoadMax:F0} %" : "not reported by the driver"),
                ("Clock (max)", pk.GpuFreqMax > 0 ? (pk.GpuFreqMax >= 1000 ? $"{pk.GpuFreqMax / 1000f:F2} GHz" : $"{pk.GpuFreqMax:F0} MHz") : "not reported by the driver"),
                ("Video memory (peak)", pk.GpuVramMax.HasValue ? $"{pk.GpuVramMax:F0} MB" : "not reported by the driver"),
                ("Power (peak)", pk.GpuPowerMax > 0 ? $"{pk.GpuPowerMax:F1} W" : "not reported"),
            };
            double tH = 28 + cpuRows.Count * 17 + 4;
            void Table(double x, string title, XColor mark, List<(string, string)> rows)
            {
                PdfKit.Card(g, x, y, cW, tH);
                g.DrawRoundedRectangle(PdfKit.B(mark), x + 12, y + 11, 7, 7, 2, 2);
                g.DrawString(title, PdfKit.F(10, true), PdfKit.B(PdfKit.Ink), x + 25, y + 19);
                double ry = y + 28;
                var fl = PdfKit.F(8.5); var fv = PdfKit.F(8.5, true);
                for (int i = 0; i < rows.Count; i++)
                {
                    var (l, v) = rows[i];
                    if (i > 0) g.DrawLine(new XPen(PdfKit.Grid, 0.6), x + 12, ry, x + cW - 12, ry);
                    g.DrawString(l, fl, PdfKit.B(PdfKit.Ink2), x + 12, ry + 11.5);
                    bool muted = v is "—" or "not reported" or "not reported by the driver";
                    var vf = muted ? fl : fv;
                    double vw = g.MeasureString(v, vf).Width;
                    g.DrawString(v, vf, PdfKit.B(muted ? PdfKit.Ink3 : PdfKit.Ink), x + cW - 12 - vw, ry + 11.5);
                    ry += 17;
                }
            }
            Table(M, "Processor", PdfKit.Accent, cpuRows);
            Table(M + cW + cGap, "Graphics", PdfKit.Orange, gpuRows);
            y += tH + 10;

            // ── benchmark (only if it ran) ──
            bool benchRan = TxtBenchTotalScore != null &&
                Dispatcher.Invoke(() => !string.IsNullOrEmpty(TxtBenchTotalScore?.Text) && TxtBenchTotalScore.Text != "—");
            if (benchRan)
            {
                string total = Dispatcher.Invoke(() => TxtBenchTotalScore?.Text ?? "—");
                string grade = Dispatcher.Invoke(() => TxtBenchGrade?.Text ?? "");
                string cpuS = Dispatcher.Invoke(() => TxtBenchCpuScore?.Text ?? "—");
                string ramS = Dispatcher.Invoke(() => TxtBenchRamScore?.Text ?? "—");
                string ssdS = Dispatcher.Invoke(() => TxtBenchSsdScore?.Text ?? "—");
                const double bH = 30;
                PdfKit.Card(g, M, y, W - 2 * M, bH);
                g.DrawString("Benchmark", PdfKit.F(10, true), PdfKit.B(PdfKit.Ink), M + 12, y + 19);
                string line = $"Total {total} / 80 {grade}   ·   CPU {cpuS}   ·   RAM {ramS}   ·   SSD {ssdS}";
                g.DrawString(PdfKit.Fit(g, line, PdfKit.F(8.5), W - 2 * M - 100), PdfKit.F(8.5), PdfKit.B(PdfKit.Ink2), M + 86, y + 19);
                y += bH + 10;
            }

            // ── charts ──
            double bottom = H - 40;
            if (hist.Count >= 4)
            {
                double chH = (bottom - y - 10) / 2;
                DateTime t0 = hist[0].t, t1 = hist[^1].t;
                double span = Math.Max(1, (t1 - t0).TotalSeconds);
                float tMax = Math.Max(100f, Math.Max(cpuWarn, gpuWarn) + 10f);
                StressChart(g, M, y, W - 2 * M, chH, "Temperature", hist, spans, t0, span,
                    h => h.cpuT, h => h.gpuT, 20f, tMax, Math.Min(cpuWarn, gpuWarn), TempUnit.Symbol, true, pk.CpuMax, pk.GpuMax);
                StressChart(g, M, y + chH + 10, W - 2 * M, chH, "Load", hist, spans, t0, span,
                    h => h.cpuL, h => h.gpuL, 0f, 100f, null, "%", false);
            }
            else
            {
                PdfKit.Card(g, M, y, W - 2 * M, 40);
                g.DrawString("Not enough readings yet for the charts (one every 5 s).", PdfKit.F(9), PdfKit.B(PdfKit.Ink3), M + 12, y + 24);
            }

            string footL = ReportBranding.Workshop.Length > 0 ? $"{ReportBranding.Workshop} · made with SMD Win" : "Generated by SMD Win";
            PdfKit.Footer(g, W, H, M, $"{footL}  ·  one reading every 5 s  ·  dashed line = warning limit  ·  shaded = stress test running", "Page 1 / 1");
            doc.Save(path);
        }

        private static void StressChart(XGraphics g, double x, double y, double w, double h, string title,
            List<(DateTime t, float cpuT, float gpuT, float cpuL, float gpuL)> hist, List<StressSpan> spans, DateTime t0, double spanSec,
            Func<(DateTime t, float cpuT, float gpuT, float cpuL, float gpuL), float> cpuSel,
            Func<(DateTime t, float cpuT, float gpuT, float cpuL, float gpuL), float> gpuSel,
            float yMin, float yMax, float? warnAt, string unit, bool isTemp, float? cpuPeakCard = null, float? gpuPeakCard = null)
        {
            PdfKit.Card(g, x, y, w, h);
            g.DrawString(title, PdfKit.F(10, true), PdfKit.B(PdfKit.Ink), x + 12, y + 19);

            // legenda
            var fL = PdfKit.F(7.5);
            double lx = x + w - 12;
            void Leg(string text, XColor c, bool band)
            {
                double tw = g.MeasureString(text, fL).Width;
                lx -= tw;
                g.DrawString(text, fL, PdfKit.B(PdfKit.Ink2), lx, y + 18);
                lx -= 15;
                if (band) g.DrawRectangle(PdfKit.B(PdfKit.StressBand), lx, y + 11.5, 11, 8);
                else g.DrawRoundedRectangle(PdfKit.B(c), lx, y + 14.5, 11, 2.2, 1, 1);
                lx -= 10;
            }
            if (spans.Count > 0) Leg("stress test", PdfKit.StressBand, true);
            Leg("GPU", PdfKit.Orange, false);
            Leg("CPU", PdfKit.Accent, false);

            double pL = 34, pR = 12, pT = 30, pB = 20;
            double ax = x + pL, ay = y + pT, aw = w - pL - pR, ah = h - pT - pB;
            double X(DateTime t) => ax + aw * Math.Clamp((t - t0).TotalSeconds / spanSec, 0, 1);
            double Y(float v) => ay + ah * (1 - Math.Clamp((v - yMin) / (yMax - yMin), 0, 1));

            // the test period
            foreach (var s in spans)
            {
                double sx0 = X(s.Start), sx1 = Math.Max(X(s.End ?? DateTime.Now), sx0 + 2.5);
                if (sx1 <= ax || sx0 >= ax + aw) continue;
                g.DrawRectangle(PdfKit.B(PdfKit.StressBand), sx0, ay, sx1 - sx0, ah);
                // each test is named on its band and starts with a thin line — two tests one after the other are not one test
                g.DrawLine(new XPen(PdfKit.Ink3, 0.6) { DashStyle = XDashStyle.Dot }, sx0, ay, sx0, ay + ah);
                string kind = string.Join(" + ", new[] { s.Cpu ? "CPU" : null, s.Gpu ? "GPU" : null, s.RamDisk ? "RAM/disk" : null }.Where(k => k != null));
                if (kind.Length > 0 && sx1 - sx0 > 22) g.DrawString(kind, PdfKit.F(6.5, true), PdfKit.B(PdfKit.Ink3), sx0 + 3, ay + 8);
            }

            var fA = PdfKit.F(7);
            float[] ticks = isTemp ? new[] { 20f, 40f, 60f, 80f, 100f } : new[] { 0f, 25f, 50f, 75f, 100f };
            foreach (float tv in ticks)
            {
                if (tv < yMin || tv > yMax) continue;
                double gy = Y(tv);
                g.DrawLine(new XPen(PdfKit.Grid, 0.6), ax, gy, ax + aw, gy);
                string lbl = isTemp ? $"{TempUnit.Convert(tv):F0}°" : $"{tv:F0}%";
                g.DrawString(lbl, fA, PdfKit.B(PdfKit.Ink3), x + 10, gy + 2.5);
            }
            if (warnAt.HasValue && warnAt > yMin && warnAt < yMax)
            {
                double wy = Y(warnAt.Value);
                g.DrawLine(new XPen(PdfKit.Problem, 0.8) { DashStyle = XDashStyle.Dash }, ax, wy, ax + aw, wy);
                string wl = $"limit {TempUnit.Fmt(warnAt.Value, 0, true)}";
                g.DrawString(wl, fA, PdfKit.B(PdfKit.Problem), ax + 4, wy - 3);
            }

            // the lines: smooth, broken where reads are missing
            void Series(Func<(DateTime t, float cpuT, float gpuT, float cpuL, float gpuL), float> sel, XColor c, float? cardPeak)
            {
                var pen = new XPen(c, 1.5) { LineCap = XLineCap.Round, LineJoin = XLineJoin.Round };
                var run = new List<XPoint>();
                var clipState = g.Save();
                g.IntersectClip(new XRect(ax, ay - 1, aw, ah + 2));
                DateTime prev = DateTime.MinValue;
                float peak = float.MinValue; XPoint peakPt = default;
                foreach (var hp in hist)
                {
                    float v = sel(hp);
                    bool gap = prev != DateTime.MinValue && (hp.t - prev).TotalSeconds > 30;
                    if (float.IsNaN(v) || (v <= 0 && isTemp) || gap) { PdfKit.SmoothLine(g, pen, run); run.Clear(); }
                    prev = hp.t;
                    if (float.IsNaN(v) || (v <= 0 && isTemp)) continue;
                    var pt = new XPoint(X(hp.t), Y(v));
                    run.Add(pt);
                    if (v > peak) { peak = v; peakPt = pt; }
                }
                PdfKit.SmoothLine(g, pen, run);
                g.Restore(clipState);   // the curve never leaves the plot area (no overshoot under the axis)
                if (peak > float.MinValue)
                {
                    // the same figure as the card at the top (the card keeps the highest reading, the chart only the sampled ones)
                    if (isTemp && cardPeak.HasValue && cardPeak.Value > peak) peak = cardPeak.Value;
                    g.DrawEllipse(new XPen(XColors.White, 1.2), PdfKit.B(c), peakPt.X - 2.6, peakPt.Y - 2.6, 5.2, 5.2);
                    string pl = isTemp ? $"{TempUnit.Convert(peak):F0}°" : $"{peak:F0}%";
                    var fp = PdfKit.F(7, true);
                    double pw = g.MeasureString(pl, fp).Width;
                    double px = Math.Clamp(peakPt.X - pw / 2, ax + 4, ax + aw - pw);
                    double py = peakPt.Y - 5 < ay + 6 ? peakPt.Y + 11 : peakPt.Y - 5;
                    g.DrawString(pl, fp, PdfKit.B(PdfKit.Ink), px, py);
                }
            }
            Series(gpuSel, PdfKit.Orange, gpuPeakCard);
            Series(cpuSel, PdfKit.Accent, cpuPeakCard);

            // ora: inceput, mijloc, sfarsit
            var fT = PdfKit.F(7);
            string fmt = spanSec < 600 ? "HH:mm:ss" : "HH:mm";
            var times = new[] { t0, t0.AddSeconds(spanSec / 2), t0.AddSeconds(spanSec) };
            for (int i = 0; i < 3; i++)
            {
                string s = times[i].ToString(fmt);
                double sw = g.MeasureString(s, fT).Width;
                double sx = i == 0 ? ax : i == 1 ? ax + aw / 2 - sw / 2 : ax + aw - sw;
                g.DrawString(s, fT, PdfKit.B(PdfKit.Ink3), sx, ay + ah + 12);
            }
        }
    }
}
