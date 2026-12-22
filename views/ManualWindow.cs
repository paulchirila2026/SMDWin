using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using WpfFontFamily = System.Windows.Media.FontFamily;
using Button        = System.Windows.Controls.Button;
using TextBlock     = System.Windows.Controls.TextBlock;
using ScrollViewer   = System.Windows.Controls.ScrollViewer;
using StackPanel     = System.Windows.Controls.StackPanel;
using Border         = System.Windows.Controls.Border;
using Orientation    = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment   = System.Windows.VerticalAlignment;

namespace SMDWin.Views
{
    public class ManualWindow : Window
    {
        /// <summary>One page of the manual: Data/Manual.json (icon, title and sections, each in en / ro / de / fr).</summary>
        private sealed class Tab
        {
            [System.Text.Json.Serialization.JsonPropertyName("icon")] public string Icon { get; set; } = "";
            [System.Text.Json.Serialization.JsonPropertyName("title")] public Dictionary<string, string> Title { get; set; } = new();
            [System.Text.Json.Serialization.JsonPropertyName("sections")] public List<Section> Sections { get; set; } = new();
        }
        private sealed class Section
        {
            [System.Text.Json.Serialization.JsonPropertyName("h")] public Dictionary<string, string> Heading { get; set; } = new();
            [System.Text.Json.Serialization.JsonPropertyName("b")] public Dictionary<string, string> Body { get; set; } = new();
        }

        /// <summary>The text in the current language; an imported language without a manual gets the English one.</summary>
        private static string In(Dictionary<string, string> texts)
            => texts.TryGetValue(SMDWin.Services.LanguageService.CurrentCode, out var t) ? t : texts.TryGetValue("en", out var en) ? en : "";

        private readonly StackPanel _bodyPanel = new();
        private readonly List<Button> _tabButtons = new();
        private List<Tab> _tabs = new();
        private int _activeTab = 0;

        public ManualWindow()
        {
            PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
            Title = MainWindow.PT("SMD Win manual");
            Width = 900; Height = 680;
            MinWidth = 640; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            FontFamily = new WpfFontFamily("Segoe UI Variable Text, Segoe UI");
            ShowInTaskbar = true;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            double radiusCardForWin = (System.Windows.Application.Current.Resources["RadiusCard"] as CornerRadius?)?.TopLeft ?? 8;
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome
            {
                CaptionHeight = 40, CornerRadius = new CornerRadius(radiusCardForWin),
                GlassFrameThickness = new Thickness(-1),
                UseAeroCaptionButtons = false,
                ResizeBorderThickness = new Thickness(4),
            });

            try
            {
                foreach (ResourceDictionary rd in System.Windows.Application.Current.Resources.MergedDictionaries)
                    Resources.MergedDictionaries.Add(rd);
                foreach (var key in System.Windows.Application.Current.Resources.Keys)
                    try { Resources[key] = System.Windows.Application.Current.Resources[key]; } catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); }
                if (System.Windows.Application.Current.Resources["BgDarkBrush"] is System.Windows.Media.Brush bg)
                    Background = bg;
            }
            catch (Exception ex) { SMDWin.Services.AppLogger.Debug(ex.Message); }

            SourceInitialized += (_, _) =>
            {
                try
                {
                    var helper = new System.Windows.Interop.WindowInteropHelper(this);
                    SMDWin.Services.ThemeManager.ApplyTitleBarColor(helper.Handle, SMDWin.Services.SettingsService.Current.ThemeName);
                }
                catch (Exception ex) { SMDWin.Services.AppLogger.Debug(ex.Message); }
            };

            _tabs = LoadTabs();
            Content = BuildUI();
        }

        private UIElement BuildUI()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // title bar
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // body (nav + content)

            var titleBar = new Grid { Height = 40 };
            titleBar.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove(); };
            var titleTxt = new TextBlock { Text = MainWindow.PT("SMD Win manual"), FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            titleTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            var closeBtn = Net.NetWindowHelper.CloseIconButton(40);
            closeBtn.HorizontalAlignment = HorizontalAlignment.Right;
            closeBtn.Click += (_, _) => Close();
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(closeBtn, true);
            titleBar.Children.Add(titleTxt);
            titleBar.Children.Add(closeBtn);
            Grid.SetRow(titleBar, 0);
            root.Children.Add(titleBar);

            var bodyGrid = new Grid();
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) }); // side nav
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // content

            var navScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var nav = new StackPanel { Margin = new Thickness(10, 6, 6, 10) };
            for (int i = 0; i < _tabs.Count; i++)
            {
                int idx = i;
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var icon = SMDWin.Services.FluentIcons.Box(_tabs[i].Icon, 16);
                icon.Margin = new Thickness(0, 0, 9, 0);
                row.Children.Add(icon);
                row.Children.Add(new TextBlock { Text = In(_tabs[i].Title), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                var btn = new Button { Content = row, HorizontalContentAlignment = HorizontalAlignment.Left,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 2),
                    Cursor = System.Windows.Input.Cursors.Hand };
                btn.Click += (_, _) => SelectTab(idx);
                _tabButtons.Add(btn);
                nav.Children.Add(btn);
            }
            navScroll.Content = nav;
            Grid.SetColumn(navScroll, 0);
            bodyGrid.Children.Add(navScroll);

            var contentScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(24, 16, 24, 24) };
            contentScroll.Content = _bodyPanel;
            Grid.SetColumn(contentScroll, 1);
            bodyGrid.Children.Add(contentScroll);

            Grid.SetRow(bodyGrid, 1);
            root.Children.Add(bodyGrid);

            SelectTab(0);
            return root;
        }

        private void SelectTab(int idx)
        {
            _activeTab = idx;
            // the same look as the menu of the main window (until b202 the pages were grey boxes and the mouse turned them light blue)
            for (int i = 0; i < _tabButtons.Count; i++)
                if (System.Windows.Application.Current.TryFindResource(i == idx ? "NavButtonActiveStyle" : "NavButtonStyle") is Style st)
                    _tabButtons[i].Style = st;

            _bodyPanel.Children.Clear();
            var tab = _tabs[idx];
            var title = new TextBlock { Text = In(tab.Title), FontSize = Ui.FontXXL, FontWeight = FontWeights.SemiBold };
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            _bodyPanel.Children.Add(title);
            foreach (var sec in tab.Sections)
            {
                string heading = In(sec.Heading), body = In(sec.Body);
                if (!string.IsNullOrEmpty(heading))
                {
                    var h = new TextBlock { Text = heading, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 6) };
                    h.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                    _bodyPanel.Children.Add(h);
                }
                var b = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 20, MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left };
                b.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                _bodyPanel.Children.Add(b);
            }
        }

        // ── Content ──────────────────────────────────────────────────────────
        private static List<Tab> LoadTabs()
        {
            try
            {
                using var rs = typeof(ManualWindow).Assembly.GetManifestResourceStream("SMDWinBundle/Manual.json");
                if (rs != null && System.Text.Json.JsonSerializer.Deserialize<List<Tab>>(rs) is { Count: > 0 } tabs) return tabs;
                SMDWin.Services.AppLogger.Warning("Manual: the embedded Manual.json was not found");
            }
            catch (Exception ex) { SMDWin.Services.AppLogger.Warning(ex, "Manual"); }
            return new List<Tab> { new() { Icon = "info", Title = new() { ["en"] = "SMD Win" } } };
        }
    }
}
