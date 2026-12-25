using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SMDWin.Services
{
    /// <summary>
    /// What was in Windows before a change made from SMD Win, kept for Undo. These values belong to ONE computer, while the program often runs from
    /// a stick used on many: with one common file, the values of the first computer were put into the second one (audit of 25.12.2026).
    ///
    /// Two copies are written, each marked with the computer it belongs to:
    ///   • on the computer itself (C:\ProgramData\SMDWin\Undo) — still there when the stick is gone or another copy of SMD Win is used;
    ///   • next to the program (Data\Undo\&lt;computer&gt;) — when the first one cannot be written.
    /// The one with the higher number is the current one. Emptying is written too, so an old copy on another stick never comes back to life.
    /// </summary>
    public sealed class UndoFile<T> where T : class, new()
    {
        private sealed class Envelope
        {
            public string Machine { get; set; } = "";
            public long Revision { get; set; }
            public DateTime SavedUtc { get; set; }
            public T? Data { get; set; }
        }

        private readonly string _pcPath, _dataPath, _machine, _legacyPath;
        private readonly bool _adoptLegacy;

        /// <param name="legacyPath">the common file of older versions</param>
        /// <param name="adoptLegacy">true when that file can only be from this computer (the program is installed on it, not on a stick)</param>
        internal UndoFile(string name, string pcFolder, string dataFolder, string machine, string legacyPath, bool adoptLegacy)
        {
            _machine = machine;
            _pcPath = Path.Combine(pcFolder, name);
            _dataPath = Path.Combine(dataFolder, machine, name);
            _legacyPath = legacyPath;
            _adoptLegacy = adoptLegacy;
        }

        public UndoFile(string name) : this(name, UndoFolders.Pc, AppPaths.Data("Undo"), MachineIdentity.Code, AppPaths.Data(name), UndoFolders.ProgramIsOnSystemDrive) { }

        /// <summary>The values kept for this computer (empty when there are none).</summary>
        public T Load()
        {
            var env = Current();
            if (env != null) return env.Data ?? new T();
            if (_adoptLegacy && ReadLegacy() is T old)
            {
                if (Save(old)) try { File.Delete(_legacyPath); } catch (Exception ex) { AppLogger.Swallowed(ex); }
                return old;
            }
            return new T();
        }

        /// <summary>false when neither copy could be written: then the change must not be made, since it could not be undone.</summary>
        public bool Save(T? data)
        {
            var env = new Envelope { Machine = _machine, Revision = (Current()?.Revision ?? 0) + 1, SavedUtc = DateTime.UtcNow, Data = data };
            string json = JsonSerializer.Serialize(env, new JsonSerializerOptions { WriteIndented = true });
            bool any = false;
            foreach (var path in new[] { _pcPath, _dataPath })
                try { SafeFile.WriteAllText(path, json, durable: true); any = true; }
                catch (Exception ex) { AppLogger.Warning(ex, "UndoFile.Save " + path); }
            return any;
        }

        /// <summary>Nothing left to undo.</summary>
        public void Clear() { if (Current()?.Data != null) Save(null); }

        private Envelope? Current()
        {
            Envelope? a = Read(_pcPath), b = Read(_dataPath);
            return a == null ? b : b == null ? a : b.Revision > a.Revision ? b : a;
        }

        private Envelope? Read(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var env = JsonSerializer.Deserialize<Envelope>(File.ReadAllText(path));
                return env != null && env.Machine == _machine ? env : null;   // a disk copied to another computer brings the file along
            }
            catch (Exception ex) { AppLogger.Warning(ex, "UndoFile.Read " + path); return null; }
        }

        private T? ReadLegacy()
        {
            try { return File.Exists(_legacyPath) ? JsonSerializer.Deserialize<T>(File.ReadAllText(_legacyPath)) : null; }
            catch (Exception ex) { AppLogger.Warning(ex, "UndoFile.ReadLegacy " + _legacyPath); return null; }
        }
    }

    internal static class UndoFolders
    {
        public static string Pc => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SMDWin", "Undo");

        /// <summary>The program is on the same drive as Windows: its Data folder was never on another computer.</summary>
        public static bool ProgramIsOnSystemDrive => string.Equals(
            Path.GetPathRoot(AppPaths.DataDirectory), Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), StringComparison.OrdinalIgnoreCase);

        public static string CodeOf(string machine) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(machine.ToUpperInvariant())), 0, 6);
    }
}
