using System;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SMDWin.Services;

namespace SMDWin.Views
{
    public partial class SplashWindow : Window
    {
        private readonly DispatcherTimer _failsafe = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        private bool _closed;

        public SplashWindow()
        {
            InitializeComponent();

            // The WPF-UI resources (fonts/styles) — the splash is the first window created, before MainWindow calls Apply() on its
            // pages. (only when the splash is on the app thread — on its separate thread the app resources are not touched)
            if (System.Windows.Application.Current?.Dispatcher.CheckAccess() == true)
            {
                try { Wpf.Ui.Appearance.ApplicationThemeManager.Apply(this); }
                catch (Exception ex) { AppLogger.Debug($"SplashWindow theme apply: {ex.Message}"); }
            }

            try { TxtStatus.Text = LanguageService.S("Splash", "Starting"); }
            catch (Exception ex) { AppLogger.Debug($"SplashWindow localization: {ex.Message}"); }

            try
            {
                int b = SMDWin.Services.AppVersionInfo.Build;
                TxtFooter.Text = SMDWin.Services.AppVersionInfo.Number + (b > 0 ? $" · build {b}" : "");
            }
            catch (Exception ex) { AppLogger.Debug($"SplashWindow footer: {ex.Message}"); }

            SetProgress(0);

            // the splash animations:
            //   • entry: the central block rises 8 px and fades in over ~450 ms
            //   • the logo fills with the real progress, smoothly (see SetProgress)
            StartSplashAnimations();

            StartupProgress.StepChanged += OnStepChanged;
            StartupProgress.Ready += OnReady;
            StartupProgress.WindowShown += OnWindowShown;
            Closed += (_, _) =>
            {
                _closed = true;
                StartupProgress.StepChanged -= OnStepChanged;
                StartupProgress.Ready -= OnReady;
                StartupProgress.WindowShown -= OnWindowShown;
                _failsafe.Stop();
            };

            // Failsafe (30 s): if a real start-up step hangs (e.g. WMI timeout), the user is not kept in front of a splash that
            // never closes.
            _failsafe.Tick += (_, _) =>
            {
                _failsafe.Stop();
                AppLogger.Warning(new TimeoutException("Splash failsafe triggered"), "SplashWindow: start-up took over 30 s, the splash closes anyway");
                OnReady();
            };
            _failsafe.Start();
        }

        private void StartSplashAnimations()
        {
            try
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                CenterBlock.Opacity = 0;
                CenterBlock.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)) { EasingFunction = ease });
                CenterShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
                    new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(450)) { EasingFunction = ease });
                if (SMDWin.Services.SettingsService.Current.EnableAnimations)
                    SplashLogo.BeginAnimation(SmdLogo.PulseProgressProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600))
                        { BeginTime = TimeSpan.FromMilliseconds(200), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
                else SplashLogo.PulseProgress = 1;
            }
            catch (Exception ex) { AppLogger.Debug($"SplashWindow intro animation: {ex.Message}"); }

        }

        // ===================== PROGRES =====================

        private void OnStepChanged(StartupStep step, string message)
        {
            if (_closed) return;
            Dispatcher.Invoke(() =>
            {
                TxtStatus.Text = message;

                // Real progress: each step is worth 1/N of the bar; while the current step is active, half a segment is added so the bar
                // does not look stuck at a fixed value for the whole step.
                int current = (int)step;
                SetProgress((current + 0.5) / 4.0 * 100.0);
            });
        }

        /// <summary>
        /// Shows the real progress (0–100) on the logo's dial.
        /// </summary>
        internal void SetProgress(double percent)
        {
            percent = Math.Max(0, Math.Min(100, percent));
            AnimateLogoTo(percent);
        }

        private double _logoTarget = -1;

        /// <summary>
        /// The logo follows the progress without visible steps: it glides to the new value, then keeps creeping slowly towards
        /// the next step (never reaching it) — a step such as PawnIO can last a while, and the logo must not look stuck.
        /// </summary>
        private void AnimateLogoTo(double percent)
        {
            try
            {
                double target = percent / 100.0 * SmdLogo.SegmentCount;
                if (Math.Abs(target - _logoTarget) < 0.01) return;
                _logoTarget = target;
                if (!SMDWin.Services.SettingsService.Current.EnableAnimations) { SplashLogo.Level = target; return; }
                // glide to the value (0.7 s), then creep a quarter of a step further over 12 s
                double creepTo = Math.Min(SmdLogo.SegmentCount - 0.3, target + SmdLogo.SegmentCount / 4.0 * 0.45);
                var anim = new DoubleAnimationUsingKeyFrames();
                anim.KeyFrames.Add(new EasingDoubleKeyFrame(target, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(percent >= 100 ? 350 : 700)),
                    new CubicEase { EasingMode = EasingMode.EaseOut }));
                if (percent < 100)
                    anim.KeyFrames.Add(new EasingDoubleKeyFrame(creepTo, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(12700)),
                        new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                SplashLogo.BeginAnimation(SmdLogo.LevelProperty, anim, HandoffBehavior.SnapshotAndReplace);
            }
            catch (Exception ex) { AppLogger.Debug($"SplashWindow logo progress: {ex.Message}"); }
        }

        private void OnReady()
        {
            if (_closed) return;
            Dispatcher.Invoke(() =>
            {
                if (_closed) return;
                SetProgress(100);
                try { TxtStatus.Text = LanguageService.S("Splash", "Ready"); }
                catch (Exception ex) { AppLogger.Debug($"SplashWindow.OnReady localization: {ex.Message}"); }

                // The program appears behind the splash: the splash stays on top, and leaves only after the program is drawn
                // (OnWindowShown). If that signal does not come, it leaves by itself.
                Topmost = true;
                _readyAt = Environment.TickCount64;
                var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
                wait.Tick += (_, _) => { wait.Stop(); Leave(); };
                wait.Start();
            });
        }

        private long _readyAt;
        private bool _leaving;

        private void OnWindowShown()
        {
            if (_closed) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_closed || _leaving) return;
                // the dial needs a moment to reach the top (0.35 s) before the picture closes
                long since = _readyAt == 0 ? 0 : Environment.TickCount64 - _readyAt;
                var rest = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Clamp(480 - since, 1, 480)) };
                rest.Tick += (_, _) => { rest.Stop(); Leave(); };
                rest.Start();
            }));
        }

        /// <summary>
        /// The end of the splash, over the program that is already open: with animations on, it closes like an old television — the
        /// picture folds into a bright line, the line shrinks to a point. With animations off (slow PCs) it only fades away.
        /// The picture is frozen first (BitmapCache), so the movement is a single scaled texture and stays smooth.
        /// </summary>
        private void Leave()
        {
            if (_closed || _leaving) return;
            _leaving = true;
            try
            {
                if (!SMDWin.Services.SettingsService.Current.EnableAnimations)
                {
                    var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180));
                    fade.Completed += (_, _) => CloseNow();
                    Stage.BeginAnimation(OpacityProperty, fade);
                    return;
                }
                SplashLogo.BeginAnimation(SmdLogo.LevelProperty, null);
                SplashLogo.Level = SmdLogo.SegmentCount;
                RootPanel.CacheMode = new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX);

                var fold = TimeSpan.FromMilliseconds(230);
                var shrink = TimeSpan.FromMilliseconds(180);
                const double line = 0.009;   // 300 px high → a line of just under 3 px
                var y = new DoubleAnimation(1, line, fold) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
                var x = new DoubleAnimation(1, 0, shrink) { BeginTime = fold + TimeSpan.FromMilliseconds(40), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
                var light = new DoubleAnimation(0, 1, fold) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
                x.Completed += (_, _) => CloseNow();
                Flash.BeginAnimation(OpacityProperty, light);
                StageScale.BeginAnimation(ScaleTransform.ScaleYProperty, y);
                StageScale.BeginAnimation(ScaleTransform.ScaleXProperty, x);
            }
            catch (Exception ex) { AppLogger.Debug($"SplashWindow.Leave: {ex.Message}"); CloseNow(); }
        }

        private void CloseNow()
        {
            try { if (!_closed) Close(); }
            catch (Exception ex) { AppLogger.Debug($"SplashWindow.Close: {ex.Message}"); }
        }
    }
}
