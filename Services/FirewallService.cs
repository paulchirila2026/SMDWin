using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace SMDWin.Services
{
    public class FirewallRule
    {
        public string Name        { get; set; } = "";
        /// <summary>The rule's unique id in Windows (Get-NetFirewallRule .Name, e.g. {GUID}); two duplicates share the display
        /// name but not this — it is what removes one copy without touching the other.</summary>
        public string Id          { get; set; } = "";
        public string AppPath     { get; set; } = "";
        public string AppName     { get; set; } = "";
        public string Direction   { get; set; } = "";  // Inbound / Outbound
        public string Action      { get; set; } = "";  // Allow / Block
        public string Protocol    { get; set; } = "";
        public string LocalPorts  { get; set; } = "";
        public string RemotePorts { get; set; } = "";
        public string Profile     { get; set; } = "";
        public bool   Enabled     { get; set; } = true;

        public string DisplayName => ExtractPackageName(Name) ?? Name;

        public string AppDisplayName => !string.IsNullOrEmpty(AppName) ? AppName : (ExtractPackageName(Name) ?? "—");

        private static string? ExtractPackageName(string raw)
        {
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith("@{")) return null;
            var m = System.Text.RegularExpressions.Regex.Match(raw, @"^@\{([^_?}]+)");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>Everything that decides what the rule does: two rules with the same key are exact duplicates.</summary>
        // 21.12: every condition of the rule — two rules alike in name / program / ports but different in addresses, service,
        // network type, app package, ICMP type or edge traversal do different jobs and are NOT duplicates
        public string LocalAddress   { get; set; } = "";
        public string RemoteAddress  { get; set; } = "";
        public string Service        { get; set; } = "";
        public string InterfaceType  { get; set; } = "";
        public string Package        { get; set; } = "";
        public string IcmpType       { get; set; } = "";
        public string EdgeTraversal  { get; set; } = "";
        public string Owner          { get; set; } = "";
        /// <summary>False when one of the conditions could not be read — such a rule is never offered as a duplicate.</summary>
        public bool   FullyRead      { get; set; }
        public string DuplicateKey => string.Join("|", Name, AppPath.ToLowerInvariant(), Direction, Action, Protocol, LocalPorts, RemotePorts, Profile,
                                                  Enabled ? "1" : "0", LocalAddress, RemoteAddress, Service.ToLowerInvariant(), InterfaceType,
                                                  Package, IcmpType, EdgeTraversal, Owner);

        // ── grouping by program (Firewall page) ──
        /// <summary>The program's full path, or the rule name for rules without a program (services, ports).</summary>
        // S171: a version folder in the path (…\Application\158.0.4370.61\msedgewebview2.exe) is merged — one group for
        // the program, not one per version (msedgewebview2 was there 8 times); "Any" / "System" = a rule without a program.
        public string GroupKey => HasProgram
            ? System.Text.RegularExpressions.Regex.Replace(AppPath.ToLowerInvariant(), @"\\\d+(\.\d+)+\\", @"\*\")
            : "~" + DisplayName;
        public bool HasProgram => !string.IsNullOrEmpty(AppPath)
            && !AppPath.Equals("System", StringComparison.OrdinalIgnoreCase) && !AppPath.Equals("Any", StringComparison.OrdinalIgnoreCase);
        public string GroupTitle { get; set; } = "";
        public string GroupSummary { get; set; } = "";
        public string GroupTip { get; set; } = "";
        /// <summary>The second line of a group: the program's path, or what the Windows component is.</summary>
        public string GroupSub { get; set; } = "";
        public int GroupAllow { get; set; }
        public int GroupBlock { get; set; }
        public string GroupAllowText { get; set; } = "";
        public string GroupBlockText { get; set; } = "";
        /// <summary>0 = a program installed by the user, 1 = a Windows program, 2 = a Windows rule without a program.</summary>
        public int GroupOrder { get; set; }

        public string ActionColor => Action == "Allow" ? "#22C55E" : "#EF4444";
        public string DirectionIcon => Direction == "Inbound" ? "⬇" : "⬆";
        public string EnabledText => Enabled ? "✔" : "✘";
        public string EnabledColor => Enabled ? "#22C55E" : "#94A3B8";
        public string StatusLabel => Action == "Allow" ? "✔ Allow" : "🚫 Deny";
        public string ActionText  => Action == "Allow" ? "Allow" : "Block";
        public string ActionTip   => (Action == "Allow" ? "Allowed — click to block this rule" : "Blocked — click to allow this rule")
                                   + (Enabled ? "" : "\nThis rule is turned off in Windows (it does not apply)");
    }

    public class FirewallService
    {
        public async Task<List<FirewallRule>> GetRulesAsync(string filter = "")
        {
            return await Task.Run(() => GetRules(filter));
        }

        private static List<FirewallRule> GetRules(string filter)
        {
            var rules = new List<FirewallRule>();
            try
            {
                // Rules are read through PowerShell (Get-NetFirewallRule + the related filters): .NET/CIM properties with FIXED names,
                // whatever the Windows language (netsh translates its labels → impossible to parse on Windows in another language).
                // 3 bulk queries (not one per rule) + an in-memory join on InstanceID.
                const string script = @"
                    $ErrorActionPreference = 'SilentlyContinue'
                    $rules = Get-NetFirewallRule
                    $ports = Get-NetFirewallPortFilter
                    $apps  = Get-NetFirewallApplicationFilter
                    $addrs = Get-NetFirewallAddressFilter
                    $svcs  = Get-NetFirewallServiceFilter
                    $ifts  = Get-NetFirewallInterfaceTypeFilter
                    $portById = @{}
                    foreach ($p in $ports) { $portById[$p.InstanceID] = $p }
                    $appById = @{}
                    foreach ($a in $apps) { $appById[$a.InstanceID] = $a }
                    $addrById = @{}; foreach ($x in $addrs) { $addrById[$x.InstanceID] = $x }
                    $svcById  = @{}; foreach ($x in $svcs)  { $svcById[$x.InstanceID]  = $x }
                    $iftById  = @{}; foreach ($x in $ifts)  { $iftById[$x.InstanceID]  = $x }
                    $out = foreach ($r in $rules) {
                        $p = $portById[$r.InstanceID]
                        $a = $appById[$r.InstanceID]
                        $ad = $addrById[$r.InstanceID]
                        $sv = $svcById[$r.InstanceID]
                        $it = $iftById[$r.InstanceID]
                        [PSCustomObject]@{
                            Name        = $r.DisplayName
                            Id          = $r.Name
                            Enabled     = ($r.Enabled.ToString() -eq 'True')
                            Direction   = $r.Direction.ToString()
                            Action      = $r.Action.ToString()
                            Profile     = $r.Profile.ToString()
                            Protocol    = if ($p) { $p.Protocol } else { '' }
                            LocalPort   = if ($p) { ($p.LocalPort  -join ',') } else { '' }
                            RemotePort  = if ($p) { ($p.RemotePort -join ',') } else { '' }
                            AppPath     = if ($a) { $a.Program } else { '' }
                            Package     = if ($a) { [string]$a.Package } else { '' }
                            LocalAddr   = if ($ad) { ($ad.LocalAddress -join ',') } else { $null }
                            RemoteAddr  = if ($ad) { ($ad.RemoteAddress -join ',') } else { $null }
                            Service     = if ($sv) { [string]$sv.Service } else { $null }
                            IfType      = if ($it) { [string]$it.InterfaceType } else { $null }
                            Icmp        = if ($p) { ($p.IcmpType -join ',') } else { '' }
                            Edge        = [string]$r.EdgeTraversalPolicy
                            Owner       = [string]$r.Owner
                        }
                    }
                    $out | ConvertTo-Json -Compress -Depth 3
                ";

                var psi = new ProcessStartInfo(SMDWin.Services.WinTool.Exe("powershell.exe"),
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command -")
                {
                    RedirectStandardInput  = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError  = true,
                    UseShellExecute = false,
                    CreateNoWindow  = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                };
                using var proc = Process.Start(psi);
                if (proc == null) return rules;

                proc.StandardInput.Write(script);
                proc.StandardInput.Close();

                var stdoutTask = proc.StandardOutput.ReadToEndAsync();
                var stderrTask = proc.StandardError.ReadToEndAsync();
                bool exited = proc.WaitForExit(20000);
                if (!exited) { try { proc.Kill(entireProcessTree: true); } catch (System.Exception __ignored) { SMDWin.Services.AppLogger.Swallowed(__ignored); } return rules; }
                string output = stdoutTask.GetAwaiter().GetResult();
                _ = stderrTask.GetAwaiter().GetResult();

                rules = ParsePowerShellRules(output);

                // Apply filter
                if (!string.IsNullOrWhiteSpace(filter))
                {
                    string f = filter.ToLowerInvariant();
                    rules = rules.Where(r =>
                        r.Name.ToLowerInvariant().Contains(f) ||
                        r.AppName.ToLowerInvariant().Contains(f) ||
                        r.AppPath.ToLowerInvariant().Contains(f)).ToList();
                }
            }
            catch (Exception ex) { AppLogger.Warning(ex, "FirewallService.GetRulesAsync"); }

            return rules
                .OrderBy(r => r.Action == "Allow" ? 0 : 1)
                .ThenBy(r => r.Direction)
                .ThenBy(r => r.Name)
                .ToList();
        }

        private static List<FirewallRule> ParsePowerShellRules(string json)
        {
            var rules = new List<FirewallRule>();
            if (string.IsNullOrWhiteSpace(json)) return rules;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                // ConvertTo-Json returns a single object (not an array) when there is only one rule — both forms are normalized.
                var root = doc.RootElement;
                IEnumerable<System.Text.Json.JsonElement> items = root.ValueKind == System.Text.Json.JsonValueKind.Array
                    ? root.EnumerateArray()
                    : new[] { root };

                string S(System.Text.Json.JsonElement e, string prop) =>
                    e.TryGetProperty(prop, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String
                        ? v.GetString() ?? "" : "";
                bool B(System.Text.Json.JsonElement e, string prop) =>
                    e.TryGetProperty(prop, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.True;

                foreach (var e in items)
                {
                    string name = S(e, "Name");
                    if (string.IsNullOrEmpty(name)) continue;
                    string appPath = S(e, "AppPath");
                    var rule = new FirewallRule
                    {
                        Name        = name,
                        Id          = S(e, "Id"),
                        Enabled     = B(e, "Enabled"),
                        Direction   = S(e, "Direction"),
                        Action      = S(e, "Action"),
                        Protocol    = S(e, "Protocol"),
                        LocalPorts  = S(e, "LocalPort"),
                        RemotePorts = S(e, "RemotePort"),
                        Profile     = S(e, "Profile"),
                        AppPath     = appPath,
                        LocalAddress  = S(e, "LocalAddr"),
                        RemoteAddress = S(e, "RemoteAddr"),
                        Service       = S(e, "Service"),
                        InterfaceType = S(e, "IfType"),
                        Package       = S(e, "Package"),
                        IcmpType      = S(e, "Icmp"),
                        EdgeTraversal = S(e, "Edge"),
                        Owner         = S(e, "Owner"),
                        // the address, service and network-type filters must all have been read (null = not read)
                        FullyRead     = e.TryGetProperty("LocalAddr", out var la) && la.ValueKind == System.Text.Json.JsonValueKind.String
                                        && e.TryGetProperty("Service", out var sv) && sv.ValueKind == System.Text.Json.JsonValueKind.String
                                        && e.TryGetProperty("IfType", out var it) && it.ValueKind == System.Text.Json.JsonValueKind.String,
                    };
                    if (!string.IsNullOrEmpty(appPath) && !appPath.Equals("System", StringComparison.OrdinalIgnoreCase))
                    {
                        try { rule.AppName = System.IO.Path.GetFileNameWithoutExtension(appPath); }
                        catch { rule.AppName = appPath; }
                    }
                    rules.Add(rule);
                }
            }
            catch (Exception ex) { AppLogger.Warning(ex, "FirewallService.ParsePowerShellRules"); }
            return rules;
        }


        /// <summary>The backup made before the last removal (empty if none).</summary>
        public static string LastBackupPath { get; private set; } = "";

        /// <summary>Exports the firewall policy to Data\FirewallBackups\firewall-yyyyMMdd-HHmmss.wfw. Empty string on failure.</summary>
        public static string BackupPolicy()
        {
            try
            {
                string dir = System.IO.Path.Combine(AppContext.BaseDirectory, "Data", "FirewallBackups");
                System.IO.Directory.CreateDirectory(dir);
                string file = System.IO.Path.Combine(dir, $"firewall-{DateTime.Now:yyyyMMdd-HHmmss}.wfw");
                var psi = new ProcessStartInfo(SMDWin.Services.WinTool.Exe("netsh.exe"), $"advfirewall export \"{file}\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using var p = Process.Start(psi);
                if (p == null) return "";
                _ = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } return ""; }
                bool ok = p.ExitCode == 0 && System.IO.File.Exists(file) && new System.IO.FileInfo(file).Length > 0;
                AppLogger.Info("Firewall backup {0}: {1}", ok ? "saved" : "FAILED", file);
                return ok ? file : "";
            }
            catch (Exception ex) { AppLogger.Warning(ex, "Firewall backup"); return ""; }
        }

        /// <summary>Removes the rules with these Windows ids (Remove-NetFirewallRule -Name). Returns how many are gone afterwards.
        /// Used for exact duplicates only: one copy of each rule always stays.</summary>
        public async Task<int> RemoveRulesByIdAsync(IReadOnlyCollection<string> ids)
        {
            var list = ids.Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList();
            if (list.Count == 0) return 0;
            return await Task.Run(() =>
            {
                int removed = 0;
                // 21.12: the whole firewall policy is exported first (netsh advfirewall export, a .wfw file Windows can import back
                // with "netsh advfirewall import" or the Firewall console) — no backup, no deletion
                LastBackupPath = BackupPolicy();
                if (LastBackupPath.Length == 0) { AppLogger.Warning("Firewall: backup failed — no rule was removed"); return 0; }
                try
                {
                    // in batches, so the command line stays short; single quotes doubled inside the PowerShell string
                    foreach (var batch in list.Chunk(40))
                    {
                        string names = string.Join(",", batch.Select(i => "'" + i.Replace("'", "''") + "'"));
                        string script = "$ErrorActionPreference='SilentlyContinue'\n$n=0\nforeach($id in @(" + names + ")){ Remove-NetFirewallRule -Name $id -ErrorAction SilentlyContinue; if($?){$n++} }\n$n";
                        var psi = new ProcessStartInfo(SMDWin.Services.WinTool.Exe("powershell.exe"), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command -")
                        {
                            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                            UseShellExecute = false, CreateNoWindow = true,
                        };
                        using var proc = Process.Start(psi);
                        if (proc == null) continue;
                        proc.StandardInput.Write(script);
                        proc.StandardInput.Close();
                        var outTask = proc.StandardOutput.ReadToEndAsync();
                        _ = proc.StandardError.ReadToEndAsync();
                        if (!proc.WaitForExit(30000)) { try { proc.Kill(entireProcessTree: true); } catch (Exception kex) { AppLogger.Debug(kex.Message); } continue; }
                        if (int.TryParse(outTask.GetAwaiter().GetResult().Trim().Split('\n').LastOrDefault()?.Trim(), out int n)) removed += n;
                    }
                }
                catch (Exception ex) { AppLogger.Warning(ex, "FirewallService.RemoveRulesByIdAsync"); }
                AppLogger.Info("Firewall: removed {0} of {1} duplicate rules", removed, list.Count);
                InvalidateBlockedCache();
                return removed;
            });
        }

        /// <summary>What each rule did before it was first changed from SMD Win (rule id → "Allow" / "Block"), for "Put back".</summary>
        private static readonly UndoFile<Dictionary<string, string>> _before = new("firewall-actions.json");
        private static readonly object _beforeLock = new();

        public static Dictionary<string, string> ActionsBefore() { lock (_beforeLock) return _before.Load(); }

        /// <summary>
        /// Changes exactly these rules, by their own id. (Until build 221 they were changed by name: every rule with the same name changed too — the other
        /// direction, the other protocol, even another program.) Returns the ids Windows really changed.
        /// </summary>
        public async Task<HashSet<string>> SetActionsAsync(IReadOnlyDictionary<string, bool> allowById, IReadOnlyDictionary<string, string> actionNow)
        {
            var ids = allowById.Keys.Where(k => k.Length > 0).ToList();
            var done = new HashSet<string>();
            if (ids.Count == 0) return done;
            return await Task.Run(() =>
            {
                try
                {
                    lock (_beforeLock)
                    {
                        var before = _before.Load();
                        foreach (var id in ids) if (actionNow.TryGetValue(id, out var now)) before.TryAdd(id, now);
                        if (!_before.Save(before)) { AppLogger.Warning("Firewall: the state of the rules could not be saved — nothing was changed"); return done; }
                    }
                    foreach (var batch in ids.Select((id, i) => (id, i)).Chunk(40))
                    {
                        var (ok, output) = RunScript(ActionScript(batch.Select(b => (b.i, b.id, allowById[b.id]))), 60000);
                        if (!ok) continue;
                        foreach (var line in output.Split('\n'))
                            if (line.Trim().StartsWith("ok ", StringComparison.Ordinal) && int.TryParse(line.Trim()[3..], out int i) && i >= 0 && i < ids.Count) done.Add(ids[i]);
                    }
                    // back to what it was = nothing left to put back
                    lock (_beforeLock)
                    {
                        var before = _before.Load();
                        foreach (var id in ids)
                            if (before.TryGetValue(id, out var was) && (done.Contains(id) ? (allowById[id] ? "Allow" : "Block") : actionNow.GetValueOrDefault(id)) == was) before.Remove(id);
                        _before.Save(before);
                    }
                }
                catch (Exception ex) { AppLogger.Warning(ex, "FirewallService.SetActionsAsync"); }
                AppLogger.Info("Firewall: action changed for {0} of {1} rules", done.Count, ids.Count);
                InvalidateBlockedCache();
                return done;
            });
        }

        /// <summary>One line per rule; each rule is read back and reported by its number only when it has the new action.</summary>
        internal static string ActionScript(IEnumerable<(int Number, string Id, bool Allow)> rules)
        {
            var sb = new System.Text.StringBuilder("$ErrorActionPreference='Stop'\n");
            foreach (var (n, id, allow) in rules)
            {
                string q = Quoted(id), a = allow ? "Allow" : "Block";
                sb.Append($"try {{ Set-NetFirewallRule -Name {q} -Action {a}; if ((Get-NetFirewallRule -Name {q}).Action -eq '{a}') {{ 'ok {n}' }} }} catch {{ }}\n");
            }
            return sb.ToString();
        }

        /// <summary>A text for PowerShell. Letters outside plain English are written as codes: the console may use another code page.</summary>
        internal static string Quoted(string s)
        {
            string plain = "'" + s.Replace("'", "''") + "'";
            if (s.All(c => c is >= ' ' and < (char)127)) return plain;
            var sb = new System.Text.StringBuilder();
            foreach (char c in s) sb.Append(c is >= ' ' and < (char)127 && c != '\\' && c != '\'' ? c.ToString() : $"\\u{(int)c:x4}");
            return "([regex]::Unescape('" + sb + "'))";
        }

        private static (bool Ok, string Output) RunScript(string script, int timeoutMs)
        {
            var psi = new ProcessStartInfo(WinTool.Exe("powershell.exe"), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command -")
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            };
            using var proc = Process.Start(psi);
            if (proc == null) return (false, "");
            var o = proc.StandardOutput.ReadToEndAsync(); var e = proc.StandardError.ReadToEndAsync();
            proc.StandardInput.Write(script + "\n");
            proc.StandardInput.Close();
            if (!proc.WaitForExit(timeoutMs)) { try { proc.Kill(entireProcessTree: true); } catch (Exception ex) { AppLogger.Debug(ex.Message); } return (false, ""); }
            _ = e.GetAwaiter().GetResult();
            return (true, o.GetAwaiter().GetResult());
        }

        // ── App-level block/unblock via Windows Firewall ──────────────────────

        // the rule name includes a fingerprint of the full path: two programs with the same .exe name no longer overwrite each other
        private static string RuleName(string appPath)
        {
            string full = appPath.Trim().ToLowerInvariant();
            var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(full));
            return $"{BlockRulePrefix}{System.IO.Path.GetFileNameWithoutExtension(appPath)}_{Convert.ToHexString(hash, 0, 4)}";
        }
        // the older name (file name only) — for rules created by older versions
        private static string LegacyRuleName(string appPath)
            => $"{BlockRulePrefix}{System.IO.Path.GetFileNameWithoutExtension(appPath)}";

        /// <summary>Creates an outbound BLOCK rule for the given executable path.</summary>
        public async Task<bool> BlockAppAsync(string appPath)
        {
            if (string.IsNullOrWhiteSpace(appPath)) return false;
            return await Task.Run(() =>
            {
                try
                {
                    string name = RuleName(appPath);
                    // Remove any existing rule first
                    RunNetsh($"advfirewall firewall delete rule name=\"{name}\"");
                    // Add new block rule
                    bool ok = RunNetsh(
                        $"advfirewall firewall add rule name=\"{name}\" dir=out action=block program=\"{appPath}\" enable=yes");
                    InvalidateBlockedCache();
                    return ok;
                }
                catch (Exception ex) { AppLogger.Warning(ex, "FirewallService.BlockApp"); return false; }
            });
        }

        /// <summary>Removes the SMDWin outbound BLOCK rule for the given executable.</summary>
        public async Task<bool> UnblockAppAsync(string appPath)
        {
            if (string.IsNullOrWhiteSpace(appPath)) return false;
            return await Task.Run(() =>
            {
                try
                {
                    string name = RuleName(appPath);
                    bool ok = RunNetsh($"advfirewall firewall delete rule name=\"{name}\"");
                    ok |= RunNetsh($"advfirewall firewall delete rule name=\"{LegacyRuleName(appPath)}\"");   // rules created by older versions
                    InvalidateBlockedCache();
                    return ok;
                }
                catch (Exception ex) { AppLogger.Warning(ex, "FirewallService.UnblockApp"); return false; }
            });
        }

        private const string BlockRulePrefix = "SMDWin_Block_";
        private static readonly object _blockedLock = new();
        private static HashSet<string> _blockedNames = new(StringComparer.OrdinalIgnoreCase);
        private static DateTime _blockedLoadedUtc = DateTime.MinValue;

        /// <summary>Returns true if an SMDWin block rule exists for this executable.</summary>
        public bool IsAppBlocked(string appPath)
        {
            if (string.IsNullOrWhiteSpace(appPath)) return false;
            lock (_blockedLock)
            {
                if ((DateTime.UtcNow - _blockedLoadedUtc).TotalSeconds > 20)
                {
                    _blockedNames = LoadBlockedRuleNames();
                    _blockedLoadedUtc = DateTime.UtcNow;
                }
                return _blockedNames.Contains(RuleName(appPath)) || _blockedNames.Contains(LegacyRuleName(appPath));
            }
        }

        private static void InvalidateBlockedCache()
        {
            lock (_blockedLock) _blockedLoadedUtc = DateTime.MinValue;
        }

        // A single enumeration of the rules through the firewall API (in process), instead of one netsh per application.
        private static HashSet<string> LoadBlockedRuleNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                if (type == null) return names;
                dynamic policy = Activator.CreateInstance(type)!;
                foreach (dynamic rule in policy.Rules)
                {
                    string name = rule.Name ?? "";
                    if (name.StartsWith(BlockRulePrefix, StringComparison.OrdinalIgnoreCase)) names.Add(name);
                }
            }
            catch (Exception ex) { AppLogger.Warning(ex, "FirewallService: reading the SMDWin_Block rules failed"); }
            return names;
        }

        private static bool RunNetsh(string args)
        {
            var psi = new ProcessStartInfo(SMDWin.Services.WinTool.Exe("netsh"), args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError  = true,
                UseShellExecute = false,
                CreateNoWindow  = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(8000);
            return proc?.ExitCode == 0;
        }
    }
}
