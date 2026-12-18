using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace SMDWin.Services
{
    /// <summary>
    /// Writes the app's Windows resource counts to the log once a minute (drawing objects, window objects, handles,
    /// threads, memory). Windows allows 10 000 drawing (GDI) and 10 000 window (USER) objects per program; past that it
    /// fails with error 1816 "Not enough quota". The log shows which number grows, so a leak can be found.
    /// </summary>
    internal static class ResourceWatch
    {
        [DllImport("user32.dll")] private static extern int GetGuiResources(IntPtr hProcess, int uiFlags);

        private const int WarnAt = 8000;
        private static System.Threading.Timer? _timer;
        private static int _lastGdi = -1, _lastUser = -1, _ticks;

        public static void Start()
        {
            if (_timer != null) return;
            _timer = new System.Threading.Timer(_ => Tick(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        }

        /// <summary>One line with the current counts (also used when error 1816 happens).</summary>
        public static string Snapshot()
        {
            try
            {
                using var p = Process.GetCurrentProcess();
                int gdi = GetGuiResources(p.Handle, 0), user = GetGuiResources(p.Handle, 1);
                return $"GDI {gdi}, USER {user}, handles {p.HandleCount}, threads {p.Threads.Count}, private {p.PrivateMemorySize64 / 1048576} MB, managed {GC.GetTotalMemory(false) / 1048576} MB";
            }
            catch (Exception ex) { return "resource counts unavailable: " + ex.Message; }
        }

        private static void Tick()
        {
            try
            {
                using var p = Process.GetCurrentProcess();
                int gdi = GetGuiResources(p.Handle, 0), user = GetGuiResources(p.Handle, 1);
                _ticks++;
                bool high = gdi >= WarnAt || user >= WarnAt;
                bool moved = _lastGdi < 0 || Math.Abs(gdi - _lastGdi) >= 200 || Math.Abs(user - _lastUser) >= 200;
                // every 10 minutes in any case, every minute when a count moved a lot or is close to the limit
                if (high || moved || _ticks % 10 == 0)
                {
                    string line = $"RESOURCES: {Snapshot()}" + (_lastGdi >= 0 ? $" (GDI {gdi - _lastGdi:+#;-#;0}, USER {user - _lastUser:+#;-#;0} since last line)" : "");
                    // theme listeners: a number that keeps growing = controls that are never freed (S174)
                    try { line += $" · theme listeners {ThemeManager.ListenerCount} ({ThemeManager.ListenerSummary(4)})"; } catch (Exception ex) { AppLogger.Swallowed(ex); }
                    if (high) AppLogger.Warning(line + $" — close to the Windows limit of 10 000");
                    else AppLogger.Info(line);
                    _lastGdi = gdi; _lastUser = user;
                }
            }
            catch (Exception ex) { AppLogger.Debug($"ResourceWatch: {ex.Message}"); }
        }
    }
}
