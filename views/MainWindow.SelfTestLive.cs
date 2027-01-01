using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using SMDWin.Services;
using SMDWin.Views.Net;
using Brush   = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;

namespace SMDWin.Views
{
    /// <summary>
    /// The long self-test: after the page tour, every tool is started for about 10 seconds and captured while it
    /// runs and after it stops — the speed test, ping, traceroute, DNS, ports, LAN, Wi-Fi Live, the surface scan, the basic
    /// RAM test and the CPU + GPU stress with full dials. A tool that runs shows texts and columns that an idle page does not
    /// (that is how the cut columns in Network were found), and the same text checks run on these pictures.
    /// Nothing is written to the disk and no setting changes: the disk benchmark is left out (it writes a test file).
    /// The pictures go to screenshots/live/ in the zip, on the user's theme.
    /// </summary>
    public partial class MainWindow
    {
        /// <summary>How many live steps there are (for the progress bar).</summary>
        private const int LiveStepCount = 11;   // 10 tools + the benchmark

        private async Task CaptureSelfTestLiveToolsAsync(string folder, List<string> files, Action<string, double>? progress,
                                                         CancellationToken ct, SelfTestUiData data)
        {
            string sub = Path.Combine(folder, "live");
            Directory.CreateDirectory(sub);
            int n = 0, done = 0;
            string label = PT("Tools running");
            // 20.12 (report): only what the self-test started is stopped at the end — a test the user had running stays on
            var startedNet = new HashSet<string>();
            bool startedStress = false, startedBench = false;

            // What a picture must show: the page, the network tool (if any) and, for "-running", that the tool still runs.
            // 20.12 (report): "Ping-after" showed Drivers and "Traceroute" showed Settings — the name did not prove the state.
            string? Mismatch(string panel, string? netKey, Func<bool>? running)
            {
                if (_currentPanel != panel) return $"page {(_currentPanel.Length > 0 ? _currentPanel : "(none)")} instead of {panel}";
                if (netKey != null && _netToolKey != netKey) return $"network tool {_netToolKey} instead of {netKey}";
                if (running != null && !running()) return "the tool had already stopped";
                return null;
            }

            // checked → if wrong, the page is put back and checked once more → if still wrong, the picture is kept with
            // "-INVALID" in its name, the reason goes in the report, and it is left out of the text / contrast checks
            async Task Shoot(string what, string panel, string? netKey = null, Func<bool>? running = null)
            {
                string? why = Mismatch(panel, netKey, running);
                if (why != null && !why.StartsWith("the tool", StringComparison.Ordinal))   // a stopped tool is not brought back
                {
                    try
                    {
                        if (_currentPanel != panel) await NavigateTo(panel);
                        if (netKey != null && _netToolKey != netKey) ShowNetTool(netKey, null);
                        await Task.Delay(700, ct);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { AppLogger.Debug($"Self-test live: put back {panel}/{netKey}: {ex.Message}"); }
                    why = Mismatch(panel, netKey, running);
                }
                var toastWas = ToastBorder.Visibility;
                ToastBorder.Visibility = Visibility.Collapsed;
                if (ShowForPictures()) await Task.Delay(700, ct);
                ShotPipeline.Time("layout (UI)", UpdateLayout);
                try
                {
                    string f = Path.Combine(sub, $"{++n:00}-{what}{(why != null ? "-INVALID" : "")}.png");
                    if (SaveElementPng(this, f)) files.Add(f);
                    if (why != null)
                    {
                        data.InvalidShots.Add($"{Path.GetFileNameWithoutExtension(f)}: {why}");
                        AppLogger.Info("Self-test live: picture {0} left out — {1}", what, why);
                    }
                    else
                        ShotPipeline.Time("text and contrast checks (UI)", () => CheckPicture(this, $"Live · {Path.GetFileNameWithoutExtension(f)}",
                                     TryFindResource("BgDarkBrush") as Brush ?? Brushes.White, data.Issues));
                }
                catch (Exception ex) { AppLogger.Debug($"Self-test live shot {what}: {ex.Message}"); }
                finally { ToastBorder.Visibility = toastWas; }
            }

            // start → run → picture while running → stop → picture after; a step that fails is logged and the next one runs.
            // shotMs: when the "running" picture is taken (the speed test is captured mid-way, then left to finish: 20.12, both
            // its pictures showed the final values); runMs: how long it runs in total.
            // resultOnly: tools that finish in a few seconds (traceroute, DNS, LAN) — a "running" picture could not show them
            // running (21.12: running and after were the same picture), so they get one picture of the result
            async Task Step(string what, string panel, string? netKey, Func<Task<bool>> start, Action stop, int runMs,
                            Func<bool>? running = null, int shotMs = -1, bool resultOnly = false)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Invoke($"{label} · {what}", done / (double)LiveStepCount);
                bool started = false;
                try
                {
                    started = await start();
                    if (!started) { AppLogger.Info("Self-test live: {0} skipped (not available or already running)", what); return; }
                    int first = shotMs > 0 ? Math.Min(shotMs, runMs) : runMs;
                    await Task.Delay(first, ct);
                    if (!resultOnly) await Shoot(what + "-running", panel, netKey, running);
                    if (runMs > first) await Task.Delay(runMs - first, ct);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { AppLogger.Warning(ex, $"Self-test live {what}"); }
                finally
                {
                    if (started)
                    {
                        try { stop(); } catch (Exception ex) { AppLogger.Warning(ex, $"Self-test live stop {what}"); }
                    }
                    done++;
                }
                if (started)
                {
                    await Task.Delay(1500, ct);
                    await Shoot(what + (resultOnly ? "-result" : "-after"), panel, netKey);
                    try
                    {
                        // 21.12: natural memory after each tool (no forced clean-up — that blocked the window 4 s in total and is
                        // not what the user's PC does); the forced clean-up stays only at the start, the end of each tour and the end
                        var r = SampleResources("after " + what, collect: false);
                        data.ToolMemory.Add((what, r.PrivateMB, r.ManagedMB));
                    }
                    catch (Exception ex) { AppLogger.Debug($"Self-test tool memory {what}: {ex.Message}"); }
                }
            }

            // the network tools: each page knows how to start and stop itself (NetToolPage.SelfTestStart / SelfTestStop)
            async Task<bool> StartNet(string key, int openMs = 900)
            {
                ShowNetTool(key, null);
                await Task.Delay(openMs, ct);
                bool ok = _netToolPages.TryGetValue(key, out var page) && page.SelfTestStart();
                if (ok) startedNet.Add(key);
                return ok;
            }
            void StopNet(string key) { if (_netToolPages.TryGetValue(key, out var page)) page.SelfTestStop(); startedNet.Remove(key); }

            try
            {
                await NavigateTo("Network");
                foreach (var (key, ms, shot) in new[] { ("SpeedTest", 50000, 15000), ("Ping", 10000, -1), ("Traceroute", 10000, -1), ("Dns", 5000, -1),
                                                        ("Ports", 10000, -1), ("Lan", 10000, -1), ("Wifi", 10000, -1) })
                {
                    if (_currentPanel != "Network") await NavigateTo("Network");
                    await Step("Network-" + key, "Network", key, () => StartNet(key), () => StopNet(key), ms, shotMs: shot,
                               resultOnly: key is "Traceroute" or "Dns" or "Lan");
                }
                ShowNetTool("Overview", null);

                // the surface scan only reads the disk
                bool selfScan = false;
                await Step("Disk-Surface", "Disk", null, async () =>
                {
                    await NavigateTo("Disk");
                    ClickNamed("BtnStorageTabSurface");
                    await Task.Delay(900, ct);
                    if (_surfaceScanCts != null && !_surfaceScanCts.IsCancellationRequested) return false;   // the user's own scan runs
                    if (CbSurfaceDisk != null && CbSurfaceDisk.SelectedIndex < 0 && _allDisks.Count > 0) CbSurfaceDisk.SelectedIndex = 0;
                    SurfaceScan_Start_Click(this, new RoutedEventArgs());
                    selfScan = true;
                    return true;
                }, () => { if (selfScan && _surfaceScanCts != null && !_surfaceScanCts.IsCancellationRequested) _surfaceScanCts.Cancel(); selfScan = false; },
                10000, running: () => _surfaceScanCts != null && !_surfaceScanCts.IsCancellationRequested);
                ClickNamed("BtnStorageTabOverview");

                // the basic RAM test (memory only), stopped after 10 s
                bool selfRam = false;
                await Step("Ram-Test", "Ram", null, async () =>
                {
                    await NavigateTo("Ram");
                    await Task.Delay(700, ct);
                    if (_ramSequenceCts != null && !_ramSequenceCts.IsCancellationRequested) return false;
                    RunBasicRamTests_Click(this, new RoutedEventArgs());
                    selfRam = true;
                    return true;
                }, () => { if (selfRam) _ramSequenceCts?.Cancel(); selfRam = false; },
                10000, running: () => _ramSequenceCts != null && !_ramSequenceCts.IsCancellationRequested);

                // CPU + GPU stress, long enough for the dials to fill
                await Step("Stress-CpuGpu", "Stress", null, async () =>
                {
                    await NavigateTo("Stress");
                    await Task.Delay(700, ct);
                    if (AnyStressActive) return false;
                    await SelfTestCoolDownAsync(null, 60, ct);
                    StartCpuStress();
                    StartGpuStress();
                    UpdateStressPlanUi();
                    startedStress = true;
                    return true;
                }, () => { StopStressFromPlan(); startedStress = false; }, 15000, running: () => AnyStressActive);

                // the Benchmark page, a full run (~2 min): its record (raw values, sensor timeline) goes into the zip
                ct.ThrowIfCancellationRequested();
                progress?.Invoke($"{label} · Benchmark", done / (double)LiveStepCount);
                if (!_benchRunning && !AnyStressActive)
                {
                    await NavigateTo("Benchmark");
                    await Task.Delay(800, ct);
                    // the benchmark started 3 s after the stress test, with the processor still busy and hot
                    // ("busy 93 %"). Wait until the load stays under 15 % for 5 s (at most 45 s), so the marks are comparable.
                    var calm = System.Diagnostics.Stopwatch.StartNew();
                    int quiet = 0;
                    while (calm.Elapsed.TotalSeconds < 45 && quiet < 5)
                    {
                        await Task.Delay(1000, ct);
                        quiet = BenchRecentCpuLoad() is float benchLoad && benchLoad < 15 ? quiet + 1 : 0;
                    }
                    AppLogger.Info($"Self-test: benchmark starts after {calm.Elapsed.TotalSeconds:0} s of waiting for a quiet processor (quiet: {quiet >= 5})");
                    startedBench = true;
                    var run = RunBenchmarkAsync();
                    await Task.Delay(20000, ct);
                    await Shoot("Benchmark-running", "Benchmark", running: () => _benchRunning);
                    var finished = await Task.WhenAny(run, Task.Delay(TimeSpan.FromMinutes(6), ct));
                    if (finished != run) { _benchCts?.Cancel(); await run; }
                    startedBench = false;
                    // the finale: each part pulses, then the general mark counts up (~3 s) — the picture shows the final numbers
                    await Task.Delay(4500, ct);
                    await Shoot("Benchmark-done", "Benchmark");
                    try
                    {
                        var r = SampleResources("after Benchmark", collect: false);
                        data.ToolMemory.Add(("Benchmark", r.PrivateMB, r.ManagedMB));
                    }
                    catch (Exception ex) { AppLogger.Debug($"Self-test tool memory Benchmark: {ex.Message}"); }
                }
                done++;
            }
            finally
            {
                // only what this self-test started is stopped; the user's own tests keep running
                try { if (startedStress && AnyStressActive) StopStressFromPlan(); } catch (Exception ex) { AppLogger.Debug(ex.Message); }
                try { if (startedBench) _benchCts?.Cancel(); } catch (Exception ex) { AppLogger.Debug(ex.Message); }
                foreach (var key in new List<string>(startedNet))
                    try { StopNet(key); } catch (Exception ex) { AppLogger.Debug(ex.Message); }
                try { await NavigateTo("Dashboard"); } catch (Exception ex) { AppLogger.Debug(ex.Message); }
            }
            progress?.Invoke(label, 1);
        }
    }
}
