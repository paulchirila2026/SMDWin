using System;

namespace SMDWin.Views
{
    /// <summary>
    /// S173: whether anyone can see the main window. Minimized or sent to the notification area, the drawings that move by
    /// themselves (the per-frame animations, the sidebar logo) stop — the 15.12 log showed WPF drawing at 16–26 % of a core
    /// with the window hidden. They start again when the window comes back.
    /// </summary>
    internal static class UiActivity
    {
        private static bool _paused;

        /// <summary>True while the main window is minimized or hidden.</summary>
        public static bool Paused => _paused;

        /// <summary>Raised on the UI thread when <see cref="Paused"/> changes.</summary>
        public static event Action? Changed { add => _changed.Add(value); remove => _changed.Remove(value); }
        private static readonly SMDWin.Services.WeakActions _changed = new();   // weak for controls (S174), like ThemeChanged

        public static void Set(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            SMDWin.Services.AppLogger.Info("UI activity: {0}", paused ? "paused (window minimized or hidden)" : "resumed");
            _changed.Invoke();
        }
    }
}
