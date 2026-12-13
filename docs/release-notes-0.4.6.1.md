# SMD Win 0.4.6.1 Beta

A fix release for testing on many laptops: clearer stress-test alerts, a check for processors held back by the motherboard, a tidier Firewall page and detailed checks in the log.

**Download:** `SMDWin.exe` below — one portable file for Windows 10/11 x64, no installation, no .NET needed.

### Processor limited by the motherboard (new)
- When a laptop runs at a very low clock (for example 0.4 GHz) under load while the processor stays cool, SMD Win now says so plainly: **the limit comes from the motherboard, not from the temperature** (BD PROCHOT).
- It tells whether it happens **only on the charger**, on the charger, on battery or on a desktop, with the likely causes (charger not recognised, power jack, charging circuit, battery) and the checks in order.
- Shown on Temp & Stress, in the alerts and in the stress test report.

### Stress test
- **No more alarm at 90 °C** under a stress test: the threshold during a test is TjMax − 5 (95 °C on most processors), and an alert appears only when the processor really slows down because of the heat or stays at the limit for more than 30 seconds.
- **Reset Min/Max and PDF** stay visible when the bar has room (for example on a 15.6" Full HD laptop); on small screens they are in "⋯".

### Firewall
- **One row per program**, opening to its rules, with a short summary.
- **Duplicate rules** are counted, and "Delete duplicates" removes the identical copies (one copy of each rule stays, nothing changes in what is allowed or blocked).
- A switch between the grouped view and all the rules.

### Checks in the log (for testing)
- Sensors that do not move, values that do not fit together, how long and why the processor slowed down, how fast it heats up and cools down, the battery (real capacity, jumps, discharge), every alert shown, page opening times and freezes.
- A summary after every stress test and when the app closes — the logs of different computers can be compared line by line.

### Steadier
- The Dashboard no longer gets slower the longer it stays open; page changes are fast again with the Spectrum style.

Full list: [CHANGELOG](../CHANGELOG.md)

### Good to know
- The exe is **not code-signed yet**, so Windows SmartScreen may warn on first run: **More info → Run anyway**.
- This exe was **built on GitHub Actions** directly from the public source code.
- **SHA-256:** `<to be filled in at release>`
