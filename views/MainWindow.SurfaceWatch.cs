using System;
using System.Linq;
using System.Threading;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// Surface Scan watchdog (S131, idea from SSD Sentinel). Every minute during the scan the disk's SMART is read again:
    ///   • too hot (HDD ≥ 55 °C, SSD ≥ 70 °C) → the scan pauses until the disk cools by 5 °C, then goes on;
    ///   • 8 or more sectors reallocated since the scan began → the scan stops: the disk is failing while being read, and
    ///     reading on would only wear it further — the data should be copied off first.
    /// Disks without SMART (USB sticks, some adapters) are scanned as before.
    /// </summary>
    public partial class MainWindow
    {
        private string? _surfaceWatchStop;

        private sealed class SurfaceWatch
        {
            public readonly string Device;
            public readonly int HotC;
            public long BaseRealloc = -1;
            public bool NoSmart;
            private readonly System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew();
            public SurfaceWatch(string device, bool hdd) { Device = device; HotC = hdd ? 55 : 70; }
            public bool Due
            {
                get
                {
                    if (NoSmart || _sw.Elapsed.TotalSeconds < 60) return false;
                    _sw.Restart();
                    return true;
                }
            }
        }

        /// <summary>The reallocation limit and the cooling margin, kept here so the tests can check the decision.</summary>
        internal const int SurfaceReallocStop = 8, SurfaceCoolMargin = 5;

        /// <summary>The decision for one reading: "go", "pause" or "stop".</summary>
        internal static string SurfaceWatchDecision(int tempC, int hotC, long realloc, long baseRealloc)
        {
            if (baseRealloc >= 0 && realloc >= 0 && realloc - baseRealloc >= SurfaceReallocStop) return "stop";
            if (tempC > 0 && tempC >= hotC) return "pause";
            return "go";
        }

        private static (int TempC, long Realloc, bool Ok) ReadSurfaceWatch(string device)
        {
            try
            {
                if (!SmartctlService.IsAvailable) return (-1, -1, false);
                var r = SmartctlService.ReadAsync(device, forceFresh: true).GetAwaiter().GetResult();
                if (!r.Success) return (-1, -1, false);
                int t = r.TemperatureCelsius.HasValue ? (int)Math.Round(r.TemperatureCelsius.Value) : -1;
                long realloc = r.IsNvme ? (r.NvmeMediaErrors ?? -1)
                             : r.AtaAttributes.FirstOrDefault(a => a.Id == 5)?.RawValue ?? -1;
                return (t, realloc, true);
            }
            catch (Exception ex) { AppLogger.Debug("Surface watchdog read: " + ex.Message); return (-1, -1, false); }
        }

        /// <summary>Called from the scan thread once a minute. False = stop the scan (the reason is in _surfaceWatchStop).</summary>
        private bool SurfaceWatchCheck(SurfaceWatch w, CancellationToken ct)
        {
            var (t, realloc, ok) = ReadSurfaceWatch(w.Device);
            if (!ok) { if (w.BaseRealloc < 0) w.NoSmart = true; return true; }
            if (w.BaseRealloc < 0) { w.BaseRealloc = realloc; }
            string d = SurfaceWatchDecision(t, w.HotC, realloc, w.BaseRealloc);
            if (d == "stop")
            {
                _surfaceWatchStop = PT("✕ The scan was stopped: {0} sectors were reallocated while reading. The disk is failing — copy the data off it first.", (realloc - w.BaseRealloc).ToString());
                AppLogger.Warning($"Surface Scan watchdog: reallocated {w.BaseRealloc} → {realloc}, scan stopped");
                return false;
            }
            if (d == "pause")
            {
                AppLogger.Info($"Surface Scan watchdog: {t} °C ≥ {w.HotC} °C, pausing to cool down");
                while (!ct.IsCancellationRequested && t >= w.HotC - SurfaceCoolMargin)
                {
                    int shown = t;
                    Dispatcher.InvokeAsync(() => { if (TxtSurfaceStatus != null) TxtSurfaceStatus.Text = PT("Paused: the disk is at {0} °C — waiting for it to cool down", shown.ToString()); });
                    for (int i = 0; i < 20 && !ct.IsCancellationRequested; i++) Thread.Sleep(1000);
                    var again = ReadSurfaceWatch(w.Device);
                    if (!again.Ok) break;
                    t = again.TempC;
                    if (SurfaceWatchDecision(-1, w.HotC, again.Realloc, w.BaseRealloc) == "stop") return SurfaceWatchCheck(w, ct);
                }
                Dispatcher.InvokeAsync(() => { if (TxtSurfaceStatus != null) TxtSurfaceStatus.Text = LanguageService.S("Common", "Scanning"); });
            }
            return true;
        }
    }
}
