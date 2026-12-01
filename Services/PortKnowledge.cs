using System.Collections.Generic;

namespace SMDWin.Services
{
    /// <summary>
    /// What an open TCP port usually means, in plain words, and how much attention it deserves:
    /// 0 = normal, 1 = worth checking (should not be reachable from other networks), 2 = risky when open to other PCs.
    /// </summary>
    public static class PortKnowledge
    {
        public readonly record struct Info(string Meaning, int Level);

        private static readonly Dictionary<int, (string Meaning, int Level)> Known = new()
        {
            [7]    = ("Simple TCP/IP Services (echo) — old Windows feature, better turned off", 1),
            [9]    = ("Simple TCP/IP Services (discard) — old Windows feature, better turned off", 1),
            [13]   = ("Simple TCP/IP Services (daytime) — old Windows feature, better turned off", 1),
            [17]   = ("Simple TCP/IP Services (quote of the day) — old Windows feature, better turned off", 1),
            [19]   = ("Simple TCP/IP Services (chargen) — old, can be abused for attacks, better turned off", 2),
            [21]   = ("FTP file transfer — sends passwords unencrypted", 2),
            [22]   = ("SSH remote console — fine when it is yours and has a strong password", 1),
            [23]   = ("Telnet — remote console without encryption, should not be open", 2),
            [25]   = ("SMTP e-mail server", 1),
            [53]   = ("DNS — name lookups (normal on a router)", 0),
            [80]   = ("Web page (HTTP) — on a router or printer: its settings page", 0),
            [110]  = ("POP3 e-mail", 1),
            [135]  = ("Windows RPC — normal on Windows, must not be reachable from the internet", 0),
            [139]  = ("Windows file sharing (NetBIOS) — normal in a home network", 1),
            [143]  = ("IMAP e-mail", 1),
            [443]  = ("Secure web page (HTTPS)", 0),
            [445]  = ("Windows file sharing (SMB) — normal at home, dangerous if open to the internet", 1),
            [515]  = ("Printer (LPD)", 0),
            [554]  = ("Video stream (RTSP) — cameras and recorders", 1),
            [631]  = ("Printer (IPP)", 0),
            [1433] = ("Microsoft SQL Server database", 1),
            [1723] = ("Old VPN (PPTP) — weak encryption", 2),
            [1900] = ("UPnP — devices announcing themselves in the network", 1),
            [3306] = ("MySQL database", 1),
            [3389] = ("Remote Desktop — only with a strong password, never open to the internet", 2),
            [5000] = ("UPnP / web control panel of a device", 1),
            [5040] = ("Windows service (Connected Devices Platform) — normal", 0),
            [5357] = ("Windows network discovery (WSD) — normal", 0),
            [5432] = ("PostgreSQL database", 1),
            [5900] = ("VNC remote control — check that it has a password", 2),
            [7680] = ("Windows Update sharing (Delivery Optimisation) — normal", 0),
            [8000] = ("Web control panel of a device or a test server", 1),
            [8080] = ("Web proxy or the control panel of a device", 1),
            [8443] = ("Secure web control panel of a device", 0),
            [9100] = ("Printer (raw printing) — normal on a printer", 0),
            [27036]= ("Steam (game streaming in the home network)", 0),
            [37777]= ("Dahua camera / recorder service", 1),
            [49664]= ("Windows internal service (dynamic port) — normal", 0),
        };

        /// <summary>The usual ports a preset "Common ports" checks (fast instead of a whole range).</summary>
        public static readonly int[] Common =
        {
            21, 22, 23, 25, 53, 80, 110, 135, 139, 143, 443, 445, 515, 554, 631, 1433, 1723, 1900, 3306, 3389,
            5000, 5357, 5432, 5900, 7680, 8000, 8080, 8443, 9100, 27036, 37777,
        };

        /// <summary>Ports for printers and cameras.</summary>
        public static readonly int[] PrinterCamera = { 80, 443, 515, 554, 631, 8000, 8080, 8443, 9100, 37777, 34567, 8899 };

        public static Info? Lookup(int port)
        {
            if (Known.TryGetValue(port, out var k)) return new Info(k.Meaning, k.Level);
            if (port >= 49152) return new Info("Windows or a program, dynamic port — usually normal", 0);
            return null;
        }
    }
}
