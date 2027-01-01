using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// Why SMD Win stopped a stress test by itself. The notice was a toast of 8 seconds: whoever was not in front of the PC found a
    /// stopped test and no reason. Now the reason stays on Temp &amp; Stress until it is closed or another test starts, and it is
    /// also in the notifications, in the Tools history and in the PDF report.
    /// </summary>
    public partial class MainWindow
    {
        /// <param name="Part">"CPU" / "GPU"; "" when the temperature could not be read any more.</param>
        internal sealed record StressStopInfo(DateTime When, string Part, float TempC, float LimitC, double AfterSec)
        {
            public bool Hot => Part.Length > 0;
        }

        private StressStopInfo? _stressStop;
        private readonly List<StressStopInfo> _stressStops = new();   // of this session, for the PDF

        /// <summary>How long the running test has been going (the oldest of its parts).</summary>
        private double StressElapsedSec()
        {
            var starts = new List<DateTime>();
            if (_cpuStress.Running && (_cpuStress.StartedUtc ?? _cpuStressStartUtc) is DateTime c) starts.Add(c);
            if (_gpuStress.IsRunning && (_gpuStress.StartedUtc ?? _gpuStressStartUtc) is DateTime g) starts.Add(g);
            if (_psuStress.IsRunning && _psuStress.StartedUtc is DateTime p) starts.Add(p);
            return starts.Count == 0 ? 0 : Math.Max(0, (DateTime.UtcNow - starts.Min()).TotalSeconds);
        }

        private static string StopAfter(double sec) => sec < 60 ? $"{sec:0} s" : $"{(int)sec / 60} min {(int)sec % 60:00} s";

        /// <summary>"Stopped at 14:36 after 2 min 05 s, to protect the computer: the processor reached 100 °C …"</summary>
        private static (string Title, string Text) StressStopTexts(StressStopInfo s)
        {
            string time = s.When.ToString("HH:mm"), after = StopAfter(s.AfterSec);
            if (!s.Hot)
                return (PT("The stress test was stopped: the temperature could not be read"),
                        string.Format(PT("Stopped at {0}, after {1}. The processor temperature was missing for 30 seconds, and a test is not left running without it."), time, after));
            string part = s.Part == "CPU" ? PT("Processor") : PT("Graphics card");
            return (string.Format(PT("The stress test was stopped for safety: {0} at {1}"), part, TempUnit.Fmt(s.TempC, space: true)),
                    string.Format(PT("Stopped at {0}, after {1}. The safety stop is at {2}: 10 degrees above the limit in Settings ({3}). It is not a fault of the test: check the fan, the dust and the thermal paste, then try again."),
                        time, after, TempUnit.Fmt(s.LimitC + StressThermalMarginC, space: true), TempUnit.Fmt(s.LimitC, space: true)));
        }

        private void NoteStressStop(StressStopInfo s)
        {
            _stressStop = s;
            lock (_stressStops) { _stressStops.Add(s); if (_stressStops.Count > 50) _stressStops.RemoveAt(0); }
            var (title, text) = StressStopTexts(s);
            try { NotificationCenter.Add(NotifCategory.Temperature, NotifSeverity.Warning, title + " · " + text, "stress-stop|" + s.When.Ticks); }
            catch (Exception ex) { AppLogger.Debug($"Stress stop notification: {ex.Message}"); }
            ToolActivityLog.Add("Stress test", title, "warn");
            UpdateStressStopCard();
        }

        /// <summary>Draws the card again (also after a language change).</summary>
        private void UpdateStressStopCard()
        {
            try
            {
                if (FindName("StressStopCard") is not Border card) return;
                if (_stressStop is not { } s) { card.Visibility = Visibility.Collapsed; return; }
                var (title, text) = StressStopTexts(s);
                SetPlanText("TxtStressStopTitle", title);
                SetPlanText("TxtStressStopText", text);
                if (FindName("BtnStressStopClose") is FrameworkElement x) x.ToolTip = PT("Close");
                card.Visibility = Visibility.Visible;
            }
            catch (Exception ex) { AppLogger.Debug($"UpdateStressStopCard: {ex.Message}"); }
        }

        internal void HideStressStop()
        {
            if (_stressStop == null) return;
            _stressStop = null;
            UpdateStressStopCard();
        }

        /// <summary>For the PDF: the safety stops of this session, one sentence ("" = none).</summary>
        private string StressStopsForPdf()
        {
            List<StressStopInfo> all;
            lock (_stressStops) all = new(_stressStops);
            if (all.Count == 0) return "";
            var l = all[^1];
            string last = l.Hot
                ? $"the {(l.Part == "CPU" ? "processor" : "graphics card")} reached {TempUnit.Fmt(l.TempC, 0, true)} at {l.When:HH:mm}, {StopAfter(l.AfterSec)} after the start (safety stop at {TempUnit.Fmt(l.LimitC + StressThermalMarginC, 0, true)})"
                : $"the processor temperature could not be read for 30 s ({l.When:HH:mm})";
            return all.Count == 1 ? $"SMD Win stopped the test: {last}." : $"SMD Win stopped the test {all.Count} times; the last time {last}.";
        }
    }
}
