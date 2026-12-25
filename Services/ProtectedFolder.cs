using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SMDWin.Services
{
    /// <summary>
    /// A temporary folder from which SMD Win starts a program as administrator. The program itself is checked and held open, but it also loads what
    /// lies next to it (a .dll) — so nobody without administrator rights may write in that folder.
    /// </summary>
    internal static class ProtectedFolder
    {
        /// <summary>Makes the folder writable only for administrators and Windows, then deletes what is not in <paramref name="keep"/> (a file put
        /// there earlier). Does nothing without administrator rights: then there is nothing to gain from the folder either.</summary>
        public static void Secure(string dir, IReadOnlyCollection<string>? keep = null)
        {
            if (!Environment.IsPrivilegedProcess) return;
            try
            {
                var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                var rules = new DirectorySecurity();
                rules.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                rules.SetOwner(admins);
                const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
                void Allow(WellKnownSidType who, FileSystemRights what) => rules.AddAccessRule(
                    new FileSystemAccessRule(new SecurityIdentifier(who, null), what, inherit, PropagationFlags.None, AccessControlType.Allow));
                Allow(WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.FullControl);
                Allow(WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl);
                Allow(WellKnownSidType.BuiltinUsersSid, FileSystemRights.ReadAndExecute);
                var info = Directory.CreateDirectory(dir);
                info.SetAccessControl(rules);
                foreach (var f in info.GetFiles().Where(f => keep == null || !keep.Contains(f.Name, StringComparer.OrdinalIgnoreCase)))
                {
                    AppLogger.Warning("ProtectedFolder: {0} does not belong here — deleted", f.FullName);
                    try { f.Delete(); } catch (Exception ex) { AppLogger.Warning(ex, "ProtectedFolder: " + f.FullName); }
                }
            }
            catch (Exception ex) { AppLogger.Warning(ex, "ProtectedFolder.Secure " + dir); }
        }
    }
}
