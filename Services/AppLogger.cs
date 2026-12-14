using System;
using System.IO;
using Serilog;
using Serilog.Events;

namespace SMDWin.Services
{
    /// <summary>
    /// Thin static wrapper around Serilog.
    /// Usage:  AppLogger.Info("message");
    ///         AppLogger.Warning(ex, "context");
    ///         AppLogger.Error(ex, "fatal context");
    ///
    /// Logs are written to:
    ///   Data\Logs\smdwin-.log next to SMDWin.exe (rolling, one file per day, 7 days kept)
    /// Debug sink is also active in Debug builds.
    /// </summary>
    public static class AppLogger
    {
        private static ILogger _log = Serilog.Core.Logger.None;
        private static bool _initialized;
        private static string? _logDir; // effective directory (portable or AppData)

        private static string ResolveLogDirectory()
        {
            return AppPaths.LogsDirectory;
        }

        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            string logDir = ResolveLogDirectory();
            _logDir = logDir;

            Directory.CreateDirectory(logDir);

            string logPath = Path.Combine(logDir, "smdwin-.log");

            // Beta and debug builds keep the detailed log (it is what testers send back); a stable release writes
            // only Information and above, so the log stays small.
            bool detailed = AppVersionInfo.Prerelease;
#if DEBUG
            detailed = true;
#endif
            var cfg = new LoggerConfiguration()
                .MinimumLevel.Is(detailed ? Serilog.Events.LogEventLevel.Debug : Serilog.Events.LogEventLevel.Information)
                .Enrich.WithThreadId()
                .WriteTo.File(
                    path:              logPath,
                    rollingInterval:   RollingInterval.Day,
                    retainedFileCountLimit: 7,
                    outputTemplate:    "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] (tid:{ThreadId}) {Message:lj}{NewLine}{Exception}",
                    shared:            false)
#if DEBUG
                .WriteTo.Debug(
                    outputTemplate:    "[SMDWin {Level:u3}] {Message:lj}{NewLine}{Exception}")
#endif
                ;

            Log.Logger = cfg.CreateLogger();
            _log = Log.Logger;

            // the build first: a log sent back must say which build it came from
            _log.Information("─── SMDWin started ─── {Build} (v{Version}) — logs: {LogDir}",
                AppVersionInfo.Long,
                System.Reflection.Assembly.GetExecutingAssembly()
                    .GetName().Version?.ToString() ?? "?",
                logDir);
            CheckPreviousSession(logDir);
        }

        // ── a session that ended without closing (Acer of 14.12: the program vanished during the self-test, nothing in the log) ──
        private static string? _sessionMarker;
        /// <summary>When the previous session ended without closing: its start time (the self-test adds its log).</summary>
        public static DateTime? PreviousSessionCrashedStart { get; private set; }

        private static void CheckPreviousSession(string logDir)
        {
            try
            {
                _sessionMarker = Path.Combine(logDir, "session.running");
                if (File.Exists(_sessionMarker) && DateTime.TryParse(File.ReadAllText(_sessionMarker).Trim(), System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.RoundtripKind, out var prev))
                {
                    PreviousSessionCrashedStart = prev;
                    _log?.Warning("PREVIOUS SESSION: started {Start:dd.MM HH:mm:ss} and ended without closing — looking for the cause in the Windows log", prev);
                    _ = System.Threading.Tasks.Task.Run(() => LogWindowsCrashRecords(prev));
                }
                File.WriteAllText(_sessionMarker, DateTime.Now.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception ex) { _log?.Debug("CheckPreviousSession: {Msg}", ex.Message); }
        }

        /// <summary>A clean close: the marker goes away (App exit).</summary>
        public static void MarkCleanExit()
        {
            try { if (_sessionMarker != null && File.Exists(_sessionMarker)) File.Delete(_sessionMarker); } catch { /* best effort */ }
        }

        /// <summary>Application Error (1000), .NET Runtime (1026) and Windows Error Reporting (1001) records for SMDWin.exe since the
        /// previous start: the faulting module and exception code tell a sensor-driver crash from one in the program.</summary>
        private static void LogWindowsCrashRecords(DateTime since)
        {
            try
            {
                string t = since.ToUniversalTime().AddSeconds(-5).ToString("o");
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("Application", System.Diagnostics.Eventing.Reader.PathType.LogName,
                    $"*[System[(EventID=1000 or EventID=1026 or EventID=1001) and TimeCreated[@SystemTime>='{t}']]]");
                int n = 0;
                using var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q);
                for (var e = r.ReadEvent(); e != null && n < 6; e = r.ReadEvent())
                {
                    using (e)
                    {
                        string msg = "";
                        try { msg = e.FormatDescription() ?? ""; } catch { }
                        if (msg.IndexOf("SMDWin", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        n++;
                        msg = System.Text.RegularExpressions.Regex.Replace(msg, @"\s+", " ");
                        _log?.Warning("PREVIOUS SESSION crash record ({Id}, {Time:dd.MM HH:mm:ss}): {Msg}", e.Id, e.TimeCreated, msg.Length > 600 ? msg[..600] : msg);
                    }
                }
                if (n == 0) _log?.Information("PREVIOUS SESSION: no crash record for SMDWin.exe in the Windows log (power loss, forced close or the PC restarted)");
            }
            catch (Exception ex) { _log?.Debug("LogWindowsCrashRecords: {Msg}", ex.Message); }
        }

        public static void Shutdown()
        {
            try { Log.CloseAndFlush(); } catch { }
        }

        /// <summary>Effective log directory (Data\Logs, see AppPaths).</summary>
        public static string LogDirectory => _logDir ?? ResolveLogDirectory();

        // ── Convenience methods ───────────────────────────────────────────────

        public static void Info(string message, params object?[] args)
            => _log.Information(message, args);

        public static void Debug(string message, params object?[] args)
            => _log.Debug(message, args);

        public static void Warning(string message, params object?[] args)
            => _log.Warning(message, args);

        public static void Warning(Exception ex, string context)
            => _log.Warning(ex, context);

        public static void Error(string message, params object?[] args)
            => _log.Error(message, args);

        public static void Error(Exception ex, string context)
            => _log.Error(ex, context);

        public static void Fatal(Exception ex, string context)
            => _log.Fatal(ex, context);

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _swallowed = new();

        /// <summary>
        /// An exception caught on purpose (optional read, element that may be missing): logged at Debug level at most
        /// 3 times per location, so a sensor or read that always fails shows in the log without flooding it.
        /// </summary>
        /// <summary>How many times each place (file:line) has ignored an error since start (for the self-test report).</summary>
        public static System.Collections.Generic.Dictionary<string, int> SwallowedCounts() => new(_swallowed);

        public static void Swallowed(Exception ex,
            [System.Runtime.CompilerServices.CallerMemberName] string member = "",
            [System.Runtime.CompilerServices.CallerFilePath] string file = "",
            [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            try
            {
                string where = $"{System.IO.Path.GetFileName(file)}:{line}";
                int n = _swallowed.AddOrUpdate(where, 1, (_, c) => c + 1);
                if (n <= 3) _log.Debug("Ignored at {Where} ({Member}): {Type}: {Message}", where, member, ex.GetType().Name, ex.Message);
            }
            catch { /* logging must never throw */ }
        }

        public static void LogSection(string title, params (string Key, object? Value)[] fields)
        {
            try
            {
                _log.Information("=== {Title} ===", title);
                foreach (var (key, value) in fields)
                    _log.Information("  {Key}: {Value}", key, value ?? "—");
            }
            catch (Exception ex) { Warning(ex, "AppLogger.LogSection"); }
        }

        /// <summary>
        /// Returns last N lines from the most recent log file.
        /// Used by the Debug Panel.
        /// </summary>
        public static string GetRecentLines(int count = 50)
        {
            try
            {
                string logDir = _logDir ?? ResolveLogDirectory();

                if (!Directory.Exists(logDir)) return "(no log files yet)";

                var files = Directory.GetFiles(logDir, "smdwin-*.log");
                if (files.Length == 0) return "(no log files yet)";

                // Most recent file
                Array.Sort(files);
                string latest = files[^1];

                // Read with FileShare.ReadWrite — Serilog keeps the file open
                using var fs = new FileStream(latest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(fs);
                string content = reader.ReadToEnd();

                var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                int start = Math.Max(0, lines.Length - count);
                return string.Join('\n', lines[start..]);
            }
            catch (Exception ex)
            {
                return $"(error reading log: {ex.Message})";
            }
        }
    }
}
