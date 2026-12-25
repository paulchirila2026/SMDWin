using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace SMDWin.Services
{
    /// <summary>
    /// A System Restore point made automatically before SMDWin changes the system (Optimize, disabling a service, turning off
    /// Windows Update), so any of these can be undone from Windows itself. At most one per hour: they all describe the same
    /// state, and Windows keeps only a limited number.
    /// </summary>
    public static class RestorePointGuard
    {
        private static DateTime _lastOkUtc = DateTime.MinValue;
        private static readonly SemaphoreSlim _lock = new(1, 1);

        /// <summary>Last result, for the message the caller shows ("" = not tried yet).</summary>
        public static string LastMessage { get; private set; } = "";

        /// <summary>Makes the restore point (or reuses the one from the last hour). true = there is one to go back to.</summary>
        public static async Task<bool> EnsureAsync(string reason)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (DateTime.UtcNow - _lastOkUtc < TimeSpan.FromHours(1)) return true;
                bool ok = await CreateAsync($"SMD Win - before {reason}").ConfigureAwait(false);
                if (ok) _lastOkUtc = DateTime.UtcNow;
                return ok;
            }
            finally { _lock.Release(); }
        }

        /// <summary>Checkpoint-Computer with the 24 h frequency limit lifted for this one call (restored after).</summary>
        public static async Task<bool> CreateAsync(string description)
        {
            string d = description.Replace("'", "");
            string ps = "$k='HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore'; " +
                        "$old=(Get-ItemProperty $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue).SystemRestorePointCreationFrequency; " +
                        "Set-ItemProperty $k -Name SystemRestorePointCreationFrequency -Value 0 -Type DWord; " +
                        $"try {{ Checkpoint-Computer -Description '{d}' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop; 'OK' }} catch {{ 'ERR ' + $_.Exception.Message }} " +
                        "finally { if ($old -ne $null) { Set-ItemProperty $k -Name SystemRestorePointCreationFrequency -Value $old -Type DWord } else { Remove-ItemProperty $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue } }";
            try
            {
                var psi = new ProcessStartInfo(SMDWin.Services.WinTool.Exe("powershell.exe"),
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + ps.Replace("\"", "\\\"") + "\"")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                };
                using var p = Process.Start(psi);
                if (p == null) { LastMessage = "powershell did not start"; return false; }
                var outTask = p.StandardOutput.ReadToEndAsync();
                var errTask = p.StandardError.ReadToEndAsync();
                using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(4));
                try { await p.WaitForExitAsync(cts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { try { p.Kill(true); } catch (Exception ex) { AppLogger.Debug(ex.Message); } LastMessage = "timed out"; return false; }
                string output = (await outTask.ConfigureAwait(false)) + (await errTask.ConfigureAwait(false));
                bool ok = output.Contains("OK") && !output.Contains("ERR ");
                LastMessage = ok ? "" : output.Replace("ERR ", "").Trim();
                AppLogger.Info("RestorePointGuard: {0} → {1}", description, ok ? "created" : "not created: " + LastMessage);
                ToolActivityLog.Add("Restore point", ok ? $"created ({description})" : "not created", ok ? "ok" : "warn");
                return ok;
            }
            catch (Exception ex) { AppLogger.Warning(ex, "RestorePointGuard"); LastMessage = ex.Message; return false; }
        }
    }
}
