# SMD Win 0.4.9 Beta

A game test with a black box for PCs that freeze or restart, a safer way back after every change, and .NET 10 underneath.

**Download:** `SMDWin.exe` below — one portable file for Windows 10/11 x64, no installation, no .NET needed.

### Game test and black box
- **Game test:** a slow flight over a 3D bay (Direct3D 11) that loads the graphics card, processor, memory and disk in stages, with four levels of detail or automatic.
- **In the background:** the scene in a small window while the PC is used as always, for PCs that freeze after hours of light work. Ctrl+Alt+M marks an incident.
- **Black box:** during any stress test the values are written to the disk five times a second. After a freeze or a sudden restart, the next start says when it happened, in which stage and which part stopped answering first.

### Clearer results
- **Health check:** no overall percentage any more; it says in words what needs checking, with the problems first.
- **Battery:** one dial, one health bar in the colour of its state; laptops with two batteries show both.
- **Benchmark:** a run disturbed by sleep or pauses is not compared with others; a hard disk no longer gets the mark of an SSD because of its cache.
- **SMART:** more is read from the disk's own statistics; an SSD read only partly says "partial data", not 100 %.
- A test that could not run says so, for example the graphics tests when the video driver is missing.

### Safer changes
- The values from before a change are kept for each PC, also when the program runs from one stick on several PCs.
- **Firewall:** a click changes only that rule; "Put back" returns every rule to what it was.
- **Startup:** scheduled tasks and 32-bit programs are listed and can be turned off and on again.
- **Drivers:** "Back up this driver" saves the driver and checks the files.
- Windows tools are started only from their own folder; keys and Wi-Fi passwords stay out of the clipboard history.
- Network settings that were not confirmed also go back when the program is closed.

### Under the hood
- .NET 10, with security fixes until November 2028 (those for .NET 8 have ended).
- Lighter on slow PCs: a light mode decided for each computer, icons and lists loaded after the window.
- New installations start with the Spectrum style; a saved choice stays.

Full list: [CHANGELOG](../CHANGELOG.md)

### Good to know
- This is a beta. Most of the changes to undo, firewall, batteries and .NET 10 passed the automatic tests on Windows but have had little use on real PCs so far.
- The exe is **not code-signed yet**, so Windows SmartScreen may warn on first run: **More info → Run anyway**.
- This exe was **built on GitHub Actions** directly from the public source code.
- **SHA-256:** `<to be filled in at release>`
