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
        private void AnimateCardsIn(FrameworkElement page)
        {
            if (!Fx.Motion) return;
            page.BeginAnimation(UIElement.OpacityProperty, null);
            page.Opacity = 0;
            // after layout, so the first frame of the motion is the finished page
            _ = Dispatcher.InvokeAsync(() =>
            {
                try { RunPageIn(page); }
                catch (Exception ex) { AppLogger.Debug($"AnimateCardsIn: {ex.Message}"); page.BeginAnimation(UIElement.OpacityProperty, null); page.Opacity = 1; }
            }, DispatcherPriority.Loaded);
        }

        private static void RunPageIn(FrameworkElement page)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ease.Freeze();
            var oldCache = page.CacheMode;
            double scale = 1.0;
            try { scale = VisualTreeHelper.GetDpi(page).DpiScaleX; } catch (Exception ex) { AppLogger.Debug($"RunPageIn dpi: {ex.Message}"); }
            page.CacheMode = new BitmapCache(scale) { SnapsToDevicePixels = true };

            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease };
            fade.Completed += (_, _) =>
            {
                page.BeginAnimation(UIElement.OpacityProperty, null);
                page.Opacity = 1;
                page.CacheMode = oldCache;
            };

            // the rise only when the page has no transform of its own
            if (page.RenderTransform == null || page.RenderTransform == Transform.Identity)
            {
                var tt = new TranslateTransform(0, 12);
                page.RenderTransform = tt;
                var rise = new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(230)) { EasingFunction = ease };
                rise.Completed += (_, _) => page.RenderTransform = Transform.Identity;
                tt.BeginAnimation(TranslateTransform.YProperty, rise);
            }
            page.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        /// <summary>The previous entrance (cards one after another) — kept for the developer window, not used when a page opens.</summary>
        private bool RunCardsIn(FrameworkElement page)
        {
            if (!page.IsVisible) return false;
            _cardStyles ??= new HashSet<Style>(CardStyleKeys.Select(k => TryFindResource(k)).OfType<Style>());
            if (_cardStyles.Count == 0) return false;

            var cards = new List<Border>();
            void Walk(DependencyObject d)
            {
                if (cards.Count >= 16) return;
                int n = VisualTreeHelper.GetChildrenCount(d);
                for (int i = 0; i < n; i++)
                {
                    var c = VisualTreeHelper.GetChild(d, i);
                    if (c is Border b && b.Style != null && _cardStyles.Contains(b.Style))
                    {
                        if (b.IsVisible && b.ActualHeight > 0) cards.Add(b);
                        continue;   // a card inside a card does not move separately
                    }
                    if (c is UIElement u && !u.IsVisible) continue;
                    Walk(c);
                }
            }
            Walk(page);

            Point Pos(Border b)
            {
                try { return b.TransformToAncestor(page).Transform(new Point(0, 0)); }
                catch (InvalidOperationException) { return new Point(0, 0); }
            }
            if (cards.Count == 0) return false;
            var ordered = cards.Select(b => (b, p: Pos(b)))
                               .OrderBy(t => Math.Round(t.p.Y / 40)).ThenBy(t => t.p.X)
                               .Select(t => t.b).ToList();

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ease.Freeze();
            for (int i = 0; i < ordered.Count; i++)
            {
                var card = ordered[i];
                var begin = TimeSpan.FromMilliseconds(i * 35);
                var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { BeginTime = begin, EasingFunction = ease };
                fade.Completed += (_, _) => card.BeginAnimation(UIElement.OpacityProperty, null);
                card.BeginAnimation(UIElement.OpacityProperty, fade);

                // the rise only on cards without a transform of their own
                if (card.RenderTransform == null || card.RenderTransform == Transform.Identity)
                {
                    var tt = new TranslateTransform(0, 10);
                    card.RenderTransform = tt;
                    var rise = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(300)) { BeginTime = begin, EasingFunction = ease };
                    rise.Completed += (_, _) => card.RenderTransform = Transform.Identity;
                    tt.BeginAnimation(TranslateTransform.YProperty, rise);
                }
            }
            return true;
        }
    }
}
