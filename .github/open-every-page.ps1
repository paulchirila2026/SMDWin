# Starts SMDWin.exe, opens every page from the sidebar, takes a picture of each and fails when the program closed or logged an error.
param([string]$Exe, [string]$Out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
$auto = [System.Windows.Automation.AutomationElement]
New-Item -ItemType Directory -Force $Out | Out-Null
$Exe = (Resolve-Path $Exe).Path

function Picture($name) {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
    $bmp.Save((Join-Path (Resolve-Path $Out) "$name.png")); $g.Dispose(); $bmp.Dispose()
}
function ById($id) { New-Object System.Windows.Automation.PropertyCondition($auto::AutomationIdProperty, $id) }

# what is on the screen and what the program wrote, when something is wrong
function Tell {
    $top = New-Object System.Windows.Automation.PropertyCondition($auto::ProcessIdProperty, $p.Id)
    foreach ($w in $auto::RootElement.FindAll('Children', $top)) {
        Write-Host "WINDOW '$($w.Current.Name)' id=$($w.Current.AutomationId) $($w.Current.BoundingRectangle) hidden=$($w.Current.IsOffscreen)"
        $k = 0
        foreach ($c in $w.FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition)) { if ($k++ -lt 25) { Write-Host "   $($c.Current.ClassName) '$($c.Current.Name)' id=$($c.Current.AutomationId)" } }
    }
    Get-ChildItem (Join-Path (Split-Path $Exe) 'Data') -Recurse -Filter *.log -ErrorAction SilentlyContinue | ForEach-Object {
        Write-Host "LOG $($_.Name)"
        $fs = [IO.File]::Open($_.FullName, 'Open', 'Read', 'ReadWrite'); $r = New-Object IO.StreamReader $fs; $r.ReadToEnd() -split "`n" | Select-Object -Last 90 | ForEach-Object { Write-Host "  $_" }; $r.Close()
    }
}

$clock = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process $Exe -PassThru
$main = $null
while (-not $main -and $clock.Elapsed.TotalSeconds -lt 120) {
    Start-Sleep -Milliseconds 500
    if ($p.HasExited) { throw "SMDWin.exe closed by itself, code $($p.ExitCode)" }
    $mine = New-Object System.Windows.Automation.PropertyCondition($auto::ProcessIdProperty, $p.Id)
    foreach ($w in $auto::RootElement.FindAll('Children', $mine)) { if ($w.FindFirst('Descendants', (ById 'BtnDashboard'))) { $main = $w } }
}
if (-not $main) { Picture 'no-window'; Tell; throw 'The main window did not appear in 120 s' }
Write-Host "Main window after $([math]::Round($clock.Elapsed.TotalSeconds, 1)) s"
Start-Sleep 12
Picture '00-start'

$n = 0; $missing = @()
foreach ($id in 'BtnSysInfo','BtnStress','BtnBenchmark','BtnDisk','BtnRam','BtnBattery','BtnNetwork','BtnApps','BtnServices','BtnProcesses','BtnStartup','BtnShutdown','BtnEvents','BtnCrash','BtnDrivers','BtnPowerShell','BtnSettings','BtnDashboard') {
    $n++
    $b = $main.FindFirst('Descendants', (ById $id))
    if (-not $b) { $missing += $id; continue }
    $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep 5
    if ($p.HasExited) { throw "SMDWin.exe closed on $id, code $($p.ExitCode)" }
    Picture ('{0:00}-{1}' -f $n, $id.Substring(3))
    $texts = $main.FindAll('Descendants', (New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($auto::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)),
        (New-Object System.Windows.Automation.PropertyCondition($auto::IsOffscreenProperty, $false)))))
    $first = @($texts | ForEach-Object { $_.Current.Name } | Where-Object { $_.Length -gt 3 })
    Write-Host ("{0,-14} {1,4} texts: {2}" -f $id.Substring(3), $texts.Count, (($first | Select-Object -Last 6) -join ' | '))
}
if ($missing) { Write-Host "Not in the sidebar on this PC: $($missing -join ', ')" }

$p.CloseMainWindow() | Out-Null
if (-not $p.WaitForExit(20000)) { Write-Host 'Still open 20 s after closing (it may stay near the clock)'; $p.Kill(); $p.WaitForExit() }

$logs = Get-ChildItem (Join-Path (Split-Path $Exe) 'Data') -Recurse -Filter *.log -ErrorAction SilentlyContinue
if (-not $logs) { throw 'No log was written' }
$lines = $logs | Get-Content -Encoding UTF8
$bad = $lines | Select-String -Pattern '\[(ERR|FTL|Error|Fatal)\]|unhandled exception|Splash on a separate thread'
Write-Host "Log lines: $($lines.Count) - errors: $($bad.Count) - warnings: $(($lines | Select-String -Pattern '\[(WRN|Warning)\]').Count)"
$lines | Select-String -Pattern "PRHIST|Battery history|BatteryHistory" | Select-Object -First 30 | ForEach-Object { Write-Host "  $_" }
# each warning with the lines under it (where in the program it came from)
$show = 0
foreach ($l in $lines) { if ($l -match '^\d{4}-') { $show = if ($l -match '\[(WRN|ERR|FTL)\]|BOOT-TIMING|Brushes of') { 14 } else { 0 } }; if ($show-- -gt 0) { Write-Host "  $l" } }
if ($bad) { $bad | Select-Object -First 40 | ForEach-Object { Write-Host "ERROR $_" }; throw 'The log has errors' }
