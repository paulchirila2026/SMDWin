using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// Checks of what SMD Win reads and how it interprets it, for testing on many laptops (S165). Nothing here changes the
    /// interface: each check writes short "CHECK" lines in the log, and a summary at the end of every stress test and when
    /// the app closes, so the logs of different computers can be compared line by line.
    ///  · sensors that do not move (the same temperature / clock / fan at idle and under full load);
    ///  · values that do not fit together (full load and a cool processor; high power at a very low clock);
    ///  · processor limiting: how long and why (temperature, power limit, motherboard), on the charger or on battery;
    ///  · cooling: how fast the temperature climbs in the first minute of a test and how fast it falls after it;
    ///  · battery: real capacity against the factory one, percentages that jump, measured discharge against Windows' estimate;
    ///  · alert journal: every warning shown, with the values at that moment;
    ///  · app speed: page opening times and UI freezes.
    /// </summary>
    public partial class MainWindow
    {
        // ── the motherboard limit (BD PROCHOT) seen this session — the stress report uses it ──
        private ThrottleSnapshot? _boardLimitSnap;
        private DateTime _boardLimitSeenUtc = DateTime.MinValue;

        private sealed record DiagPoint(DateTime T, float Temp, float Load, float Clock, float KernelClock, float Fan, float PowerW, bool OnAc, bool Stress, ThrottleReason Reason);

        private readonly object _diagLock = new();
        private readonly List<DiagPoint> _diagIdle = new();      // the last 2 minutes outside a test
        private readonly List<DiagPoint> _diagStress = new();    // the current / last test
        private bool _diagWasStress;
        private DateTime _diagStressStartUtc, _diagStressEndUtc = DateTime.MinValue;
        private float _diagTempAtStop = float.NaN;
        private bool _diagCoolingPending;
        private int _diagStressCount;
        private DateTime _diagLastClockLogUtc = DateTime.MinValue;

        private ThrottleReason _diagLastReason = ThrottleReason.None;
        private DateTime _diagLimitSinceUtc = DateTime.UtcNow;
        private bool _diagLimitAlerted;
        private readonly Queue<DateTime> _diagPowerSwitches = new();
        /// <summary>The charger connection switched charger ↔ battery 6+ times in 2 minutes this session (Health shows it).</summary>
        internal bool _diagPowerUnstable;
        private bool? _diagLastOnAc;
        private readonly Dictionary<ThrottleReason, double> _diagThrottleSecStress = new();
        private DateTime _diagLastThrottleUtc = DateTime.MinValue;

        private readonly List<string> _diagAlerts = new();
        private readonly Dictionary<string, List<long>> _diagPages = new();
        private int _diagBatteryLastPct = -1;
        private DateTime _diagBatteryLastUtc = DateTime.MinValue;
        private readonly List<string> _diagBatteryJumps = new();
        private bool _diagBatteryChecked;
        private DateTime? _diagBusySinceUtc;
        private DateTime _diagTopLoggedUtc = DateTime.MinValue;

        [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out DiagPowerStatus sps);
        [StructLayout(LayoutKind.Sequential)]
        private struct DiagPowerStatus { public byte AC, Flag, Percent, SystemStatus; public uint LifeTime, FullLifeTime; }

        /// <summary>Every warning shown (temperature, throttling, …): in the log and in the session summary.</summary>
        private void LogAlert(string kind, string detail)
        {
            string line = $"{DateTime.Now:HH:mm:ss} {kind}: {detail}";
            AppLogger.Info("ALERT: {0} — {1}", kind, detail);
            lock (_diagLock) { _diagAlerts.Add(line); if (_diagAlerts.Count > 200) _diagAlerts.RemoveAt(0); }
        }

        /// <summary>A page opening time (Navigation), for the speed summary.</summary>
        private void DiagNotePage(string panel, long ms)
        {
            lock (_diagLock)
            {
                if (!_diagPages.TryGetValue(panel, out var l)) _diagPages[panel] = l = new List<long>();
                if (l.Count < 500) l.Add(ms);
            }
        }

        /// <summary>The limiting verdict changed, or the power source did: one line each, with the real clock.</summary>
        private void NoteThrottleForLog(ThrottleSnapshot t, float load, float temp)
        {
            try
            {
                if (_diagLastOnAc != t.IsPluggedIn)
                {
                    // a connection that flickers: 6+ switches in 2 minutes = charger, power jack or battery contact
                    if (_diagLastOnAc != null)
                    {
                        var nowU = DateTime.UtcNow;
                        _diagPowerSwitches.Enqueue(nowU);
                        while (_diagPowerSwitches.Count > 0 && (nowU - _diagPowerSwitches.Peek()).TotalSeconds > 120) _diagPowerSwitches.Dequeue();
                        if (_diagPowerSwitches.Count >= 6 && !_diagPowerUnstable)
                        {
                            _diagPowerUnstable = true;
                            LogAlert("Power unstable", $"{_diagPowerSwitches.Count} switches charger ↔ battery in 2 minutes — charger, power jack or battery");
                        }
                    }
                    AppLogger.Info("POWER: {0} (CPU clock {1} MHz, load {2:F0}%)", t.IsPluggedIn ? "on the charger" : "on battery",
                        t.FreqMHz > 0 ? t.FreqMHz.ToString("F0") : "—", float.IsFinite(load) ? load : 0);
                    _diagLastOnAc = t.IsPluggedIn;
                }
                if (t.Reason != _diagLastReason)
                {
                    AppLogger.Info("THROTTLE: {0} → {1} · clock {2} MHz of {3:F0} · load {4:F0}% · CPU {5} · {6}{7}",
                        _diagLastReason, t.Reason, t.FreqMHz > 0 ? t.FreqMHz.ToString("F0") : "—", t.MaxFreqMHz,
                        float.IsFinite(load) ? load : 0, float.IsFinite(temp) ? $"{temp:F0} °C" : "—",
                        t.IsPluggedIn ? "on the charger" : "on battery", t.OnlyOnCharger ? " (only on the charger)" : "");
                    _diagLastReason = t.Reason;
                    _diagLimitSinceUtc = DateTime.UtcNow;
                    _diagLimitAlerted = false;
                }
                // a limit counts (alert, report, Health) only after 10 s in a row: one reading at 800 MHz while the charger
                // flickers is not a diagnosis (Acer of 14.12)
                if ((t.Reason == ThrottleReason.BdProchot || t.Reason == ThrottleReason.Thermal) && !_diagLimitAlerted
                    && (DateTime.UtcNow - _diagLimitSinceUtc).TotalSeconds >= 10)
                {
                    _diagLimitAlerted = true;
                    if (t.Reason == ThrottleReason.BdProchot) { _boardLimitSnap = t; _boardLimitSeenUtc = DateTime.UtcNow; }
                    LogAlert("CPU limited", $"{t.ReasonLabel} · {t.FreqMHz:F0} MHz · {(float.IsFinite(temp) ? $"{temp:F0} °C" : "—")} · {(t.IsPluggedIn ? "charger" : "battery")} · 10 s+"
                        + (ThrottleDetector.BatteryUnresponsive ? " · the battery does not respond — likely the cause" : ""));
                }
            }
            catch (Exception ex) { AppLogger.Debug($"NoteThrottleForLog: {ex.Message}"); }
        }

        /// <summary>One sample per sensor tick (whatever page is shown): idle window, stress window, cooling after a test,
        /// battery percentage jumps.</summary>
        private void DiagSample(float cpuTemp, float load)
        {
            try
            {
                var now = DateTime.UtcNow;
                var snap = _lastTempSnap;
                var thr = _lastThrottle;
                bool stress = StressTestRunning;
                float fan = snap?.FanSpeeds is { Count: > 0 } fs ? fs.Max(f => f.Rpm) : float.NaN;
                bool onAc = thr?.IsPluggedIn ?? true;
                var p = new DiagPoint(now, cpuTemp, load, snap?.CpuFreqMHz ?? float.NaN, _lastCpuFreqMHz > 0 ? _lastCpuFreqMHz : float.NaN,
                    fan, snap?.CpuPowerW ?? float.NaN, onAc, stress, thr?.Reason ?? ThrottleReason.None);

                lock (_diagLock)
                {
                    if (stress && !_diagWasStress)
                    {
                        _diagStress.Clear();
                        _diagThrottleSecStress.Clear();
                        _diagStressStartUtc = now;
                        _diagStressCount++;
                        _diagCoolingPending = false;
                    }
                    if (!stress && _diagWasStress)
                    {
                        _diagStressEndUtc = now;
                        _diagTempAtStop = _diagStress.Count > 0 ? _diagStress[^1].Temp : cpuTemp;
                        _diagCoolingPending = true;
                        var stressCopy = _diagStress.ToList();
                        var idleCopy = _diagIdle.ToList();
                        var thrCopy = new Dictionary<ThrottleReason, double>(_diagThrottleSecStress);
                        _ = Task.Run(() => LogStressChecks(stressCopy, idleCopy, thrCopy));
                    }
                    _diagWasStress = stress;

                    if (stress)
                    {
                        _diagStress.Add(p);
                        if (_diagStress.Count > 7200) _diagStress.RemoveAt(0);
                        if (thr != null && thr.Reason != ThrottleReason.None && _diagLastThrottleUtc != DateTime.MinValue)
                            _diagThrottleSecStress[thr.Reason] = _diagThrottleSecStress.GetValueOrDefault(thr.Reason) + Math.Min(5, (now - _diagLastThrottleUtc).TotalSeconds);
                        _diagLastThrottleUtc = now;
                        // every 10 s: the clock from each source, so a frozen or nominal-only reading shows in the log
                        if ((now - _diagLastClockLogUtc).TotalSeconds >= 10)
                        {
                            _diagLastClockLogUtc = now;
                            AppLogger.Info("STRESS-CLOCK: sensors {0} MHz · Windows {1} MHz · used {2} MHz · CPU power {3} · load {4:F0}% · {5:F0} °C · {6} · {7}",
                                F0(p.Clock), F0(p.KernelClock), thr?.FreqMHz > 0 ? thr.FreqMHz.ToString("F0") : "—",
                                float.IsFinite(p.PowerW) ? $"{p.PowerW:F1} W" : "—", load, cpuTemp, onAc ? "charger" : "battery", p.Reason);
                        }
                    }
                    else
                    {
                        // busy for 30 s outside a test: which programs (Lenovo ideapad of 14.12: 100 % the whole session, cause unknown)
                        if (load > 60) _diagBusySinceUtc ??= now; else _diagBusySinceUtc = null;
                        if (_diagBusySinceUtc is DateTime bs && (now - bs).TotalSeconds >= 30 && (now - _diagTopLoggedUtc).TotalMinutes >= 5)
                        {
                            _diagTopLoggedUtc = now;
                            _ = Task.Run(() => LogTopProcesses(load));
                        }
                        _diagLastThrottleUtc = DateTime.MinValue;
                        _diagIdle.Add(p);
                        _diagIdle.RemoveAll(x => (now - x.T).TotalSeconds > 120);
                        if (_diagCoolingPending && StressTestRunning) _diagCoolingPending = false;   // another test started: no cooling to measure
                        if (_diagCoolingPending && (now - _diagStressEndUtc).TotalSeconds >= 60)
                        {
                            _diagCoolingPending = false;
                            if (float.IsFinite(_diagTempAtStop) && cpuTemp > 0)
                            {
                                float drop = _diagTempAtStop - cpuTemp;
                                AppLogger.Info("CHECK cooling: {0:F0} °C at the end of the test → {1:F0} °C after 60 s ({2}{3:F0} °C){4}",
                                    _diagTempAtStop, cpuTemp, drop >= 0 ? "−" : "+", Math.Abs(drop),
                                    drop < 8 && _diagTempAtStop >= 70 ? " — slow: the heatsink or the fan may not be moving the heat out" : "");
                            }
                        }
                    }
                }

                // battery percentage jumps (on battery, no charging): more than 5 points in under 30 s = a misread battery
                if (GetSystemPowerStatus(out var ps) && ps.Percent <= 100 && (ps.Flag & 0x80) == 0)
                {
                    int pct = ps.Percent;
                    if (_diagBatteryLastPct >= 0 && ps.AC == 0 && (now - _diagBatteryLastUtc).TotalSeconds <= 30 && Math.Abs(pct - _diagBatteryLastPct) >= 5)
                    {
                        string j = $"{DateTime.Now:HH:mm:ss} {_diagBatteryLastPct}% → {pct}% in {(now - _diagBatteryLastUtc).TotalSeconds:F0} s";
                        AppLogger.Warning("CHECK battery: the charge jumped {0}", j);
                        lock (_diagLock) _diagBatteryJumps.Add(j);
                    }
                    _diagBatteryLastPct = pct;
                    _diagBatteryLastUtc = now;
                }
                if (!_diagBatteryChecked && _appStartStopwatch.Elapsed.TotalSeconds > 60)
                {
                    _diagBatteryChecked = true;
                    _ = Task.Run(LogBatteryCheck);
                }
            }
            catch (Exception ex) { AppLogger.Debug($"DiagSample: {ex.Message}"); }
        }

        private static string F0(float v) => float.IsFinite(v) && v > 0 ? v.ToString("F0") : "—";

        /// <summary>The 5 programs using the most processor time over 2 s, plus memory in use — for a computer that is busy
        /// without a test running.</summary>
        private static void LogTopProcesses(float load)
        {
            try
            {
                var first = new Dictionary<int, (string name, TimeSpan cpu)>();
                foreach (var p in System.Diagnostics.Process.GetProcesses())
                {
                    try { first[p.Id] = (p.ProcessName, p.TotalProcessorTime); } catch { /* protected process */ }
                    finally { p.Dispose(); }
                }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                System.Threading.Thread.Sleep(2000);
                double ms = sw.Elapsed.TotalMilliseconds * Environment.ProcessorCount;
                var used = new List<(string name, double pct)>();
                foreach (var p in System.Diagnostics.Process.GetProcesses())
                {
                    try
                    {
                        if (first.TryGetValue(p.Id, out var f))
                            used.Add((f.name, (p.TotalProcessorTime - f.cpu).TotalMilliseconds / ms * 100));
                    }
                    catch { /* protected or gone */ }
                    finally { p.Dispose(); }
                }
                var top = used.GroupBy(u => u.name).Select(g => (name: g.Key, pct: g.Sum(x => x.pct), n: g.Count()))
                              .OrderByDescending(x => x.pct).Take(5);
                double totalGb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824.0, usedPct = double.NaN;
                try { using var av = new System.Diagnostics.PerformanceCounter("Memory", "Available MBytes"); usedPct = 100 - av.NextValue() / 1024.0 / Math.Max(0.1, totalGb) * 100; }
                catch (Exception mex) { AppLogger.Debug(mex.Message); }
                AppLogger.Info("CHECK busy without a test: load {0:F0}% for 30 s+ · memory {1:F0}% of {2:F1} GB · top: {3}",
                    load, usedPct, totalGb,
                    string.Join(", ", top.Select(t => $"{t.name}{(t.n > 1 ? $" ×{t.n}" : "")} {t.pct:F0}%")));
            }
            catch (Exception ex) { AppLogger.Debug($"LogTopProcesses: {ex.Message}"); }
        }

        private static bool? _isLaptopChassis;
        /// <summary>Portable / laptop / notebook / convertible enclosure (SMBIOS chassis types), read once.</summary>
        public static bool IsLaptopChassisPublic() => IsLaptopChassis();
        internal static bool IsLaptopChassis()
        {
            if (_isLaptopChassis.HasValue) return _isLaptopChassis.Value;
            bool r = false;
            try
            {
                using var q = WmiHelper.Searcher("SELECT ChassisTypes FROM Win32_SystemEnclosure", TimeSpan.FromSeconds(6));
                foreach (System.Management.ManagementObject o in q.Get())
                    if (o["ChassisTypes"] is ushort[] t && t.Any(x => x is 8 or 9 or 10 or 14 or 30 or 31 or 32)) r = true;
            }
            catch (Exception ex) { AppLogger.Debug($"IsLaptopChassis: {ex.Message}"); }
            _isLaptopChassis = r;
            return r;
        }

        /// <summary>The summary at the end of a stress test.</summary>
        private void LogStressChecks(List<DiagPoint> stress, List<DiagPoint> idle, Dictionary<ThrottleReason, double> thrSec)
        {
            try
            {
                if (stress.Count < 5) return;
                double dur = (stress[^1].T - stress[0].T).TotalSeconds;
                var lines = new List<string>();
                var underLoad = stress.Where(x => x.Load >= 80).ToList();
                if (underLoad.Count < 3) underLoad = stress;

                string Rng(IEnumerable<float> v)
                {
                    var l = v.Where(float.IsFinite).Where(x => x > 0).ToList();
                    return l.Count == 0 ? "—" : $"{l.Min():F0}–{l.Max():F0} (avg {l.Average():F0})";
                }
                lines.Add($"duration {dur:F0} s · {stress.Count} samples · {(stress.All(x => x.OnAc) ? "on the charger" : stress.All(x => !x.OnAc) ? "on battery" : "charger and battery")}");
                lines.Add($"under load: CPU {Rng(underLoad.Select(x => x.Temp))} °C · load {Rng(underLoad.Select(x => x.Load))}% · clock sensors {Rng(underLoad.Select(x => x.Clock))} MHz · clock Windows {Rng(underLoad.Select(x => x.KernelClock))} MHz · power {Rng(underLoad.Select(x => x.PowerW))} W · fan {Rng(underLoad.Select(x => x.Fan))} rpm");
                if (idle.Count >= 5)
                    lines.Add($"before the test (idle): CPU {Rng(idle.Select(x => x.Temp))} °C · load {Rng(idle.Select(x => x.Load))}% · clock {Rng(idle.Select(x => x.Clock))} MHz · fan {Rng(idle.Select(x => x.Fan))} rpm");

                // 1. sensors that do not move between idle and full load
                float idleLoad = idle.Select(x => x.Load).Where(float.IsFinite).DefaultIfEmpty(100).Average();
                bool reallyIdle = idle.Count >= 5 && idleLoad < 40;   // the "idle" window was often 100 % busy (start-up, self-test)
                void Frozen(string name, Func<DiagPoint, float> sel, float tol, bool isClock = false)
                {
                    var a = reallyIdle ? idle.Select(sel).Where(float.IsFinite).Where(x => x > 0).ToList() : new List<float>();
                    var b = underLoad.Select(sel).Where(float.IsFinite).Where(x => x > 0).ToList();
                    if (b.Count < 5) return;
                    bool flatLoad = b.Max() - b.Min() <= tol;
                    bool sameAsIdle = a.Count >= 5 && Math.Abs(a.Average() - b.Average()) <= tol && a.Max() - a.Min() <= tol;
                    if (flatLoad && (sameAsIdle || dur >= 120))
                        lines.Add(isClock
                            ? $"ℹ {name} constant at {b.Average():F0} MHz under load{(a.Count >= 5 ? " and at idle" : "")} — a processor without Turbo (fixed clock) or a nominal-only reading"
                            : $"⚠ {name} does not move: {b.Average():F0} under load{(a.Count >= 5 ? $", {a.Average():F0} at idle" : "")} — a frozen sensor or a fixed value");
                }
                Frozen("CPU temperature", x => x.Temp, 0.5f);
                Frozen("CPU clock (sensors)", x => x.Clock, 1f, true);
                Frozen("CPU clock (Windows)", x => x.KernelClock, 1f, true);
                Frozen("fan", x => x.Fan, 1f);

                // 2. values that do not fit together
                float avgLoad = underLoad.Select(x => x.Load).Where(float.IsFinite).DefaultIfEmpty(0).Average();
                float avgTemp = underLoad.Select(x => x.Temp).Where(x => x > 0).DefaultIfEmpty(0).Average();
                float avgClock = underLoad.Select(x => float.IsFinite(x.Clock) ? x.Clock : x.KernelClock).Where(x => x > 0).DefaultIfEmpty(0).Average();
                float avgPower = underLoad.Select(x => x.PowerW).Where(x => float.IsFinite(x) && x > 0).DefaultIfEmpty(float.NaN).Average();
                if (avgLoad >= 90 && avgTemp > 0 && avgTemp < 50 && dur >= 60)
                    lines.Add($"⚠ full load ({avgLoad:F0}%) with a cool processor ({avgTemp:F0} °C) — the processor is held back (motherboard / power) or the temperature sensor is wrong");
                if (float.IsFinite(avgPower) && avgPower >= 25 && avgClock > 0 && avgClock < 1200)
                    lines.Add($"⚠ high power ({avgPower:F0} W) at a very low clock ({avgClock:F0} MHz) — one of the two readings is wrong");
                if (float.IsFinite(avgPower) && avgPower < 3 && avgLoad >= 90)
                    lines.Add($"⚠ very low power ({avgPower:F1} W) under full load — the power sensor is probably wrong");
                var both = underLoad.Where(x => float.IsFinite(x.Clock) && x.Clock > 0 && float.IsFinite(x.KernelClock) && x.KernelClock > 0).ToList();
                if (both.Count >= 5)
                {
                    float s1 = both.Average(x => x.Clock), s2 = both.Average(x => x.KernelClock);
                    if (Math.Abs(s1 - s2) / Math.Max(s1, s2) > 0.25f)
                        lines.Add($"⚠ the clock from the sensors ({s1:F0} MHz) and from Windows ({s2:F0} MHz) differ by more than 25 %");
                }

                // 3. limiting: how long and why
                var thr = thrSec.Where(k => k.Value >= 1).OrderByDescending(k => k.Value).ToList();
                // the power limit (short boost, then a lower power held) is not seen by the throttle detector, but it is the most
                // common "drop" in a test — said plainly, as normal (17.12: 72 → 60 W at 85 s was logged as "limiting: none")
                var pwPts = stress.Where(x => float.IsFinite(x.PowerW) && x.PowerW > 0 && x.Load >= 80).Select(x => (x.T, x.PowerW)).ToList();
                var plStep = SMDWin.Services.StressPeaks.PowerLimitStep(pwPts);
                string plTxt = plStep is { } pls ? $"power limit: {pls.Boost:F0} W boost, then {pls.Held:F0} W held — normal, set by the manufacturer, not from heat" : "";
                if (thr.Count == 0) lines.Add(plTxt.Length > 0 ? "limiting: " + plTxt : "limiting: none");
                else { lines.Add("limiting: " + string.Join(", ", thr.Select(k => $"{k.Key} {k.Value:F0} s"))); if (plTxt.Length > 0) lines.Add(plTxt); }
                if (thrSec.GetValueOrDefault(ThrottleReason.BdProchot) >= 5)
                    lines.Add("⚠ the motherboard held the processor back (BD PROCHOT) — charger, power jack, charging circuit or battery");

                // 4. cooling: the climb in the first minute
                var first = stress.FirstOrDefault(x => x.Temp > 0);
                var at60 = stress.FirstOrDefault(x => (x.T - stress[0].T).TotalSeconds >= 60 && x.Temp > 0);
                if (first != null && at60 != null)
                {
                    float rise = at60.Temp - first.Temp;
                    // a fast climb alone proves nothing: a 70 W gaming laptop goes 37 → 91 °C in a minute when new. Only a climb to
                    // the limit at LOW power points to the cooling (paste / dust) — and even then it is "possible", not "likely".
                    float pw1 = stress.Where(x => (x.T - stress[0].T).TotalSeconds <= 60 && float.IsFinite(x.PowerW) && x.PowerW > 0)
                                      .Select(x => x.PowerW).DefaultIfEmpty(float.NaN).Average();
                    bool nearLimit = at60.Temp >= CpuAlertThresholdC() - 5;
                    string note = rise < 35 ? ""
                        : nearLimit && float.IsFinite(pw1) && pw1 < 30 ? $" — fast heating at only {pw1:F0} W: the cooling may be weak (dust, old paste) — check it if the PC is a few years old"
                        : float.IsFinite(pw1) ? $" — normal for {pw1:F0} W" : "";
                    lines.Add($"first minute: {first.Temp:F0} → {at60.Temp:F0} °C (+{rise:F0} °C)" + note);
                }
                float maxT = stress.Select(x => x.Temp).Where(x => x > 0).DefaultIfEmpty(0).Max();
                lines.Add(maxT > 0 ? $"maximum {maxT:F0} °C (alert limit during a test {CpuAlertThresholdC():F0} °C)"
                                   : "⚠ no processor temperature during the test — the sensor cannot be read on this computer");

                AppLogger.Info("CHECK-SUMMARY stress test #{0}:\n  {1}", _diagStressCount, string.Join("\n  ", lines));
            }
            catch (Exception ex) { AppLogger.Debug($"LogStressChecks: {ex.Message}"); }
        }

        /// <summary>The battery: real capacity against the factory one, cycles, and the measured discharge against Windows'
        /// time estimate (once, a minute after start).</summary>
        private async Task LogBatteryCheck()
        {
            try
            {
                var b = await _batterySvc.GetBatteryInfoAsync();
                if (b == null || !b.Present)
                {
                    bool laptop = IsLaptopChassis();
                    AppLogger.Info(laptop ? "CHECK battery: ⚠ a laptop without a detected battery — dead or disconnected; it will switch off if the charger moves"
                                          : "CHECK battery: no battery (desktop)");
                    return;
                }
                _lastBatteryInfo ??= b;
                ThrottleDetector.BatteryUnresponsive = b.ReadIssue == "dead";
                if (b.ReadIssue == "dead") LogAlert("Battery", "does not respond: 0 % and no capacity on the charger — probably dead; the laptop will switch off when unplugged");
                if (b.ReadIssue == "stuck") AppLogger.Warning("CHECK battery: ⚠ it takes {0:F0} W, but the charge stays at {1} %", b.ChargePowerW, b.ChargePercent);
                if (b.ReadIssue == "misread") AppLogger.Warning("CHECK battery: ⚠ the charge reads {0} % — a wrong reading from the battery", b.ChargePercent);
                var parts = new List<string> { $"{b.ChargePercent}%", b.IsAC ? "on the charger" : "on battery" };
                if (b.DesignCapacityMWh > 0 && b.FullCapacityMWh > 0)
                    parts.Add($"capacity {b.FullCapacityMWh} of {b.DesignCapacityMWh} mWh ({100.0 * b.FullCapacityMWh / b.DesignCapacityMWh:F0}%)");
                else parts.Add("capacity unknown");
                if (b.CycleCount > 0) parts.Add($"{b.CycleCount} cycles");
                if (b.DischargePowerW > 0) parts.Add($"discharge {b.DischargePowerW:F1} W");
                if (b.ChargePowerW > 0) parts.Add($"charge {b.ChargePowerW:F1} W");
                string warn = "";
                if (b.DesignCapacityMWh > 0 && b.FullCapacityMWh > b.DesignCapacityMWh * 1.15)
                    warn = " — ⚠ the full capacity is above the factory one: the battery reports wrong values";
                if (!b.IsAC && b.DischargePowerW > 0.5 && b.FullCapacityMWh > 0 && b.EstimatedRuntime > 0)
                {
                    double measuredMin = b.FullCapacityMWh * b.ChargePercent / 100.0 / 1000.0 / b.DischargePowerW * 60.0;
                    parts.Add($"time left: Windows {b.EstimatedRuntime} min, from the discharge {measuredMin:F0} min");
                    if (Math.Abs(measuredMin - b.EstimatedRuntime) > Math.Max(30, 0.4 * measuredMin))
                        warn += " — ⚠ Windows' estimate and the measured discharge differ a lot";
                }
                AppLogger.Info("CHECK battery: {0}{1}", string.Join(" · ", parts), warn);
            }
            catch (Exception ex) { AppLogger.Debug($"LogBatteryCheck: {ex.Message}"); }
        }

        /// <summary>The session summary when the app closes: alerts, pages, freezes, battery jumps.</summary>
        private void LogSessionChecks()
        {
            try
            {
                var lines = new List<string>();
                lock (_diagLock)
                {
                    lines.Add($"session {_appStartStopwatch.Elapsed.TotalMinutes:F0} min · {_diagStressCount} stress test(s)");
                    lines.Add(_diagAlerts.Count == 0 ? "alerts: none" : $"alerts ({_diagAlerts.Count}): " + string.Join(" | ", _diagAlerts.TakeLast(15)));
                    if (_diagPages.Count > 0)
                    {
                        var pages = _diagPages.Select(kv => (kv.Key, first: kv.Value[0], later: kv.Value.Skip(1).DefaultIfEmpty(0).Max(), n: kv.Value.Count))
                            .OrderByDescending(x => Math.Max(x.first, x.later)).Take(12);
                        lines.Add("pages (first opening / slowest later, ms): " + string.Join(", ", pages.Select(x => $"{x.Key} {x.first}/{(x.n > 1 ? x.later.ToString() : "—")}")));
                    }
                    lines.Add($"UI freezes over 0.5 s: {UiStallLogger.StallCount - UiStallLogger.SelfTestStallCount} in use ({(UiStallLogger.StallTotalMs - UiStallLogger.SelfTestStallMs) / 1000.0:F1} s)"
                        + $" + {UiStallLogger.SelfTestStallCount} during self-tests ({UiStallLogger.SelfTestStallMs / 1000.0:F1} s), longest {UiStallLogger.LongestStallMs} ms");
                    if (_diagBatteryJumps.Count > 0) lines.Add("battery jumps: " + string.Join(" | ", _diagBatteryJumps.TakeLast(5)));
                    if (_boardLimitSnap != null) lines.Add($"motherboard limit seen: {_boardLimitSnap.FreqMHz:F0} MHz, {(_boardLimitSnap.OnlyOnCharger ? "only on the charger" : _boardLimitSnap.IsPluggedIn ? "on the charger" : "on battery")}");
                }
                AppLogger.Info("CHECK-SUMMARY session:\n  {0}", string.Join("\n  ", lines));
            }
            catch (Exception ex) { AppLogger.Debug($"LogSessionChecks: {ex.Message}"); }
        }
    }
}
