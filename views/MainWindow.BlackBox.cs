using System;
using System.Threading.Tasks;
using System.Windows;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>The black box next to the stress tests of the page, and the report about a test that was cut short, shown at the next start.</summary>
    public partial class MainWindow
    {
        private System.Windows.Threading.DispatcherTimer? _uiAliveTimer;
        internal bool GameTestRunning;   // the game test keeps its own recording

        /// <summary>Called on every start / stop of a stress test: the recording runs exactly as long as any of them.</summary>
        private void SyncBlackBox()
        {
            try
            {
                if (GameTestRunning || _benchRunning) return;
                bool on = _cpuStress.Running || _gpuStress.IsRunning || _psuStress.IsRunning;
                if (on)
                {
                    BlackBox.Stage = _psuStress.IsRunning ? "Whole system" : _cpuStress.Running && _gpuStress.IsRunning ? "Processor and graphics" : _cpuStress.Running ? "Processor" : "Graphics card";
                    if (!BlackBox.Running) BlackBox.Start("Stress test");
                }
                else if (BlackBox.Running) BlackBox.Stop("stopped");
                WatchUi(on);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "SyncBlackBox"); }
        }

        internal void WatchUi(bool on)
        {
            if (on && _uiAliveTimer == null)
            {
                _uiAliveTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(200) };
                _uiAliveTimer.Tick += (_, _) => BlackBox.UiAlive();
                _uiAliveTimer.Start();
            }
            else if (!on) { _uiAliveTimer?.Stop(); _uiAliveTimer = null; }
        }

        private async Task ShowInterruptedTestAsync()
        {
            try
            {
                var s = await Task.Run(BlackBox.Unfinished);
                if (s == null) return;
                for (int i = 0; i < 120 && !IsVisible; i++) await Task.Delay(250);
                await Task.Delay(800);
                AppLogger.Info("Black box: the test of {0} did not end; last sample {1}", s.Info.Started, s.Last?.Time);
                await BlackBoxWindow.ShowAsync(s, this, () => GameTest_Click(this, new RoutedEventArgs()), s.Info.Test is "Game test" or "Test in the background" ? RepeatStage : null);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ShowInterruptedTestAsync"); }
        }
    }
}
