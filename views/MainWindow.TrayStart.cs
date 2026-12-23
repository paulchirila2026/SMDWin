using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// The icons next to the clock, created after the window is on screen. Putting an icon there is a question to Explorer, and on a slow PC shortly
    /// after Windows started Explorer can take many seconds to answer — with the window of the program waiting (ASUS X541UAK of 23.12: 13 s).
    /// So the background first waits until Explorer answers.
    /// </summary>
    public partial class MainWindow
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowW(string? cls, string? title);
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SendMessageTimeoutW(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeoutMs, out IntPtr result);

        /// <summary>true when the taskbar answered within a quarter of a second.</summary>
        private static bool TaskbarAnswers()
        {
            IntPtr bar = FindWindowW("Shell_TrayWnd", null);
            return bar != IntPtr.Zero && SendMessageTimeoutW(bar, 0, IntPtr.Zero, IntPtr.Zero, 2 /* give up if hung */, 250, out _) != IntPtr.Zero;
        }

        private async Task StartTrayAsync()
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                await Task.Run(() =>
                {
                    // the drawing library and the fonts are loaded here, not on the thread of the window
                    try { using var f = new System.Drawing.Font("Segoe UI", 9f); using var b = new System.Drawing.Bitmap(16, 16); using var g = System.Drawing.Graphics.FromImage(b); g.MeasureString("0", f); }
                    catch (Exception ex) { AppLogger.Swallowed(ex); }
                    for (int i = 0; i < 120 && !TaskbarAnswers(); i++) Thread.Sleep(500);
                });
                long waited = sw.ElapsedMilliseconds;
                InitTrayIcon(); long main = sw.ElapsedMilliseconds;
                await Dispatcher.InvokeAsync(() => { try { RebuildTraySensorIcons(); } catch (Exception ex) { AppLogger.Debug(ex.Message); } }, System.Windows.Threading.DispatcherPriority.Background);
                BootTiming.Mark($"Tray icons (after the window): waited for Explorer {waited} ms, main icon {main - waited} ms, sensor icons {sw.ElapsedMilliseconds - main} ms");
            }
            catch (Exception ex) { AppLogger.Warning(ex, "StartTrayAsync"); }
        }
    }
}
