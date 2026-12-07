<#
    loaleo PC Tool - PC check & updates
    -Progress <file>  no window: results go to the app (see Lang.ps1)
#>
param([string]$Progress = '')
. (Join-Path $PSScriptRoot 'Lang.ps1')
$Quiet = [bool]$Progress
if ($Quiet) { Start-Progress $Progress '' }
$TotalSteps = 9
function Step([int]$N, [string]$Text) { if ($Quiet) { Send-Progress 'STEP' $N $TotalSteps $Text } }

$UpdateTask = 'loaleo PC Tool - App updates'
$Host.UI.RawUI.WindowTitle = "loaleo PC Tool - $(T 'chk.title')"
$script:Issues = 0

function Write-Status {
    param([string]$Label, [string]$Value, [ValidateSet('OK', 'WARN', 'BAD', 'INFO')][string]$Level = 'OK')
    $color = @{ OK = 'Green'; WARN = 'Yellow'; BAD = 'Red'; INFO = 'Gray' }[$Level]
    $tag   = @{ OK = '[OK] '; WARN = '[ ! ]'; BAD = '[!!!]'; INFO = '     ' }[$Level]
    if ($Level -in 'WARN', 'BAD') { $script:Issues++ }
    Send-Progress 'ITEM' $Level $Label $Value
    Write-Host ("  {0} {1,-24} {2}" -f $tag, $Label, $Value) -ForegroundColor $color
}

function Write-Hint([string]$Text) { Send-Progress 'HINT' $Text; Write-Host "          -> $Text" -ForegroundColor DarkGray }

function Read-YesNo([string]$Question) {
    Write-Host "  $Question [$(T 'key.yes')/$(T 'key.no')] " -ForegroundColor White -NoNewline
    while ($true) {
        $k = [string][Console]::ReadKey($true).KeyChar
        if ($k -match '^[YyJj]$') { Write-Host (T 'key.yes'); return $true }
        if ($k -match '^[Nn]$')   { Write-Host (T 'key.no');  return $false }
    }
}

Clear-Host
Write-Host ''
Write-Host "  loaleo PC Tool - $((T 'chk.title').ToUpper())" -ForegroundColor White
Write-Host '  ------------------------------------------------------------' -ForegroundColor DarkGray
Write-Host ''

# --- Storage ----------------------------------------------------------------------
Step 1 (T 'chk.free')
$disk = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='$env:SystemDrive'"
$freeGB = [math]::Round($disk.FreeSpace / 1GB, 1)
$pct    = [math]::Round($disk.FreeSpace / $disk.Size * 100)
$lvl    = if ($pct -lt 10) { 'BAD' } elseif ($pct -lt 20) { 'WARN' } else { 'OK' }
Write-Status (T 'chk.free') (T 'chk.free.value' $freeGB $pct) $lvl
if ($lvl -ne 'OK') { Write-Hint (T 'chk.free.hint'); Send-Progress 'TODO' 'cleanup' $freeGB }

# --- Disks ------------------------------------------------------------------------
Step 2 (T 'chk.disk')
foreach ($pd in Get-PhysicalDisk -ErrorAction SilentlyContinue) {
    $lvl = if ($pd.HealthStatus -eq 'Healthy') { 'OK' } else { 'BAD' }
    $state = if ($lvl -eq 'OK') { T 'chk.disk.ok' } else { T 'chk.disk.bad' $pd.HealthStatus }
    Write-Status (T 'chk.disk') "$($pd.FriendlyName): $state" $lvl
    if ($lvl -ne 'OK') { Send-Progress 'TODO' 'disk' '' }
}

# --- Memory -----------------------------------------------------------------------
Step 3 (T 'chk.ram')
$os = Get-CimInstance Win32_OperatingSystem
$ramTotal = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1)
$ramUsed  = [math]::Round(($os.TotalVisibleMemorySize - $os.FreePhysicalMemory) / $os.TotalVisibleMemorySize * 100)
Write-Status (T 'chk.ram') (T 'chk.ram.value' $ramUsed $ramTotal) $(if ($ramUsed -gt 90) { 'WARN' } else { 'INFO' })

# --- Last restart -------------------------------------------------------------------
Step 4 (T 'chk.restart')
$days = [math]::Floor(((Get-Date) - $os.LastBootUpTime).TotalDays)
$daysText = if ($days -eq 0) { T 'chk.restart.today' } elseif ($days -eq 1) { T 'chk.restart.one' } else { T 'chk.restart.value' $days }
if ($days -ge 14) {
    Write-Status (T 'chk.restart') $daysText 'WARN'
    Write-Hint (T 'chk.restart.hint')
} else {
    Write-Status (T 'chk.restart') $daysText 'OK'
}
$rebootPending = (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') -or
                 (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending')
if ($rebootPending) { Write-Status (T 'chk.pending') (T 'chk.pending.value') 'WARN' }

# --- Battery ------------------------------------------------------------------------
Step 5 (T 'chk.battery')
$bat = Get-CimInstance Win32_Battery -ErrorAction SilentlyContinue | Select-Object -First 1
$batteryHtml = $null
if ($bat) {
    Write-Status (T 'chk.battery') "$($bat.EstimatedChargeRemaining) %" 'INFO'
    $xmlPath = Join-Path $env:TEMP 'loaleo-battery.xml'
    powercfg.exe /batteryreport /xml /output "$xmlPath" 2>$null | Out-Null
    try {
        [xml]$x = Get-Content -LiteralPath $xmlPath -Raw -ErrorAction Stop
        $b = @($x.BatteryReport.Batteries.Battery)[0]
        $health = [math]::Round([double]$b.FullChargeCapacity / [double]$b.DesignCapacity * 100)
        $lvl = if ($health -lt 70) { 'BAD' } elseif ($health -lt 80) { 'WARN' } else { 'OK' }
        $value = if ([int]$b.CycleCount -gt 0) { T 'chk.health.cycles' $health $b.CycleCount } else { T 'chk.health.value' $health }
        Write-Status (T 'chk.health') $value $lvl
        if ($lvl -eq 'BAD') { Write-Hint (T 'chk.health.hint') }
        $batteryHtml = Join-Path $env:TEMP 'loaleo-battery.html'
    } catch {
        Write-Status (T 'chk.health') (T 'chk.unreadable') 'INFO'
    }
}

# --- Antivirus ----------------------------------------------------------------------
Step 6 (T 'chk.av')
try {
    $mp = Get-MpComputerStatus -ErrorAction Stop
    if (-not $mp.RealTimeProtectionEnabled) { Write-Status (T 'chk.av') (T 'chk.av.off') 'BAD'; Send-Progress 'TODO' 'av' 'off' }
    elseif ($mp.AntivirusSignatureAge -gt 3) { Write-Status (T 'chk.av') (T 'chk.av.old' $mp.AntivirusSignatureAge) 'WARN'; Send-Progress 'TODO' 'av' 'old' }
    else { Write-Status (T 'chk.av') (T 'chk.av.ok') 'OK' }
} catch {
    Write-Status (T 'chk.av') (T 'chk.av.unknown') 'INFO'
}

# --- Startup apps ----------------------------------------------------------------------
Step 7 (T 'chk.startup')
$startup = @(Get-CimInstance Win32_StartupCommand -ErrorAction SilentlyContinue)
Write-Status (T 'chk.startup') "$($startup.Count)" $(if ($startup.Count -gt 12) { 'WARN' } else { 'INFO' })
if ($startup.Count -gt 12) { Write-Hint (T 'chk.startup.hint'); Send-Progress 'TODO' 'startup' $startup.Count }

# --- Windows Update ----------------------------------------------------------------------
Step 8 'Windows Update'
Write-Host ''
Write-Host "  $(T 'chk.wu.searching')" -ForegroundColor DarkGray
$winUpdates = 0
try {
    $searcher = (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher()
    $result   = $searcher.Search("IsInstalled=0 and IsHidden=0 and Type='Software'")
    $winUpdates = $result.Updates.Count
    if ($winUpdates -eq 0) { Write-Status 'Windows Update' (T 'chk.wu.ok') 'OK' }
    else {
        Write-Status 'Windows Update' (T 'chk.wu.count' $winUpdates) 'WARN'
        if (-not $Quiet) { foreach ($u in $result.Updates) { Write-Hint $u.Title } }   # the app shows only the count
    }
} catch {
    Write-Status 'Windows Update' (T 'chk.wu.failed') 'INFO'
}

# --- App updates (winget) ----------------------------------------------------------------
Step 9 (T 'chk.apps')
Write-Host ''
$appUpdates = 0
if ($Quiet -and (Get-Command winget -ErrorAction SilentlyContinue)) {
    # rows between the "-----" line and the summary line are packages with an update
    [Console]::OutputEncoding = [Text.Encoding]::UTF8
    $out = @(winget upgrade --accept-source-agreements 2>$null | ForEach-Object { "$_" })
    $inTable = $false
    foreach ($l in $out) {
        if ($l -match '^-{10,}') { $inTable = $true; continue }
        if (-not $inTable) { continue }
        if ($l.Trim() -eq '' -or $l -match '^\d+\s') { break }
        $appUpdates++
        $name = ($l -split '\s{2,}')[0].Trim()
        if ($name) { Send-Progress 'LIST' $name }
    }
    Write-Status (T 'chk.apps') $(if ($appUpdates -gt 0) { T 'chk.apps.count' $appUpdates } else { T 'chk.apps.none' }) $(if ($appUpdates -gt 0) { 'WARN' } else { 'OK' })
} elseif (Get-Command winget -ErrorAction SilentlyContinue) {
    Write-Host "  $(T 'chk.apps.searching')" -ForegroundColor DarkGray
    Write-Host ''
    winget upgrade --accept-source-agreements
    Write-Host ''
    if (Get-ScheduledTask -TaskName $UpdateTask -ErrorAction SilentlyContinue) {
        if (Read-YesNo (T 'chk.apps.silent')) {
            try {
                Start-ScheduledTask -TaskName $UpdateTask -ErrorAction Stop
                Write-Host "  $(T 'chk.apps.running')" -ForegroundColor Green
            } catch {
                Write-Host "  $(T 'chk.apps.failed' $_.Exception.Message)" -ForegroundColor Red
            }
        }
    } else {
        if (Read-YesNo (T 'chk.apps.prompt')) {
            winget upgrade --all --silent --accept-source-agreements --accept-package-agreements
            Write-Host "  $(T 'chk.apps.done')" -ForegroundColor Green
        }
        Write-Hint (T 'chk.apps.tip')
    }
} else {
    Write-Status (T 'chk.apps') (T 'chk.apps.nowinget') 'INFO'
}

if ($Quiet) {
    # things the app can do in one go, from least to most interrupting (the app keeps this order)
    if ($appUpdates -gt 0) { Send-Progress 'TODO' 'apps' $appUpdates }
    if ($winUpdates -gt 0 -or $rebootPending) { Send-Progress 'TODO' 'wu' $(if ($winUpdates -gt 0) { $winUpdates } else { 'restart' }) }
    Send-Progress 'DONE' "issues=$($script:Issues)" "wu=$([int]($winUpdates -gt 0 -or $rebootPending))" "apps=$appUpdates"
    exit
}

# --- Summary --------------------------------------------------------------------------------
Write-Host ''
Write-Host '  ------------------------------------------------------------' -ForegroundColor DarkGray
if ($script:Issues -eq 0) { Write-Host "  $(T 'chk.allgood')" -ForegroundColor Green }
else { Write-Host "  $(T 'chk.issues' $script:Issues)" -ForegroundColor Yellow }
Write-Host ''
if ($winUpdates -gt 0 -or $rebootPending) { Write-Host "  [W] $(T 'chk.open.wu')" -ForegroundColor White }
if ($batteryHtml)                         { Write-Host "  [B] $(T 'chk.open.battery')" -ForegroundColor White }
Write-Host "  $(T 'chk.close')" -ForegroundColor White

$k = [string][Console]::ReadKey($true).KeyChar
switch -regex ($k) {
    '^[Ww]$' { Start-Process 'ms-settings:windowsupdate' }
    '^[Bb]$' {
        if ($batteryHtml) {
            powercfg.exe /batteryreport /output "$batteryHtml" 2>$null | Out-Null
            Start-Process $batteryHtml
        }
    }
}
