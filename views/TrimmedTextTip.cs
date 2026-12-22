using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SMDWin.Services;
using TextBlock = System.Windows.Controls.TextBlock;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using MouseEventHandler = System.Windows.Input.MouseEventHandler;

namespace SMDWin.Views
{
    /// <summary>
    /// A text cut with "…" shows itself in full when the mouse is over it (ST-011: network adapter names, versions, server names
    /// and event texts were cut on small screens, many without a tooltip). One handler for the whole app; the tooltip is made
    /// only while the text is really cut and removed when the mouse leaves. A tooltip written on purpose is never replaced.
    /// </summary>
    internal static class TrimmedTextTip
    {
        private static bool _hooked;
        private static readonly DependencyProperty OwnTipProperty =
            DependencyProperty.RegisterAttached("TrimmedOwnTip", typeof(bool), typeof(TrimmedTextTip), new PropertyMetadata(false));

        public static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            EventManager.RegisterClassHandler(typeof(TextBlock), UIElement.MouseEnterEvent, new MouseEventHandler(OnEnter));
            EventManager.RegisterClassHandler(typeof(TextBlock), UIElement.MouseLeaveEvent, new MouseEventHandler(OnLeave));
        }

        private static void OnEnter(object sender, MouseEventArgs e)
        {
            try
            {
                if (sender is not TextBlock tb || tb.TextTrimming == TextTrimming.None || tb.ToolTip != null) return;
                string text = tb.Text;
                if (string.IsNullOrWhiteSpace(text) || !IsCut(tb, text)) return;
                // the tooltip of the row or card around it goes under the full text
                string around = "";
                for (DependencyObject? p = VisualTreeHelper.GetParent(tb); p != null; p = VisualTreeHelper.GetParent(p))
                    if (p is FrameworkElement { ToolTip: string s } && s.Length > 0) { around = s; break; }
                tb.ToolTip = around.Length == 0 ? text : around.Contains(text, StringComparison.Ordinal) ? around : text + "\n" + around;
                tb.SetValue(OwnTipProperty, true);
            }
            catch (Exception ex) { AppLogger.Debug($"TrimmedTextTip: {ex.Message}"); }
        }

        private static void OnLeave(object sender, MouseEventArgs e)
        {
            if (sender is not TextBlock tb || !(bool)tb.GetValue(OwnTipProperty)) return;
            tb.ClearValue(FrameworkElement.ToolTipProperty);
            tb.ClearValue(OwnTipProperty);
        }

        private static bool IsCut(TextBlock tb, string text)
        {
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, tb.FlowDirection,
                new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, System.Windows.Media.Brushes.Black,
                VisualTreeHelper.GetDpi(tb).PixelsPerDip);
            double room = tb.ActualWidth - tb.Padding.Left - tb.Padding.Right;
            if (tb.TextWrapping == TextWrapping.NoWrap) return ft.WidthIncludingTrailingWhitespace > room + 1;
            if (room <= 0) return false;
            ft.MaxTextWidth = room;
            return ft.Height > tb.ActualHeight - tb.Padding.Top - tb.Padding.Bottom + 2;   // more lines than fit
        }
    }
}
