using System;
using System.Threading.Tasks;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// What a click started and nobody waits for. An error in it used to reach the general error window ("An unexpected error occurred… Continue
    /// working?", and the program closes after three); it concerns one button, so it is written in the log and said in one line.
    /// </summary>
    internal static class TaskWatch
    {
        internal static async void Watch(this Task work, string what)
        {
            try { await work; }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                AppLogger.Error(ex, "Click: " + what);
                try { AppDialog.Show(MainWindow.PT("This could not be finished: {0}", ex.Message), "SMD Win", AppDialog.Kind.Warning); }
                catch (Exception shown) { AppLogger.Swallowed(shown); }
            }
        }
    }
}
