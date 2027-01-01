using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SMDWin.Models;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// Quick start of the self-test: 5 clicks on LIVE (Dashboard) within 3 seconds. No Developer menu needed: progress
    /// appears in a toast, and at the end a single zip file (report + app log + settings + screenshots of every page on
    /// Light and Dark) is saved next to SMDWin.exe —
    /// the name contains the computer name, so results from several PCs do not get mixed up.
    /// </summary>
    public partial class MainWindow
    {
        private int _liveClicks;
        private DateTime _liveFirstClickUtc;
        private bool _quickSelfTestRunning;
        /// <summary>Stops only the self-test (the Stop button on its progress card).</summary>
        private CancellationTokenSource? _quickSelfTestCts;

        private static string QT(string key, string en) => LanguageService.S("Diag", key, en);

        internal void LiveBadge_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var now = DateTime.UtcNow;
            if ((now - _liveFirstClickUtc).TotalSeconds > 3) { _liveFirstClickUtc = now; _liveClicks = 0; }
            if (++_liveClicks < 5) return;
            _liveClicks = 0;

            if (_quickSelfTestRunning)
            {
                ShowToastInfo(QT("QuickSelfTestBusy", "The self-test is already running."));
                return;
            }
            // short = the tests + the screenshots of every page; long = also every tool started for ~10 s and captured while it
            // runs (the last option is the primary button, so Short stays the default)
            int choice = AppDialog.Choose(
                QT("QuickSelfTestModeAsk", "Which self-test?\n\nShort: the tests and a screenshot of every page (a few minutes).\n\nLong: also starts every tool for about 10 seconds — speed test, ping, LAN, surface scan, RAM test, CPU + GPU stress — captures it while it runs, then runs the Benchmark page (about 5 minutes more; the speed test uses internet data). The storage benchmark writes a temporary file and deletes it. No setting changes."),
                QT("QuickSelfTestModeTitle", "Self-test"), LanguageService.S("Common", "Cancel", "Cancel"),
                QT("QuickSelfTestModeLong", "Long"), QT("QuickSelfTestModeShort", "Short"));
            if (choice < 0) return;
            _ = RunQuickSelfTestAsync(longMode: choice == 0); // fire-and-forget: errors are caught and logged inside
        }

        private async Task RunQuickSelfTestAsync(bool longMode = false)
        {
            _quickSelfTestRunning = true;
            string stage = "start"; var awake = KeepAwake.Begin("self-test"); var watch = new RunWatch(() => stage);
            var beat = new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(500), System.Windows.Threading.DispatcherPriority.Input, (_, _) => watch.Beat(), Dispatcher);
            UiStallLogger.SelfTestActive = true;
            AppLogger.Info("Quick self-test started from the Dashboard (LIVE ×5), {0}", longMode ? "long" : "short");
            // the progress card (a separate small window: it never shows in the screenshots); the tests take about the first 45 %,
            // the screenshots the rest
            SelfTestProgressWindow? card = null;
            var cts = new CancellationTokenSource();
            _quickSelfTestCts = cts;
            var ct = cts.Token;
            try
            {
                card = new SelfTestProgressWindow();
                card.StopRequested += () => { AppLogger.Info("Quick self-test: stopped by the user"); try { cts.Cancel(); } catch (ObjectDisposedException) { } };
                card.Show();
            }
            catch (Exception ex) { AppLogger.Debug($"Self-test progress card: {ex.Message}"); card = null; }
            void Report(double f, string? step) { if (step != null) stage = step; Dispatcher.InvokeAsync(() => { try { card?.Report(f, step); } catch (Exception ex) { AppLogger.Debug(ex.Message); } }); }
            Report(0.01, QT("SelfTestStepTests", "Tests"));
            var uiData = new SelfTestUiData { SwallowedAtStart = AppLogger.SwallowedCounts() };

            void OnProgress(string line)
            {
                // the title of each step ("── 2/7  CPU STRESS …") moves the bar
                string t = line.TrimStart();
                if (!t.StartsWith("── ") || t.Length < 8 || !char.IsDigit(t[3])) return;
                string[] parts = t[3..].Split("  ", 2, StringSplitOptions.None);
                string[] nm = parts[0].Trim().Split('/');
                if (nm.Length == 2 && int.TryParse(nm[0], out int n) && int.TryParse(nm[1], out int of) && of > 0)
                {
                    string name = parts.Length > 1 ? parts[1].Trim().TrimEnd('─', ' ') : "";
                    Report(0.38 * (n - 1) / of, $"{QT("SelfTestStepTests", "Tests")} {n}/{of} · {DisplayFormat.SentenceCase(name.ToLowerInvariant())}");
                }
            }

            try
            {
                // 20.12 (report): the summary was written after the first stage (1.5 of ~10 minutes); now it is written at the
                // end, over every stage, and a stop keeps what ran
                var run = await SelfTestRunner.RunAllAsync(this, OnProgress, ct, summaryLater: true);
                bool stopped = run.Cancelled;

                // the data checks: the same value from two sources, the sensors watched for 20 s
                string dataLabel = QT("SelfTestStepData", "Checking the readings");
                Report(0.38, dataLabel);
                if (!stopped)
                {
                    try { await RunDataChecksAsync(uiData.DataChecks, f => Report(0.38 + 0.07 * f, dataLabel), ct); }
                    catch (OperationCanceledException) { stopped = true; }
                    catch (Exception ex) { AppLogger.Warning(ex, "Quick self-test data checks"); }
                }
                Report(0.45, QT("QuickSelfTestShots", "screenshots"));

                // the screenshots (every page, Light and Dark, the tabs, the network tools and the windows), into the same zip
                string shotsDir = AppPaths.Data(Path.Combine("SelfTest-Results", $"screenshots_{DateTime.Now:yyyyMMdd_HHmmss}"));
                var shots = new System.Collections.Generic.List<string>();
                if (!stopped)
                {
                    try
                    {
                        string shotsLabel = QT("QuickSelfTestShots", "screenshots");
                        shots = await CaptureSelfTestScreenshotsAsync(shotsDir,
                            (step, f) => Report(0.45 + 0.52 * f, $"{DisplayFormat.SentenceCase(shotsLabel)} · {step}"), ct, uiData, longMode);
                        if (uiData.Cancelled) stopped = true;
                    }
                    catch (OperationCanceledException) { stopped = true; }
                    catch (Exception ex) { AppLogger.Warning(ex, "Quick self-test screenshots"); }
                }

                // the summary over everything that ran, then the report is saved (the zip below takes it)
                try { run = await run.FinishAsync(FinalStageLines(uiData, shots.Count, stopped, watch.Gaps), stopped); }
                catch (Exception ex) { AppLogger.Warning(ex, "Quick self-test summary"); }

                Report(0.98, QT("SelfTestStepZip", "Saving the file"));
                // the raw data of every disk (what smartctl says next to what SMDWin decided) and the personal data hidden
                var disks = (_allDisks ?? new System.Collections.Generic.List<DiskHealthEntry>()).ToList();
                var extras = new System.Collections.Generic.List<(string Entry, string Text)>();
                try { extras = await SelfTestArchive.StorageAsync(disks).WaitAsync(TimeSpan.FromSeconds(90)); }
                catch (Exception ex) { AppLogger.Warning(ex, "Quick self-test storage data"); }
                try { extras.Add(("results.json", SelfTestArchive.ResultsJson(run.Report, stopped))); }
                catch (Exception ex) { AppLogger.Warning(ex, "Quick self-test results.json"); }
                // 21.12: SMDWin's own crashes and hangs (Application log 1000 / 1002 / 1026 for SMDWin.exe, last 30 days)
                try { extras.Add(("app/smdwin-crashes.txt", await Task.Run(SelfTestArchive.OwnCrashesText))); }
                catch (Exception ex) { AppLogger.Warning(ex, "Quick self-test own crashes"); }
                var redactor = new SelfTestArchive.Redactor(disks.Select(d => d.SerialNumber));
                string zip = await Task.Run(() => BuildQuickSelfTestZip(run.SavedPath, shotsDir, shots, extras, redactor));
                try { if (Directory.Exists(shotsDir) && zip.Length > 0) Directory.Delete(shotsDir, true); }
                catch (Exception ex) { AppLogger.Debug($"Quick self-test: screenshot folder cleanup: {ex.Message}"); }
                if (zip.Length > 0 && stopped)
                {
                    AppLogger.Info("Quick self-test stopped, partial results saved: {0}", zip);
                    ShowToastInfo(string.Format(QT("QuickSelfTestStopped", "Self-test stopped · what ran is saved next to SMD Win: {0}"), Path.GetFileName(zip)), 10_000);
                }
                else if (zip.Length > 0)
                {
                    AppLogger.Info("Quick self-test saved: {0}", zip);
                    ShowToastSuccess(string.Format(QT("QuickSelfTestDone", "Self-test finished · saved next to SMD Win: {0}"),
                                                   Path.GetFileName(zip)), 10_000);
                    // the toast alone was easy to miss (it appeared under the progress card): a clear message once the card has
                    // closed, with the folder one click away
                    string zipPath = zip;
                    _ = Dispatcher.BeginInvoke(new Action(async () =>
                    {
                        await Task.Delay(900);
                        try
                        {
                            System.Media.SystemSounds.Asterisk.Play();
                            if (AppDialog.Confirm(string.Format(QT("QuickSelfTestDoneDialog", "Self-test done.\n\nThe file {0} is saved next to SMD Win.\n\nOpen the folder?"), Path.GetFileName(zipPath)),
                                                  QT("QuickSelfTestDoneTitle", "Self-test done")))
                                System.Diagnostics.Process.Start(SMDWin.Services.WinTool.Exe("explorer.exe"), $"/select,\"{zipPath}\"");
                        }
                        catch (Exception ex) { AppLogger.Debug($"Self-test done dialog: {ex.Message}"); }
                    }));
                }
                else
                {
                    ShowToastWarning(QT("QuickSelfTestNoZip", "Self-test finished, but the file could not be saved. The report is in Data › SelfTest-Results."), 10_000);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warning(ex, "Quick self-test");
                ShowToastError(QT("QuickSelfTestFailed", "The self-test stopped because of an error. Details are in the log."), 8_000);
            }
            finally
            {
                _quickSelfTestRunning = false;
                beat.Stop(); watch.Dispose(); awake.Dispose();
                UiStallLogger.SelfTestActive = false;
                _quickSelfTestCts = null;
                cts.Dispose();
                try { card?.Report(1, null); await Task.Delay(600); card?.Close(); }
                catch (Exception ex) { AppLogger.Debug($"Self-test progress card close: {ex.Message}"); }
            }
        }

        /// <summary>The stages after the 7 steps, as report lines: the data checks (counted like the rest), the pictures, the
        /// ones left out and why, whether the user stopped the run.</summary>
        private static System.Collections.Generic.List<string> FinalStageLines(SelfTestUiData d, int pictures, bool stopped, System.Collections.Generic.List<RunWatch.Gap> gaps)
        {
            var l = new System.Collections.Generic.List<string> { "", "── 8  DATA CHECKS (two sources, sensors over 20 s) ─────────" };
            if (d.DataChecks.Count == 0) l.Add("  ○ not run" + (stopped ? " — stopped by the user" : ""));
            foreach (var line in d.DataChecks)
                l.Add("  " + (line.StartsWith("✗ ", StringComparison.Ordinal) ? "✘ " + line[2..] : line));
            l.Add("");
            l.Add("── 9  SCREENSHOTS AND INTERFACE CHECKS ────────────────────");
            l.Add($"  · {pictures} files, {d.Issues.Count} interface findings (details in screenshots/ui-checks.txt)");
            foreach (var g in d.Issues.GroupBy(i => i.Kind)) l.Add($"  · {g.Key}: {g.Count()}");
            foreach (var bad in d.InvalidShots) l.Add($"  ⚠ picture left out — {bad}");
            l.Add("");
            l.Add("── 10  INTERRUPTIONS ──────────────────────────────────────");
            if (gaps.Count == 0) l.Add("  ✔ nothing stopped for more than a few seconds");
            // the PC asleep is not the app's fault; everything standing still or a window that does not answer is
            foreach (var g in gaps)
                l.Add(g.Kind switch
                {
                    RunWatch.Kind.Slept => $"  ◆ the PC slept for {g.Seconds:0} s ({g.Phase}) — what ran then is not a valid measurement",
                    RunWatch.Kind.Stood => $"  {(g.Seconds >= 15 ? "✘" : "⚠")} everything stood still for {g.Seconds:0} s ({g.Phase})",
                    _ => $"  {(g.Seconds >= 15 ? "✘" : "⚠")} the window did not answer for {g.Seconds:0} s ({g.Phase})",
                });
            if (stopped) { l.Add(""); l.Add("⏹ Stopped by the user — the stages after this point did not run."); }
            return l;
        }

        /// <summary>Zip next to the exe (or in Data › SelfTest-Results if the exe folder is not writable). "" on failure.</summary>
        private static string BuildQuickSelfTestZip(string reportPath, string shotsDir = "", System.Collections.Generic.IReadOnlyList<string>? shots = null,
            System.Collections.Generic.IReadOnlyList<(string Entry, string Text)>? extras = null, SelfTestArchive.Redactor? redactor = null)
        {
            string name = $"SMDWin_SelfTest_{SafeFileName(Environment.MachineName)}_b{AppVersionInfo.Build}_{DateTime.Now:yyyy-MM-dd_HHmm}.zip";   // b57 = the build
            foreach (string dir in new[] { AppPaths.ExeDirectory, AppPaths.Data("SelfTest-Results") })
            {
                string path = Path.Combine(dir, name);
                try
                {
                    Directory.CreateDirectory(dir);
                    if (File.Exists(path)) File.Delete(path);
                    using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
                    string R(string t) => redactor?.Apply(t) ?? t;
                    AddText(zip, Path.GetFileName(reportPath), R(ReadSharedText(reportPath)));
                    // only this session: the daily log on a USB stick also holds the other PCs it ran on
                    AddText(zip, "smdwin-log.txt", R(SelfTestArchive.SessionLog(Path.Combine(AppLogger.LogDirectory, $"smdwin-{DateTime.Now:yyyyMMdd}.log"))));
                    // the session before ended without closing: its log goes along (it is the one that shows what happened)
                    if (AppLogger.PreviousSessionCrashedStart is DateTime crashed)
                        AddText(zip, "smdwin-log-previous-session.txt", R(SelfTestArchive.SessionLog(Path.Combine(AppLogger.LogDirectory, $"smdwin-{crashed:yyyyMMdd}.log"), crashed)));
                    AddShared(zip, SettingsService.SettingsFilePath, "settings.json");
                    AddText(zip, "lhm-report.txt", R(ReadSharedText(AppPaths.Data("lhm-report.txt"))));   // fan / Super I/O diagnosis
                    if (extras != null)
                        foreach (var (entry, text) in extras) AddText(zip, entry, R(text));
                    // the Benchmark runs (last 10): raw values, scales, GPU batch statistics, sensor timeline — to tune the marks
                    try
                    {
                        string benchDir = AppPaths.Data("Benchmark");
                        if (Directory.Exists(benchDir))
                            foreach (string bf in Directory.GetFiles(benchDir, "benchmark-*.txt"))
                                // the stick goes from one PC to another: only the runs of this one
                                if (BenchmarkRecord.IsFrom(ReadSharedText(bf), MachineIdentity.Current, PcModelName.Of(LastSummary?.Manufacturer, LastSummary?.Model), LastSummary?.Cpu ?? ""))
                                    AddShared(zip, bf, "benchmark/" + Path.GetFileName(bf));
                    }
                    catch (Exception exB) { AppLogger.Debug($"Self-test zip benchmark files: {exB.Message}"); }
                    // screenshots/light/01-Dashboard.png … (PNG is already compressed: stored as is)
                    if (shots != null)
                        foreach (string shot in shots)
                        {
                            string rel = Path.GetRelativePath(shotsDir, shot).Replace('\\', '/');
                            // the report opens from the zip root; its picture links start with screenshots/
                            string entry = rel == "report.html" ? "report.html" : "screenshots/" + rel;
                            var level = rel.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
                            if (!rel.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) { AddText(zip, entry, R(ReadSharedText(shot))); continue; }
                            try { zip.CreateEntryFromFile(shot, entry, level); }
                            catch (Exception ex) { AppLogger.Warning(ex, $"Quick self-test zip: {rel}"); }
                        }
                    return path;
                }
                catch (Exception ex)
                {
                    AppLogger.Warning(ex, $"Quick self-test zip in {dir}");
                    try { if (File.Exists(path)) File.Delete(path); }
                    catch (Exception ex2) { AppLogger.Debug(ex2.Message); }
                }
            }
            return "";
        }

        private static string ReadSharedText(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var r = new StreamReader(fs, System.Text.Encoding.UTF8);
                return r.ReadToEnd();
            }
            catch (Exception ex) { AppLogger.Warning(ex, $"Quick self-test zip: read {Path.GetFileName(path)}"); return ""; }
        }

        private static void AddText(ZipArchive zip, string entryName, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                using var w = new StreamWriter(zip.CreateEntry(entryName, CompressionLevel.Optimal).Open(), new System.Text.UTF8Encoding(false));
                w.Write(text);
            }
            catch (Exception ex) { AppLogger.Warning(ex, $"Quick self-test zip: {entryName}"); }
        }

        /// <summary>Copies a file into the archive even if another process has it open (the log Serilog is still writing).</summary>
        private static void AddShared(ZipArchive zip, string source, string entryName)
        {
            if (string.IsNullOrEmpty(source) || !File.Exists(source)) return;
            try
            {
                using var src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var dst = zip.CreateEntry(entryName, CompressionLevel.Optimal).Open();
                src.CopyTo(dst);
            }
            catch (Exception ex) { AppLogger.Warning(ex, $"Quick self-test zip: {entryName}"); }
        }

        private static string SafeFileName(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }
    }
}
