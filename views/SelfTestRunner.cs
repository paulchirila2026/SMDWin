using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// The full self-test (the 7 steps + summary + saving the report), used both from the Developer window and from the
    /// quick start on the Dashboard (5 clicks on LIVE). The report is the text sent through <c>progress</c>.
    /// </summary>
    internal static class SelfTestRunner
    {
        internal sealed class Result
        {
            public string Report = "";
            public string SavedPath = "";
            /// <summary>The user stopped the run: what ran is in the report, the rest is marked as not run.</summary>
            public bool Cancelled;
            /// <summary>With summaryLater: writes the summary over everything (the steps here + the stages the caller ran after
            /// them: their lines go in first) and saves the report. Without summaryLater it has already run.</summary>
            public Func<System.Collections.Generic.IEnumerable<string>, bool, Task<Result>> FinishAsync = (_, _) => Task.FromResult(new Result());
        }

        /// <param name="summaryLater">20.12 (report): the summary was saved after the 7 steps, before the data checks and the
        /// screenshots (the first 1.5 of ~10 minutes) — with true the caller runs its stages and then calls FinishAsync.</param>
        internal static async Task<Result> RunAllAsync(MainWindow? mainWin, Action<string> progress, CancellationToken ct, bool summaryLater = false)
        {
            var lines = new StringBuilder();
            object gate = new();
            void P(string line)
            {
                lock (gate) lines.AppendLine(line);
                progress(line);
            }
            string Text() { lock (gate) return lines.ToString(); }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            P("═══════════════════════════════════════════════════════════");
            P($"  SMDWin — AUTOMATED SELF-TEST   ·   {SMDWin.Services.AppVersionInfo.Long}");
            P($"  Started: {DateTime.Now:dd-MM-yyyy HH:mm:ss}   Machine: {Environment.MachineName}");
            P("═══════════════════════════════════════════════════════════");

            bool cancelled = false;
            SelfTestService.SelfTestResult? backend = null;
            try
            {
            if (mainWin != null)
            {
                P("");
                P("── 1/7  PAGE SWEEP ───────────────────────────────────────");
                await mainWin.RunSelfTestPageSweepAsync(P, ct);

                P("");
                P("── 2/7  CPU STRESS (load + UI responsiveness) ────────────");
                await mainWin.RunSelfTestCpuStressAsync(P, 10, ct);

                P("");
                P("── 3/7  GPU STRESS ───────────────────────────────────────");
                await mainWin.RunSelfTestGpuStressAsync(P, 10, ct);

                P("");
                P("── 4/7  INTERNAL TIMERS (heartbeat) ──────────────────────");
                await mainWin.RunSelfTestTimerHeartbeatAsync(P, ct);

                P("");
                P("── 5/7  LHM vs. APP SENSORS ───────────────────────────────");
                await mainWin.RunSelfTestLhmVsAppAsync(P, ct);

                P("");
                P("── 6/7  DASHBOARD CHART CONTINUITY ────────────────────────");
                await mainWin.RunSelfTestDashboardContinuityAsync(P, ct);

                P("");
                P("── 7/7  BACKEND CHECKS (drivers/sensors/app/settings/i18n/icons) ───");
            }
            else
            {
                P("⚠ Main window not found — skipping page sweep, CPU/GPU stress and timer heartbeat.");
            }

            backend = await SelfTestService.RunAsync(P, ct: ct);
            }
            catch (OperationCanceledException) when (summaryLater)
            {
                cancelled = true;
                P("");
                P("⏹ Stopped by the user — the steps after this point did not run.");
            }

            var result = new Result { Report = Text(), Cancelled = cancelled };
            result.FinishAsync = async (extra, stopped) =>
            {
                foreach (var l in extra) P(l);
                return await SummarizeAsync(stopped || cancelled);
            };
            if (summaryLater) return result;
            return await SummarizeAsync(false);

            async Task<Result> SummarizeAsync(bool stopped)
            {
            sw.Stop();
            var counts = SelfTestSignalCounter.Count(Text());
            int totalWarn = counts.WarnCount, totalFail = counts.FailCount;

            var previousReadiness = AppReadinessHistoryService.GetPreviousEntry();
            var readiness = AppReadinessScoreCalculator.Calculate(
                totalWarn, totalFail, backend?.HwDbKnownCount ?? 0, backend?.HwDbTotalCount ?? 0);
            // a stopped run is not a score of the app: it is not kept in the history (the next trend compares full runs)
            if (!stopped) AppReadinessHistoryService.SaveResult(readiness, totalWarn, totalFail);

            P("");
            P("── SUMMARY ────────────────────────────────────────────────");
            P($"  Warnings: {totalWarn}   Errors: {totalFail}   (the app only)");
            // 21.12: four separate measures — the app, its interface, this computer, the hardware database
            int sysFindings = Text().Split('\n').Count(l => l.TrimStart().StartsWith("◆", StringComparison.Ordinal));
            P($"  This computer: {sysFindings} finding(s) about the PC itself (◆ — not counted against the app)");
            P($"  Hardware database: {(backend?.HwDbTotalCount > 0 ? $"{backend.HwDbKnownCount}/{backend.HwDbTotalCount} components recognised" : "not checked")}");
            string trendTxt = previousReadiness != null
                ? $" ({previousReadiness.Score} → {readiness.Score})"
                : " (first recorded run on this machine)";
            string hwCoverageTxt = readiness.HwCoveragePercent.HasValue
                ? $" · hardware database knows {readiness.HwCoveragePercent.Value:F0}% of this PC's parts (not part of the score)"
                : "";
            if (stopped) P("  Stopped by the user — partial run, no readiness score (not saved in the history)");
            else P($"  App readiness score: {readiness.Score}/100 — {readiness.Rating}{trendTxt}{hwCoverageTxt}");
            P($"  Total duration: {sw.Elapsed:mm\\:ss}");
            P("═══════════════════════════════════════════════════════════");

            string full = Text();
            string saved = await SelfTestService.SaveReportAsync(full, P);
            return new Result { Report = full, SavedPath = saved, Cancelled = stopped };
            }
        }
    }
}
