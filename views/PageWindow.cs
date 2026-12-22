using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using SMDWin.Services;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace SMDWin.Views
{
    /// <summary>A window built from the same cards as the pages: title and buttons on top, the content below fills the rest.</summary>
    internal class PageWindow : Window
    {
        protected readonly TextBlock TitleText = DialogKit.Text("", 20, semibold: true);
        protected readonly TextBlock SubtitleText = DialogKit.Text("", 13, secondary: true);
        protected readonly StackPanel TopButtons = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        protected readonly Grid Body = new();

        protected static string PT(string en, params object?[] a) => MainWindow.PT(en, a);

        protected PageWindow(string title, double width, double height)
        {
            Title = "SMD Win — " + title;
            TitleText.Text = title;
            Width = width; Height = height; MinWidth = 760; MinHeight = 520;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize; UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var area = SystemParameters.WorkArea;
            MaxHeight = double.PositiveInfinity;
            if (Height > area.Height - 20) Height = area.Height - 20;
            if (Width > area.Width - 20) Width = area.Width - 20;
            SetResourceReference(BackgroundProperty, "BgDarkBrush");
            SetResourceReference(ForegroundProperty, "TextPrimaryBrush");
            if (System.Windows.Application.Current?.Resources["AppFont"] is System.Windows.Media.FontFamily ff) FontFamily = ff;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 44, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(-1), UseAeroCaptionButtons = false });
            SourceInitialized += (_, _) =>
            {
                try { ThemeManager.ApplyTitleBarColor(new System.Windows.Interop.WindowInteropHelper(this).Handle, SettingsService.Current.ThemeName); }
                catch (Exception ex) { AppLogger.Debug($"PageWindow title bar: {ex.Message}"); }
            };
            try { Ui.UseAppScrollBars(this); } catch (Exception ex) { AppLogger.Swallowed(ex); }
            PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };

            var root = new Grid { Margin = new Thickness(20, 0, 20, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            var x = new System.Windows.Controls.Button { Content = "✕", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, -10, 0) };
            x.SetResourceReference(StyleProperty, "CaptionCloseBtnStyle");
            WindowChrome.SetIsHitTestVisibleInChrome(x, true);
            x.Click += (_, _) => Close();
            root.Children.Add(x);

            var head = new DockPanel { Margin = new Thickness(0, -10, 0, 14) };
            DockPanel.SetDock(TopButtons, Dock.Right);
            head.Children.Add(TopButtons);
            var tt = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            SubtitleText.Margin = new Thickness(0, 2, 0, 0);
            tt.Children.Add(TitleText); tt.Children.Add(SubtitleText);
            head.Children.Add(tt);
            Grid.SetRow(head, 1); root.Children.Add(head);
            Grid.SetRow(Body, 2); root.Children.Add(Body);
            Content = root;
        }

        protected static Border Card(string? title, UIElement content, Thickness? margin = null)
        {
            var b = new Border { Padding = new Thickness(18, 14, 18, 14), Margin = margin ?? new Thickness(0), Cursor = System.Windows.Input.Cursors.Arrow };
            b.SetResourceReference(StyleProperty, "CompCardStyle");
            if (title == null) { b.Child = content; return b; }
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition());
            var t = DialogKit.Text(title, Ui.FontM, semibold: true); t.Margin = new Thickness(0, 0, 0, 8);
            g.Children.Add(t); Grid.SetRow(content, 1); g.Children.Add(content);
            b.Child = g;
            return b;
        }

        protected static Wpf.Ui.Controls.Button Btn(string text, bool primary, Action click)
        {
            var b = new Wpf.Ui.Controls.Button
            {
                Content = text, Padding = new Thickness(18, 8, 18, 8), Margin = new Thickness(10, 0, 0, 0), FontSize = Ui.FontM, VerticalAlignment = VerticalAlignment.Center,
                Appearance = primary ? Wpf.Ui.Controls.ControlAppearance.Primary : Wpf.Ui.Controls.ControlAppearance.Secondary,
            };
            b.Click += (_, _) => { try { click(); } catch (Exception ex) { AppLogger.Warning(ex, "PageWindow button"); } };
            return b;
        }
    }
}
