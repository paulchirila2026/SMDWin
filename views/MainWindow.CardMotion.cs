using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SMDWin.Services;
using Point = System.Windows.Point;

namespace SMDWin.Views
{
    /// <summary>
    /// When a page opens, its cards appear one after another: each fades in and rises a few pixels, 35 ms after the previous
    /// one (top to bottom, left to right). Only the cards drawn with the shared card styles move; with animations turned off
    /// in Settings nothing moves. The animations are removed when they end, so the code can still set the cards' opacity.
    /// </summary>
    public partial class MainWindow
    {
        private static readonly string[] CardStyleKeys =
            { "CompCardStyle", "CardStyle", "BaseCardStyle", "SetCard", "DashCardStyle", "DashClickCardStyle" };

        private HashSet<Style>? _cardStyles;

        /// <summary>
        /// Opening a page has ONE motion, as in Windows 11 Settings: the whole page fades in and rises 12 px (short, slowing down
        /// at the end). It replaced the card-by-card entrance, which animated up to 16 cards at once while the page was still
        /// filling itself and looked jerky on slower PCs. During the motion the page is drawn as one cached picture
        /// (BitmapCache), so the graphics card only moves a bitmap; the cache is removed at the end so the text stays sharp.
        /// </summary>
        private readonly HashSet<FrameworkElement> _pagesShownOnce = new();

        /// <summary>
        /// Page entrance: a short fade of the opacity only (110 ms; 70 ms when the page was already shown), no movement and no
        /// bitmap cache — the motion and the cache cost a frame or two on big pages and the entrance felt jerky; with
        /// animations off it felt faster. The page is shown at once with what it has; data that arrives later just appears.
        /// </summary>
        private void AnimateCardsIn(FrameworkElement page)
        {
            if (!Fx.Motion) return;
            bool again = !_pagesShownOnce.Add(page);
            page.BeginAnimation(UIElement.OpacityProperty, null);
            page.Opacity = 0.01;
            if (page.RenderTransform is TranslateTransform) page.RenderTransform = Transform.Identity;
            // after the first frame of the page is drawn, not after its data
            _ = Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    var fade = new DoubleAnimation(0.01, 1, TimeSpan.FromMilliseconds(again ? 70 : 110));
                    fade.Completed += (_, _) => { page.BeginAnimation(UIElement.OpacityProperty, null); page.Opacity = 1; };
                    page.BeginAnimation(UIElement.OpacityProperty, fade);
                }
                catch (Exception ex) { AppLogger.Debug($"AnimateCardsIn: {ex.Message}"); page.BeginAnimation(UIElement.OpacityProperty, null); page.Opacity = 1; }
            }, DispatcherPriority.Render);
        }
    }
}
