# Changelog

All notable changes to SMD Win are listed here, newest first.
Dates are in day.month.year format.

## [Unreleased]

### Added
- Power, Battery tab: the charge over the last 24 hours or 3 days, with the time on battery and on the charger. Windows keeps this history, so it is there from the first start. The page now reaches the bottom of the window.
- Stress test: when a test stops for safety, the reason stays on the page until it is closed, and is also in the notifications, the history, the PDF and the Health window.
- Battery: one that takes power from the charger but does not fill is marked as suspect.
- Benchmark: says when the processor reached its temperature limit even if it kept its speed, when a cool processor is held back by its power limit, and when a disk answers from its own memory.
- Apps: when winget cannot start, the page says so.

### Changed
- No warning at start when the PC has no internet. The alarm comes only if the connection worked and then dropped.
- Disks: a warning that comes only from the Windows log no longer shows a made-up 80 %; it says where it comes from. Errors from before the disk was installed are not counted.
- “TJ MAX reached” only at the real limit of the processor.
- About window: the earlier look is back.
- Small screens at a high scale (under 1200 points wide) get smaller contents automatically.
- A graphics driver installed while the program runs is picked up without a restart.
- PDF report: all graphics cards in the header, clearer labels for the battery capacity and the maximum values.
- More disks and memory modules recognised.

### Fixed
- Two sudden restarts two minutes apart were counted as one.
- The maker written twice in the model (“HP HP ProBook”).
- Two disks of the same model were shown as one on the Dashboard.
- Self-test: cools down between stages, tells apart “not tested”, “stopped by temperature” and a problem of the program, and no longer warns without a reason.

## [0.4.9.1 Beta] — 28.12.2026

### Fixed
- “Run is not a Visual or Visual3D”: after a self-test, a click on a name in the menu could end with this message instead of opening the page.
- The window could stand still for many seconds at start, and shorter times during tests, on laptops where Windows lists the network adapters slowly. The adapters, Wi-Fi and Bluetooth are read in the background now.
- Graphics card power: the made-up number some laptop cards give when they fall asleep (590 W at rest) is no longer shown, recorded or put in reports.
- Settings use the whole width of the page.
- Battery health: a thinner bar, which fills up with a short gleam when the page is opened.
- Benchmark: the advice for a slow NVMe drive no longer speaks of a SATA cable.

## [0.4.9 Beta] — 27.12.2026

### Added
- Game test (Temp & Stress): a slow flight over the Bay of Kotor, drawn with Direct3D 11, that loads the parts of the PC in stages — graphics card, processor, memory, disk, power jumps, everything at once. Four levels of detail or automatic, choice of the graphics card, temperature limits, and a clock with milliseconds that stays readable on a frozen screen.
- Black box: during any stress test, what every part does is written straight to the disk five times a second. After a freeze or a sudden restart the program says at the next start when it happened, in which stage, which part stopped answering first and what to try next.
- The video memory is filled and checked while the game test runs.
- The game test says what it could not test (too little free memory or disk space, no temperatures, no recording) instead of calling the run clean, names the exact driver error and the longest pause of the picture.
- Game test in the background: the scene in a small window at 30 frames a second, no other load, while the PC is used as always and the black box records — for PCs that freeze after hours of light work. M (or Ctrl+Alt+M from any program) marks an incident; pauses over one second are marked by themselves and the values around them are saved as a table.
- After a stop, “Repeat only this stage” starts the same stage alone, from the same part of the flight.
- New installations start with the Spectrum style; a saved choice stays.
- Metal: one calm surface for the title bar and the menu. After changing from Metal to another style, the title bar, its Windows colour and the temperature and ping lines take the new colours at once.
- Temp & Stress: the game test is one of the choices of the test bar, no longer a separate button.
- Temp & Stress: the test bar no longer jumps while a test runs; what does not fit goes into “⋯” (Reset, PDF, then the chart interval).
- Health window: no health percentage any more. The result says in words how many things need checking, a bar shows what is to check, not tested and fine, the problems come first and a missing test has its button on the card.
- Power, Battery tab: one dial, the state written next to it, and the battery health as a single bar in the colour of its state. Programs at 0 % are no longer listed; the last starts and stops are on one line.
- Benchmark: a mark worked out from fewer parts says so right under it; the cards follow the order of the drawing and no longer repeat its dials; a part without a result says why.
- Drivers: the devices without a driver are a table with the maker and the identifier, so two graphics cards with the same Windows name can be told apart; one blue button searches them all.
- Dashboard: the disk dial says what it shows. Startup: one or two measured starts are a line, not a chart. Settings: the controls stand closer to their labels.
- Benchmark: “the processor kept its speed” is no longer said next to “keeps 85 %”.
- Texts that were cut: the “No Turbo” button, the last date in Event Viewer, the SMART table header.
- Processor: “limited by the motherboard” is said only when the low clock lasts and the power use is low too; short pauses between bursts of work were taken for it.
- Graphics tests do not run on the processor when the video driver is missing: they say the card could not be tested.
- Battery: at 0 % on the charger without charging it is shown as suspect, with no health percentage.
- Storage: an SSD that Windows reads only partly shows “no errors, partial data”, not 100 %.
- Light mode also when no video driver is installed; the full mode returns with the driver.
- Drivers: the page opens at once and the list follows.
- Readable white text on every main button of the dark Spectrum style.
- Benchmark: a hard disk stays a hard disk. When its small random reads come from a cache, the access time is measured over the whole disk instead; before, a 5400 rpm disk got the 4K mark of an SSD.
- Start-up on slow PCs: the icons next to the clock are created after the window, and the state of the services is asked in the background.
- The light mode for weak PCs is decided for each computer, also when the program runs from a stick used on several PCs.
- SMART: moved sectors, repeated reads and failed motor starts are also read from the disk's own statistics; a disagreement with attribute 05 is mentioned.
- Hardware errors (WHEA): the report names the device that reported them and the one behind it; in the health check they are under Stability, not under Processor.
- Self-test: only the benchmark runs of this PC go into the archive.
- GPU stress on integrated graphics: smaller pieces of work, so the window keeps answering.
- Benchmark: the PC is kept awake; a part measured while the PC slept or stood still is not counted and the run is not compared with others. “Slowed down from heat” is said only when the processor test itself shows it; a power limit, the battery or an unclear cause are named as such.
- Self-test: long interruptions are listed and lower the score; a steady clock with Turbo switched off is no longer a warning.
- Black box: records the benchmark too, shows when the window stopped answering, and a restart alone no longer points at the power supply.
- Main buttons: readable white text in every style.
- The download dial writes the unit under the figure.
- Self-test: pictures of the Dashboard in every style, dark and light; a minimized window is opened (behind the others) for the pictures.
- After a stop the report asks what was seen (the picture froze / it restarted by itself), lists the events of Windows around that moment and no longer guesses from the time until the next start.
- RAM stress: every value of the buffer is checked, with changing patterns (before: one in 64). Disk stress: the data read back is compared with what was written.
- The bay is drawn from photographed materials: limestone cliffs, woods made of real trees, stone villages along the slopes, clouds with thin ice clouds above, soft shadows, boats with wakes. The light goes from noon to sunset in 45 minutes. The villages have awnings, half-open shutters, landing stages and moored boats; small ferries cross the bay. The scene is read only when the test starts and its memory is given back afterwards.

### Fixed
- Undo on a stick used on several PCs: the values from before a change are kept for each PC, and on the PC itself. Before, the second PC could get back the values of the first one.
- Services turned on again get the start type they had (Manual, delayed start), not always Automatic.
- “Stay on this Windows version” asked for Windows 10 on Windows 11. A lock made by an older build is corrected when the program starts; unlocking puts back the policy that was there before.
- Optimize: a setting whose old value cannot be saved is not changed, and a revert that Windows refuses can be tried again.
- A damaged settings file no longer resets everything without a word: the last good copy is used and the damaged file is kept.
- Saved data (settings, undo values, histories) can no longer be left half written by a power loss or a stick pulled out.
- “Remove the sensor driver on closing” removes it only from the PCs where SMD Win installed it.
- Windows programs (netsh, powercfg, PowerShell…) are started by their full path. Before, a file with the same name next to SMDWin.exe could have started instead, with administrator rights.
- The sensor driver installer and smartctl run from folders that only administrators can change, and the installer stays locked from the check until it starts.
- Leftovers after an uninstall: all of them are listed before the question, and a registry key is deleted only when its copy was really saved.
- The BitLocker key is copied only on request; keys and Wi-Fi passwords stay out of the clipboard history and are not sent to other devices.
- Startup: the scheduled tasks that start with Windows are listed again, at once and in any Windows language; turning one off is checked afterwards.
- Startup: 32-bit programs can be turned off; shortcuts and services turned off from here stay in the list, also those turned off in Task Manager.
- Health check: an antivirus that is off with old definitions is no longer reported as active; one that is on with old definitions is a warning. The firewall of an expired suite no longer hides that the one in Windows is on.
- Drivers: “Back up this driver” really saves the driver, and the result is told only after the files were found.
- Uninstall: works for older programs whose command has spaces and no quotes; a missing uninstaller is said.
- Firewall: a click changes only that rule, not every rule with the same name. After “Block all”, “Put back” returns each rule to what it was, instead of allowing everything.
- Battery: laptops with two batteries show both, added up and one by one; the health check goes by the weaker one. A changed battery is noticed without restarting the program.
- Clock: the last synchronization is read in any Windows language, and a clock that follows only the PC itself is said.
- The program now runs on .NET 10 (security fixes until November 2028; those for .NET 8 ended in November 2026). It is still one exe with nothing to install.
- A start-up crash that could appear when the start window asked for a colour before the main window.
- Network settings changed but not confirmed with “Keep” also go back when the program is closed before the 30 seconds end.
- The shutdown timer is shown as active only when Windows accepted it, and as cancelled only when Windows cancelled it.
- Surface scan: fast new hard disks (over 250 MB/s) are measured correctly.
- Power history: the chosen period and filter are visible again on their buttons.
- An error in one button is told in one line, instead of the general error window.
- Several messages that existed only in English or only in Romanian are now in all four languages.
- The temporary files left by older versions are removed.

## [0.4.8 Beta] — 21.12.2026

### Added
- Per-core check: each processor core alone, with calculations whose answers are known and a cache test — names an unstable or slow core (P / E cores compared separately).
- Video memory test: most of the graphics card's memory filled with known patterns, copied by the card and checked word by word; the card can be chosen when there are several.
- CPU stress: every test thread checks known answers about once a second and reports a stalled thread.
- Benchmark: Office / Gaming / Workstation marks, the part that holds the PC back, comparison with the last run on this PC and the run-to-run variation; a clear outcome (completed / stopped / partial / failed) and unstable drive speeds flagged with their range.
- Battery test: wear as reported, capacity really measured, lowest voltage under load and a plain working / replace verdict, kept apart.
- RAM full scan: 30 s retention step and the first wrong addresses.
- Firewall: a full backup (.wfw) is saved before duplicates are deleted; duplicates compare every condition of a rule.
- HardwareDB 1.0 (processors, memory, graphics cards, drives) for limits and product sheets; SSD life also from the rated endurance (TBW).
- Self-test: results.json, SMDWin's own crash log, PC findings kept apart from the app's own results.

### Changed
- Settings: tabs across the top instead of a second menu, larger theme and style previews, a small dot for changed options, "N of 8 selected" for the notification area icons.
- Cards: 8 px corners and a visible edge in Dark; "Busy" in blue for heavy use; the Dashboard says "Low space" apart from the drive's health; System Info in three groups (Hardware · Connectivity · Windows and security); the RAM Diagnostics card is compact, says what each test checks and keeps the last result.
- "Could not check" is never shown as OK: no SMART data, an unreadable hardware error log, a stopped or out-of-memory RAM test, the software renderer in the GPU test.
- Health Check: the processor limit comes from its own TjMax; no 49 % cap — critical problems are shown first and separately, with the share of checks really made; throttling says whether its cause is confirmed, probable or unknown.
- Max Load is recorded like the other stress tests and is not presented as a power supply certification; a stress test stops if the processor temperature is lost for 30 s.
- Storage: surface scan, SMART reading and verdicts reworked (incomplete scans, late smartctl answers, 0 % life shown, failure prediction first).

### Fixed
- GPU stress dispatched past the Direct3D limit and counted work that never ran.
- Dashboard figures stayed white on the Light theme until the next reading.
- Several texts cut, low contrast in Dark (Power History hours, battery timer) and unclear wording.

## [0.4.7 Beta] — 15.12.2026

### Added
- Drive readings: the drive's own device statistics (SATA) give the exact data written and read and the wear when the usual attributes do not; a library of 17 real drives checks every SMART rule automatically.
- Health window: two halves (Hardware / Software) with one card per category, a score bar that fills while checking, new checks (two antivirus programs, battery misread or dead, tiny page file) and a one-page client report.
- Drivers: power switches in the details — wake the PC, Windows may turn it off, only a magic packet wakes it (network cards).
- Power: "Keep awake" Off / 30 min / 1 h / 2 h / Always; processor step "No Turbo".
- Process Monitor: five live cards (processor, memory, disk, network, graphics card), usage shading in the columns, a side panel with this PC or the chosen process.
- Firewall: rules grouped by program, with Block / Allow per rule and for the whole program.
- Light mode once on weak PCs; a log note when the previous session ended abruptly.

### Changed
- Themes: Metal (aluminium menu) and a brighter Duotone; Spectrum page colours in the titles.
- Power & sleep and Battery tabs reorganised to fit one screen; charts over 30 minutes with a scale.
- Settings: cards in rows of two; defaults for new installs — background monitoring "Reduced", the close button sends SMD Win to the notification area.
- One search box style everywhere.
- Single channel memory is information, not a warning (and is not mentioned on one-slot laptops).
- Health score colour follows the score (97 % with one pending update is green).
- Nothing animates while the window is minimized or in the notification area.

### Fixed
- Network › Apps did not open.
- A black flash when choosing Metal on Light; the Dashboard disk bar kept the old colour after a theme change.
- LAN details window blurred; DNS lookups that failed in the background; DNS and Firewall layouts.
- Samsung OEM SSDs: command timeouts and maker counters no longer lower the health; attribute 243 named as a copy of "written".
- Memory size shown as 12 GB on 2 × 8 GB laptops; processor sensor missing at the start of a self-test.

## [0.4.6.1 Beta] — 13.12.2026

### Added
- Processor limited by the motherboard (BD PROCHOT): detected from a very low clock under load with a cool processor, explained in plain words — only on the charger, on the charger, on battery or on a desktop — with the likely causes (charger not recognised, power jack, charging circuit, battery) and the checks in order. Shown on Temp & Stress, in the alerts and in the stress test report.
- Firewall: one row per program that opens to its rules, with a summary (allow / block, directions, protocols, profiles); exact duplicates counted and removed with "Delete duplicates" (one copy of each rule stays); a switch between the grouped view and all rules.
- Checks for testing on many computers, written to the log: sensors that do not move, values that do not fit together, how long and why the processor was limited, how fast it heats up and cools down, battery capacity / jumps / discharge, every alert shown, page opening times and UI freezes — a summary after each stress test and when the app closes; the power source and the real clock in the log.

### Changed
- Stress test: the processor alert threshold is TjMax − 5 (95 °C for most processors) and an alert appears only when the processor really slows down because of the heat or stays at the threshold for more than 30 s — 90 °C under a stress test is normal for most laptops.
- Temp & Stress: Reset Min/Max and PDF stay visible next to the interval when the bar has room; on narrow windows they move into "⋯".

### Fixed
- The Dashboard no longer slows down the longer it stays open (the pulse at the end of the chart lines piled up work on every redraw); page changes are fast again with the Spectrum style.
- A laptop held at 0.4 GHz by its motherboard was reported as a harmless "Power Limit" when its base clock was low (2.5 GHz).

## [0.4.6 Beta] — December 2026

### Added
- Network › Settings: address, mask, gateway and DNS per network card; 10 DNS presets timed from this PC; a free-address check and "Find a free one"; a backup before every change, named backups, export / import; an automatic undo after 30 s unless confirmed, with router / name / internet checks; adapter order, encrypted DNS (Windows 11), hosts file, proxy, MAC address; the quick repairs (flush DNS, renew IP, MTU, winsock) plus a full network reset, in a 2 × 2 card grid. The Quick fixes tab is part of it now.
- Themes: Settings › Appearance › Style — Blue, Graphite, Duotone and Spectrum (per-page colours), each on Light and Dark. The chart colour comes from the theme (the right-click "Chart color" choice is gone); the accent colours moved to the Experiments window; Mica is an on / off switch.
- Drivers: problems first, main components, a folded tree of the other devices (virtual ones hidden), details under the row, a context menu with wake-from-sleep and power-saving switches.
- Process Monitor: tree tab with folding, multi-select, priority, efficiency mode, low disk priority, end process tree, memory dump, Find window, extra columns (threads, handles, parent, publisher), possible leaks marked, the program's full name, tooltips on every action.
- Self-test: smartctl dumps of every drive, only the current session's log, private details (serials, MAC, public IP) hidden.
- A restore point before Optimize, the Windows Update switch and disabling services (at most one an hour).

### Changed
- Disk verdict: wear and bad sectors only from the attributes that mean them (pre-fail vs old-age), life left only from model-reliable counters, a few bad sectors = Watch, many = Failing, a score under 90 = Watch only; data written and SSD life checked for sense; a failed self-test, smartctl's warning bit and recent unreadable areas count.
- GPU benchmark: implausible timings rejected (very fast calls, identical samples, memory read far above copy); marks from 1 to 10.
- Device drawings at real size: rear view in desktop bays (SATA plugs as on a real drive), top view elsewhere; M.2 SATA vs NVMe; the all-in-one power supply seen from above.
- Sensors every 3 s while the window is in the background; Temp & Stress Top processes can fold; fan duty shown per fan.
- About: version and build.

### Fixed
- Crash when opening Drivers on some PCs (an animation while the list was emptied).
- PCs with a broken WMI: CPU, RAM and graphics read another way; the self-test reports it.
- LAN scan: "NEW" is a label, not part of the name.

## [0.4.5 Beta] — December 2026

### Changed
- Start-up: the window no longer waits more than 3.5 s for the sensor driver and the Dashboard data; the process list preload starts 8 s later.
- Storage: the drive/partition picker is the same bar on SMART, Surface Scan, Benchmark and Space usage (choice on the left, action on the right).
- Sidebar: the open page shows the filled Fluent icon (as in Windows 11 Settings); the "test running" badge no longer covers the icon when the sidebar is collapsed.
- Benchmark: idle device drawing no longer redraws 60 times a second (SMD Win was the top battery user on that page); note when the processor stayed well under its clock; integrated-graphics callout no longer crosses the memory.
- No more multi-second freeze after the benchmark / memory test (background garbage collection instead of a blocking one).
- Sensors are read at most every 2 s on battery (unless a test runs).
- Screenshots: no empty band at 125–150 % scaling, previous thumbnail not captured.
- RAM: clearer "needs more RAM" wording, "Hard faults" counts read operations, laptop memory speed limit worded as normal, "Dual Channel (likely)" when Windows does not report it.
- Power: action buttons switch to icons when names do not fit, cost line wraps, ignored sleep blockers no longer listed twice, fading chart fills, "Measuring…" in the apps list.
- Diagnostics log: modal dialogs are no longer reported as UI stalls.
- Storage: drive picker buttons are now one line (36 px); Space usage partitions are compact pills the same height as Scan.
- Storage benchmark: larger speed dials, smaller live chart.
- Dashboard charts glide only at ~1 s sensor reads; at 2–3 s they step once per reading.
- RAM usage is read with a direct kernel call (no performance counter on the UI thread) — fixes multi-second UI stalls during disk scans/benchmarks.
- Benchmark "processor busy" check uses the lowest of the last 5 readings (short spikes no longer count).
- Surface scan: note for slow SSD reads (old data on low-cost SSDs).
- Diagnostics log: CPU-WATCH per-thread breakdown no longer shows 0 %.
- Dashboard charts: one reading behind, the line runs in a straight segment from the previous value to the new one over the whole interval (smooth at 3 s readings).
- Space usage: the partition buttons and Scan sit in the totals card (one row less).
- Benchmark: a 10 s cooling pause before the graphics test; the rows in the drawing follow the test order; the storage test moves to another partition of the same disk when C: is short of space; the processor check no longer counts SMD Win's own load; the drawings no longer have heat pipes over the processor or the arm through the foot.
- Notifications: the panel keeps Mica (it no longer takes the focus); the same warning at most once an hour, with a "Hide repeated notifications" setting.
- Temp & Stress: "SMDWin (stress test)" in Top processes while a test runs; the graphics load in the normal colour.
- System Info: clean processor name, "Life left" for SSDs, "almost full" everywhere, "Driver from 2019" instead of "Old driver", TPM and Secure Boot not counted as missing on Intel Macs. SMART: "Wear" follows the life left.
- Drivers: translucent cards like the other pages.
- Tables take the colour of their card (no more grey/brown block on Mica).
- Dashboard charts glide smoothly again at slow readings (also behind other windows, at a lower frame rate); with animations off they move once per reading.
- Drive and partition pickers are real buttons with a soft edge, a light shadow and an accent glow on hover; Space usage picks the partition with buttons and "Scan" is the main button until the first scan.
- Dashboard: GPU "Idle" only under 10 %; the RAM figure turns orange only from 90 %; the temperature colour follows the card limit; Secure Boot shows "Not supported" (grey) on PCs that cannot have it, such as Intel Macs.
- PC optimisation (audit): Undo no longer deletes text values (MinAnimate) and writes them back as text; a service turned back on also starts again right away; "News and interests" also works on Windows 11 (Widgets); refused commands are logged as failed; clearer descriptions of what each change costs; a hint about a restore point before applying.
- SMART: an SSD shows how much it writes per day and about how many years of life are left at that pace (from the history kept on this PC).
- Network › Apps: the columns fit a narrower window; a note when Windows sends no network events.
- Storage: on USB drives the serial is labelled as possibly the adapter's.
- Disks: one word for the state — Healthy, Warning or Critical — with the reason in the tooltip; the figure never says more than the word (at most 80 % with a warning, 40 % when critical). Unstable sectors are a warning, unreadable ones critical; read/write errors in the Windows log make a warning.
- Partitions under 4 GB and system partitions (System Reserved, Recovery, EFI) no longer raise "almost full".
- RAM: "Critical" only when memory really runs out; 90 % in use is "High".
- GPU load is read like Task Manager (the busiest engine, not the sum of all engines).
- Surface scan: the sector map fills its card, slow and unreadable blocks are clearly different (unreadable with a cross), big "now" speed and scanned size, the first blocks are read again before being called slow, SSDs show "Life left", texts translated.
- Storage: drive picker as buttons on SMART, Surface scan and Benchmark (the choice is shared); taller activity charts with two or three disks; SMART table without side scrolling.
- Lower CPU use: the Dashboard charts glide only while the window is in front; a CPU-WATCH line in the log every minute shows what uses the processor.
- Pages open with a short fade only; slimmer card headers and footers; the ping status turns red only after about a minute without an answer.
- Cards and tables are the same everywhere: slightly see-through, taking the Mica tint like Windows Settings (the network tables, the storage drive header and some buttons were opaque grey and looked brownish next to the tinted window).
- Settings › Window transparency (Mica): how much of the desktop colour shows through the window, from all Mica to almost solid (Windows 11).
- Storage overview: "Drive 1 of 1" is no longer shown with a single drive (the model is the title).
- Traceroute: a looked-up city that cannot be true for the measured time (a company answering from many cities, e.g. Cloudflare listed in San Francisco while answering in 16 ms) is shown as "a server near you"; the provider's name on its internal hops; "—" instead of repeating the address as the name; a dotted line over hops that did not answer; "8, 9 · Bucharest" on the map.
- DNS: long answers (e.g. google.com's text records) are no longer cut, so SPF and the TXT list are right (EDNS0, then TCP when still cut); the map moved to the right column.
- Ports: no more repeated columns (protocol, status, service); a "Turn off…" button for the old Simple TCP/IP Services (ports 7, 9, 13, 17, 19).
- LAN: the broadcast address is no longer listed as a device; this PC shows its MAC and maker; cameras (answer on 554) and printers (9100 / 631 / 515) are recognised by a short port check; cash registers / POS (Datecs and others).
- Network › Apps: the Risk column appears only when a program has a risk mark; narrower columns so Location fits.
- Power › Power use now: a line from the first reading instead of "Collecting data…".
- Network › LAN: devices appear in the table as soon as they answer (no more 40 s of empty table); a Type column (router, this PC, computer, phone, printer, camera, TV…, guessed from the maker and the name); devices not seen in the previous scan of the same network are marked "new"; a summary line (how many of each type).
- Network › Traceroute: what each hop is (your router, your provider's network, the provider's exit to the internet, the destination — e.g. "Google Public DNS"), an explanation for hops that do not answer, a chart of the time to each hop with the biggest increase marked, a map of the route (approximate: router names with airport codes, or the country), a one-sentence verdict. Optional, after asking once: owner and city of each public address (ipinfo.io).
- Network › DNS: country / owner of each address, mail servers (MX), name servers (NS), alias (CNAME), IPv6, text records, e-mail protection (SPF, DMARC), reverse name for an address, the same name asked to your DNS server and to Cloudflare, Google and Quad9 with the answer time, a warning when your DNS server blocks or redirects the name, and a map of the servers.
- Network › Ports: quick choices (this PC, the router, printer / camera — common ports in a few seconds, or 1–1024), for each open port what it usually is and whether it deserves attention (normal / check / risky), on this PC the program that opened it, a progress bar and a summary.
- Network tools start with a card that explains the test instead of an empty table.
- Processor load as in Task Manager ("% Processor Utility", counts turbo); the first reading after start, which showed 100 %, is skipped. The Benchmark "processor busy" note now says it was measured at the start of the test, and the check card refreshes every 2 s.
- About window in the Windows 11 style: a standard title bar, the values one per row (the build date is no longer cut), standard buttons, the new logo; the logo's heartbeat is slower.
- Storage › Benchmark: much larger read/write dials while the test runs, a lower chart.
- Ping chart: the newest point slides in from the right edge instead of appearing at once.
- Opening a page: one short fade and rise of the whole page (as in Windows 11 Settings) instead of the cards coming in one by one, which looked jerky on slower PCs.
- Dark theme: the remaining warm (brownish) greys of tables and cards replaced with the neutral Windows greys; Light theme greys neutral too.
- Screenshots (camera button and self-test) have a solid background again (they showed a transparent checkerboard with Mica).
- Contrast: TPM and licence values on the Dashboard kept the Light text colour after switching to Dark; driver arrows, disabled firewall rules; wider columns in Apps (name, "old → new" version) and Startup; long service names in a tooltip.
- Stability: the app's Windows resource counts (drawing and window objects, handles, threads) are written to the log every few minutes; when Windows runs out of them (error 1816 "Not enough quota") the app logs the counts and closes cleanly instead of showing an error dialog.
- Self-test fixes (build 133): Wi-Fi access points table — the Security column stayed white after switching to the Light theme; it now follows the theme. Manufacturer column wider.
- Better contrast for page subtitles, the sidebar search hint, stress plan labels and secondary card labels (no extra transparency on top of the secondary text colour).
- Dashboard: an idle CPU/GPU is no longer drawn in the accent colour (a red accent made it look like an error).

## [0.4.4 Beta] — November 2026

### Changed
- Process analysis: the CPU chart uses a fixed 0–100 % scale (3 % no longer looks like a full chart).
- The small logo (under 30 px: taskbar, tray, menu) keeps its pulse, so it does not look empty; new app icon.
- Wi-Fi channel analysis: the 2.4 GHz chart ends at channel 13 and uses the whole width (channel 14 only when a network uses it).
- Network › LAN: the device details open as a separate panel with an edge and a shadow, clearly above the list.
- Process Monitor: the charts in the four cards are about twice as tall.
- Search fields in the menu and in Process Monitor look like the Windows ones (the typed text was cut off in Process Monitor).
- Toggle switches as in Windows 11: an outlined track when off, a solid accent track with a small white knob when on.
- Storage › Space usage: right-click on a block — open the folder in Explorer, show it, copy its path or move it to the Recycle Bin (with a confirmation); Windows, program and system folders, the Users folder and profile folders are protected.
- Storage › SMART: "Life left (estimate)" for SSDs — the years left at today's writing rate, from the saved SMART readings (shown only after a few days of history).
- Surface Scan watchdog: SMART is read every minute; the scan pauses while the disk is too hot (HDD 55 °C, SSD 70 °C) and stops if 8 or more sectors are reallocated during the scan.
- Storage › Overview: the drive cards fill the page from the first display (they used to leave an empty strip until the window was resized).
- Event Viewer: the "Last year" map uses the whole card width; the "Last year / Selected range" switch is readable on the Light theme.
- Logo retouched: a thinner pulse, one violet segment between the blues and the warm colours, unlit segments drawn as a faint version of their own colour; under 30 px (taskbar, tray, menu) a simpler ten-segment ring without the pulse. New app icon.
- "CPU temp", "GPU temp", "Disk I/O", "Top CPU" and "Top RAM" on the Dashboard are translated (Romanian, German, French).
- Windows look, round 2: the cards built directly in code (Power, RAM, System Info, Storage, Drivers, Network, dialogs) use the same 4 px corners; buttons have no shadow; the theme previews in Settings show the new colours.
- Section labels in normal letters on every page ("CPU temp", "Storage", "Time remaining" instead of capitals); status badges (STRESS, THROTTLE, LIVE) stay in capitals.
- New look, closer to Windows 11 (Settings / Task Manager): neutral grey colours instead of the navy tint, cards with 4 px corners, a fine edge and no shadow, no coloured lights in the background; on Windows 11 the window uses Mica, as Settings does. Layout, charts and buttons are unchanged.
- Accent colour: follows the Windows accent by default; Settings › Appearance offers presets or any colour ("Custom…"). Charts use the accent colour (they stay blue when the accent looks like a warning colour, e.g. red or orange).
- Menu group titles in normal letters ("Hardware" instead of "HARDWARE").

## [0.4.3 Beta] — November 2026

### Changed
- Network › Apps: new "Group by program" button — all processes of the same program (for example several ffmpeg) become one row with the traffic and connections added up.
- Network › Wi-Fi › Channel analysis: the channel map now uses the whole width; the "Your connection" card moved next to Interference and Recommendations; the −67 dBm caption was removed (the line stays).
- Event Viewer: the year map follows the level buttons — Critical, Error or Warning show only the days with that kind of event.
- Network › Overview: the "Active connections" card now looks like the Adapters card (rows with an app tile, the busiest destination under the name, connection count on the right, amber dot for risky programs).
- build.bat: finds the real SMDWin.exe (it used to point to a file that did not exist).
- Ping monitor chart now glides smoothly like the other charts.
- Space usage uses the NTFS index again; it falls back to file-by-file scanning only when the estimated index size really does not fit in free memory.
- Wi-Fi channel analysis: fixed the cut-off table header, network names on the hills chart appear only on hover; removed the QR button from saved Wi-Fi passwords.
- About window: logo animation twice as fast, softer blue top glow.
- Removed the empty PowerShell sidebar entry that reappeared after clearing the search box.
- Settings: "Data & reports", Sensor logging and Sensor data sharing moved to the developer window (new "Moved settings" tab); sensor driver state shown as an LED, the Install row appears in Advanced only when the driver is missing; page columns rebalanced.
- Dashboard: the LIVE badge now shows a steady green/orange LED by sensor driver state (with tooltip); "PC health" renamed "Health"; the RAM card keeps only its red border, its background is no longer tinted.
- **Wi-Fi › Channel analysis** (new tab): every access point in range, read from the Windows WLAN API with the details each router announces (channel width, Wi-Fi 4–7, MIMO streams, max speed, WPA2/WPA3/PMF, WPS, clients and channel load, country). A chart draws each network as a hill as wide as the block it uses on 2.4 / 5 / 6 GHz, with the 1 / 6 / 11 guides, the DFS area and the recommended channel. Cards for your connection (and the other units of your mesh), the interference on your channel (same channel vs partial overlap, crowding per channel) and recommendations (best channel and width, security findings, band steering). Full sortable table; rescans every 10 s while visible.
- USB drives: SMART is also tried through the older SATA bridges (JMicron, Cypress, Prolific, Sunplus); the card shows the connection (speed, UAS or BOT mode, adapter chip maker — a USB 3 device on a USB 2 link in amber); when the adapter does not pass the health data, the app says which adapter it is and that a direct connection or another adapter would show it; USB sticks and memory cards are explained as having no SMART.
- Windows on another drive: Event Viewer and BSOD can read a Windows that is not running — the internal disk of a PC started from a rescue stick (Hiren's BootCD PE / WinPE: chosen by itself when there is only one) or the disk of another PC on USB. The logs come from its .evtx files and the dumps from its Minidump folder; the year calendar follows. A window shows what its System log says about the last 90 days (last start, normal and unexpected shutdowns, blue screens, disk and WHEA errors, the likely cause) and runs offline checks (SFC, DISM scan, CHKDSK) in their own console.
- Windows Update off: now done with the pause Windows itself offers (stretched to 10 years) plus the "no automatic updates" policy, instead of disabling the update services — Settings shows "Updates paused" instead of an error. A PC turned off with the old method is switched over automatically; turning it back on restores the exact previous values. When Windows still asks for a restart, the app explains that it finishes updates installed before the pause (also in Health check).
- Disk health: one verdict for every screen and report (Storage, SMART, Dashboard, System Info, Surface Scan, Health check, notifications, exports). The figure is the lower of the SMART score and the life left an SSD reports; the state no longer depends on the temperature or on time once spent hot, so an NVMe no longer shows "93 %" on one page, "100 % — Needs attention" on another and "minimum 100 %" in Health check. Disks without SMART data are shown as "no health data" instead of 0 %.
- Health check: Windows Update paused from SMD Win is shown as information, not as pending updates; the most frequent critical event is named; Secure Boot / TPM text shortened (the explanation is in the tooltip); "Clock" renamed "Time sync"; new check "Hardware errors (WHEA)" for the last 30 days; the verdict explains why the dial counts fewer checks than the groups.
- Storage: every disk card starts with a title band ("Drive 1 of 2", the model and its drive letters), so the cards of two disks cannot be mixed up.
- Storage: the hard-disk drawing moves — the platter spins fast while it is on screen and the head arm jumps between tracks when the disk reads or writes (never over the hub). Nothing moves with animations turned off.
- Event Viewer: a "Last year" calendar (GitHub style) on the chart card — red = blue screen, orange = serious errors, light orange = small problems; months and days are labelled, a click on a day loads it in the table; under it: the first serious error of the year, the blue screens and the last 30 days.
- Dark background: the blue lights are back at 80 % of the 0.4 Beta strength (the red alert likewise).
- Benchmark drawings: a fan's spin speed now follows the load much more slowly (about two seconds to speed up or slow down), so at idle it turns steadily instead of in jerks when the processor load flickers
- Opening a page has one motion: the cards come in one after another. The page is no longer shown whole first and then restarted card by card (the extra fade and slide are gone)
- Background alert (red above 90 °C) also works on the Light theme, as a soft red wash; it goes back to normal only below 87 °C, so a reading hovering around the limit no longer makes it flicker
- Network › traffic chart: the scale never goes below 500 KB/s (4 Mbit/s), so a few hundred KB/s of background traffic no longer fills half the chart
- Memory: the dual-channel advice is translated and worded correctly (a second matching module turns on Dual Channel: up to twice the transfer speed, not twice the frequency)
- GitHub: the workflows use the current action versions (Node 24); "Build check" also runs on check/* branches, so a change is tested before it reaches main
- The build number comes from the source (build-number.txt, raised with each source package) and is no longer counted on each publish, so the same code has the same build number on every computer and in the GitHub release.
- Temp & Stress › GPU test: works the whole card, closer to OCCT. The old test repeated one chain of calculations (part of the units waited for the previous result) and painted with one-colour fills, which modern cards do almost for free — on a GTX 1080 Ti it drew 191 W against 274 W in OCCT. Now each step runs 8 independent calculation chains with a read and a write in a large buffer spread over the video memory (64–512 MB), plus a full-screen draw that samples a texture, so the texture units, the pixel writers and the memory work too. The work per frame still starts small and grows only while frames are short, far from the 2 s after which Windows resets the driver.
- Temp & Stress › CPU test: the heavy vector work (AVX2) runs all the time; the lighter integer check now takes 2 s of every 30 s instead of every other 20 s, so the power and the temperature no longer drop in waves (34 W average against 40 W in OCCT on a Xeon E5-2680 v3). 12 parallel calculation chains instead of 8 keep all the units busy.
- Temp & Stress: the graphics card's power (W) has its own row in the sensor list, right after load, with its lowest and highest value (shown when the card reports it).
- Benchmark: the drawing shows the computer's real parts — the memory modules that are fitted (empty slots faint; 2 or 4 slots on a desktop, 2 on the others), the M.2 drive on the board, the 2.5" / 3.5" drives in their bays (up to 3 on a desktop, one 2.5" bay on a laptop, all-in-one or mini PC) and the optical drive when Windows sees one; the storage line points at the drive Windows runs from.
- Benchmark drawings, more realistic: the blowers of laptops, all-in-ones and mini PCs sit right under their fin stacks inside a faint housing, and the heat pipes go round the fan and run along the fins (in the all-in-one they used to end in the fan); 7-blade fans; square memory chips; a shorter, wider M.2 drive; screws, the Wi-Fi card with its antenna wires, the coin battery, speakers with their membranes, smaller laptop hinges, a recognisable power board in the all-in-one, the processor and graphics power plugs and SATA plugs on a desktop; the desktop feet sit under the case.
- Benchmark drawings: the air is drawn as a faint path with short glowing pulses — cool and straight going in, warm and slightly rippling going out — faster with the fans, and about 30 % brighter while the processor or graphics card works. The processor line no longer repeats the thread count shown under it.
- Finishing touches (short, light, off with Settings › Appearance › Animations or Windows' own animation setting): a camera flash and a thumbnail with "Open folder" after a screenshot (on a solid card: the Dark theme's see-through card surface made it look washed out); a tick that draws itself when a stress test, the benchmark or a surface scan ends; the "PC health" dot pulses with every sensor reading; pages slide in by a few pixels; dials sweep from 0 the first time they are shown; a chart that opens with a history draws its line from left to right; copy buttons say "✓ Copied" for a moment.
- Sounds (Settings › Appearance › Sounds, on by default): quiet sounds made by the app itself — a shutter for a screenshot, a short chime when a test ends, a warning when a temperature crosses its limit (once, not on every reading).
- Storage › Overview: the drive cards fill the visible height. With one drive its activity chart grows into the free space; with two or more, the first two fit the screen without scrolling — a taller chart when there is room, otherwise a tighter card (smaller picture, the activity values on two columns, the peak in the chart's tooltip, a chart between 48 and 96 px). Further drives scroll.
- Benchmark: the test threads run below the window's priority — during the all-threads test on a 4-core laptop the window froze for up to 4.6 s. The score is the same (the threads still get all the free processor time). The processor name is shortened ("Intel Core i7-6700HQ" instead of "Intel(R) Core(TM) i7-6700HQ CPU @ 2.60GHz").
- Dashboard: a laptop graphics card that Windows switched off shows "Asleep" (its temperature is the last reading) instead of a frozen value read as live.
- Memory: after the memory test and the benchmark the freed memory is given back to Windows (before, .NET kept it reserved: 2.8 GB held with only 111 MB in use). The self-test lists the memory after each running tool.
- Dark background: only one alert state left — a faint red while the processor or graphics card is above 90 °C, fading back to blue as soon as it drops below (no amber state, no saved Health check result).
- Settings: Advanced is a card on the same page (the sensor read rate is now a compact 3 s / 1 s / 0.5 s choice); the Advanced and About links and the second page are gone (About opens from the logo in the sidebar). The "Data folder" and "Reports folder" rows are removed (both folders are next to SMDWin.exe), so all settings fit on one page. The sensor driver state uses the Windows mark.
- Storage › Surface scan: the progress and the read-speed chart are side by side with "Response time" at the top, and the sector map spans the whole width below, filling the rest of the page.
- Cards no longer light up under the mouse (Dashboard and everywhere else); list rows still do. The remaining coloured pills and dots (Applications, Windows Services, Space usage, Event Viewer, SMART attributes, the sensor banner) are Windows-style state marks with plain words; "Do not disable" is a small lock with neutral text instead of a red pill.
- Page action buttons are 8 px apart with more room inside. Storage: Disk Management and Diskpart are in one "Windows tools" menu button.
- Dark background: three subtle states — blue when all is well (a little stronger than before), a faint amber for warnings, a faint red when something is critical.
- Windows Services: "Quick switches" is one compact row (the explanations are in the tooltips); "Block Win version" is now "Pause feature updates".
- Applications: programs that declare no size get one measured from their folder (shown as an estimate, in the background, remembered between runs). Driver packages have their own "Drivers" filter, a common driver icon, their date under "Installed" and a clean version. No empty size bar for programs without a size; "possibly unwanted" is orange only when there are some.
- Space usage: "yesterday" instead of "1 days ago" (also in System Info and Power), "Open folder" and "Copy path" as icon buttons so the actions fit on one row, finer hatching on "safe to remove" blocks.
- Storage: the shared "Disk activity · All drives" card is gone from every tab, which frees space for the content. Surface scan shows its speed (now, average, min, max) above its own chart again. The last coloured status dots (RAM, Dashboard battery, SMART verdict, disk cards, power checks) are now Windows-style state marks, and the words are in the text colour unless they are a warning. RAM chart labels use sentence case.
- Storage › Overview: every disk card's activity chart has the same height, and each card is as tall as its content. The shared "Disk activity · All drives" chart is shown only on SMART, Surface scan and Benchmark, because on Overview each disk already has its own chart. The activity charts start at 1 minute instead of 5.
- Charts show only the horizontal grid lines by default; the vertical ones can be turned on with "Gridlines" in the chart menu. Storage partition and temperature bars are thin solid bars, as on the Dashboard. Temp & Stress: chart labels in sentence case ("Temperature · highest 73 °C"), values in the normal text colour unless they need attention, and Windows-style state marks.
- Settings: redesigned as one page. All categories (General, Appearance, Alerts, Widget & tray, Sensors, Data & reports) are visible at once, in compact cards on two columns, or one column on a narrow window. Advanced and About open on a separate page with a back button. The tab bar and the coloured icon in front of every row are gone; each card has one simple icon in its title.
- Charts: one grid style everywhere (Dashboard, Temp & Stress, Storage, Network, Benchmark, Power, battery and drive tests). There is no frame around the chart, only thin horizontal and vertical lines in a neutral colour that fade out towards their ends. The Storage "Disk activity" chart is taller and the empty space above and below it is gone; only cards that open something light up under the mouse.
- Dashboard: calmer look. Values are shown in the normal text colour; red is kept for errors and orange for warnings (Secure Boot off is now a warning, not an error). Partition bars are thin solid bars with "free of total" text. Chart labels use sentence case and consistent units (for example "2560 × 1440, 59 Hz"). The LIVE dot pulses gently, cards are highlighted under the mouse instead of showing arrows, and the background lights are about half as strong.
- A more Windows-like look, keeping the SMDWin colours and dials: states are shown the Windows way (a small tick / ! / i mark in a filled circle and the coloured word) instead of coloured pills — on the Dashboard, in System Info, PC health, the Storage and RAM checks and the labels of Applications, Services and Startup; the component icons no longer sit on tinted tiles; cards use the Windows 11 corner radius (8 px) and buttons and lists 4 px; the active page in the menu has a faint neutral background and the short accent bar on the left, as in Windows apps. The Dashboard charts look like Task Manager: a thin frame and a fine grid in the colour of the component.
- Benchmark drawing: the lines from the callouts to the parts no longer cross — the callouts follow the order in which the lines leave the drawing, and each line goes through a free gap (on the laptop the processor line passes above the chips, the graphics line under its chip). On the laptop the two memory modules sit side by side, as in most laptops, instead of stacked; the second cooler and the graphics chip are drawn when the laptop has a dedicated graphics card.
- Developer window: tidied up — five tabs (Status with the settings and the log below it, Self-Test, Design, Experimental, Databases); pages are built when first opened, so the window opens at once. Design keeps the choices still open (About animation, sidebar task indicator, battery style, processor picture) and shows the illustration gallery only on request, with still Benchmark drawings, so the page scrolls smoothly. Removed: the accent colour pickers, the old System Info layouts, the old power map, the PDF style choice, the monospace numbers toggle, and the old CPU / GPU Benchmark, System Diagnostic, Health Check and unfinished Manual entries (all replaced by pages of the app); the removed variants fall back to the defaults.
- System Info: while the hardware is read (5–10 s the first time), the page shows the drawing of this computer (laptop, all-in-one, mini PC or tower) with a magnifying glass passing over it, a progress bar and the list of the readings (processor and board, memory, storage, graphics, displays, network, audio, USB and Bluetooth, Windows), each ticked when it really finishes. A fast load shows nothing; a reading still running after 8 s says so.
- Benchmark drawing: the case has volume (a soft gradient and a still reflection on the glass / screen / cover), finer detail lines, memory chips on the modules and the M.2 drive, a grille on the power supply; the heat on the tested part is paler and subtler; small dots flow from the tested part to its callout and a small live chart follows its value (GHz, FPS, MB/s…); a finished part gets a short ring in the colour of its mark and then keeps a quieter tone of it.
- The "running" comet on the general mark dial (and on the other dials that show work in progress) goes round a full circle — it passes the gap at the bottom instead of jumping from the end straight back to the start.
- Translations: the "What it means" column and the tooltips of the SMART table, the tiles of the SMART card ("times turned on", "right now", "over its lifetime"…), the blue-screen advice (likely area, what to do, buttons) and about a hundred texts of secondary windows (firewall, LAN scan, battery report, sound test, USB monitor, power history, shutdown timer…) now follow the app language (ro / de / fr).
- A new automatic test fails the build when a text passed through PT() has no translation in ro, de or fr.
- Network ping monitor: the chart no longer regroups old points on every new reading; each group is tied to its measurement number, so peaks stay where they are.
- SMART page: the left card no longer stretches its values over the whole height; Raw and Status columns are wider (no cut text); Value / Worst / Limit are hidden on NVMe drives, which do not report them.
- Disk benchmark: Read is blue and Write is orange (no green), Read comes first in the dials and legend; removed the tinted background of the 4K / latency / queue-depth sections; "max" shown under each dial; section values have a solid background so they do not overlap the curve.
- Stress test PDF report: long model names shrink instead of being cut; the text under the verdict is written in full; the peak mark shows the same value as the card at the top; the curve cannot go below the axis; missing GPU data says "not reported by the driver"; the shaded area is explained in the footer.
- Blue screens: a crash date read from a damaged dump header (2125, 2253…) is ignored — the file time is used instead; removed the duplicate "Open minidump folder" button.
- Storage › Surface scan: the last row of the sector map is always complete (3 squares were missing at the bottom right)
- Storage › Overview with one drive: the free height now also takes away the maintenance cards (TRIM, file system, free up space) under the drive, so the page fits without scrolling
- Memory: the slot cards start at the same height, whether the slot is occupied or empty
- Graphics cards with 4 GB or more of video memory showed "4 GB" (Windows' WMI value is 32-bit — reported on an RTX 2080 Super with 8 GB). The full amount now comes from DirectX, or from the display driver's registry entry.
- Confirmation windows left in English: Optimize (apply / revert), Reset Winsock, the driver search, the shutdown timer, the network export and connection details; the Yes / No / OK buttons of every confirmation window now follow the app language.
- Storage › SMART: on Samsung SSDs attribute 183 (0xB7) counts blocks that went bad in use ("Runtime Bad Block"), not SATA speed drops — the advice to check the cable was wrong. Health also counts the raw number of replaced blocks when the maker's value is still far from its threshold, and a drive with uncorrectable errors is never shown as healthy (a Samsung 870 EVO with 130 replaced blocks and 122 uncorrectable errors read 88 %).
- Dashboard: the storage card showed the health of the weakest drive under the name of the system drive (82 % of an HDD on a Samsung SSD card); it now shows the named drive, with all drives in the tooltip. A 99 % battery was shown in red. "Connected" on the Wi-Fi card was invisible in the Dark theme after a theme switch.
- Temp & Stress: the graphics card no longer reads "Idle" while its stress test runs.
- Texts left in English: the Network tool buttons (Start Test, Scan, Start…), Surface scan (Scanning…, Start Scan, Stopped), "Show all" links, "no volumes", the slowdown reason in the Health window. Long findings in the Health window wrap instead of being cut; the XMP / EXPO state on the RAM page wraps; better contrast for the iGPU row and the battery test percentage.
- Self-test: an idle graphics card keeping the same values is no longer reported as a stuck sensor.
- Temp & Stress: "CPU + GPU" could end up running only the CPU test. The GPU start waited in a queue behind the processor load, and the one-second check took it for a GPU test that had stopped by itself. The GPU test now starts right away (before the CPU load), and a GPU test that really stops by itself is written to the log with its reason.
- Storage: USB and other external drives no longer show "bad-block errors" from the Windows log as a critical problem. Windows numbers removable disks in the order they are connected, and removing a stick without "Eject" also leaves such entries, so these are now shown as a warning about read / write errors in the log.
- Dashboard: "Secure Boot: Disabled" was shown in green; it is now orange (a warning).
- Benchmark drawing: every memory module has its chips (on the all-in-one only one of the two had them); the mini PC modules sit side by side too.
- Benchmark drawing: on Dark the case of the computer was drawn as a white slab (the translucent card colour was mixed as an opaque one); it keeps the card transparency again.

## [0.4.2 Beta] — November 2026

### Changed
- Storage → Benchmark: the chart under the dials shows the whole run — sequential write and read, then 4K read, 4K write, latency and the queue-depth tests each in their own section, with the disk speed while they run and their live value (IOPS, latency) on top; it used to stop at about half of the test. The section names under the chart show what is done (✓), what runs now and what follows. The chart is larger and grows with the window (the dials give it room); the 4K and latency steps update several times a second, also on slow hard disks.
- Storage checks on every drive card, as small chips (the explanation in the tooltip): the SATA link speed when it runs below what the drive supports (SATA II instead of III — an older port or a poor cable), the PCIe link of an NVMe SSD (generation and lanes, warned when fewer lanes than the SSD can use), the disk errors Windows logged for this drive in the last 30 days (bad blocks, controller errors, retried operations, file system errors — each mapped to its own drive), partitions not aligned to 4 KB, TRIM turned off, SMR hard disks, and Samsung 980 PRO / 990 PRO firmware with the known fast-wear bug.
- Storage → Benchmark → "More tests": Real capacity (fills the free space of a USB stick or memory card with known data and reads it back — finds a fake capacity; the test files are always deleted, the existing files stay), Sustained write (up to 80 GB / 4 minutes, shows how big the fast cache of an SSD is and its speed after it, with a chart) and Access time (300 random reads — the seek time of a hard disk, the sign of worn mechanics; read only).
- SMART: NVMe drives show how many times and how long they slowed down because of heat (thermal throttling); drives in USB cases with JMicron, ASMedia and Realtek bridges are probed for SMART with the matching method.
- RAM: XMP / EXPO is now read from the module part number (Kingston, G.Skill, Corsair, Crucial, Micron, Samsung, SK hynix, Patriot, ADATA…) — "Off — runs at 2666 of 3600" with what to do, or normal for a laptop. New chips under the configuration: mixed modules (size, speed or model), the last Windows Memory Diagnostic result, corrected memory errors (ECC) in the last 30 days, and whether the RAM is enough for what runs now (10 seconds of measuring how often Windows reads memory back from the disk, and how full the commit limit is).
- RAM test: the bandwidth result shows how much of the theoretical peak of the modules and channels it reached. The Advanced (full) scan adds a second pass on all processor threads at once — own-address, random data and moving inversions over the whole tested memory — which finds addressing faults and errors that show only under load and heat.
- New drive and memory drawings: hard disks drawn open (platter, hub, head arm, voice-coil magnet), SSDs with brushed aluminium and a real board (controller, flash, small parts), USB stick and external drives with their cable, memory modules with a dark board, chips with a sheen and a label sticker (DDR5 shows its power chip). The state shows as an LED or a coloured label band.
- Drive status: "Watch" is now "Needs attention".
- Tools → Clear temporary files: first shows the folders, their size and the largest items (with "only files older than 7 days", on by default, like Windows' Disk Cleanup), and deletes only after confirmation, in the app; SMD Win's own folder is never touched. Old Windows components: first asks Windows how much can be freed and whether a clean-up is recommended, and explains what happens (updates older than about 30 days can no longer be uninstalled).
- Settings: on a wide window the card lines up with the tabs on the left (it sat centered); the Close button and Language rows have their own icons.
- Self-test: the speed test runs to the end and the finished Benchmark is captured after its final count-up, so the pictures show real results.
- README: new screenshots (Benchmark, SMART, surface scan, Applications, Services, Tools).
- Benchmark: while the test runs, its button in the sidebar shows the running-test animation, like Storage and RAM.
- Benchmark: the drawing comes first — it is larger (a wider column, a smaller general-mark dial) and on a laptop screen the page fits without scrolling, before and after the test (the test descriptions under the bars step out into tooltips when the drawing would get less than about 380 px), the texts next to the drawing are larger on a small drawing, and the checks before the test follow the PC while the page is open (charger, processor load).
- Settings: the search box next to the tabs is gone — the search in the sidebar finds the options too and marks them on the Settings page; the note on Advanced is a light band instead of a dark one.
- Start cards: they only explain the test (what it does, how long, what it needs); Start stays the button at the top right, as everywhere else.
- Tools: History shows the last 3 entries, with "Show all" for the rest, so the page fits on a laptop screen.
- Applications: the program names line up on the left, and Uninstall in the details card is an outlined red button like the others.
- Settings, reorganized: eight tabs at the top (General, Appearance, Alerts, Widget & tray, Sensors, Data & reports, Advanced, About) with a search box next to them; one category is shown at a time. Every row has an icon; an option that differs from its default shows a small dot and a "Default" link that puts it back; a few options are marked "Recommended". Advanced starts with a short note, and About has the version, the update check and the links.
- Tests start from a large card: while there are no results, the empty area of Disk benchmark, Surface scan, Internet speed test and Ping monitor shows what the test does, how long it takes, what it needs and a big Start button (the small button at the top stays). When the test starts, the live view takes the same place.
- Applications: an "Updates" filter (the programs with a newer version, found with winget — update one from the right-click menu or all with one button; hidden when winget is not on the PC), an "Unused" filter (not started for more than 90 days, as recorded by Windows), and after an uninstall SMD Win looks for the folders and registry keys left behind and offers to remove them (folders to the Recycle Bin, keys saved first).
- Tools, grouped by what has to be done: SFC, DISM and the new "Old Windows components" clean-up run inside the page, with progress, time left and the result in plain words. New: Reset Windows Update, Reset print queue, a restore point in one click (with the date of the last one), driver back-up to a folder, BitLocker state and recovery key, Windows memory test and battery report. "Recent activity" became the History: everything run from Tools plus the service changes, each with Undo.
- Applications, Services, Startup: while nothing is selected, the card on the right shows a summary instead of one sentence — the largest, recently installed and possibly unwanted programs; the services that crashed or did not start in the last 7 days, the changes made from SMD Win (each with Undo) and the services of other makers; what Windows measured as slowing the start, suggestions (with a one-click clean-up of broken entries) and the entries added recently. A click on a row selects it in the list.
- Services: a new "Non-Microsoft" view (the services installed by other programs, with their maker), and every start-type change made from SMD Win is remembered so it can be undone.
- Startup Manager: a "Measured delay" column (how much later the start ended because of a program, measured by Windows) and a "New" badge on entries whose program appeared in the last 14 days.
- Applications, Services, Startup, Process Monitor: in a small window the less important columns step out instead of every column being cut ("Stoppe", "4.2 (", "Installe"), the details card gets narrower, and the program name no longer draws its badges over the next columns. The Startup switches are no longer squeezed, the quick-switch titles of Services wrap instead of being cut, and Tools shows 2 cards per row on a narrow page.
- Ctrl+F now also jumps to the search box on Services and Startup Manager.
- Benchmark: "Copy results" confirms on the button itself ("✓ Copied" for a moment).
- Benchmark drawing: it now follows the real readings — the fans turn with the processor and graphics load, the processor and graphics glow with their temperature (reddish when very hot), the disk LED blinks with the disk activity. A part that finishes turns from orange into the colour of its mark, a dot runs along its line and its ring fills while the number counts up; at the end every part pulses in turn and the general mark counts up. The mouse over a card lights up its part in the drawing, and the mouse over a part lights up its card.
- Benchmark: the graphics card is now tested before the storage, the same order as the drawing, the cards and the steps. The weakest card has a faint outline instead of a strong frame. The banner after a test shows the temperatures as text and everything else as the same soft pills, with a small Turbo switch. The drawing and the card rings animate with the screen refresh (the fans no longer jerk).
- Benchmark: before the test, a short check as tiles (power, Turbo, power plan, free space, processor load), each green when fine or amber with what to do. The Turbo tile is also its switch: a click turns Turbo on for the test and the tile turns green. After the test, the conditions it ran in are soft pills.
- Benchmark: a line drawing of this computer (desktop, laptop, all-in-one or mini PC) replaces the four big dials. Each component has a callout with its mark ring, hardware and value; the part being tested lights up while it runs (fans speed up, memory and disk activity blink), and after the test each part takes the colour of its mark. The general mark and the performance class sit next to the drawing; the component cards keep their values and tests, with a small mark ring in the header. Before the first run the page shows the same layout with Start in the top bar. The drawing grows with the window, each test shows what it measures under its bar, and the large cards no longer light up under the mouse. The warnings before a test are small chips on one row (the full advice in the tooltip), and the drawing shrinks to fit so the whole page fits on a laptop screen.

### Fixed
- RAM: the XMP state was guessed from the speed Windows reports as "rated" — for XMP kits that is the standard speed, so XMP showed as on when it was off. It now comes from the part number (see above).
- Clean-up safety (Clear temporary files and Auto-Clean): only the two real Temp folders are cleaned (%LOCALAPPDATA%\Temp and %WINDIR%\Temp) — no longer the TEMP/TMP variables, which some PCs point at C:\ or a data folder. Links are never followed, files a pending restart still needs and System files are kept, folders are removed only when empty. Windows Update downloads are cleaned only when no update is being installed and no restart is pending, with the update services stopped meanwhile. The event logs are no longer offered (they are the history SMD Win diagnoses from). The Storage page's Auto Clean uses the same code. Uninstall leftovers never include anything inside the Windows folder.
- Surface scan: when the drive was unplugged or lost power, the scan raced through the rest in seconds, called the drive clean, and the drive list jumped to the first disk. Now the scan stops with "Drive disconnected" and shows only the part read, and the drive list does not change during a scan.
- Applications: programs installed long ago (Edge, Chrome, other browsers, VS Code) showed as "New" because their updates rewrite the install date. The date now comes from the program's folder when it is older; the details card shows "updated …" next to it.
- Startup Manager: entries from places Windows does not let a switch control (Active Setup, Winlogon, shell extensions) no longer have a switch that jumped back on (reported with Edge); Active Setup entries, which run once per new user and not at every start, are listed only in the advanced view. When a program turns its start back on by itself, SMD Win now says so — for Edge with the setting to change.
- Startup Manager: the boot time no longer counts the time the sign-in screen waited for the password (a PC left at the sign-in screen showed boots of several minutes); the wait is shown in the tooltip.
- Process Monitor: the first reading no longer shows 0.0 % and 0.0 GB at the top while the list has values, and a process without a signature reading shows its description instead of a dash.
- Benchmark: Start no longer ends in an error window after ticking "Turn on Turbo for the test".
- About: "Check for updates" asks GitHub whether a newer version exists and opens its download page (it only opened the project page before).
- Command Timeout (SMART 188): on drives that pack three counters into the value (Seagate), the count read through Windows is decoded correctly; it turns yellow only above 5 timeouts.

## [0.4.1 Beta] — November 2026

### Changed
- Windows Update check counts only the updates Windows would install, not the optional ones.
- Health check: the "Run missing tests" button fits its card; the "not tested" lines are fully translated; the top-bar button reads "PC health".
- Dashboard temperature charts: a steady scale in 5 °C steps that follows the readings, with both ends written on the chart; the chart is taller.
- Dialogs follow the Light theme; every dialog and modal window dims the window behind it.
- Translated texts left in English on Storage (SMART verdict), Power history and Processes.
- Firewall rule colours follow a theme change; clearer labels on the speed test in the Light theme.
- AMD processors show one clock per core (the "effective" and "average" clocks were listed as extra cores).
- A real graphics card is always shown instead of "Microsoft Basic Display Adapter" when Windows lists both.
- The battery drawing on System info is centred.
- Added Ryzen 7 5825U, WD PC SN5000S and Samsung M471A1G44CB0-CWE to the hardware database.
- Safe sensor start: if the app closes while loading the sensor libraries, the next start opens without them and explains why, with an option to try again.
- Laptop processors with a digit at the end of the name (i5-1035G1, i7-1165G7) and GeForce MX cards are now found in the hardware database.
- Disk health reasons and signature tooltips are translated in every language (they were in Romanian).
- A slow graphics card reading is logged once, then summarised every 10 minutes.

## [0.4 Beta] — November 2026

### Added
- Network › Apps: traffic per program now counts TCP and UDP over IPv4 and IPv6 (video calls, games, QUIC/HTTP3 were missing before), using Windows' own network events. Programs that only use UDP or IPv6 now appear too.
- Network › Apps: a "Site / service" column — the site name taken from the DNS answers and what the port is for (Web, DNS, Remote Desktop, VPN…) — plus Total and Protocol columns.
- Network › Apps: double-click opens the program's traffic: a 5-minute download/upload chart and every address it talked to, with site, service, country and bytes each way; exportable as CSV.
- Network › Apps › Export: the list of programs and their traffic as CSV.
- Network alerts (off by default, Network › Apps › Alerts): a program uses the internet for the first time on this PC; a program moves more than a chosen amount of data in a minute; contact with a known malware control server (abuse.ch Feodo Tracker list, downloaded only when this alert is on). Alerts appear in the notification centre.
- Process Monitor and Process Analyzer use the same per-program network counts.
- Network › Apps: the country of each remote address, from an offline database included in the program (IP to country data by DB-IP, CC BY 4.0) — nothing is sent anywhere.
- Tools › USB monitor: a live log of USB devices connecting and disconnecting, reconnections since Windows started, and the two power-saving settings that most often make a mouse drop out, each with a one-click fix.
- Screenshot button (camera icon next to Health): saves a picture of the program window only to Data\Screenshots and copies it to the clipboard; right click opens the folder.
- Dark theme: the soft background light slowly turns red while a temperature stays over its limit or the health check finds a critical problem, and fades back just as slowly; it can be switched off in Settings.
- New logo: a gauge with a pulse line, used for the program icon, sidebar, splash, About and the tray. A simpler drawing is used at small sizes.
- About window: the logo's segments light up one by one and the pulse line is drawn, then a small light runs along it every few seconds (when animations are on).
- Splash screen: the logo fills smoothly with the real start-up progress and gives one short pulse when the program is ready.
- Sidebar logo: lit up to orange at rest, rising to red while a test, benchmark or scan is running.
- Taskbar button: shows a moving progress band while a test is running.
- Tray icon: a small live gauge showing how busy the PC is (the highest of processor load, memory use and processor temperature relative to its limit).
- Loading messages and Network › Diagnostics checks use the logo as a spinner.
- Self-test: the result file now also holds screenshots on Light and Dark — every page with its tabs (Storage, Settings), every Network tool and the separate windows (Health, power history, battery test, benchmark, clean-up, notifications, manual, features, licenses, About, sensor driver). Only SMD Win's own windows are captured.
- Turbo Boost: every change (Turbo button, Processor boost mode) asks whether it should last only while SMD Win is open or stay permanently.
- The Turbo button reads the real state from Windows at start.
- Temporary Turbo changes are restored when SMD Win closes, or at the next start if it did not close normally.
- Turbo indicator: the Turbo button and the Power page show whether the current setting lasts until SMD Win closes or stays permanently.
- The processor range slider on the Power page asks the same question as Turbo (only while open / permanent) and shows when a change is temporary.
- Paused processes are resumed automatically when SMD Win closes, or at the next start if it did not close normally.
- Stress tests stop automatically when the processor or graphics card stays more than 10 °C above its limit from Settings.

### Changed
- First start: a one-time notice (beta, no warranty, what SMD Win can change and how to undo it, stress tests heat the hardware, logs contain hardware details).
- Driver search opens a Google search by default (driverpack.io is still available in Settings).
- README: screenshots, the Benchmark page, a complete list of internet connections, known limitations; the bug report template warns that logs contain serial numbers and network details.
- Benchmark: the start page shows the memory (size, type, modules) and no longer turns dark on hover; a warning and a clear note when there is not enough free space for the storage test; the graphics memory test frees the other tests' resources first.
- Status colours (green / orange / red texts) follow a theme change everywhere; a WMI timeout is no longer counted as an unsigned driver.
- Benchmark: the graphics compute test can no longer be shortened by the driver (Intel showed impossible values); Turbo off is detected, with an option to turn it on for the test; recalibrated compression and memory latency marks; advice for a single memory module; the memory card shows size, type and modules.
- Faster: the Network page and Tools page no longer block when they open; the app gives memory back after the memory test and the benchmark; it no longer checks its own signature (10 s).
- Fixes: base clock of Intel processors in System Info, "1 × 8 GB" for a single module, the uptime message names the real cause, "Turbo off" on Temp & Stress, power button choices no longer cut, longer disk names, "idle" instead of "—".
- Benchmark: warnings before the test (on battery, Power saver plan, busy processor); choice of graphics card on laptops with two (the dedicated one by default).
- Benchmark: new tests — processor compression, storage write; "keeps X% of its speed under load"; a short advice per component; values that look wrong are marked "?" and not counted; tooltips on the class names; Esc stops the test.
- Benchmark: a start card before the first run (components of this PC, their tests, Start); no numbers under the class bar; smaller dials with the main value under them.
- Benchmark: processor test fixed (the all-cores result was inflated); graphics memory now also measured with a read test; marks recalibrated.
- Fixed build errors on the Benchmark page (CS0102, CS0104, CS0664, CS1061).
- Benchmark: fixed the processor and graphics memory measurements; new performance class bar (Entry level … Workstation) with "suitable for"; animated scenes per component (processor engraving read from the real model, HDD / SATA SSD / M.2, dedicated or integrated graphics); Copy results; drive selector; thermal slowdown note.
- Storage: disk cards one under another at full width; interface, serial and capacity moved to the top of the card.
- Power: "What keeps the PC awake" uses three tabs and a full-width list; start-up rows show only the title and the switch, details on hover.
- The build number keeps counting when the project is replaced by a new copy, and one publish counts once.
- System Info › Protection: disabled protections are shown by colour and ✕ only, without strikethrough.
- Benchmark: every run is written in full to the log and to a file (the last 10 runs) — raw values, how each mark was computed, the graphics test details and the temperatures / clocks second by second — and the self-test zip includes them. The long self-test now also runs the Benchmark page.
- New Benchmark page (under Temp & Stress): marks from 0 to 10 for the processor, memory, storage and graphics card, and a general mark (their mean) with what the PC is good for. While it runs, an animated banner shows what is being tested, with the total progress.
- Dashboard: on Intel integrated graphics, which do not report their frequency, the graphics card shows its power draw instead of "—".
- Fewer cut-off texts on small screens: the speed test chart stays inside its card on 768 px screens, the frequency under load in Temp & Stress is shorter, wider traffic columns in Network › Apps, the Traceroute / Ports hints wrap, shorter uptime advice in the Health window.
- Drivers: no more "?" chip for drivers without a date. Network: opening the page no longer freezes the window while the Wi-Fi details are read.
- Self-test: a choice between short and long. The long one also starts every tool for about 10 seconds (speed test, ping, traceroute, DNS, ports, LAN, Wi-Fi Live, surface scan, RAM test, CPU + GPU stress) and captures it while it runs and after.
- Wi-Fi › Saved networks: read through the Windows Wi-Fi interface, so the list works on any Windows language (it stayed empty on non-English Windows); the security type has clear names (WPA2-Personal, WPA3-Personal…).
- RAM: memory soldered on the board (LPDDR) is shown as chips on the board with its channels, not as slots and sticks; the speed shows the configured value (the rated one in the tooltip) and no longer gets cut off.
- Storage: every disk card has its own activity chart (read / write), with the response time, how busy the disk is and the peak, over the same time window as the "All drives" chart. From two disks up the cards sit two per row.
- Translations: the System Health window and its report, every health-check result, Storage / SMART, Surface scan, Drivers, Processes, Services, Speed test, Ping, Power history, the Manual tabs and the crash legend now follow the app language (Romanian, German, French).
- Power: every dial looks like the Dashboard dials; the power button and lid choices always fit; no empty space under the plans; on batteries that report no power, the time left comes from Windows and the power is worked out from the charge drop; tighter layout on short screens.
- System Info: performance + efficiency cores on hybrid processors, base / turbo frequency, a cleaner battery with the charge next to it, protections that are on or off are clearly different (not only by colour), the storage total no longer counts USB sticks, the battery shows only its health.
- AMD processors with Radeon graphics: the graphics temperature is shown; no more sensor restarts at start-up when the sensor driver is not installed (they kept the processor busy).
- Processor core voltages under 0.3 V are not shown as readings. The self-test ends with a clear message and opens the folder.
- Dashboard: the network dial shows its unit (KB/s, MB/s) next to the figure on every screen size; the drive's health cell shows only the figure.
- Network › Wi-Fi: the Live tab no longer freezes the window while Windows waits for the location question; the tab is translated.
- Power: the recent starts and stops no longer push the page beyond the screen; small text fixes.
- Storage: the drive card is centred again (anchoring it at the top left a gap in the middle).
- Power page, after the first test: "Power use now" has a larger chart and keeps a decimal for small monthly amounts; Battery saver explains what it does; Battery health shows all its details on any screen; start-up and shut-down settings take one line each, so the page fits a 1080p screen; every power button and lid choice has its label; 1080p screens also show the recent starts and stops.
- Storage: the drive card starts at the top; the dial shows the life left reported by the drive (the "health" figure next to it is gone); healthy drives no longer show a green dot in the picture.
- The main window no longer flashes black when it opens: it appears with a short fade.
- Power page redesigned. A laptop now has two tabs, Battery and Power & sleep; a desktop PC keeps everything on one page:
  - The power plan is shown on a dial made of blocks, with a needle. On a laptop, the plan and the processor mode can be different when plugged in and on battery; SMD Win switches the plan when the charger is plugged in or out, while it runs.
  - "When the PC is not used": each time has its own slider, with separate columns for plugged in and on battery on a laptop, plus "Then hibernate", the power button and the lid.
  - What keeps the PC awake: the apps that stop sleep, what wakes the PC and the devices that can wake it, shown as three lists side by side.
  - Battery tab: the charge ring, the main figures, battery health, a battery saver threshold (with lower brightness on/off), the apps using the battery and the power used now.
  - Power use now: on battery it is the laptop's own reading; on a desktop the processor and graphics card are measured and the rest is estimated, with a monthly estimate in kWh and cost.
  - Large screens also show the recent starts and stops and open the advanced processor settings directly in the plan card.
  - "Reset to defaults" returns to the Balanced plan, the Normal processor mode and the recommended times. It asks first.
  - The Battery test button is hidden until the test is finished.
- New Power page, meant to fit on one screen and be changed in place:
  - "When the PC is not used": screen off, sleep, hard disks, power button and (laptop) the lid, each changed with one click; a laptop shows plugged in and on battery side by side.
  - The processor in three steps: Cool & quiet, Normal, Full speed. The detailed controls are under "Advanced settings".
  - A hidden "Ultimate Performance" plan can be added on desktops.
  - "Sleep" is one row of labels: what stops sleep, what wakes the PC, which devices can wake it, and the last wake-up. A label opens its list with actions: ignore an app or driver, close an app, stop a scheduled task from waking the PC, allow or block wake-ups and devices.
  - "Start-up and shut-down": Fast Startup (with the days since the last full restart and a Restart button), Hibernate (with the space it uses), the sleep type and a reset of the power plans.
  - "Keep awake" keeps the PC and the screen on for a while (30 min to "until turned off", or while a test runs) without changing the plan.
  - "Power check" lists what wastes power or stops sleep, each item with its fix; the full Windows report is still one click away.
- Disks show their exact type and form, read from the disk itself: "M.2 SATA SSD", "M.2 NVMe SSD", "2.5" SATA SSD", "3.5" HDD · 7200 rpm". This appears on the Storage page, in System Info, on the PDF sheet and in the self-test.
- USB disks and sticks show their USB link ("USB 3.0 · 5 Gb/s"), read from the USB hub. A USB 3 device running at USB 2 speed is flagged (USB 2 port, cable or old hub).
- External disks: when the enclosure lets it, the disk inside is read (HDD or SSD, form, rpm).
- Every published build now has a number that grows by one ("Build 57"). It is shown in About, Settings, the splash, the PDF report, the first line of the log and the self-test report and zip name, so a log tells which build it came from. The "v0.4 Beta" label is no longer shown.
- New splash screen: the logo fills up as the app loads, then its pulse is drawn and beats once; the empty row at the bottom is gone.
- Dialog windows have a fine border and a visible shadow, so they stand out from the page on the Light theme.
- The red background on Dark no longer stays after an old stress test reached 95 °C; it shows while the temperature is high right now.
- System Info no longer shows a "Nothing needs attention" box when there is nothing to check.
- The temperature check in the self-test reads the sensors again if the first reading is empty, and says the real reason when no temperature can be read.
- Uptime now counts from when the PC was switched on. With Fast Startup, Windows' own counter keeps running across shut-downs and showed weeks right after power-on.
- The red background on Dark appears only for physical danger (overheating, failing disk, RAM or stress-test errors, repeated blue screens, worn-out battery). Items such as activation, updates or a long time without restart stay in the Health check list only.
- Health check: battery health is orange under 70 % and red under 40 %; disk health red under 50 %; Windows not activated, missing drivers, network driver errors and a long time without restart are warnings; a fixed clock or charger throttling is a warning, only overheating is critical.
- The welcome window that offers the sensor driver now looks like About: the live logo with its animation, the name, three chips with what the driver brings and one line about PawnIO. It follows the Light/Dark theme.
- Dark background lights: wider and softer (about 30 % larger, 80 % of the strength), a wash over the page instead of a patch in the corner; the same for the red tint.
- Network › Apps: the columns fit — current upload and download share one column, the local address moved into the Remote tooltip, states are short words ("Connected", "Listening"), countries without the code; every cut-off text shows in full as a tooltip; short-lived programs are shown as "(ended)".
- Taskbar and tray icon: the ring and pulse are 30 % thicker, so the icon no longer looks thin next to other apps (the logo inside the program is unchanged).
- About window: five logo animations to choose from in the developer window (Design): Heartbeat, Rev, Monitor, Glint, Live gauge.
- About window: the pulse line now beats like a heart (a strong beat, a smaller one, a rest) instead of a dot running along it.
- Tray icon: the unlit segments follow the taskbar's light/dark colour, so they no longer look black on a dark taskbar.
- Network › Firewall: the Allow / Block state is a flat coloured chip (dot and word) instead of an outlined button; the tooltip says what a click does and whether the rule is turned off.
- Sidebar: the selected page is a flat tinted pill (no glass, shadow or outline) with a blue icon and bold text; the other pages are in a secondary grey, with a very faint grey on hover.
- Windows location prompt: SMD Win no longer asks for location at start. The Dashboard and tray read the Wi-Fi name from the network profile and the signal strength without it; only Network › Wi-Fi › Live may ask, with a note explaining why (Windows treats Wi-Fi details as location data) and a link to the setting.
- Taskbar button: the surface scan shows its real progress (red when bad sectors are found).
- Windows version, edition, build, architecture and install date are read from the registry instead of WMI: instant, and in English on every Windows language.
- The disk list is read while the splash screen is showing, so the Dashboard and Storage open faster.
- Older processors that report the temperature in whole degrees: the frozen-sensor checks are more tolerant, so the sensors are no longer restarted needlessly.
- Light theme: darker colours for the Features headers and Power History events, and visible hour lines and labels.
- The line under "Win" in the program name and the line under the System Information header were removed.
- Light theme: a softer blue-grey page, two very faint blue-grey lights in the corners, and lighter blue-grey card shadows.
- Sidebar: the selected page on Light is a pale blue pill with a thin line instead of a white pill with a blurred shadow.
- The program name is drawn the same way everywhere (sidebar, splash, About, Features): "SMD" light, "Win" bold.
- Self-test: the interface checks give fewer false alarms (table data, short words common to several languages, a few pixels of measuring noise).
- Self-test: a progress card with the current step, percentage and time left. The result file now opens with report.html: interface problems found on every screenshot (cut-off or hard-to-read text, overlaps, untranslated texts, empty values), page times, memory and resources across two tours, ignored errors, readings compared between two sources and sensors watched for 20 s.
- Licenses window: refreshed look; the SMD Win license text now matches GPL-3.0.
- Traceroute, Ports and DNS show a short hint instead of an empty card before the first run; Space usage keeps its recommendations while it refreshes them.
- Start-up no longer waits for the sensor driver question: the welcome window appears after the app has loaded and the app keeps working behind it.
- Processor clock: impossible readings (for example 9–15 GHz on some Ryzen 7020 laptops) are detected and replaced with the clock Windows reports.
- Soldered LPDDR memory is recognised as LPDDR (not DDR5), drawn as chips on the board, with no XMP/EXPO estimate; laptop modules are drawn with real SO-DIMM proportions.
- More texts translated (RAM, Storage, Temp & Stress, Event Viewer, Power) and dates use the interface language.
- First start: a new welcome window offers the sensor driver in plain words, installs it in place and confirms when sensors are active.
- System Information: on a low window (laptop) the rows get tighter and the header becomes a one-line "To check" strip, so everything fits without scrolling.
- Dashboard charts show the last minute by default; the time range (1 min – 1 h) is in the chart's right-click menu. Temp & Stress keeps 5 minutes.
- New About window: the logo in a slowly turning gradient ring, version · build · license at a glance, links to GitHub, licenses and updates.
- Buttons and input fields have softer corners (8 px), in line with the menu and the cards.
- Light theme: a slightly deeper page with a soft white glow behind the title, so the cards stand out.
- Menu: the selected page is a gently raised pill (white on Light, glass on Dark); Network moved under Hardware, the System group is now Software, Settings sits at the bottom; labels fade in when the menu expands; a quiet neutral hover.
- Temp & Stress: while a test runs, a progress line and the time left under the temperature dial.
- Dial arcs move to a new value in a steady sweep; the figure inside changes directly; animations are on by default.
- Charts: a soft pulse at the end of the line, and a lighter fill on Dark; dial figures turn orange / red smoothly when they pass a limit.
- Dials fill up from zero when the app opens.
- Storage › Overview: the drive cards use the full page height, with larger text and pictures.
- New look, step 3: System Information, Space usage and benchmark cards follow the new style; the selected page in the sidebar is a blue pill; dial figures roll to their new value and cards fade in one after another when a page opens (both follow the animations setting).
- New look, step 2: each component has its own colour (icon tile on the Dashboard, temperature line), dials fade from blue to violet along the arc, charts fill with a soft gradient, larger figures in the dials.
- New look, step 1: deeper Dark theme with soft coloured lights behind the pages, glass cards on Dark and clean white cards on Light, rounder corners, coloured status pills on the Dashboard.
- New icon set: Fluent UI System Icons (the icons of Windows 11) across the whole app — pages, buttons, dialogs, System Information and network tools.
- An unexpected error no longer closes SMD Win right away: it shows where the log is and offers to keep working; repeated errors still close it cleanly.
- Dialog and notification messages are translated (English, Romanian, German, French).
- Power page: the Plugged in / On battery choice uses the app's standard selector (sharp text), and the page is slightly more compact so it fits without scrolling on Full HD laptops.
- Log messages are now in English.
- Unused code removed (about 230 methods, including the old needle dial of the storage benchmark).
- Build warnings cleaned up (possible missing values, unused variables and leftovers).
- Project prepared for public release: single changelog, English build scripts and code comments, project renamed to `SMDWin.csproj`, README and third-party notices added.
- SMD Win is now free and open source under the GNU GPL v3 (or later); the About window shows the new license.

### Fixed
- Lower CPU and GPU use while the window is open: all animations run at most at 30 frames per second, and the slow decorative pulses (chart end points, card glow) at 15.
- Sidebar: the collapse button lines up with the menu icons.
- High CPU use: the GPU-per-process reading re-read Windows' whole GPU counter list once per process every 2 seconds; it now reads it once. The Dashboard and Stress cards no longer collect GPU and network data per process, and the window check no longer scans every window once per process.
- Dashboard: the Wi-Fi network name is read again (it failed on Windows 11).
- Storage: Seagate laptop and desktop HDDs (e.g. ST500LM021) were not recognised by name; when Windows cannot tell the disk type, smartctl's rotation rate and the SMART table decide, and an unknown disk is no longer drawn as an SSD.
- SMART: values that some makers pack with extra counters (Seagate power-on hours, command timeouts) now show the real number instead of a huge one.
- A USB stick on a system where Windows' storage information is unavailable is shown as a USB stick, not an SSD.
- Network › Apps: the program name column had shrunk to nothing on a 1680 px screen; the Blocked column (shown by the Firewall button anyway) was removed to make room, and totals now show KB / MB / GB instead of "0.0 MB".
- Desktops that hold their all-core turbo (e.g. a steady 4.0–4.1 GHz): the frequency sensor is no longer restarted because the clock does not change.
- Missing Romanian, German and French texts for the Network tabs and the USB monitor.
- A 3.5-second freeze right after the window appeared (Windows update, TPM and licence details were read a second time on the interface thread).
- Network › Apps: Send / Recv always showed "—" (the wrong TCP statistics were requested); the page also kept refreshing in the background after leaving it.
- The CPU clock from Windows counters is now the real clock (nominal × % Processor Performance) instead of the fixed nominal value.
- The sensors are no longer rebuilt when the CPU simply stays on its turbo step under varying load.
- Every WMI query now has a time limit, so a broken WMI on a client's PC cannot freeze a card.
- Process Monitor reads each process's path directly from Windows (much faster for explorer and similar processes).
- The computer name could be empty in the system summary.
- Process Monitor: memory is now the private working set (the same value as Task Manager; before, shared memory was counted too and values were about twice as high).
- Process Monitor: the Apps tab adds each app's helper processes to its row (Edge's many msedge processes, a program's child processes), like Task Manager.
- Process Monitor: the Network column and card were always empty; they now show TCP traffic per process and the real traffic of the network adapters.
- Process Monitor: the Disk card shows the real disk throughput; the per-process column is renamed I/O, because it also counts network and pipe transfers.
- Process Monitor: CPU uses the same measure as Task Manager (time weighted by the real clock speed).
- Process Analyzer: CPU and I/O were read by process name, so with several processes of the same name they could belong to another one; everything is now read by PID. Network showed the whole PC's traffic; it now shows only this process.
- The sidebar search box kept its highlighted border; a click outside it or Esc now releases it.
- Primary buttons on Dark (Start test, Start Scan, Short self-test…) had white text on a light blue at 2.9:1 contrast; they now use the base blue (about 4.7:1).
- Menu group titles (MAIN, HARDWARE…) on Dark were too faint.
- Applications: the Version column cut long version numbers; the SMART "What it means" column now wraps instead of cutting the text.
- When the sensor driver is installed but the processor sensors do not answer, SMD Win now says so (Settings, sidebar, install window) instead of "active", and shows "—" rather than an approximate temperature that has not been seen to change.
- Laptops without the sensor driver: a firmware temperature that never moves (e.g. a fixed 24 °C) is no longer shown as real, and the processor clock no longer stays frozen on the value read during a stress test.
- Network page: opening it (and the firewall list) no longer freezes the window for several seconds — long lists now draw only the visible rows.
- Light theme: status colours used as text (Allow, Review, Block…) are darkened so they stay readable; sidebar group titles have more contrast.
- Translations: Network tools and their tabs, the sidebar search hint and the "Health" badge in the title bar now follow the chosen language.
- Sensor driver window, Health cards, SMART headers and System info status pills no longer cut or overlap their texts in Romanian.
- Opening Network after a theme change could freeze the app for several seconds.
- Dashboard: the figures inside the dials could stay dark (nearly invisible on Dark) after a value crossed a limit.
- Disabled blue buttons (Clean up, Clean Now) no longer turn blank on Light; the Block buttons in Network › Apps follow the theme.
- Port scanner shows Scan (not Stop) when idle; the LAN scan no longer restarts on its own; Wi-Fi button text is no longer cut.
- Health check: the card headers no longer overlap on narrow cards; Temp & Stress says "Not reported" for a GPU clock that is never read.
- About: five clicks on the version, the build or the author open the developer panel again.
- Dark theme: soft background lights with no visible steps on any monitor, the same every time.
- Switching from Light back to Dark no longer paints the menu, the title bar buttons and the pages over the background.
- Dark and Light: the desktop wallpaper no longer tints the window, so the app looks the same on every monitor.
- Dashboard dials: the unlit part of the dial is visible again on Dark (e.g. on the Storage card at low activity).
- Space usage: the drive selector showed a small box over the drive name; the scan now shows a progress bar in the map card.
- Internet speed test chart starts at 100 Mbps; storage benchmark dials and chart start at 200 MB/s with round grid values.
- System Information: a narrow partition shows only its free space instead of a cut-off label; the benchmark rating no longer shows an empty box.
- Blurry text on selected buttons and tabs (Event Viewer, Drivers, Apps, Storage, Settings, Process Analyzer) and in several dialogs.
- Storage benchmark: pressing Stop restarted the test instead of stopping it.
- The bundled smartctl is checked against the copy inside SMDWin.exe and locked while the app runs.
- External drives were labelled "(extern)" instead of "(external)".
- Sharper text on cards, right-click menus, tooltips, drop-down lists, dialogs and the floating widget (shadows no longer blur the text).
- RAM page: the Configuration and Diagnostics cards no longer leave an empty band under the title.
- Drivers: the Problems / Not installed / Important filters have their own icons; the System Information PDF uses the same icons as the app.

## [0.3 Beta] — October 2026

### Added
- Illustration library: desktops, laptops, all-in-ones, mini PCs, motherboards, drives, memory modules, displays and peripherals drawn from the detected hardware.
- System Information page: the whole machine on one screen (processor, memory, storage, graphics, displays, network, peripherals, Windows), with exportable PDF.
- Network page with built-in tools: diagnosis, Wi-Fi with router view, ping monitor, traceroute, DNS, port scanner, LAN scanner, LAN speed, speed test with several connections, firewall rules and network apps.
- Settings in two tabs (Settings and Advanced), with an optional computer-service mode that puts the workshop name on reports.
- One `Data` folder next to the exe for settings, logs, reports and history (portable, nothing written to the Desktop).
- Hardware database for processors, graphics cards, memory modules and drives, plus a report for hardware it does not recognise yet.
- Windows event explanations (199 common events) in English and Romanian.
- Stress test bar: what to test, intensity (Standard or Long), stop after, start.

### Changed
- Dashboard redesigned: one row per component with current value, short history, details and status.
- Storage: Overview with space, health, SMART and temperature; Space usage tab; redesigned benchmark with live dials.
- Power page: plans as cards, sleep and wake timeline, battery health and history.
- RAM page: memory slots drawn as they are on the board, including empty slots.
- Single choice-button style and a fixed blue data colour across the app; contrast checked in Light and Dark.
- Faster start: language packs and tools are extracted on demand instead of unpacking the whole runtime.

### Fixed
- Freeze during the large-files scan.
- False throttling warnings on some Ryzen systems.
- Interface freeze with the maximum stress mode (mode removed; Standard and Long remain).

## [0.2 Beta] — 26.09.2026 – 03.10.2026

Version numbering restarted at 0.2 to mark the complete interface redesign.

### Added
- Background recording of sensors, with charts and markers for stress tests.
- Throttling detection and BSOD analysis with plain-language advice.
- Notification centre, Event Viewer redesign, installed apps with categories.
- Self-test that visits every page and writes a report.
- Splash screen showing the real start-up steps.

### Changed
- Windows 11 style (Mica, rounded cards, Fluent controls) applied page by page.
- Compact widget with three styles (Gauges, Pill, Minimal).
- English, Romanian, German and French throughout the interface.

## [0.9.x] — August – September 2026

### Added
- Storage health with smartctl as the main SMART source, SMART history, NVMe diagnostics and surface scan.
- Processor and graphics stress tests with a second workload each, and Max Load (processor, graphics, memory and disk together).
- Fan speed readings, graphics memory temperature, live battery power.
- Driver backup, Windows Update and driver-update blocking with restore scripts.
- Optimize and Auto-Clean with saved original values and revert.
- Battery report viewer independent of the Windows language.

### Fixed
- Stale sensor values shown as current; sensors validated before display.
- Orderly shutdown: sensor driver closed and stress tests stopped on exit.
- Processor temperature freezes, graphics card detection on systems with integrated and dedicated graphics.
- Several handle leaks and slow pages (Startup, Drivers).

## [0.8.x and earlier] — until August 2026

- First versions: live monitoring of processor, graphics, memory, disk and network; temperatures through LibreHardwareMonitor; floating widgets; process monitor; tray icon; PDF and HTML reports; light and dark themes.
