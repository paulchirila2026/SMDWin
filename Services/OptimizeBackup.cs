using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace SMDWin.Services
{
    /// <summary>
    /// Keeps the ORIGINAL values of the settings changed by the Optimize window, so "Revert" restores them exactly
    /// (not fixed values). On the first apply of a setting, what was there before is saved; on revert it is read from here
    /// and the entry is removed. Kept separately for each computer (see UndoFile).
    /// </summary>
    public static class OptimizeBackup
    {
        public enum Mode { None, Apply, Restore }

        [ThreadStatic] public static Mode Current;

        public class Entry
        {
            public bool Exists { get; set; }
            public int Value { get; set; }
            public int Delayed { get; set; }
            public string Text { get; set; } = "";
            /// <summary>The value was a text (REG_SZ), not a number — it is written back as text.</summary>
            public bool IsText { get; set; }
        }

        private static readonly object _lock = new();
        private static readonly UndoFile<Dictionary<string, Entry>> _file = new("optimize-backup.json");

        /// <summary>Saves the previous value, only if there is no copy yet (the first value stays the original). Throws when it cannot be
        /// read or written: then the setting must stay as it is, since it could not be put back.</summary>
        public static void Remember(string key, Func<Entry> read)
        {
            lock (_lock)
            {
                var d = _file.Load();
                if (d.ContainsKey(key)) return;
                d[key] = read();
                if (!_file.Save(d)) throw new InvalidOperationException("the value for Undo could not be saved: " + key);
            }
        }

        /// <summary>Returns and removes the copy; null if there is none.</summary>
        public static Entry? Take(string key)
        {
            lock (_lock)
            {
                var d = _file.Load();
                if (!d.TryGetValue(key, out var e)) return null;
                d.Remove(key); _file.Save(d);
                return e;
            }
        }

        /// <summary>The value could not be put back in Windows: its copy stays, for another try.</summary>
        public static void PutBack(string key, Entry? e)
        {
            if (e == null) return;
            lock (_lock) { var d = _file.Load(); if (d.TryAdd(key, e)) _file.Save(d); }
        }

        public static string RegKey(string hive, string sub, string name) => $"reg|{hive}|{sub}|{name}";
        public static string SvcKey(string name) => "svc|" + name;
        public const string PowerKey = "power|scheme";

        public static Entry ReadReg(RegistryKey hive, string sub, string name)
        {
            using var k = hive.OpenSubKey(sub);
            var v = k?.GetValue(name);
            // a text value (e.g. MinAnimate "1") was seen as missing, and Undo deleted it
            return v is int i ? new Entry { Exists = true, Value = i }
                 : v is string t ? new Entry { Exists = true, IsText = true, Text = t }
                 : new Entry { Exists = false };
        }

        public static Entry ReadService(string name)
        {
            using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}");
            if (k?.GetValue("Start") is not int start) return new Entry { Exists = false };
            return new Entry { Exists = true, Value = start, Delayed = k.GetValue("DelayedAutostart") is int d ? d : 0 };
        }

        internal static string ScNameOf(string startType) => startType switch
        {
            "Automatic" => "auto", "Automatic (delayed)" => "delayed-auto", "Manual" => "demand", _ => "disabled",
        };

        /// <summary>sc command for the start type (2 auto, 3 manual, 4 disabled).</summary>
        public static string ScStartType(Entry e) => e.Value switch
        {
            2 => e.Delayed == 1 ? "delayed-auto" : "auto",
            3 => "demand",
            4 => "disabled",
            0 => "boot",
            1 => "system",
            _ => "demand",
        };
    }
}
