using System;
using System.Collections.Generic;

namespace SMDWin.Services
{
    /// <summary>
    /// What the known Windows services do and whether they can be turned off, in plain words (en, ro, de, fr). The advice is careful on
    /// purpose: until b205 it said "Disable: YES on SSD" for Windows Search and SysMain, which breaks the search or gains nothing.
    /// Services that are not here keep the description given by Windows.
    /// </summary>
    public static class ServiceDescriptions
    {
        public static string? For(string? serviceName, string? language)
        {
            if (string.IsNullOrEmpty(serviceName) || !Texts.TryGetValue(serviceName, out var t)) return null;
            return t[(language ?? "").ToLowerInvariant() switch { "ro" => 1, "de" => 2, "fr" => 3, _ => 0 }];
        }

        internal static readonly Dictionary<string, string[]> Texts = new(StringComparer.OrdinalIgnoreCase)
        {
            ["wuauserv"] = new[]
            {
                "Windows Update — downloads and installs automatic system and security updates. Leave it on: without it Windows gets no security fixes. Updates can be paused from Windows Settings.",
                "Windows Update — descarcă și instalează actualizări automate de sistem și securitate. Se lasă pornit: fără el Windows nu mai primește reparații de securitate. Actualizările se pot amâna din Setări Windows.",
                "Windows Update — lädt automatische System- und Sicherheitsupdates herunter und installiert sie. Eingeschaltet lassen: Ohne ihn erhält Windows keine Sicherheitsupdates. Updates lassen sich in den Windows-Einstellungen pausieren.",
                "Windows Update — télécharge et installe les mises à jour système et sécurité automatiques. À laisser activé : sans lui, plus de correctifs de sécurité. Les mises à jour peuvent être suspendues dans les Paramètres Windows.",
            },
            ["WinDefend"] = new[]
            {
                "Windows Defender Antivirus — built-in antivirus and antimalware protection. Leave it on, unless another antivirus is installed (Windows then stops it by itself).",
                "Windows Defender Antivirus — protecție antivirus și antimalware încorporată. Se lasă pornit. Dacă există alt antivirus, Windows îl oprește singur.",
                "Windows Defender Antivirus — integrierter Antiviren- und Antimalware-Schutz. Eingeschaltet lassen. Ist ein anderer Virenschutz installiert, schaltet Windows ihn selbst ab.",
                "Windows Defender Antivirus — protection antivirus et antimalware intégrée. À laisser activé. Si un autre antivirus est installé, Windows l'arrête de lui-même.",
            },
            ["Spooler"] = new[]
            {
                "Print Spooler — sends documents to the printers, \"Print to PDF\" included. Can be turned off on a PC that never prints. Printing to PDF stops too.",
                "Print Spooler — trimite documentele la imprimante, inclusiv la „Print to PDF”. Se poate opri pe un PC de la care nu se printează niciodată. Se oprește și salvarea ca PDF prin imprimantă.",
                "Print Spooler — schickt Dokumente an die Drucker, auch an „Print to PDF“. Kann auf einem PC, der nie druckt, abgeschaltet werden. Auch das Drucken als PDF entfällt dann.",
                "Print Spooler — envoie les documents aux imprimantes, « Print to PDF » compris. Peut être désactivé sur un PC qui n'imprime jamais. L'impression en PDF s'arrête aussi.",
            },
            ["bits"] = new[]
            {
                "BITS (Background Intelligent Transfer Service) — background downloads (Windows Update, etc.). Leave it on: Windows Update and the Store download through it.",
                "BITS (Background Intelligent Transfer Service) — descărcări în fundal (Windows Update, etc.). Se lasă pornit: prin el descarcă Windows Update și Microsoft Store.",
                "BITS (Background Intelligent Transfer Service) — Hintergrund-Downloads (Windows Update usw.). Eingeschaltet lassen: Windows Update und der Store laden darüber herunter.",
                "BITS (Background Intelligent Transfer Service) — téléchargements en arrière-plan (Windows Update, etc.). À laisser activé : Windows Update et le Store téléchargent par lui.",
            },
            ["WSearch"] = new[]
            {
                "Windows Search — keeps an index of files, so searches are instant. Leave it on: without it, search in Start, File Explorer and Outlook is slow or misses files. It is worth stopping only on a weak PC with a hard disk that stays at 100%.",
                "Windows Search — ține o listă a fișierelor, ca să fie găsite imediat. Se lasă pornit: fără el, căutarea din Start, Explorer și Outlook merge greu sau nu găsește tot. Merită oprit doar pe un PC slab, cu hard disk care stă la 100%.",
                "Windows Search — führt einen Index der Dateien, damit die Suche sofort antwortet. Eingeschaltet lassen: Ohne ihn ist die Suche in Start, Explorer und Outlook langsam oder unvollständig. Abschalten lohnt nur auf einem schwachen PC mit Festplatte, die ständig bei 100 % liegt.",
                "Windows Search — tient un index des fichiers, pour une recherche immédiate. À laisser activé : sans lui, la recherche (Démarrer, Explorateur, Outlook) est lente ou incomplète. À n'arrêter que sur un PC faible dont le disque dur reste à 100 %.",
            },
            ["DiagTrack"] = new[]
            {
                "Connected User Experiences & Telemetry — sends usage data to Microsoft. Can be turned off: Windows works the same, Microsoft gets less usage data.",
                "Connected User Experiences & Telemetry — trimite date de utilizare la Microsoft. Se poate opri: Windows merge la fel, iar Microsoft primește mai puține date de utilizare.",
                "Connected User Experiences & Telemetry — sendet Nutzungsdaten an Microsoft. Kann abgeschaltet werden: Windows läuft genauso, Microsoft erhält weniger Nutzungsdaten.",
                "Connected User Experiences & Telemetry — envoie des données d'utilisation à Microsoft. Peut être désactivé : Windows fonctionne pareil, Microsoft reçoit moins de données d'utilisation.",
            },
            ["SysMain"] = new[]
            {
                "SysMain (Superfetch) — loads the programs used often into memory ahead of time. Leave it on, also on an SSD. It is worth stopping only if it keeps the hard disk at 100%.",
                "SysMain (Superfetch) — încarcă din timp în memorie programele folosite des. Se lasă pornit, și pe SSD. Merită oprit doar dacă ține hard diskul la 100%.",
                "SysMain (Superfetch) — lädt oft benutzte Programme vorab in den Arbeitsspeicher. Eingeschaltet lassen, auch mit SSD. Abschalten lohnt nur, wenn er die Festplatte bei 100 % hält.",
                "SysMain (Superfetch) — charge à l'avance en mémoire les programmes souvent utilisés. À laisser activé, même avec un SSD. À n'arrêter que s'il maintient le disque dur à 100 %.",
            },
            ["wscsvc"] = new[]
            {
                "Windows Security Center — monitors antivirus and firewall status. Leave it on: it is part of the PC's protection.",
                "Windows Security Center — monitorizează starea antivirus și firewall. Se lasă pornit: face parte din protecția PC-ului.",
                "Windows Security Center — überwacht den Status von Antivirus und Firewall. Eingeschaltet lassen: Er gehört zum Schutz des PCs.",
                "Windows Security Center — surveille l'état de l'antivirus et du pare-feu. À laisser activé : il fait partie de la protection du PC.",
            },
            ["MpsSvc"] = new[]
            {
                "Windows Firewall — filters network traffic and blocks unauthorized connections. Leave it on: it is part of the PC's protection.",
                "Windows Firewall — filtrează traficul de rețea și blochează conexiuni neautorizate. Se lasă pornit: face parte din protecția PC-ului.",
                "Windows Firewall — filtert den Netzwerkverkehr und blockiert unautorisierte Verbindungen. Eingeschaltet lassen: Er gehört zum Schutz des PCs.",
                "Windows Firewall — filtre le trafic réseau et bloque les connexions non autorisées. À laisser activé : il fait partie de la protection du PC.",
            },
            ["EventLog"] = new[]
            {
                "Windows Event Log — records system, application, and security events. Leave it on: without it there is no trace of errors and crashes, here or in Windows.",
                "Windows Event Log — înregistrează evenimentele de sistem, aplicații și securitate. Se lasă pornit: fără el nu rămâne nicio urmă a erorilor și blocărilor, nici aici, nici în Windows.",
                "Windows Event Log — protokolliert System-, Anwendungs- und Sicherheitsereignisse. Eingeschaltet lassen: Ohne ihn bleibt von Fehlern und Abstürzen keine Spur, weder hier noch in Windows.",
                "Windows Event Log — enregistre les événements système, applicatifs et de sécurité. À laisser activé : sans lui, aucune trace des erreurs et des plantages, ni ici ni dans Windows.",
            },
            ["RpcSs"] = new[]
            {
                "Remote Procedure Call (RPC) — core infrastructure for inter-process communication. Leave it on: Windows does not work properly without it.",
                "Remote Procedure Call (RPC) — infrastructură de bază pentru comunicarea între procese. Se lasă pornit: fără el Windows nu merge cum trebuie.",
                "Remote Procedure Call (RPC) — Kerninfrastruktur für die Kommunikation zwischen Prozessen. Eingeschaltet lassen: Ohne ihn arbeitet Windows nicht richtig.",
                "Remote Procedure Call (RPC) — infrastructure de base pour la communication entre processus. À laisser activé : sans lui, Windows ne fonctionne pas correctement.",
            },
            ["Schedule"] = new[]
            {
                "Task Scheduler — runs automated tasks at scheduled times. Leave it on: Windows does not work properly without it.",
                "Task Scheduler — rulează sarcini automate la ore programate. Se lasă pornit: fără el Windows nu merge cum trebuie.",
                "Task Scheduler — führt automatisierte Aufgaben zu geplanten Zeiten aus. Eingeschaltet lassen: Ohne ihn arbeitet Windows nicht richtig.",
                "Task Scheduler — exécute des tâches automatisées à des heures programmées. À laisser activé : sans lui, Windows ne fonctionne pas correctement.",
            },
            ["CryptSvc"] = new[]
            {
                "Cryptographic Services — verifies digital signatures of Windows drivers and files. Leave it on: Windows does not work properly without it.",
                "Cryptographic Services — verifică semnăturile digitale ale driverelor și fișierelor Windows. Se lasă pornit: fără el Windows nu merge cum trebuie.",
                "Cryptographic Services — überprüft digitale Signaturen von Windows-Treibern und -Dateien. Eingeschaltet lassen: Ohne ihn arbeitet Windows nicht richtig.",
                "Cryptographic Services — vérifie les signatures numériques des pilotes et fichiers Windows. À laisser activé : sans lui, Windows ne fonctionne pas correctement.",
            },
            ["TrustedInstaller"] = new[]
            {
                "Windows Modules Installer — installs Windows updates and optional components. Leave it as it is: it starts only while Windows installs something.",
                "Windows Modules Installer — instalează actualizări Windows și componente opționale. Se lasă așa cum este: pornește doar cât timp Windows instalează ceva.",
                "Windows Modules Installer — installiert Windows-Updates und optionale Komponenten. So lassen: Er startet nur, während Windows etwas installiert.",
                "Windows Modules Installer — installe les mises à jour Windows et les composants optionnels. À laisser tel quel : il ne démarre que pendant une installation de Windows.",
            },
            ["WMPNetworkSvc"] = new[]
            {
                "Windows Media Player Network Sharing — shares music and films over the local network. Can be turned off if music and films are not shared from this PC.",
                "Windows Media Player Network Sharing — oferă muzica și filmele în rețeaua locală. Se poate opri dacă de pe acest PC nu se oferă muzică sau filme în rețea.",
                "Windows Media Player Network Sharing — gibt Musik und Filme im lokalen Netzwerk frei. Kann abgeschaltet werden, wenn dieser PC keine Musik oder Filme freigibt.",
                "Windows Media Player Network Sharing — partage la musique et les films sur le réseau local. Peut être désactivé si ce PC ne partage ni musique ni films.",
            },
            ["RemoteRegistry"] = new[]
            {
                "Remote Registry — allows editing the Windows registry from another machine on the network. Best kept off: only company networks need it.",
                "Remote Registry — permite modificarea registrului Windows de pe o altă mașină în rețea. Cel mai bine rămâne oprit: e nevoie de el doar în rețelele de firmă.",
                "Remote Registry — ermöglicht die Bearbeitung der Windows-Registrierung von einem anderen Rechner im Netzwerk. Am besten ausgeschaltet: Nur Firmennetzwerke brauchen ihn.",
                "Remote Registry — permet de modifier le registre Windows depuis une autre machine du réseau. Mieux vaut le laisser désactivé : seuls les réseaux d'entreprise en ont besoin.",
            },
            ["LanmanServer"] = new[]
            {
                "Server (File & Printer Sharing) — shares files and printers on the local network. Can be turned off if this PC shares no folders or printers. Reaching other PCs still works.",
                "Server (File & Printer Sharing) — partajare fișiere și imprimante în rețea locală. Se poate opri dacă PC-ul nu oferă foldere sau imprimante în rețea. Accesul la alte PC-uri merge în continuare.",
                "Server (Datei- und Druckerfreigabe) — gibt Dateien und Drucker im lokalen Netzwerk frei. Kann abgeschaltet werden, wenn dieser PC keine Ordner oder Drucker freigibt. Der Zugriff auf andere PCs funktioniert weiter.",
                "Server (partage de fichiers et d'imprimantes) — partage des fichiers et imprimantes sur le réseau local. Peut être désactivé si ce PC ne partage ni dossiers ni imprimantes. L'accès aux autres PC continue de fonctionner.",
            },
            ["Dnscache"] = new[]
            {
                "DNS Client — caches DNS lookups for faster browsing. Leave it on: Windows does not work properly without it.",
                "DNS Client — cache de rezolvare DNS pentru navigare mai rapidă. Se lasă pornit: fără el Windows nu merge cum trebuie.",
                "DNS Client — zwischenspeichert DNS-Abfragen für schnelleres Surfen. Eingeschaltet lassen: Ohne ihn arbeitet Windows nicht richtig.",
                "DNS Client — met en cache les résolutions DNS pour une navigation plus rapide. À laisser activé : sans lui, Windows ne fonctionne pas correctement.",
            },
            ["DHCP"] = new[]
            {
                "DHCP Client — automatically obtains an IP address from the router. Leave it on: without it the PC usually has no network.",
                "DHCP Client — obține automat adresa IP de la router. Se lasă pornit: fără el PC-ul rămâne de obicei fără rețea.",
                "DHCP Client — bezieht automatisch eine IP-Adresse vom Router. Eingeschaltet lassen: Ohne ihn hat der PC meist kein Netzwerk.",
                "DHCP Client — obtient automatiquement une adresse IP depuis le routeur. À laisser activé : sans lui, le PC n'a en général plus de réseau.",
            },
            ["Netlogon"] = new[]
            {
                "Netlogon — authentication in a Windows Active Directory domain. Leave it as it is: it works only on company PCs, joined to a domain.",
                "Netlogon — autentificare în domeniu Windows Active Directory. Se lasă așa cum este: lucrează doar pe PC-urile de firmă, legate la un domeniu.",
                "Netlogon — Authentifizierung in einer Windows Active Directory-Domäne. So lassen: Er arbeitet nur auf Firmen-PCs in einer Domäne.",
                "Netlogon — authentification dans un domaine Windows Active Directory. À laisser tel quel : il ne travaille que sur les PC d'entreprise, dans un domaine.",
            },
            ["W32Time"] = new[]
            {
                "Windows Time — automatically syncs the clock with NTP servers. Leave it on: with a wrong clock, websites and sign-ins stop working.",
                "Windows Time — sincronizare automată ceas cu servere NTP. Se lasă pornit: cu ceasul greșit nu mai merg site-urile și conectarea la conturi.",
                "Windows Time — synchronisiert die Uhr automatisch mit NTP-Servern. Eingeschaltet lassen: Bei falscher Uhrzeit funktionieren Webseiten und Anmeldungen nicht mehr.",
                "Windows Time — synchronise automatiquement l'horloge avec des serveurs NTP. À laisser activé : avec une heure fausse, les sites et les connexions ne marchent plus.",
            },
            ["WerSvc"] = new[]
            {
                "Windows Error Reporting — sends error reports to Microsoft. Can be turned off, but then the details of program crashes are no longer saved.",
                "Windows Error Reporting — trimite rapoarte de eroare la Microsoft. Se poate opri, dar atunci nu se mai salvează detaliile când se blochează un program.",
                "Windows Error Reporting — sendet Fehlerberichte an Microsoft. Kann abgeschaltet werden, dann werden Details zu Programmabstürzen nicht mehr gespeichert.",
                "Windows Error Reporting — envoie des rapports d'erreur à Microsoft. Peut être désactivé, mais les détails des plantages de programmes ne sont alors plus enregistrés.",
            },
            ["lmhosts"] = new[]
            {
                "TCP/IP NetBIOS Helper — resolves legacy NetBIOS names (LAN). Can be turned off on a home network with new devices. Old network drives and printers may need it.",
                "TCP/IP NetBIOS Helper — rezolvare nume NetBIOS vechi (LAN). Se poate opri într-o rețea de acasă cu aparate noi. Unele imprimante și discuri de rețea vechi au nevoie de el.",
                "TCP/IP NetBIOS Helper — löst veraltete NetBIOS-Namen auf (LAN). Kann im Heimnetz mit neuen Geräten abgeschaltet werden. Alte Netzlaufwerke und Drucker brauchen ihn eventuell.",
                "TCP/IP NetBIOS Helper — résout les anciens noms NetBIOS (LAN). Peut être désactivé sur un réseau domestique récent. D'anciens disques ou imprimantes réseau peuvent en avoir besoin.",
            },
            ["TabletInputService"] = new[]
            {
                "Touch Keyboard and Handwriting — touch keyboard and handwriting input. Leave it on, also without a touchscreen: typing in Start and in Windows apps can stop without it.",
                "Touch Keyboard and Handwriting — tastatură tactilă și scriere de mână. Se lasă pornit și fără ecran tactil: fără el se poate bloca scrisul în Start și în aplicațiile Windows.",
                "Touch Keyboard and Handwriting — Touch-Tastatur und Handschrifteingabe. Eingeschaltet lassen, auch ohne Touchscreen: Ohne ihn kann die Eingabe in Start und Windows-Apps ausfallen.",
                "Touch Keyboard and Handwriting — clavier tactile et saisie manuscrite. À laisser activé, même sans écran tactile : sans lui, la saisie dans Démarrer et les applications Windows peut se bloquer.",
            },
            ["Fax"] = new[]
            {
                "Fax — sending and receiving faxes. Can be turned off: it starts only when a fax is sent.",
                "Fax — transmitere și primire faxuri. Se poate opri: pornește doar când se trimite un fax.",
                "Fax — Senden und Empfangen von Faxen. Kann abgeschaltet werden: Er startet nur beim Senden eines Fax.",
                "Fax — envoi et réception de fax. Peut être désactivé : il ne démarre que pour envoyer un fax.",
            },
            ["XblGameSave"] = new[]
            {
                "Xbox Live Game Save — syncs Xbox game saves. Can be turned off if Xbox / Game Pass games are not played here.",
                "Xbox Live Game Save — sincronizare save-uri jocuri Xbox. Se poate opri dacă nu se joacă jocuri Xbox / Game Pass pe acest PC.",
                "Xbox Live Game Save — synchronisiert Xbox-Spielstände. Kann abgeschaltet werden, wenn hier keine Xbox- / Game-Pass-Spiele gespielt werden.",
                "Xbox Live Game Save — synchronise les sauvegardes de jeux Xbox. Peut être désactivé si l'on ne joue pas à des jeux Xbox / Game Pass ici.",
            },
            ["XboxGipSvc"] = new[]
            {
                "Xbox Accessory Management — Xbox controller drivers. Can be turned off if no Xbox controller is used.",
                "Xbox Accessory Management — drivere controller Xbox. Se poate opri dacă nu se folosește un controller Xbox.",
                "Xbox Accessory Management — Treiber für Xbox-Controller. Kann abgeschaltet werden, wenn kein Xbox-Controller benutzt wird.",
                "Xbox Accessory Management — pilotes de manette Xbox. Peut être désactivé si aucune manette Xbox n'est utilisée.",
            },
            ["OneSyncSvc"] = new[]
            {
                "Sync Host — syncs mail, contacts, calendar (Outlook, People). Leave it on if the Mail, Calendar or Contacts apps of Windows are used.",
                "Sync Host — sincronizare mail, contacte, calendar (Outlook, People). Se lasă pornit dacă se folosesc aplicațiile Mail, Calendar sau Persoane din Windows.",
                "Sync Host — synchronisiert Mail, Kontakte, Kalender (Outlook, People). Eingeschaltet lassen, wenn Mail, Kalender oder Kontakte von Windows benutzt werden.",
                "Sync Host — synchronise mail, contacts, calendrier (Outlook, People). À laisser activé si les applications Courrier, Calendrier ou Contacts de Windows sont utilisées.",
            },
            ["CDPSvc"] = new[]
            {
                "Connected Devices Platform — connects Windows devices (phone, IoT). Can be turned off if the PC is not linked to a phone and nearby sharing is not used.",
                "Connected Devices Platform — conectare dispozitive Windows (telefon, IoT). Se poate opri dacă PC-ul nu e legat de un telefon și nu se folosește partajarea cu dispozitivele din apropiere.",
                "Connected Devices Platform — verbindet Windows-Geräte (Telefon, IoT). Kann abgeschaltet werden, wenn der PC nicht mit einem Handy verbunden ist und die Umgebungsfreigabe nicht genutzt wird.",
                "Connected Devices Platform — connecte des appareils Windows (téléphone, IoT). Peut être désactivé si le PC n'est pas lié à un téléphone et que le partage de proximité n'est pas utilisé.",
            },
            ["VSS"] = new[]
            {
                "Volume Shadow Copy (VSS) — restore points and incremental backup. Leave it as it is: it starts only for restore points and backups, which do not work without it.",
                "Volume Shadow Copy (VSS) — punct de restaurare și backup incremental. Se lasă așa cum este: pornește doar pentru punctele de restaurare și copiile de siguranță, care nu merg fără el.",
                "Volume Shadow Copy (VSS) — Wiederherstellungspunkte und inkrementelles Backup. So lassen: Er startet nur für Wiederherstellungspunkte und Sicherungen, die ohne ihn nicht funktionieren.",
                "Volume Shadow Copy (VSS) — points de restauration et sauvegarde incrémentielle. À laisser tel quel : il ne démarre que pour les points de restauration et les sauvegardes, qui ne marchent pas sans lui.",
            },
            ["MSDTC"] = new[]
            {
                "Distributed Transaction Coordinator — distributed transactions (enterprise databases). Leave it as it is: it starts only when a database program asks for it.",
                "Distributed Transaction Coordinator — tranzacții distribuite (baze de date enterprise). Se lasă așa cum este: pornește doar când îl cere un program cu baze de date.",
                "Distributed Transaction Coordinator — verteilte Transaktionen (Unternehmensdatenbanken). So lassen: Er startet nur, wenn ein Datenbankprogramm ihn braucht.",
                "Distributed Transaction Coordinator — transactions distribuées (bases de données d'entreprise). À laisser tel quel : il ne démarre que si un programme de base de données le demande.",
            },
            ["TermService"] = new[]
            {
                "Remote Desktop Services — remote desktop access via RDP. Can be turned off if nobody connects to this PC with Remote Desktop.",
                "Remote Desktop Services — acces desktop la distanță prin RDP. Se poate opri dacă nimeni nu se conectează la acest PC prin Remote Desktop.",
                "Remote Desktop Services — Remotedesktopzugriff über RDP. Kann abgeschaltet werden, wenn sich niemand per Remotedesktop mit diesem PC verbindet.",
                "Remote Desktop Services — accès bureau à distance via RDP. Peut être désactivé si personne ne se connecte à ce PC par Bureau à distance.",
            },
        };
    }
}
