using System;
using System.Collections.Generic;

namespace SMDWin.Services
{
    /// <summary>
    /// Remembers, per service, the start type before the LAST disable done from SMDWin, so re-enabling returns exactly to it
    /// (it may have been "Manual" or "Automatic (Delayed Start)"), not to a generic "Automatic".
    /// </summary>
    public static class StartupOriginalStateStore
    {
        public class Entry
        {
            public string StartType { get; set; } = "Automatic";
            public bool   Delayed   { get; set; }
        }

        private static readonly UndoFile<Dictionary<string, Entry>> _file = new("startup-original-state.json");
        private static readonly object _lock = new();

        /// <summary>Called right before disabling a service — remembers its current state (before this disable), so it can be
        /// restored exactly when re-enabled.</summary>
        public static void RecordBeforeDisable(string serviceName, string startType, bool delayed)
        {
            lock (_lock)
            {
                var data = _file.Load();
                data[serviceName] = new Entry { StartType = startType, Delayed = delayed };
                _file.Save(data);
            }
        }

        /// <summary>The state remembered for this service, if any (i.e. if it was disabled at least once from SMDWin). Null if
        /// nothing is remembered — <see cref="ToRestore"/> then uses the Windows default.</summary>
        public static (string startType, bool delayed)? GetOriginal(string serviceName)
        {
            lock (_lock)
            {
                var data = _file.Load();
                return data.TryGetValue(serviceName, out var e) ? (e.StartType, e.Delayed) : null;
            }
        }

        // the start types of a clean Windows 10 / 11, for services turned off without SMD Win (nothing remembered)
        private static readonly Dictionary<string, (string startType, bool delayed)> WindowsDefaults = new(StringComparer.OrdinalIgnoreCase)
        {
            ["SysMain"] = ("Automatic", false), ["WSearch"] = ("Automatic", true), ["DiagTrack"] = ("Automatic", false),
            ["dmwappushservice"] = ("Manual", false), ["wuauserv"] = ("Manual", false),
            ["XblAuthManager"] = ("Manual", false), ["XblGameSave"] = ("Manual", false), ["XboxNetApiSvc"] = ("Manual", false),
        };

        public static (string startType, bool delayed) WindowsDefault(string serviceName)
            => WindowsDefaults.TryGetValue(serviceName, out var d) ? d : ("Automatic", false);

        /// <summary>The start type to give back when a service is turned on again: the one it had, else the Windows default.</summary>
        public static (string startType, bool delayed) ToRestore(string serviceName) => GetOriginal(serviceName) ?? WindowsDefault(serviceName);
    }
}
