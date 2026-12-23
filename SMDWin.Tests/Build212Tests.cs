using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SMDWin.Models;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>Build 212: nothing of the Metal style stays behind when another one is chosen.</summary>
    public class Build212Tests
    {
        [Fact]
        public void AfterMetal_TheTitleBarIsEmptyAgain()
        {
            Exception? error = null;
            var t = new Thread(() =>
            {
                string style0 = SettingsService.Current.ThemeStyle;
                try
                {
                    foreach (string next in new[] { "Blue", "Sections", "Duotone" }) foreach (string theme in new[] { "Dark", "Light" })
                    {
                        var res = new ResourceDictionary(); var bar = new Border { Resources = res }; bar.SetResourceReference(Border.BackgroundProperty, "StyleTitleBarBrush");
                        SettingsService.Current.ThemeStyle = "Graphite"; ThemeManager.Apply(theme, res); Assert.IsType<LinearGradientBrush>(bar.Background);
                        SettingsService.Current.ThemeStyle = next; ThemeManager.Apply(theme, res); Assert.Equal(0, Assert.IsType<SolidColorBrush>(bar.Background).Color.A);
                    }
                    // white text on the filled buttons of Spectrum
                    SettingsService.Current.ThemeStyle = "Sections"; var r = new ResourceDictionary(); ThemeManager.Apply("Dark", r); var c = ((SolidColorBrush)r["AccentButtonBackground"]).Color;
                    static double L(byte v) { double x = v / 255.0; return x <= .03928 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); }
                    Assert.True(1.05 / (.2126 * L(c.R) + .7152 * L(c.G) + .0722 * L(c.B) + .05) >= 4.5);
                }
                catch (Exception ex) { error = ex; }
                finally { SettingsService.Current.ThemeStyle = style0; }
            });
            t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); Assert.True(error == null, error?.ToString());
        }

        [Fact]
        public void ANewInstallation_StartsWithSpectrum() => Assert.Equal("Sections", new AppSettings().ThemeStyle);
    }
}
