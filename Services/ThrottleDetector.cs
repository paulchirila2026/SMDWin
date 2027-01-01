
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SMDWin.Services
{
    public enum ThrottleReason
    {
        None,           // No throttle
        BdProchot,      // BD PROCHOT — the charger / EC signals overcurrent
        Thermal,        // TJ MAX reached — temperature too high
        PowerLimit,     // PL1/PL2 power limit
        BatterySaver,   // Windows Battery Saver / power plan
        VrThermal,      // VR (voltage regulator) thermal — similar to BD PROCHOT
        Unknown,        // Limited clock but unknown cause
        FixedFrequency,
    }

    public class ThrottleSnapshot
    {
        public float FreqMHz       { get; init; }   // Current frequency
        public float MaxFreqMHz    { get; init; }   // Frecventa maxima (turbo)
        public float FreqRatio     { get; init; }   // 0..1 (1.0 = full speed)
        public bool  IsThrottled   { get; init; }   // true if < 50% of max
        public bool  IsSevere      { get; init; }   // true if < 15% of max (0.4 GHz pattern)
        public ThrottleReason Reason { get; init; }
        public string ReasonLabel  { get; init; } = "";
        public string ReasonDetail { get; init; } = "";
        public bool  IsPluggedIn   { get; init; }
        public float CpuTempC      { get; init; }   // NaN if unknown
        /// <summary>false = the frequency could not be read now; the verdict is based only on temperature.</summary>
        public bool  HasFrequency  { get; init; } = true;
        /// <summary>Turbo is disabled in the Windows power plan (Processor performance boost mode = Disabled) for the current
        /// source (AC / battery). Not throttling: the processor is limited to its base frequency by a setting.</summary>
        public bool  BoostDisabled { get; set; }
        /// <summary>For a board limit (BdProchot): the limit was seen only on the charger, while on battery the processor
        /// reached its normal speed in this session.</summary>
        public bool  OnlyOnCharger { get; init; }

        /// <summary>The same reading, without a verdict of limiting.</summary>
        internal ThrottleSnapshot WithoutLimit() => new()
        {
            FreqMHz = FreqMHz, MaxFreqMHz = MaxFreqMHz, FreqRatio = FreqRatio, Reason = ThrottleReason.None, ReasonLabel = "OK",
            IsPluggedIn = IsPluggedIn, CpuTempC = CpuTempC, HasFrequency = HasFrequency, BoostDisabled = BoostDisabled,
        };
    }

    public sealed class ThrottleDetector : IDisposable
    {
        // ── PerformanceCounters ───────────────────────────────────────────────
        private PerformanceCounter? _pcFreqPct;   // % of Maximum Frequency
        private PerformanceCounter? _pcFreqMHz;   // Processor Frequency (MHz) — the NOMINAL clock, it does not move
        // % Processor Performance: the real clock as a share of the nominal one (above 100 with turbo, below when it slows down).
        // Real MHz = Processor Frequency × this / 100 — what Task Manager shows. Without it the counter "froze" at the base clock
        // (3201 MHz on the iMac) while the processor was actually at 3.4–3.6 GHz.
        private PerformanceCounter? _pcPerfPct;
        private bool _initialized = false;
        private float _baseMHz    = 0f;           // base frequency from WMI (fallback)
        private DateTime _lastThrottleDiagLog = DateTime.MinValue;

        private int _readGate = 0; // 0 = free, 1 = a Read() is running
        private float? _pcLastFreqMHz = null;
        private float _pcMinFreqSeen, _pcMaxFreqSeen;   // the range seen this session (turbo-ceiling rule)
        private readonly System.Collections.Generic.HashSet<int> _pcLearnedFixed = new();
        private readonly System.Collections.Generic.Dictionary<int, int> _pcReinitCounts = new();
        private int    _pcFreqStaleCount = 0;
        private float? _pcReinitFreqMHz = null;
        private float? _pcFixedClockMHz = null;
        private const int PcFreqStaleReinitThreshold = 6; // the same order of magnitude as StaleFreqReinitThreshold in TempReader
        private readonly System.Collections.Generic.Queue<float> _pcLoadHistory = new();
        private const int   PcLoadHistoryMax     = 8;
        private const float PcLoadVarianceMin    = 20f; // % — the same threshold as for LHM

        private DateTime? _lowFreqUnderLoadSince = null;
        private const int SustainedThrottleSeconds = 8;

        private float _observedMaxMHz = 0f;
        // full speed under load seen on each source this session — "only on the charger" needs both sides
        private bool _fullSpeedSeenOnBattery;
        private bool _boardLimitSeenOnAc, _boardLimitSeenOnBattery;
        /// <summary>A board limit: the frequency is at most this, under real load, with a cool processor (0.4 GHz on the HP
        /// Pavilion 15-eg of 12.12: 400 MHz is 16 % of its 2496 MHz base — above the old 15 % "severe" rule, so it was
        /// reported as a harmless power limit).</summary>
        private const float BoardLimitMaxMHz = 1200f;
        private const float BoardLimitMaxRatio = 0.35f;
        private const float BoardLimitCoolC = 65f;

        private static string PT(string en, params object?[] a) => a.Length == 0 ? LiteralTexts.Translate(en) : string.Format(LiteralTexts.Translate(en), a);
        private const float HighLoadForCalibration = 85f;

        private readonly System.Collections.Generic.List<(DateTime t, float freq, float load)> _sustainedSamples = new();
        private const int   StuckWindowSeconds     = 20;
        private const float StuckFreqToleranceMHz  = 60f;   // variation below this = "fixed"
        private const float StuckRatioCeiling      = 0.75f; // below what fraction of the calibrated max it counts as real throttling

        // ── Win32 API for the battery state ─────────────────────────────────
        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS sps);

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte  ACLineStatus;      // 0 = baterie, 1 = AC
            public byte  BatteryFlag;
            public byte  BatteryLifePercent;
            public byte  SystemStatusFlag;  // bit0 = Battery Saver active
            public uint  BatteryLifeTime;
            public uint  BatteryFullLifeTime;
        }

        /// <summary>Maximum junction temperature (°C) for the current processor. The thermal thresholds are computed relative to
        /// it: thermal throttling = temperature near TjMax AND a low frequency (below 90 % of max at TjMax − 3, below 85 % from
        /// TjMax − 10); at TjMax itself, always.</summary>
        public float TjMaxC
        {
            get => _tjMaxC;
            set { if (value >= 70f && value <= 125f) _tjMaxC = value; }
        }
        private float _tjMaxC = 100f;

        private DateTime _boostCheckedUtc = DateTime.MinValue;
        private bool _boostDisabled;
        private bool _boostCheckedForAc;

        /// <summary>The performance counters and the WMI query are created on the first read (<see cref="Read"/>, on a background
        /// thread), not here: the first counter in the process can take a few seconds, and the detector is created with the window.</summary>
        public ThrottleDetector() { }

        /// <summary>No performance counters — only the classification logic (<see cref="Evaluate"/>), for tests.</summary>
        internal ThrottleDetector(float baseMHz)
        {
            _baseMHz = baseMHz;
            _countersDisabled = true;
        }
        private readonly bool _countersDisabled;

        private void TryInit()
        {
            if (_countersDisabled) return;
            try
            {
                _pcFreqPct = new PerformanceCounter(
                    "Processor Information", "% of Maximum Frequency", "_Total", true);
                _pcFreqMHz = new PerformanceCounter(
                    "Processor Information", "Processor Frequency", "_Total", true);
                try
                {
                    _pcPerfPct = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total", true);
                    _pcPerfPct.NextValue();
                }
                catch (Exception ex) { AppLogger.Debug($"ThrottleDetector % Processor Performance: {ex.Message}"); _pcPerfPct = null; }
                // Prime counters
                _pcFreqPct.NextValue();
                _pcFreqMHz.NextValue();
                _initialized = true;
            }
            catch (Exception ex)
            {
                AppLogger.Debug($"ThrottleDetector TryInit counters: {ex.Message}");
                _initialized = false;
            }

            // Base frequency from WMI as a fallback
            try
            {
                using var searcher = SMDWin.Services.WmiHelper.Searcher(
                    "SELECT MaxClockSpeed, Name FROM Win32_Processor", System.TimeSpan.FromSeconds(10));
                using (var __wmiTmp1 = searcher.Get())
                {
                    foreach (var obj in __wmiTmp1)
                {
                    _baseMHz = Convert.ToSingle(obj["MaxClockSpeed"]);
                    break;
                }
                }
            }
            catch (Exception ex) { AppLogger.Debug($"ThrottleDetector TryInit MaxClockSpeed: {ex.Message}"); }
        }

        private void ReinitCounters()
        {
            try { _pcFreqPct?.Dispose(); } catch (Exception ex) { AppLogger.Debug($"ThrottleDetector ReinitCounters dispose _pcFreqPct: {ex.Message}"); }
            try { _pcFreqMHz?.Dispose(); } catch (Exception ex) { AppLogger.Debug($"ThrottleDetector ReinitCounters dispose _pcFreqMHz: {ex.Message}"); }
            try { _pcPerfPct?.Dispose(); } catch (Exception ex) { AppLogger.Debug($"ThrottleDetector ReinitCounters dispose _pcPerfPct: {ex.Message}"); }
            _pcFreqPct = null;
            _pcFreqMHz = null;
            _pcPerfPct = null;
            _initialized = false;
            _pcLastFreqMHz = null;
            _pcFreqStaleCount = 0;
            _pcLoadHistory.Clear();
            TryInit();
        }

        /// <param name="sensorClockMHz">The real core frequency read by the sensors (LibreHardwareMonitor), when available.
        /// It takes precedence over the Windows counters: on many processors (Ryzen, some Intel) the counter always shows the
        /// base frequency and does not see the boost.</param>
        public ThrottleSnapshot? Read(float cpuTempC = float.NaN, float cpuLoadPct = float.NaN, float sensorClockMHz = float.NaN, float powerW = float.NaN)
        {
            if (System.Threading.Interlocked.CompareExchange(ref _readGate, 1, 0) != 0)
                return null;
            try
            {
                return ReadCore(cpuTempC, cpuLoadPct, sensorClockMHz, powerW);
            }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _readGate, 0);
            }
        }

        private ThrottleSnapshot ReadCore(float cpuTempC, float cpuLoadPct, float sensorClockMHz, float powerW)
        {
            if (!_initialized) TryInit();

            // ── Current frequency ─────────────────────────────────────────────
            float freqPct = 0f, freqMHz = 0f, perfPct = 0f;
            try
            {
                if (_pcFreqPct != null) freqPct = _pcFreqPct.NextValue();   // 0..100
                if (_pcFreqMHz != null) freqMHz = _pcFreqMHz.NextValue();
                if (_pcPerfPct != null) perfPct = _pcPerfPct.NextValue();   // 0..~150
            }
            catch (Exception ex)
            {
                // counter invalidated (sleep/resume, performance service restarted): recreated on the next read
                AppLogger.Debug($"ThrottleDetector counters read: {ex.Message}");
                try { _pcFreqPct?.Dispose(); } catch (Exception dex) { AppLogger.Debug(dex.Message); }
                try { _pcFreqMHz?.Dispose(); } catch (Exception dex) { AppLogger.Debug(dex.Message); }
                _pcFreqPct = null; _pcFreqMHz = null;
                _initialized = false;
                freqPct = 0f; freqMHz = 0f;
            }

            float maxMHz = _baseMHz > 0 ? _baseMHz : (freqMHz > 0 ? freqMHz / Math.Max(0.01f, freqPct / 100f) : 0f);

            if (freqMHz <= 0f && freqPct > 0f && maxMHz > 0f)
                freqMHz = maxMHz * (freqPct / 100f);
            // the real clock: nominal × % Processor Performance (see _pcPerfPct)
            if (freqMHz > 0f && perfPct > 1f && perfPct < 300f)
                freqMHz = freqMHz * perfPct / 100f;

            if (freqMHz > 0f)
            {
                _pcLoadHistory.Enqueue(cpuLoadPct);
                while (_pcLoadHistory.Count > PcLoadHistoryMax) _pcLoadHistory.Dequeue();

                if (freqMHz > 0)
                {
                    if (_pcMinFreqSeen <= 0 || freqMHz < _pcMinFreqSeen) _pcMinFreqSeen = freqMHz;
                    if (freqMHz > _pcMaxFreqSeen) _pcMaxFreqSeen = freqMHz;
                }
                if (_pcLastFreqMHz.HasValue && Math.Abs(freqMHz - _pcLastFreqMHz.Value) < 0.5f)
                {
                    _pcFreqStaleCount++;
                    if (_pcFreqStaleCount >= PcFreqStaleReinitThreshold)
                    {
                        bool loadVaries = _pcLoadHistory.Count >= PcLoadHistoryMax
                            && (_pcLoadHistory.Max() - _pcLoadHistory.Min()) >= PcLoadVarianceMin;
                        // at the turbo ceiling (a desktop holding its all-core boost) a steady value is normal — see TempReader
                        bool pcAtCeiling = _pcMaxFreqSeen - _pcMinFreqSeen > 300f && freqMHz >= _pcMaxFreqSeen * 0.95f;
                        bool pcFixedKnown = CpuClockFacts.SteadyClockIsNormal || pcAtCeiling || (_pcFixedClockMHz.HasValue && Math.Abs(freqMHz - _pcFixedClockMHz.Value) < 0.5f);
                        bool pcSurvived = !pcFixedKnown && _pcReinitFreqMHz.HasValue && Math.Abs(freqMHz - _pcReinitFreqMHz.Value) < 0.5f;
                        if (pcSurvived)
                        {
                            _pcFixedClockMHz = freqMHz;
                            AppLogger.Info("ThrottleDetector: frequency stays {0:F0} MHz even after recreating the counters — fixed clock, not a stuck sensor; freeze detection stops while the value does not change", freqMHz);
                        }
                        // the same frequency recreated twice with no effect = a fixed value of this computer (e.g. iMac: always 3201 MHz)
                        int roundedMHz = (int)Math.Round(freqMHz);
                        bool learnedFixed = _pcLearnedFixed.Contains(roundedMHz);
                        if (loadVaries && !pcFixedKnown && !pcSurvived && !learnedFixed)
                        {
                            _pcReinitCounts[roundedMHz] = _pcReinitCounts.GetValueOrDefault(roundedMHz) + 1;
                            if (_pcReinitCounts[roundedMHz] >= 2) _pcLearnedFixed.Add(roundedMHz);
                            _pcReinitFreqMHz = freqMHz;
                            AppLogger.Warning(
                                "ThrottleDetector: freq frozen at {0:F0}MHz (PerformanceCounter) but Load varies ({1:F0}%↔{2:F0}%) — recreating the PerformanceCounters",
                                freqMHz, _pcLoadHistory.Min(), _pcLoadHistory.Max());
                            ReinitCounters();
                            freqPct = 0f; freqMHz = 0f; // the next tick starts clean; this one stays without a reading, better than a broken one
                        }
                        _pcFreqStaleCount = 0;
                    }
                }
                else
                {
                    _pcFreqStaleCount = 0;
                    if (_pcFixedClockMHz.HasValue && Math.Abs(freqMHz - _pcFixedClockMHz.Value) >= 0.5f) _pcFixedClockMHz = null;
                    if (_pcReinitFreqMHz.HasValue && Math.Abs(freqMHz - _pcReinitFreqMHz.Value) >= 0.5f) _pcReinitFreqMHz = null;
                }
                if (freqMHz > 0f) _pcLastFreqMHz = freqMHz;
            }

            // The real frequency from the sensors, when available, replaces the Windows counter. Without it, a counter stuck at a
            // fixed value under variable load (learned fixed clock) says nothing about throttling: it is treated as "no frequency",
            // and the verdict rests on temperature only.
            // Exception: the Windows effective clock (nominal × % Processor Performance, an average over the interval) far below the
            // sensor value — the sensors read an instant per core and can jump 400 ↔ 3800 MHz while the processor really runs at
            // ~600 MHz (ASUS X712 of 14.12, held back by a dead battery). The lower, averaged value is the honest one then.
            bool windowsMuchLower = freqMHz > 0f && perfPct > 1f && float.IsFinite(sensorClockMHz) && sensorClockMHz > freqMHz * 1.6f && freqMHz < 1500f;
            // And the other way round (Acer Nitro of 24.12): with work in short bursts the sensor caught the pauses — 1000 MHz — in seconds whose
            // average was over 2 GHz, and the program blamed the motherboard. The average wins, unless the Windows counter stands still.
            bool windowsMoves = perfPct > 1f && _pcFreqStaleCount == 0 && !_pcFixedClockMHz.HasValue && !_pcLearnedFixed.Contains((int)Math.Round(freqMHz));
            bool sensorCaughtAPause = SensorCaughtAPause(sensorClockMHz, freqMHz, windowsMoves);
            if (float.IsFinite(sensorClockMHz) && sensorClockMHz > 100f && !windowsMuchLower && !sensorCaughtAPause)
            {
                freqMHz = sensorClockMHz;
                freqPct = 0f;
            }
            else if (freqMHz > 0f && _pcFixedClockMHz.HasValue && Math.Abs(freqMHz - _pcFixedClockMHz.Value) < 0.5f)
            {
                freqMHz = 0f;
                freqPct = 0f;
            }

            // ── Starea AC/Baterie ─────────────────────────────────────────────
            bool isPluggedIn    = true;
            bool batterySaverOn = false;
            bool hasBattery     = true;
            try
            {
                if (GetSystemPowerStatus(out var sps))
                {
                    isPluggedIn    = sps.ACLineStatus != 0;   // 1 = mains, 255 = unknown (treated as mains), 0 = battery
                    batterySaverOn = (sps.SystemStatusFlag & 0x01) != 0;
                    hasBattery     = sps.BatteryFlag != 128; // 0x80 = No system battery
                }
            }
            catch (Exception ex) { AppLogger.Debug($"ThrottleDetector GetSystemPowerStatus: {ex.Message}"); }

            bool ac0 = _boardLimitSeenOnAc, bat0 = _boardLimitSeenOnBattery;
            var result = Evaluate(freqMHz, freqPct, cpuTempC, cpuLoadPct, isPluggedIn, batterySaverOn, hasBattery, DateTime.UtcNow);
            if (!BoardLimitHasEvidence(result.Reason == ThrottleReason.BdProchot, cpuLoadPct, powerW, DateTime.UtcNow))
            {
                _boardLimitSeenOnAc = ac0; _boardLimitSeenOnBattery = bat0;
                result = result.WithoutLimit();
            }
            result.BoostDisabled = IsBoostDisabled(isPluggedIn);
            return result;
        }

        internal static bool SensorCaughtAPause(float sensorMHz, float windowsMHz, bool windowsMoves)
            => windowsMoves && float.IsFinite(sensorMHz) && sensorMHz > 100f && windowsMHz > sensorMHz * 1.3f;

        private float _maxPowerUnderLoad; private DateTime? _boardLimitSince;
        /// <summary>A limit of the board is named only when it lasts (5 s in a row) and the processor really uses little power: at 1 GHz it cannot
        /// take more than half of what it takes at full speed (Acer: “1000 MHz” at 25–28 W, 44 W at full speed). true also when there is no limit to judge.</summary>
        internal bool BoardLimitHasEvidence(bool limit, float loadPct, float powerW, DateTime now)
        {
            if (float.IsFinite(powerW) && powerW > _maxPowerUnderLoad && loadPct >= 55f) _maxPowerUnderLoad = powerW;
            if (!limit) { _boardLimitSince = null; return true; }
            if (float.IsFinite(powerW) && _maxPowerUnderLoad >= 15f && powerW > _maxPowerUnderLoad * 0.45f) { _boardLimitSince = null; return false; }
            _boardLimitSince ??= now;
            return (now - _boardLimitSince.Value).TotalSeconds >= 5;
        }

        /// <summary>Turbo disabled in the power plan, for the current source. Re-read at most once every 30 s
        /// (or immediately when the source changes).</summary>
        private bool IsBoostDisabled(bool onAc)
        {
            var now = DateTime.UtcNow;
            if (onAc == _boostCheckedForAc && (now - _boostCheckedUtc).TotalSeconds < 30) return _boostDisabled;
            _boostCheckedUtc = now;
            _boostCheckedForAc = onAc;
            try { _boostDisabled = PowerAdvancedService.GetBoostMode(onAc) == PowerAdvancedService.BoostMode.Disabled; }
            catch (Exception ex) { AppLogger.Debug($"ThrottleDetector boost mode: {ex.Message}"); _boostDisabled = false; }
            return _boostDisabled;
        }

        /// <summary>The verdict for one reading: current frequency (MHz and/or % of max), temperature, load and power state.
        /// Separate from reading the counters so it can be tested.</summary>
        internal ThrottleSnapshot Evaluate(float freqMHz, float freqPct, float cpuTempC, float cpuLoadPct,
            bool isPluggedIn, bool batterySaverOn, bool hasBattery, DateTime now)
        {
            float maxMHz = _baseMHz > 0 ? _baseMHz : (freqMHz > 0 && freqPct > 0 ? freqMHz / Math.Max(0.01f, freqPct / 100f) : 0f);
            if (freqMHz <= 0f && freqPct > 0f && maxMHz > 0f)
                freqMHz = maxMHz * (freqPct / 100f);

            // Without a frequency (counter not ready or just recreated) there is no frequency verdict: a 0 MHz reading does not
            // mean a stopped processor. Only the thermal limit remains, which does not depend on frequency.
            if (freqMHz <= 0f)
            {
                _lowFreqUnderLoadSince = null;
                // without a frequency a drop cannot be seen: thermal throttling only when the temperature really reached TjMax
                bool atLimitNoFreq = !float.IsNaN(cpuTempC) && cpuTempC >= _tjMaxC;
                string noFreqDetail = atLimitNoFreq
                    ? string.Format(
                        LanguageService.S("Throttle", "ThermalDetail",
                            "CPU at {0}°C — TJ MAX reached. Check the thermal paste and clean the heatsink.\nFrequency: {1} MHz ({2}% of max)"),
                        cpuTempC.ToString("F0"), "—", "—")
                    : "";
                return new ThrottleSnapshot
                {
                    FreqMHz      = 0f,
                    MaxFreqMHz   = Math.Max(maxMHz, _observedMaxMHz),
                    FreqRatio    = 1f,
                    IsThrottled  = atLimitNoFreq,
                    IsSevere     = false,
                    Reason       = atLimitNoFreq ? ThrottleReason.Thermal : ThrottleReason.None,
                    ReasonLabel  = atLimitNoFreq ? LanguageService.S("Throttle", "ThermalLabel", "Thermal Throttle") : "OK",
                    ReasonDetail = noFreqDetail,
                    IsPluggedIn  = isPluggedIn,
                    CpuTempC     = cpuTempC,
                    HasFrequency = false,
                };
            }

            // Under heavy load the observed frequency is a better reference than MaxClockSpeed (which on many CPUs is really the
            // base frequency, not the real turbo).
            if (!float.IsNaN(cpuLoadPct) && cpuLoadPct >= HighLoadForCalibration && freqMHz > _observedMaxMHz)
                _observedMaxMHz = freqMHz;
            float effectiveMaxMHz = Math.Max(maxMHz, _observedMaxMHz);

            float ratio = effectiveMaxMHz > 0 ? freqMHz / effectiveMaxMHz : (freqPct / 100f);

            _sustainedSamples.Add((now, freqMHz, cpuLoadPct));
            _sustainedSamples.RemoveAll(s => (now - s.t).TotalSeconds > StuckWindowSeconds);
            bool stuckUnderLoad = false;
            if (effectiveMaxMHz > 0 && _sustainedSamples.Count >= 2
                && (now - _sustainedSamples[0].t).TotalSeconds >= StuckWindowSeconds - 1)
            {
                bool allUnderRealLoad = true;
                float minF = float.MaxValue, maxF = float.MinValue;
                foreach (var smp in _sustainedSamples)
                {
                    if (float.IsNaN(smp.load) || smp.load < 55f) { allUnderRealLoad = false; break; }
                    if (smp.freq < minF) minF = smp.freq;
                    if (smp.freq > maxF) maxF = smp.freq;
                }
                if (allUnderRealLoad && (maxF - minF) <= StuckFreqToleranceMHz
                    && (maxF / effectiveMaxMHz) < StuckRatioCeiling)
                    stuckUnderLoad = true;
            }

            bool isSevere = ratio < 0.15f;   // < 15% → 0.4GHz on a 3.2GHz i5-4570

            var (reason, label, detail) = ClassifyThrottle(
                ratio, isSevere, isPluggedIn, batterySaverOn, cpuTempC, freqMHz, effectiveMaxMHz, cpuLoadPct, stuckUnderLoad, hasBattery, now);

            if (!float.IsNaN(cpuTempC) && cpuTempC >= _tjMaxC - 12f
                && (now - _lastThrottleDiagLog).TotalSeconds >= 1)
            {
                _lastThrottleDiagLog = now;
                AppLogger.Debug("ThrottleDetector: temp={0:F0}°C tjMax={1:F0} load={2:F0}% freq={3:F0}MHz effMax={4:F0}MHz ratio={5:F2} severe={6} stuck={7} → reason={8}",
                    cpuTempC, _tjMaxC, cpuLoadPct, freqMHz, effectiveMaxMHz, ratio, isSevere, stuckUnderLoad, reason);
            }

            return new ThrottleSnapshot
            {
                OnlyOnCharger = reason == ThrottleReason.BdProchot && isPluggedIn && _fullSpeedSeenOnBattery && !_boardLimitSeenOnBattery,
                FreqMHz    = freqMHz,
                MaxFreqMHz = effectiveMaxMHz,
                FreqRatio  = ratio,
                IsThrottled = reason != ThrottleReason.None,
                IsSevere    = isSevere,
                Reason      = reason,
                ReasonLabel = label,
                ReasonDetail = detail,
                IsPluggedIn = isPluggedIn,
                CpuTempC    = cpuTempC,
            };
        }

        private (ThrottleReason, string, string) ClassifyThrottle(
            float ratio, bool severe, bool pluggedIn, bool batterySaver,
            float temp, float freqMHz, float maxMHz, float loadPct, bool stuckUnderLoad,
            bool hasBattery, DateTime now)
        {
            float limitC = _tjMaxC - 3f;    // here the processor surely reduces the frequency
            float hotC   = _tjMaxC - 10f;   // zona fierbinte
            float nearC  = _tjMaxC - 20f;

            // full speed under real load on battery — the comparison behind "only on the charger"
            if (!pluggedIn && !float.IsNaN(loadPct) && loadPct >= 55f && ratio >= 0.60f) _fullSpeedSeenOnBattery = true;

            bool tempInThermalRange = !float.IsNaN(temp) && temp >= hotC;
            if (!severe && ratio >= 0.50f && !stuckUnderLoad && !tempInThermalRange)
            {
                _lowFreqUnderLoadSince = null;
                return (ThrottleReason.None, "OK", "");
            }

            bool lowLoad = !float.IsNaN(loadPct) && loadPct < 55f;

            // Limited by the motherboard (BD PROCHOT and the like): a very low clock under real load while the processor stays
            // cool. Windows Battery Saver is a known, harmless cause on battery and goes first.
            bool boardLimited = !lowLoad && !float.IsNaN(loadPct) && freqMHz > 0f
                && (severe || (freqMHz <= BoardLimitMaxMHz && ratio < BoardLimitMaxRatio))
                && (float.IsNaN(temp) || temp < Math.Min(nearC, BoardLimitCoolC));
            if (boardLimited && !(batterySaver && !pluggedIn))
            {
                if (pluggedIn) _boardLimitSeenOnAc = true; else _boardLimitSeenOnBattery = true;
                return (ThrottleReason.BdProchot, PT("Probably limited by the motherboard"), BoardLimitDetail(freqMHz, temp, pluggedIn, hasBattery));
            }

            // Thermal = hot AND a low frequency. Modern processors (Ryzen, recent Intel) climb by themselves close to TjMax and hold
            // the maximum frequency there — that is normal operation, not throttling. Near the limit (TjMax − 3) a small drop is
            // enough (below 90 % of the maximum seen under load); in the hot zone below it, a clear one (below 85 %).
            // At TjMax itself it counts anyway.
            if (!float.IsNaN(temp) && (temp >= _tjMaxC || (temp >= limitC && ratio < 0.90f) || (temp >= hotC && ratio < 0.85f)))
            {
                // "TJ MAX reached" was said from TjMax − 10 on (ASUS of 28.12: 94–97 °C, limit 100)
                string detail = string.Format(
                    temp >= _tjMaxC
                        ? LanguageService.S("Throttle", "ThermalDetail",
                            "CPU at {0}°C — TJ MAX reached. Check the thermal paste and clean the heatsink.\nFrequency: {1} MHz ({2}% of max)")
                        : LanguageService.S("Throttle", "ThermalHotDetail",
                            "CPU at {0}°C, close to its limit, and the clock dropped. Check the thermal paste and clean the heatsink.\nFrequency: {1} MHz ({2}% of max)"),
                    temp.ToString("F0"), freqMHz.ToString("F0"), (ratio * 100).ToString("F0"));
                return (ThrottleReason.Thermal, LanguageService.S("Throttle", "ThermalLabel", "Thermal Throttle"), detail);
            }

            if (!float.IsNaN(temp) && temp >= nearC && severe)
            {
                string detail = string.Format(
                    LanguageService.S("Throttle", "ThermalNearDetail",
                        "CPU at {0}°C — near TJ MAX. Risk of thermal throttling.\nFrequency: {1} MHz ({2}% of max)"),
                    temp.ToString("F0"), freqMHz.ToString("F0"), (ratio * 100).ToString("F0"));
                return (ThrottleReason.Thermal, LanguageService.S("Throttle", "ThermalNearLabel", "Thermal (near TJ)"), detail);
            }

            // hot, but the clock is at its normal level: no limiting
            if (!severe && ratio >= 0.50f && !stuckUnderLoad)
            {
                _lowFreqUnderLoadSince = null;
                return (ThrottleReason.None, "OK", "");
            }

            if (lowLoad) { _lowFreqUnderLoadSince = null; return (ThrottleReason.None, "OK", ""); }

            // Battery Saver / on battery
            if (batterySaver || (!pluggedIn && ratio < 0.40f))
            {
                string detail = pluggedIn
                    ? LanguageService.S("Throttle", "BatterySaverPluggedDetail",
                        "Windows Battery Saver is active — limiting the processor.\nDisable Battery Saver from Settings → System → Power.")
                    : LanguageService.S("Throttle", "BatterySaverUnpluggedDetail",
                        "On battery, and a restrictive power plan is limiting the frequency.\nPlug in the charger or switch to Performance mode.");
                return (ThrottleReason.BatterySaver, LanguageService.S("Throttle", "BatterySaverLabel", "Battery Saver"), detail);
            }

            // Power Limit PL1/PL2 — reached here only with real load (>=55%)
            if (!severe && ratio < 0.50f)
            {
                _lowFreqUnderLoadSince ??= now;
                double sustainedSec = (now - _lowFreqUnderLoadSince.Value).TotalSeconds;
                if (sustainedSec < SustainedThrottleSeconds)
                    return (ThrottleReason.None, "OK", "");

                string detail = string.Format(
                    LanguageService.S("Throttle", "PowerLimitDetail",
                        "CPU limited to {0}% of max frequency, under real load ({1}% load), for {2}s.\nPower Limit (PL1/PL2) set by BIOS or Windows.\nNormal under sustained workload — no action needed."),
                    (ratio * 100).ToString("F0"), loadPct.ToString("F0"), sustainedSec.ToString("F0"));
                return (ThrottleReason.PowerLimit, LanguageService.S("Throttle", "PowerLimitLabel", "Power Limit"), detail);
            }

            if (stuckUnderLoad)
            {
                string detail = string.Format(
                    LanguageService.S("Throttle", "FixedFreqDetail",
                        "CPU locked at {0} MHz ({1}% of the observed maximum), with no variation, under real load ({2}% load) for at least {3}s.\nTurbo never kicks in — Power Limit (PL1/PL2) or thermal throttling that doesn't drop below the usual 50% threshold.\nAfter cooling down, the frequency should become variable again."),
                    freqMHz.ToString("F0"), (ratio * 100).ToString("F0"), loadPct.ToString("F0"), StuckWindowSeconds.ToString());
                return (ThrottleReason.FixedFrequency, LanguageService.S("Throttle", "FixedFreqLabel", "Fixed frequency (turbo locked)"), detail);
            }
            // Not on the Power Limit branch (either the ratio is fine, or we already left above) — reset the timer, so the next
            // episode starts from zero, not from an old leftover.
            _lowFreqUnderLoadSince = null;

            // Severe but without temperature + on battery
            if (severe && !pluggedIn)
            {
                string detail = string.Format(
                    LanguageService.S("Throttle", "BatteryLimitedDetail",
                        "Severe frequency drop ({0} MHz) on battery.\nBattery Saver or an aggressive power plan.\nPlug in the charger."),
                    freqMHz.ToString("F0"));
                return (ThrottleReason.BatterySaver, LanguageService.S("Throttle", "BatteryLimitedLabel", "Battery limited"), detail);
            }

            // Fallback sever
            if (severe)
            {
                string detail = string.Format(
                    LanguageService.S("Throttle", "UnknownDetail",
                        "Frequency: {0} MHz ({1}% of max)\nUnknown cause. Possibly VR Thermal or external PROCHOT."),
                    freqMHz.ToString("F0"), (ratio * 100).ToString("F0"));
                return (ThrottleReason.Unknown, LanguageService.S("Throttle", "UnknownLabel", "Throttle (unknown)"), detail);
            }

            return (ThrottleReason.None, "OK", "");
        }

        /// <summary>The explanation for a board limit: what is happening, the likely causes for the current situation (only on
        /// the charger / on the charger / on battery / a desktop), and the checks in order, cheapest first.</summary>
        /// <summary>The battery reports 0 % and no capacity on the charger (set by the battery page / checks). Many laptops then
        /// keep the processor slow even on the charger (ASUS X712, ThinkPad T570 of 14.12).</summary>
        public static bool BatteryUnresponsive { get; set; }

        private string BoardLimitDetail(float freqMHz, float temp, bool pluggedIn, bool hasBattery)
        {
            string t = float.IsNaN(temp) ? "—" : $"{temp:F0} °C";
            string what = PT("The processor runs at {0} MHz under load while it stays cool ({1}). The temperature is not the cause; probably the motherboard asks it to slow down (BD PROCHOT). This is worked out from the clock, the load and the power, not read as a signal.", freqMHz.ToString("F0"), t);
            string causes;
            if (BatteryUnresponsive)
                causes = PT("The battery does not respond (probably dead). Many laptops keep the processor slow when the battery cannot help the charger — a new battery usually brings back the normal speed.");
            else if (!hasBattery)
                causes = PT("Possible causes: the power circuit on the motherboard or the BIOS settings.");
            else if (pluggedIn && _fullSpeedSeenOnBattery && !_boardLimitSeenOnBattery)
                causes = PT("It happens only on the charger: on battery the processor reached its normal speed. Possible causes: the charger is not recognised (not original, too little power, damaged cable or centre pin), the power jack or the charging circuit on the motherboard.");
            else if (pluggedIn && _boardLimitSeenOnBattery)
                causes = PT("It happens both on the charger and on battery. Possible causes: the power circuit on the motherboard, the battery or the BIOS settings.");
            else if (pluggedIn)
                causes = PT("On the charger, possible causes: the charger is not recognised (not original, too little power, damaged cable or centre pin), the power jack or the charging circuit on the motherboard. Worth comparing: the same load on battery.");
            else if (_boardLimitSeenOnAc)
                causes = PT("It happens both on the charger and on battery. Possible causes: the power circuit on the motherboard, the battery or the BIOS settings.");
            else
                causes = PT("On battery, possible causes: a worn or unrecognised battery, or power-saving settings in the BIOS.");
            string steps = hasBattery
                ? PT("Checks, in order: another original charger with the right power → the power jack → a test with the battery disconnected → the manufacturer's diagnostics → a BIOS update.")
                : PT("Checks: the BIOS settings and a BIOS update, then the power supply.");
            return what + "\n" + causes + "\n" + steps;
        }

        public void Dispose()
        {
            _pcFreqPct?.Dispose();
            _pcFreqMHz?.Dispose();
            _pcPerfPct?.Dispose();
        }
    }
}
