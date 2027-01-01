using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Windows.Threading;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// A graphics driver installed while SMD Win runs (Windows Update does it by itself on a fresh installation): the name of the card is
    /// read again everywhere. On the Acer Swift of 30.12 the benchmark ran on the Intel card while its header still said "Microsoft Basic
    /// Display Adapter".
    /// </summary>
    public partial class MainWindow
    {
        private DispatcherTimer? _gpuChangeTimer;
        private string? _gpuNamesSeen;
        private bool _gpuChangeBusy;

        /// <summary>Windows says the devices changed: after 5 quiet seconds the graphics cards are compared with the last list.</summary>
        private void ScheduleGpuCheckAfterDeviceChange()
        {
            if (_gpuChangeTimer == null)
            {
                _gpuChangeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                _gpuChangeTimer.Tick += async (_, _) => { _gpuChangeTimer!.Stop(); await CheckGpuChangedAsync(); };
            }
            _gpuChangeTimer.Stop(); _gpuChangeTimer.Start();
        }

        private static string ReadGpuNames()
        {
            var names = new List<string>();
            using var s = WmiHelper.Searcher("SELECT Name FROM Win32_VideoController", TimeSpan.FromSeconds(10));
            using var r = s.Get();
            foreach (ManagementObject o in r) using (o) if (o["Name"]?.ToString()?.Trim() is { Length: > 0 } n) names.Add(n);
            return string.Join(" | ", names.OrderBy(x => x, StringComparer.Ordinal));
        }

        private async Task CheckGpuChangedAsync()
        {
            if (_gpuChangeBusy || _summary == null) return;
            _gpuChangeBusy = true;
            try
            {
                string now = await Task.Run(ReadGpuNames);
                if (now.Length == 0) return;
                // the first time there is no earlier list: what the summary shows is compared
                bool changed = _gpuNamesSeen != null ? now != _gpuNamesSeen : !now.Contains((_summary.GpuName ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
                bool hadNoDriver = GpuPackage.IsBasicDriver(_summary.GpuName ?? "");
                _gpuNamesSeen = now;
                if (!changed) return;
                AppLogger.Info("Graphics card list changed: {0} — the hardware data is read again", now);
                _hwService.ForgetSummary();
                var fresh = await _hwService.GetSystemSummaryAsync();
                _summary = fresh; LastSummary = fresh; _summaryLoadedAt = DateTime.Now;
                PopulateDashboardFromSummary(fresh);
                if (!_benchRunning && _benchComps.Length > 3 && _benchComps[3] != null)
                {
                    _benchGpuAdapters = await Task.Run(() => GpuSuiteBenchmark.Adapters());
                    _benchGpuAdapter = GpuSuiteBenchmark.DefaultAdapterIndex(_benchGpuAdapters);
                    _benchComps[3].Device = BenchGpuName() is { Length: > 0 } n ? n : fresh.GpuName ?? "";
                }
                // the sensor library looks for cards when it opens: without this the new card has no temperature until the next start
                if (hadNoDriver && !AnyStressActive && !_benchRunning) _ = Task.Run(() => _tempReader?.ReinitLhm());
            }
            catch (Exception ex) { AppLogger.Warning(ex, "CheckGpuChanged"); }
            finally { _gpuChangeBusy = false; }
        }
    }
}
