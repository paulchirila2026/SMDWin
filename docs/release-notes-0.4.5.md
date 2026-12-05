# SMD Win 0.4.5 Beta

A calmer, lighter and more consistent release: less processor and battery use, no more freezes after the tests, clearer Storage, RAM and Power pages, and much better network tools.

**Download:** `SMDWin.exe` below — one portable file for Windows 10/11 x64, no installation, no .NET needed.

### Faster and lighter
- **Lower CPU use** in the background and on battery; the Benchmark drawing no longer redraws when nothing moves.
- **No more freeze** of several seconds after the benchmark or the memory test, or while a disk is scanned.
- **Faster start:** the window no longer waits for slow sensor drivers.
- Processor and graphics load are read like Task Manager.

### Storage
- **The same picker everywhere:** the drive (or partition) on the left, the action on the right, on SMART, Surface Scan, Benchmark and Space usage.
- **One word for the state** of each drive — Healthy, Warning or Critical — with the reason in the tooltip.
- **SSD life:** how much the SSD writes per day and about how many years are left at that pace.
- **Surface scan:** the sector map fills its card, slow and unreadable blocks are clearly different, and a note explains slow reads on low-cost SSDs.
- **Benchmark:** much larger speed dials while the test runs.

### RAM, Power, Dashboard
- RAM: "Critical" only when memory really runs out; clearer advice when the programs need more RAM; "Dual Channel (likely)" when Windows does not say.
- Power: nothing cut off on smaller screens, ignored sleep blockers listed once, smoother charts.
- Notifications: the same warning at most once an hour (can be turned off in Settings).
- Settings › Window transparency (Mica), and tables that take the colour of their card.

### Network
- **Traceroute** says what each hop is (your router, your provider, the destination); **DNS** shows owners, mail and protection records; **Ports** offers quick choices and explains each open port; **LAN** fills the table as devices answer and recognises routers, printers and cameras.

Full list: [CHANGELOG](../CHANGELOG.md)

### Good to know
- The exe is **not code-signed yet**, so Windows SmartScreen may warn on first run: **More info → Run anyway**.
- This exe was **built on GitHub Actions** directly from the public source code.
- **SHA-256:** `<to be filled in at release>`
