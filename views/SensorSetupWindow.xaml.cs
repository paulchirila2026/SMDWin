using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// The welcome window that offers the sensor driver (PawnIO). It only asks: "Install" closes it and the main window installs the
    /// driver in the background, with the progress in the title bar. It opens by itself once; after "Not now" the title-bar button
    /// and Settings remain. When an install fails it opens again with the reason and "Try again".
    /// </summary>
    public partial class SensorSetupWindow : Window
    {
        /// <summary>True when "Install" was pressed. The install runs in the main window, after this one closes.</summary>
        public bool InstallChosen { get; private set; }

        /// <summary><paramref name="failed"/>: why the last try did not work (null = the first question).</summary>
        public SensorSetupWindow(string? failed = null)
        {
            InitializeComponent();
            if (SettingsService.Current.EnableAnimations) Opacity = 0;
            PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };

            string theme = SettingsService.Current.ThemeName == "Auto" ? ThemeManager.ResolveAuto() : SettingsService.Current.ThemeName;
            SourceInitialized += (_, _) =>
            {
                var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                ThemeManager.ApplyTitleBarColor(handle, theme);
                if (ThemeManager.Themes.TryGetValue(ThemeManager.Normalize(theme), out var t))
                    ThemeManager.SetCaptionColor(handle, t["BgDark"]);
            };
            ThemeManager.Apply(theme, Resources);

            try
            {
                ApplyLocalizedText();
                ApplyButtons();
                LoadLogo();
                ChkTemporary.Content = MainWindow.PT("Remove the driver when SMD Win closes");
                ChkTemporary.ToolTip = MainWindow.PT("For PCs that come in for service: nothing stays behind. It is put back at the next start.");
                ChkTemporary.IsChecked = SettingsService.Current.SensorDriverRemoveOnExit;
                if (failed != null) ShowFailed(failed);
                if (ThemeManager.IsLight(ThemeManager.Normalize(theme))) SoftenGlowForLight();
            }
            catch (Exception ex) { AppLogger.Warning(ex, "SensorSetupWindow init"); }

            Loaded += (_, _) => Opening();
            Closed += (_, _) => { try { AboutWindow.StopLogoAnimation(SetupLogo); } catch (Exception ex) { AppLogger.Debug($"SensorSetup logo stop: {ex.Message}"); } };
        }

        private static string S(string key, string en) => LanguageService.S("SensorSetup", key, en);

        private void ApplyLocalizedText()
        {
            TxtTitle.Text = S("Welcome", "Welcome");
            TxtSubtitle.Text = S("Subtitle2", "One small step and the sensors come alive");
            TxtPoint1.Text = S("Chip1", "Temperatures");
            TxtPoint2.Text = S("Chip2", "Fan speeds");
            TxtPoint3.Text = S("Chip3", "Voltages & power");
            TxtCardTitle.Text = S("CardTitle2", "PawnIO sensor driver");
            TxtCardText.Text = S("CardText3", "Digitally signed · open source · installed in a few seconds, in the background");
            TxtWhatIs.Text = S("WhatIs", "What is this?");
            TxtDetails.Text = DetailsText();
        }

        private static string DetailsText() => S("Details", "The driver is called PawnIO. It is digitally signed and lets SMD Win read the processor and motherboard sensors safely. It replaces the older WinRing0 driver, which antivirus programs flag as a known weakness (CVE-2020-14979). Without it, SMD Win still works, but temperatures come from a limited source and voltages and fans are not shown. You can install it later from Settings.");

        private void ApplyButtons()
        {
            BtnNotNow.Content = S("NotNow", "Not now");
            BtnInstall.Content = S("Install", "Install (recommended)");
            BtnClose.ToolTip = LanguageService.S("About", "Close", "Close") + " (Esc)";
        }

        /// <summary>The live logo: the About animation when animations are on, otherwise drawn full and still.</summary>
        private void LoadLogo()
        {
            if (SettingsService.Current.EnableAnimations) return;   // started in Opening()
            SetupLogo.Level = SmdLogo.SegmentCount;
            SetupLogo.PulseProgress = 1;
        }

        /// <summary>On Light the glow at the top is kept at about half, as in About.</summary>
        private void SoftenGlowForLight()
        {
            var mask = new RadialGradientBrush();
            mask.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x20, 0, 0, 0), 0));
            mask.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x12, 0, 0, 0), 0.35));
            mask.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x07, 0, 0, 0), 0.65));
            mask.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x00, 0, 0, 0), 1));
            mask.Freeze();
            HeroGlow.OpacityMask = mask;
        }

        /// <summary>A short fade and a slight growth when it opens (only with animations on).</summary>
        private void Opening()
        {
            if (!SettingsService.Current.EnableAnimations) return;
            try { AboutWindow.PlayLogoAnimation(SetupLogo, "Heartbeat"); }
            catch (Exception ex) { AppLogger.Debug($"SensorSetup logo animation: {ex.Message}"); }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var grow = new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease };
            CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        }

        // ── Steps ─────────────────────────────────────────────────────────────────────────────────────────────

        private void ShowFailed(string why)
        {
            PanelChecks.Visibility = Visibility.Collapsed;
            PanelProgress.Visibility = Visibility.Visible;
            TxtProgress.Text = S("Failed", "The driver could not be installed.");
            TxtProgress.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "StatusCheckBrush");
            TxtProgressSub.Text = why.Length > 0 ? why : S("LaterNote", "You can install it later from Settings.");
            BtnInstall.Content = S("TryAgain", "Try again");
            BtnNotNow.Content = S("Close", "Close");
        }

        private void BtnInstall_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.Current.SensorDriverRemoveOnExit = ChkTemporary.IsChecked == true;
            InstallChosen = true;
            Close();
        }

        private void BtnNotNow_Click(object sender, RoutedEventArgs e) => Close();

        private void BtnWhatIs_Click(object sender, RoutedEventArgs e)
        {
            TxtDetails.Text = DetailsText();
            TxtDetails.Visibility = TxtDetails.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }

        private void TitleBar_DragMove(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove();
        }
    }
}
