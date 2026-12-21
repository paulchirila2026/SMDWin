using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SMDWin.Services;
using Color = System.Windows.Media.Color;

namespace SMDWin.Views
{
    /// <summary>
    /// Text that changes colour smoothly (about half a second) instead of jumping, e.g. a dial figure turning orange or red
    /// when the value passes a limit. <c>ColorFx.Foreground(textBlock, "StatusWarnBrush")</c> blends from the colour shown now to
    /// the theme colour of that key. With animations turned off in Settings the colour is set at once.
    /// The text block gets its own brush; after a theme change it follows on the next call (every sensor read).
    /// </summary>
    internal static class ColorFx
    {
        private sealed class State
        {
            public SolidColorBrush Brush = null!;
            public Color Target;
            public string Key = "";
        }

        private static readonly ConditionalWeakTable<TextBlock, State> _states = new();
        private static readonly IEasingFunction Ease = CreateEase();

        private static IEasingFunction CreateEase()
        {
            var e = new QuadraticEase { EasingMode = EasingMode.EaseInOut };
            e.Freeze();
            return e;
        }

        // 21.12: a theme change re-applies every coloured value at once, without waiting for its next reading — the Dashboard
        // figures kept the Dark theme's white on the Light theme until the value changed (white on white)
        private static readonly List<WeakReference<TextBlock>> _tracked = new();
        private static bool _hooked;
        private static void HookTheme()
        {
            if (_hooked) return;
            _hooked = true;
            ThemeManager.ThemeChanged += () =>   // [app-lifetime] hooked once for the whole app
            {
                try
                {
                    System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                    {
                        foreach (var w in _tracked.ToArray())
                        {
                            if (!w.TryGetTarget(out var t)) { _tracked.Remove(w); continue; }
                            if (!_states.TryGetValue(t, out var st) || st.Key.Length == 0) continue;
                            if (t.TryFindResource(st.Key) is SolidColorBrush b)
                            {
                                st.Brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                                st.Brush.Color = b.Color;
                                st.Target = b.Color;
                            }
                        }
                    }, System.Windows.Threading.DispatcherPriority.Render);
                }
                catch (Exception ex) { AppLogger.Debug($"ColorFx theme: {ex.Message}"); }
            };
        }

        public static void Foreground(TextBlock? tb, string brushKey)
        {
            if (tb == null) return;
            HookTheme();
            try
            {
                if (tb.TryFindResource(brushKey) is not SolidColorBrush target)
                {
                    tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
                    return;
                }
                var to = target.Color;
                bool animate = SettingsService.Current?.EnableAnimations != false && tb.IsVisible;

                if (!_states.TryGetValue(tb, out var st) || !ReferenceEquals(tb.Foreground, st.Brush))
                {
                    // the first call (or the colour was set elsewhere meanwhile): start from the colour shown now
                    var from = (tb.Foreground as SolidColorBrush)?.Color ?? to;
                    st = new State { Brush = new SolidColorBrush(from), Target = from };
                    _states.AddOrUpdate(tb, st);
                    tb.Foreground = st.Brush;
                    _tracked.Add(new WeakReference<TextBlock>(tb));
                }
                st.Key = brushKey;
                if (st.Target == to) return;
                st.Target = to;

                if (!animate)
                {
                    st.Brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                    st.Brush.Color = to;
                    return;
                }
                // The brush's own (base) colour is set to the target FIRST, and the blend runs on top of it with FillBehavior.Stop.
                // If the animation never ticks (window minimized, animations paused, a picture of the window taken by the
                // self-test) or never completes, what shows is the target — before, the base kept the old theme's colour and the
                // dial figures stayed #1B1B1B (Light ink) on the Dark Dashboard.
                var brush = st.Brush;
                var cur = brush.Color;   // the colour shown right now (also mid-blend)
                brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                brush.Color = to;
                var anim = new ColorAnimation(cur, to, TimeSpan.FromMilliseconds(550)) { EasingFunction = Ease, FillBehavior = FillBehavior.Stop };
                brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
            }
            catch (Exception ex) { AppLogger.Debug($"ColorFx.Foreground: {ex.Message}"); }
        }
    }
}
