using System;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// When a temperature counts as an alert (toast, sidebar badge, card border, tray balloon).
    /// Outside a stress test: the thresholds from Settings, as before.
    /// During a stress test most laptops pass 90 °C — that is the test working, not a problem. Then the processor threshold
    /// becomes TjMax − 5 (95 °C for TjMax 100), and an alert is raised only when the processor really slows down because of the
    /// heat (thermal throttling) or stays at the threshold for more than 30 s. The graphics card keeps its threshold, with the
    /// same 30 s hold.
    /// </summary>
    public partial class MainWindow
    {
        private DateTime? _cpuHotSinceUtc, _gpuHotSinceUtc;
        private const double StressHotHoldSec = 30;
        private bool _cpuAlertWasOn, _gpuAlertWasOn;
        // the alert state is asked from several places (raw and smoothed temperature): one journal line a minute at most
        private DateTime _cpuAlertLoggedUtc = DateTime.MinValue, _gpuAlertLoggedUtc = DateTime.MinValue;

        // the benchmark loads the processor and the graphics card just as hard: same thresholds (Lenovo / ProBook of 14.12)
        private bool StressTestRunning => _cpuStress.Running || _gpuStress.IsRunning || _psuStress.IsRunning || _benchRunning;

        /// <summary>The processor alert threshold now (°C): the setting, or TjMax − 5 during a stress test.</summary>
        private float CpuAlertThresholdC()
        {
            float warn = SettingsService.Current.TempWarnCpu > 0 ? SettingsService.Current.TempWarnCpu : 90f;
            if (!StressTestRunning) return warn;
            float tj = _tempReader != null ? Math.Clamp((float)_tempReader.EstimatedTjMaxC, 85f, 115f) : 100f;
            return Math.Max(warn, tj - 5f);
        }

        private float GpuAlertThresholdC() => SettingsService.Current.TempWarnGpu > 0 ? SettingsService.Current.TempWarnGpu : 90f;

        /// <summary>True when the processor temperature should be shown as an alert now.</summary>
        private bool IsCpuTempAlert(float tempC)
        {
            bool on = EvalTempAlert(tempC, CpuAlertThresholdC(), ref _cpuHotSinceUtc,
                _lastThrottle?.IsThrottled == true && _lastThrottle.Reason == ThrottleReason.Thermal);
            if (on != _cpuAlertWasOn)
            {
                _cpuAlertWasOn = on;
                if (on && (DateTime.UtcNow - _cpuAlertLoggedUtc).TotalSeconds >= 60 && (_cpuAlertLoggedUtc = DateTime.UtcNow) != default) LogAlert("CPU temperature", $"{tempC:F0} °C (threshold {CpuAlertThresholdC():F0} °C{(StressTestRunning ? ", stress test" : "")})");
            }
            return on;
        }

        /// <summary>True when the graphics card temperature should be shown as an alert now.</summary>
        private bool IsGpuTempAlert(float tempC)
        {
            // an integrated graphics card without its own sensor shows the processor temperature: one alert is enough
            if (_lastTempSnap?.GpuSensorName?.Contains("≈ CPU", StringComparison.Ordinal) == true) return false;
            bool on = EvalTempAlert(tempC, GpuAlertThresholdC(), ref _gpuHotSinceUtc, false);
            if (on != _gpuAlertWasOn)
            {
                _gpuAlertWasOn = on;
                if (on && (DateTime.UtcNow - _gpuAlertLoggedUtc).TotalSeconds >= 60 && (_gpuAlertLoggedUtc = DateTime.UtcNow) != default) LogAlert("GPU temperature", $"{tempC:F0} °C (threshold {GpuAlertThresholdC():F0} °C{(StressTestRunning ? ", stress test" : "")})");
            }
            return on;
        }

        private bool EvalTempAlert(float tempC, float thresholdC, ref DateTime? hotSince, bool thermalThrottle)
        {
            if (!(tempC > 0) || tempC >= 125) { hotSince = null; return false; }
            if (!StressTestRunning)
            {
                hotSince = null;
                return tempC >= thresholdC;
            }
            if (thermalThrottle) return true;
            if (tempC < thresholdC) { hotSince = null; return false; }
            hotSince ??= DateTime.UtcNow;
            return (DateTime.UtcNow - hotSince.Value).TotalSeconds >= StressHotHoldSec;
        }
    }
}
