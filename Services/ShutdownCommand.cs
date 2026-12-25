using System;
using System.Diagnostics;

namespace SMDWin.Services
{
    /// <summary>shutdown.exe, with its answer: the timer may be shown as active only when Windows accepted it.</summary>
    internal static class ShutdownCommand
    {
        private const int AlreadyScheduled = 1190, NothingScheduled = 1116;

        /// <summary>null when Windows accepted, otherwise the reason.</summary>
        internal static string? Schedule(int seconds)
        {
            var (code, text) = Run($"/s /f /t {seconds}");
            if (code == AlreadyScheduled) { Run("/a"); (code, text) = Run($"/s /f /t {seconds}"); }   // one set earlier, by this or by another program
            return Reason(code, text);
        }

        internal static string? Cancel()
        {
            var (code, text) = Run("/a");
            return code == NothingScheduled ? null : Reason(code, text);
        }

        internal static string? Reason(int code, string text) =>
            code == 0 ? null : text.Trim() is { Length: > 0 } t ? t : new System.ComponentModel.Win32Exception(code).Message;

        private static (int Code, string Text) Run(string args)
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(WinTool.Exe("shutdown"), args)
                { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
                if (p == null) return (-1, "shutdown.exe");
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(5000)) { try { p.Kill(); } catch (Exception ex) { AppLogger.Debug(ex.Message); } return (-1, "shutdown.exe did not answer in 5 s"); }
                string text = e.GetAwaiter().GetResult().Trim(); if (text.Length == 0) text = o.GetAwaiter().GetResult().Trim();
                if (p.ExitCode != 0) AppLogger.Info("shutdown {0}: code {1} {2}", args, p.ExitCode, text);
                return (p.ExitCode, text);
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ShutdownCommand"); return (-1, ex.Message); }
        }
    }
}
