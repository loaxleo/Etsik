<#
    Etsik - Clean up C:
    Temp files, update/delivery-optimization caches, shader caches, browser caches,
    WinSxS (DISM), optionally Windows.old, hibernation and restore points.

    -Auto       run without questions (answers from $AutoConfig), one confirmation first
    -Scheduled  started by the monthly reminder task: only asks when a cleanup is due
    -Progress   no window: progress and questions go to the app (see Lang.ps1)
#>
param(
    [switch]$Auto,
    [switch]$Confirmed,   # internal: confirmation already given
    [switch]$Scheduled,
    [switch]$Progress,
    [string]$Answers = ''
)

. (Join-Path $PSScriptRoot 'Lang.ps1')

# ==============================================================================
# ANSWERS FOR AUTOMATIC MODE  ($true = yes, $false = no)
# ==============================================================================
$AutoConfig = @{
    Basic         = $true    # temp folders, crash dumps
    RecycleBin    = $true    # empty the recycle bin
    Caches        = $true    # Windows Update, delivery optimization, shader caches
    Browser       = $true    # browser caches (running browsers are skipped)
    Spotify       = $true    # Spotify cache (only if Spotify is closed)
    AppCaches     = $true    # pip, npm, VS Code C++, Arduino downloads, Bambu Studio logs, old update installers
    Cleanmgr      = $true    # Windows Disk Cleanup
    WindowsOld    = $false   # !! delete Windows.old -> no way back to the previous Windows version
    DISM          = $true    # clean up the WinSxS component store
    ResetBase     = $false   # !! installed updates can no longer be uninstalled
    Hibernation   = 'N'      # 'O' = off, 'R' = reduced, 'N' = no change
    RestoreDelete = $false   # !! delete ALL restore points (and create a fresh one)
    RestoreLimit  = $true    # limit restore points to 5 %
    StorageSense  = $true    # weekly Storage Sense
    LargeFiles    = $false   # list of large files (nobody reads it in automatic mode)
}
$IntervalDays = 28
$SecureDir    = Join-Path $env:ProgramData 'Etsik'      # admin-only folder
$StateFile    = Join-Path $SecureDir 'last-cleanup.txt'
$LogDir       = Join-Path $SecureDir 'logs'
$Title        = "Etsik - $(T 'cl.title')"
$PsExe        = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
$ProgressPath = Join-Path $SecureDir 'progress\cleanup.txt'
$AppExe       = Join-Path $env:LOCALAPPDATA 'Programs\Etsik\etsik.exe'
$TotalSteps   = 12
$Culture      = [Globalization.CultureInfo]::GetCultureInfo($(if ($script:LangCode -eq 'en') { 'en-US' } else { 'de-DE' }))

function Get-LastRun {
    try { return [datetime]::Parse((Get-Content -LiteralPath $StateFile -ErrorAction Stop | Select-Object -First 1)) }
    catch { return [datetime]::MinValue }   # never ran -> due now
}
function Set-LastRun {
    # Only works elevated (the folder is admin-only) - all cleanups run elevated
    New-Item -ItemType Directory -Path $SecureDir -Force -ErrorAction SilentlyContinue | Out-Null
    (Get-Date).ToString('o') | Set-Content -LiteralPath $StateFile -ErrorAction SilentlyContinue
}

# ==============================================================================
# 0. CONFIRMATION & ADMIN RIGHTS
# ==============================================================================
Add-Type -AssemblyName System.Windows.Forms

function Show-Box {
    param([string]$Text, [string]$Buttons = 'OK', [string]$Icon = 'Information')
    # Invisible topmost owner so the box never ends up behind other windows
    $owner = New-Object System.Windows.Forms.Form -Property @{ TopMost = $true }
    $result = [System.Windows.Forms.MessageBox]::Show($owner, $Text, $Title, $Buttons, $Icon)
    $owner.Dispose()
    return $result
}

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
$isAdmin   = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

# Automatic mode: ask BEFORE the admin prompt
if ($Progress -and -not $Scheduled) { $Confirmed = $true }
if ($Auto -and -not $Confirmed) {
    $disk = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='$env:SystemDrive'"
    $free = [math]::Round($disk.FreeSpace / 1GB, 1)

    if ($Scheduled) {
        # Reminder task: only ask when the last cleanup is long enough ago.
        # A missed date (PC was off) is caught up at the next start.
        $last = Get-LastRun
        if ((Get-Date) -lt $last.AddDays($IntervalDays)) { exit }
        $lastText = if ($last -eq [datetime]::MinValue) { T 'cl.never' } else { $last.ToString('d', $Culture) }
        $answer = Show-Box -Buttons 'YesNoCancel' -Icon 'Question' -Text (T 'cl.reminder' $lastText $env:SystemDrive $free $IntervalDays)
        switch ($answer) {
            'Yes'    { }
            'Cancel' { Set-LastRun; exit }
            default  { exit }
        }
    } else {
        $answer = Show-Box -Text (T 'cl.confirm' $env:SystemDrive $free) -Buttons 'YesNo' -Icon 'Question'
        if ($answer -ne 'Yes') { exit }
    }
    $Confirmed = $true
}

# The reminder task: continue without a window and open the app, which shows the progress
if ($Scheduled -and $isAdmin) {
    Start-Process -FilePath $PsExe -WindowStyle Hidden -ArgumentList "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$PSCommandPath`" -Auto -Confirmed -Progress"
    # via Explorer -> the app runs as the normal user, not elevated
    if (Test-Path -LiteralPath $AppExe) { Start-Process -FilePath "$env:WINDIR\explorer.exe" -ArgumentList "`"$AppExe`"" }
    exit
}

if (-not $isAdmin -and $Progress) { exit 3 }   # the app always starts this elevated
if (-not $isAdmin) {
    $switches = @()
    if ($Auto)      { $switches += '-Auto' }
    if ($Confirmed) { $switches += '-Confirmed' }
    try {
        Start-Process $PsExe -Verb RunAs -ErrorAction Stop -ArgumentList ("-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" " + ($switches -join ' '))
    } catch { }   # admin prompt declined
    exit
}

$Host.UI.RawUI.WindowTitle = $Title
$SysDrive = $env:SystemDrive
if ($Progress) { Start-Progress $ProgressPath $Answers }

New-Item -ItemType Directory -Path $LogDir -Force -ErrorAction SilentlyContinue | Out-Null
Start-Transcript -Path (Join-Path $LogDir ("cleanup_{0:yyyyMMdd_HHmm}.log" -f (Get-Date))) | Out-Null

# Warn if elevated with a DIFFERENT admin account: user caches and Storage Sense would hit that account
$runUser     = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$consoleUser = (Get-CimInstance Win32_ComputerSystem -ErrorAction SilentlyContinue).UserName
if ($consoleUser -and ($consoleUser -ne $runUser)) {
    Write-Warning (T 'cl.otheruser' $runUser $consoleUser)
}

# ==============================================================================
# HELPERS
# ==============================================================================
function Get-FreeSpaceGB {
    $disk = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='$SysDrive'"
    return [math]::Round($disk.FreeSpace / 1GB, 2)
}

function Get-ItemsNoReparse {
    # Recursive listing that NEVER follows junctions/symlinks
    # (Remove-Item -Recurse in PS 5.1 could otherwise delete targets outside the folder)
    param([string]$Dir)
    Get-ChildItem -LiteralPath $Dir -Force -ErrorAction SilentlyContinue | ForEach-Object {
        if ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) { return }
        $_
        if ($_.PSIsContainer) { Get-ItemsNoReparse -Dir $_.FullName }
    }
}

function Remove-FolderContentsSafe {
    param (
        [string]$Path,
        [string]$Description,
        [int]$OlderThanDays = 0   # e.g. 1 = only files older than 24 h (don't disturb running installers)
    )
    if (-not (Test-Path -LiteralPath $Path)) { return }
    Write-Host "  -> $(T 'cl.cleaning' $Description $Path)" -ForegroundColor Gray

    $cutoff = (Get-Date).AddDays(-$OlderThanDays)
    $items  = @(Get-ItemsNoReparse -Dir $Path)
    $bytes = 0; $skipped = 0

    # 1) Delete files one by one -> locked files don't block the rest of the folder
    foreach ($f in ($items | Where-Object { -not $_.PSIsContainer -and $_.LastWriteTime -lt $cutoff })) {
        try { Remove-Item -LiteralPath $f.FullName -Force -ErrorAction Stop; $bytes += $f.Length }
        catch { $skipped++ }
    }
    # 2) Remove empty folders from the inside out
    $dirs = $items | Where-Object { $_.PSIsContainer } | Sort-Object { $_.FullName.Length } -Descending
    foreach ($d in $dirs) {
        if (-not (Get-ChildItem -LiteralPath $d.FullName -Force -ErrorAction SilentlyContinue)) {
            Remove-Item -LiteralPath $d.FullName -Force -ErrorAction SilentlyContinue
        }
    }
    Write-Host ("     " + (T 'cl.removed' ('{0:N0}' -f ($bytes / 1MB)) $skipped)) -ForegroundColor DarkGray
}

function Test-ProcessRunning {
    param([string[]]$Names)
    return [bool](Get-Process -Name $Names -ErrorAction SilentlyContinue)
}

function Test-PlainFolder([string]$Path) {
    # exists and is not redirected (junction/symlink) anywhere below the user profile -
    # this script runs elevated and must not be led to another place
    if (-not (Test-Path -LiteralPath $Path -PathType Container)) { return $false }
    $p = $Path
    while ($p -and $p.Length -gt $env:USERPROFILE.Length) {
        $item = Get-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue
        if (-not $item -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { return $false }
        $p = Split-Path $p -Parent
    }
    return $true
}

function Clear-AppFolder {
    # cache folder of one app; skipped while the app is running
    param([string]$Path, [string]$Name, [string[]]$Processes, [int]$OlderThanDays = 0)
    if (-not (Test-PlainFolder $Path)) { return }
    if (Test-ProcessRunning $Processes) { Write-Host "  !! $(T 'cl.running' $Name)" -ForegroundColor DarkYellow; return }
    Remove-FolderContentsSafe -Path $Path -Description $Name -OlderThanDays $OlderThanDays
}

function Remove-OldInstallers {
    # Installers that apps leave behind after updating themselves, older than 7 days.
    # An update that is still waiting to be installed is never touched.
    $old = (Get-Date).AddDays(-7)
    $found = @()

    # Electron apps: %LOCALAPPDATA%\<app>-updater\installer.exe (waiting updates sit in "pending")
    foreach ($d in (Get-ChildItem -LiteralPath $env:LOCALAPPDATA -Filter '*-updater' -Directory -ErrorAction SilentlyContinue)) {
        if (-not (Test-PlainFolder $d.FullName)) { continue }
        if (Test-Path -LiteralPath (Join-Path $d.FullName 'pending\update-info.json')) { continue }
        $found += Get-Item -LiteralPath (Join-Path $d.FullName 'installer.exe') -ErrorAction SilentlyContinue
    }

    # PowerToys: only installers that are not newer than the installed version
    $dir = Join-Path $env:LOCALAPPDATA 'Microsoft\PowerToys\Updates'
    $exe = @("$env:LOCALAPPDATA\PowerToys\PowerToys.exe", "$env:ProgramFiles\PowerToys\PowerToys.exe") |
           Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if ($exe -and (Test-PlainFolder $dir)) {
        $vi = (Get-Item -LiteralPath $exe).VersionInfo
        $installed = [version]('{0}.{1}.{2}.{3}' -f $vi.FileMajorPart, $vi.FileMinorPart, $vi.FileBuildPart, $vi.FilePrivatePart)
        foreach ($f in (Get-ChildItem -LiteralPath $dir -Filter 'powertoys*setup-*.exe' -File -ErrorAction SilentlyContinue)) {
            if ($f.Name -notmatch '-(\d+\.\d+\.\d+)(\.\d+)?-') { continue }
            $v = [version]($Matches[1] + $(if ($Matches[2]) { $Matches[2] } else { '.0' }))
            if ($v -le $installed) { $found += $f }
        }
    }

    foreach ($f in $found) {
        if (-not $f -or $f.LastWriteTime -ge $old -or ($f.Attributes -band [IO.FileAttributes]::ReparsePoint)) { continue }
        $mb = '{0:N0}' -f ($f.Length / 1MB); $skipped = 0
        Write-Host "  -> $(T 'cl.cleaning' (T 'cl.d.installer') $f.FullName)" -ForegroundColor Gray
        try { Remove-Item -LiteralPath $f.FullName -Force -ErrorAction Stop } catch { $mb = 0; $skipped = 1 }
        Write-Host ("     " + (T 'cl.removed' $mb $skipped)) -ForegroundColor DarkGray
    }
}

function Ask-YesNo {
    param ([string]$Question, [string]$Key)
    $y = T 'key.yes'; $n = T 'key.no'
    if ($Auto) {
        $a = [bool]$AutoConfig[$Key]
        Write-Host ("$Question [AUTO: {0}]" -f $(if ($a) { $y } else { $n })) -ForegroundColor DarkCyan
        return $a
    }
    if ($Progress) {
        $r = Wait-Answer 'yesno' $Question.Trim()
        if ($r -eq 'cancel' -or $null -eq $r) { Stop-Cleanup }
        return ($r -eq 'yes')
    }
    while ($true) {
        $choice = (Read-Host "$Question [$y/$n]").Trim()
        if ($choice -match '^[YyJj]$') { return $true }
        if ($choice -match '^[Nn]$')   { return $false }
    }
}

function Ask-Choice {
    param ([string]$Question, [string[]]$Options, [string]$Key)
    if ($Auto) {
        Write-Host "$Question [AUTO: $($AutoConfig[$Key])]" -ForegroundColor DarkCyan
        return $AutoConfig[$Key]
    }
    if ($Progress) {
        $labels = $Options | ForEach-Object { "$_=$(T ('cl.choice.' + $_.ToLower()))" }
        $r = Wait-Answer 'choice' $Question.Trim() $labels
        if ($r -eq 'cancel' -or $null -eq $r) { Stop-Cleanup }
        if ($Options -contains $r) { return $r }
        return $Options[-1]
    }
    while ($true) {
        $c = (Read-Host "$Question [$($Options -join '/')]").Trim().ToUpper()
        if ($Options -contains $c) { return $c }
    }
}

# next step for the app's scale; stops here when the app asked to cancel
function Step([int]$N, [string]$Text) {
    if (-not $Progress) { return }
    if (Test-Cancel) { Stop-Cleanup }
    Send-Progress 'STEP' $N $TotalSteps $Text
}

function Stop-Cleanup {
    $now = Get-FreeSpaceGB
    $freed = [math]::Round($now - $startFreeGB, 2)
    Send-Progress 'DONE' 'cancelled=1' "freed=$freed" "free=$now"   # "$x" always writes 1.23 (not 1,23)
    Stop-Transcript | Out-Null
    exit
}

if (-not $Auto) { Clear-Host }
Write-Host ""
Write-Host "  Etsik - $((T 'cl.title').ToUpper())" -ForegroundColor White
Write-Host "  ------------------------------------------------------------" -ForegroundColor DarkGray
Write-Host ""

$startFreeGB = Get-FreeSpaceGB
Write-Host "$(T 'cl.free' $SysDrive $startFreeGB)`n" -ForegroundColor Green

# ==============================================================================
# PHASE 1: BASIC CLEANUP
# ==============================================================================
Step 1 (T 'cl.s.temp')
Write-Host (T 'cl.p1') -ForegroundColor Yellow
if (Ask-YesNo (T 'cl.p1.ask') -Key Basic) {
    Remove-FolderContentsSafe -Path "$env:windir\Temp"             -Description (T 'cl.d.wintemp') -OlderThanDays 1
    Remove-FolderContentsSafe -Path $env:TEMP                      -Description (T 'cl.d.usertemp') -OlderThanDays 1
    Remove-FolderContentsSafe -Path "$env:LOCALAPPDATA\CrashDumps" -Description (T 'cl.d.dumps')
    # Prefetch is deliberately NOT deleted: hardly any space, and apps start slower until Windows rebuilds it.
    Write-Host "$(T 'cl.phase.done' 1 (Get-FreeSpaceGB))`n" -ForegroundColor Green
} else {
    Write-Host "$(T 'cl.phase.skipped' 1)`n" -ForegroundColor DarkGray
}

Step 2 (T 'cl.s.bin')
if (Ask-YesNo (T 'cl.bin.ask') -Key RecycleBin) {
    Clear-RecycleBin -Force -ErrorAction SilentlyContinue
    Write-Host "  -> $(T 'cl.bin.done')`n" -ForegroundColor Green
}

# ==============================================================================
# PHASE 2: UPDATE, GPU & APP CACHES
# ==============================================================================
Step 3 (T 'cl.s.caches')
Write-Host (T 'cl.p2') -ForegroundColor Yellow
if (Ask-YesNo (T 'cl.p2.ask') -Key Caches) {
    # Windows Update: stop wuauserv AND BITS, otherwise files are locked
    Write-Host "  -> $(T 'cl.wu.stop')" -ForegroundColor Gray
    Stop-Service -Name wuauserv, bits -Force -ErrorAction SilentlyContinue
    Remove-FolderContentsSafe -Path "$env:windir\SoftwareDistribution\Download" -Description (T 'cl.d.wucache')
    Start-Service -Name bits, wuauserv -ErrorAction SilentlyContinue

    # Delivery optimization: official cmdlet instead of deleting the folder (the service keeps files open)
    if (Get-Command Delete-DeliveryOptimizationCache -ErrorAction SilentlyContinue) {
        Write-Host "  -> $(T 'cl.do')" -ForegroundColor Gray
        Delete-DeliveryOptimizationCache -Force -ErrorAction SilentlyContinue
    }

    # GPU shader caches
    $localLow = "$env:USERPROFILE\AppData\LocalLow"
    $shader = T 'cl.d.shader'
    Remove-FolderContentsSafe -Path "$env:LOCALAPPDATA\NVIDIA\DXCache"          -Description "NVIDIA DX $shader"
    Remove-FolderContentsSafe -Path "$env:LOCALAPPDATA\NVIDIA\GLCache"          -Description "NVIDIA GL $shader"
    Remove-FolderContentsSafe -Path "$localLow\NVIDIA\PerDriverVersion\DXCache" -Description "NVIDIA DX $shader"
    Remove-FolderContentsSafe -Path "$env:LOCALAPPDATA\AMD\DxCache"             -Description "AMD DX $shader"
    Remove-FolderContentsSafe -Path "$env:LOCALAPPDATA\AMD\DxcCache"            -Description "AMD DXC $shader"
    Remove-FolderContentsSafe -Path "$env:LOCALAPPDATA\AMD\VkCache"             -Description "AMD Vulkan $shader"
    Remove-FolderContentsSafe -Path "$env:LOCALAPPDATA\AMD\GLCache"             -Description "AMD GL $shader"
    Remove-FolderContentsSafe -Path "$localLow\Intel\ShaderCache"               -Description "Intel $shader"
    Remove-FolderContentsSafe -Path "$env:LOCALAPPDATA\D3DSCache"               -Description "Windows D3D $shader"

    Write-Host "$(T 'cl.phase.done' 2 (Get-FreeSpaceGB))`n" -ForegroundColor Green
} else {
    Write-Host "$(T 'cl.phase.skipped' 2)`n" -ForegroundColor DarkGray
}

# ------------------------------------------------------------------------------
# PHASE 2b: BROWSER, SPOTIFY & APP CACHES
# ------------------------------------------------------------------------------
Step 4 (T 'cl.s.browser')
Write-Host (T 'cl.p2b') -ForegroundColor Yellow
if (Ask-YesNo (T 'cl.browser.ask') -Key Browser) {
    $chromium = @(
        @{ Name = "Edge";   Proc = "msedge"; Root = "$env:LOCALAPPDATA\Microsoft\Edge\User Data" },
        @{ Name = "Chrome"; Proc = "chrome"; Root = "$env:LOCALAPPDATA\Google\Chrome\User Data" },
        @{ Name = "Brave";  Proc = "brave";  Root = "$env:LOCALAPPDATA\BraveSoftware\Brave-Browser\User Data" },
        @{ Name = "Vivaldi"; Proc = "vivaldi"; Root = "$env:LOCALAPPDATA\Vivaldi\User Data" }
    )
    foreach ($b in $chromium) {
        if (-not (Test-Path $b.Root)) { continue }
        if (Test-ProcessRunning $b.Proc) { Write-Host "  !! $(T 'cl.running' $b.Name)" -ForegroundColor DarkYellow; continue }
        # Profiles: "Default", "Profile 1", ...
        Get-ChildItem -LiteralPath $b.Root -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -eq 'Default' -or $_.Name -like 'Profile *' } | ForEach-Object {
                foreach ($sub in 'Cache', 'Code Cache', 'GPUCache') {
                    Remove-FolderContentsSafe -Path (Join-Path $_.FullName $sub) -Description "$($b.Name) $sub ($($_.Name))"
                }
            }
    }
    $ffProfiles = "$env:LOCALAPPDATA\Mozilla\Firefox\Profiles"
    if (Test-Path $ffProfiles) {
        if (Test-ProcessRunning 'firefox') { Write-Host "  !! $(T 'cl.running' 'Firefox')" -ForegroundColor DarkYellow }
        else {
            Get-ChildItem -LiteralPath $ffProfiles -Directory | ForEach-Object {
                Remove-FolderContentsSafe -Path (Join-Path $_.FullName 'cache2') -Description "Firefox cache ($($_.Name))"
            }
        }
    }
}

Step 5 (T 'cl.s.spotify')
if (Ask-YesNo (T 'cl.spotify.ask') -Key Spotify) {
    if (Test-ProcessRunning 'Spotify') { Write-Host "  !! $(T 'cl.running' 'Spotify')" -ForegroundColor DarkYellow }
    else {
        Remove-FolderContentsSafe -Path "$env:LOCALAPPDATA\Spotify\Data" -Description "Spotify cache"
        Get-ChildItem -Path "$env:LOCALAPPDATA\Packages" -Filter "SpotifyAB.SpotifyMusic*" -Directory -ErrorAction SilentlyContinue | ForEach-Object {
            Remove-FolderContentsSafe -Path (Join-Path $_.FullName "LocalCache\Spotify\Data") -Description "Spotify (Store) cache"
        }
    }
}

Step 6 (T 'cl.s.apps')
if (Ask-YesNo (T 'cl.apps.ask') -Key AppCaches) {
    if (Get-Command pip -ErrorAction SilentlyContinue) { pip cache purge 2>$null | Out-Null; Write-Host "  -> pip cache" -ForegroundColor Gray }
    if (Get-Command npm -ErrorAction SilentlyContinue) { npm cache clean --force 2>$null | Out-Null; Write-Host "  -> npm cache" -ForegroundColor Gray }

    # All of this is rebuilt or downloaded again when needed; settings, boards and projects stay
    Clear-AppFolder "$env:LOCALAPPDATA\Microsoft\vscode-cpptools\ipch" 'VS Code C++' @('Code', 'Code - Insiders', 'VSCodium', 'cpptools')
    foreach ($sub in 'packages', 'libraries') {
        Clear-AppFolder "$env:LOCALAPPDATA\Arduino15\staging\$sub" 'Arduino' @('Arduino IDE', 'arduino', 'arduino-cli')
    }
    Clear-AppFolder "$env:APPDATA\BambuStudio\log" 'Bambu Studio' @('bambu-studio') -OlderThanDays 7
    Remove-OldInstallers
}
Write-Host ""

# ==============================================================================
# PHASE 3: WINDOWS DISK CLEANUP (CLEANMGR) & COMPONENT STORE (DISM)
# ==============================================================================
Step 7 (T 'cl.s.cleanmgr')
Write-Host (T 'cl.p3') -ForegroundColor Yellow
if (Ask-YesNo (T 'cl.cleanmgr.ask') -Key Cleanmgr) {
    $regPath = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches"
    $cleanItems = [System.Collections.Generic.List[string]]@(
        "Active Setup Temp Folders",
        "D3D Shader Cache",
        "Delivery Optimization Files",
        "Device Driver Packages",          # old driver versions -> no driver rollback afterwards
        "Diagnostic Data Viewer database files",
        "Downloaded Program Files",
        "Feedback Hub Archive log files",
        "Internet Cache Files",
        "Language Pack",
        "Old ChkDsk Files",
        "Setup Log Files",
        "System error memory dump files",
        "System error minidump files",
        "Temporary Files",
        "Temporary Setup Files",
        "Temporary Sync Files",
        "Thumbnail Cache",
        "Update Cleanup",
        "Upgrade Discarded Files",
        "Windows Defender",
        "Windows Error Reporting Files",
        "Windows Upgrade Log Files"
        # NOT included: "Windows ESD installation files" -> needed for "Reset this PC"!
    )

    if (Test-Path "$SysDrive\Windows.old") {
        Write-Host "  $(T 'cl.winold.found')" -ForegroundColor Cyan
        if (Ask-YesNo "  $(T 'cl.winold.ask')" -Key WindowsOld) { $cleanItems.Add("Previous Installations") }
    }

    foreach ($item in $cleanItems) {
        $fullRegPath = Join-Path $regPath $item
        if (Test-Path $fullRegPath) {
            Set-ItemProperty -Path $fullRegPath -Name "StateFlags0100" -Value 2 -Type DWord -ErrorAction SilentlyContinue
        }
    }

    Write-Host "  -> $(T 'cl.cleanmgr.running')" -ForegroundColor Gray
    if ($Progress) { Start-Process -FilePath "cleanmgr.exe" -ArgumentList "/sagerun:100" -WindowStyle Hidden -Wait }
    else { Start-Process -FilePath "cleanmgr.exe" -ArgumentList "/sagerun:100" -Wait }

    # Remove the profile flags again so nothing stays in the registry
    Get-ChildItem $regPath | ForEach-Object {
        Remove-ItemProperty -Path $_.PSPath -Name "StateFlags0100" -ErrorAction SilentlyContinue
    }
    Write-Host "$(T 'cl.step.done' 'cleanmgr' (Get-FreeSpaceGB))`n" -ForegroundColor Green
}

Step 8 (T 'cl.s.dism')
if (Ask-YesNo (T 'cl.dism.ask') -Key DISM) {
    Dism.exe /Online /Cleanup-Image /StartComponentCleanup
    if (Ask-YesNo "  $(T 'cl.resetbase.ask')" -Key ResetBase) {
        Dism.exe /Online /Cleanup-Image /StartComponentCleanup /ResetBase
    }
    Write-Host "$(T 'cl.step.done' 'DISM' (Get-FreeSpaceGB))`n" -ForegroundColor Green
}

# ==============================================================================
# PHASE 4: HIBERNATION & RESTORE POINTS
# ==============================================================================
Step 9 (T 'cl.s.hiber')
Write-Host (T 'cl.p4') -ForegroundColor Yellow

$hiberFile = "$SysDrive\hiberfil.sys"
if (Test-Path $hiberFile) {
    $hiberSize = [math]::Round((Get-Item $hiberFile -Force).Length / 1GB, 2)
    Write-Host "  $(T 'cl.hiber.info' $hiberSize)" -ForegroundColor Cyan
    Write-Host "  $(T 'cl.hiber.o')" -ForegroundColor Gray
    Write-Host "  $(T 'cl.hiber.r')" -ForegroundColor Gray
    Write-Host "  $(T 'cl.hiber.n')" -ForegroundColor Gray
    switch (Ask-Choice "  $(T 'cl.choice')" @('O', 'R', 'N') -Key Hibernation) {
        'O' { powercfg.exe /hibernate off;           Write-Host "  -> $(T 'cl.hiber.off')" -ForegroundColor Green }
        'R' { powercfg.exe /hibernate /type reduced; Write-Host "  -> $(T 'cl.hiber.reduced')" -ForegroundColor Green }
    }
}

Step 10 (T 'cl.s.restore')
Write-Host "`n  $(T 'cl.restore.info')" -ForegroundColor Cyan
vssadmin.exe list shadowstorage /for=$SysDrive 2>$null | Select-String '%' | ForEach-Object { Write-Host "   $($_.Line.Trim())" -ForegroundColor Gray }

if (Ask-YesNo "  $(T 'cl.restore.ask')" -Key RestoreDelete) {
    vssadmin.exe delete shadows /for=$SysDrive /all /quiet | Out-Null
    Write-Host "  -> $(T 'cl.restore.deleted')" -ForegroundColor Green

    # Create a fresh point so you're never left without one (Windows' 24 h limit is lifted briefly)
    $srKey = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore'
    try {
        Set-ItemProperty -Path $srKey -Name SystemRestorePointCreationFrequency -Value 0 -Type DWord -ErrorAction Stop
        Checkpoint-Computer -Description "Etsik" -RestorePointType MODIFY_SETTINGS -ErrorAction Stop
        Write-Host "  -> $(T 'cl.restore.created')" -ForegroundColor Green
    } catch {
        Write-Warning (T 'cl.restore.failed' $SysDrive)
    } finally {
        Remove-ItemProperty -Path $srKey -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue
    }
}

if (Ask-YesNo "  $(T 'cl.limit.ask' $SysDrive)" -Key RestoreLimit) {
    vssadmin.exe resize shadowstorage /for=$SysDrive /on=$SysDrive /maxsize=5% | Out-Null
    if ($LASTEXITCODE -eq 0) { Write-Host "  -> $(T 'cl.limit.done')" -ForegroundColor Green }
    else { Write-Warning (T 'cl.limit.failed') }
}
Write-Host "$(T 'cl.phase.done' 4 (Get-FreeSpaceGB))`n" -ForegroundColor Green

# ==============================================================================
# PHASE 5: STORAGE SENSE & LARGE FILES
# ==============================================================================
Step 11 (T 'cl.s.ss')
Write-Host (T 'cl.p5') -ForegroundColor Yellow

if (Ask-YesNo (T 'cl.ss.ask') -Key StorageSense) {
    $ssPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy"
    if (-not (Test-Path $ssPath)) { New-Item -Path $ssPath -Force | Out-Null }
    Set-ItemProperty -Path $ssPath -Name "01"   -Value 1  -Type DWord   # Storage Sense on
    Set-ItemProperty -Path $ssPath -Name "2048" -Value 7  -Type DWord   # weekly
    Set-ItemProperty -Path $ssPath -Name "04"   -Value 1  -Type DWord   # delete temporary app files
    Set-ItemProperty -Path $ssPath -Name "08"   -Value 1  -Type DWord   # clean recycle bin ...
    Set-ItemProperty -Path $ssPath -Name "256"  -Value 30 -Type DWord   # ... after 30 days
    Set-ItemProperty -Path $ssPath -Name "32"   -Value 0  -Type DWord   # NEVER delete Downloads
    Write-Host "  -> $(T 'cl.ss.done' $runUser)" -ForegroundColor Green
}

Write-Host ""
Step 12 (T 'cl.s.large')
if (Ask-YesNo (T 'cl.large.ask') -Key LargeFiles) {
    Write-Host "  -> $(T 'cl.large.searching' $env:USERPROFILE)" -ForegroundColor Gray
    $cloudOnly = 0x400000 -bor 0x40000   # skip OneDrive placeholders (they use no local space)
    $largeFiles = Get-ChildItem -Path $env:USERPROFILE -Recurse -File -Force -ErrorAction SilentlyContinue |
                  Where-Object { $_.Length -gt 500MB -and -not ([int]$_.Attributes -band $cloudOnly) } |
                  Sort-Object Length -Descending |
                  Select-Object -First 15
    if ($largeFiles) {
        Write-Host "`n  $(T 'cl.large.title')" -ForegroundColor Cyan
        foreach ($file in $largeFiles) {
            Write-Host ("  [{0,6:N2} GB]  {1}" -f ($file.Length / 1GB), $file.FullName) -ForegroundColor White
            Send-Progress 'LIST' ("{0:N1} GB  {1}" -f ($file.Length / 1GB), $file.Name)
        }
    } else {
        Write-Host "  $(T 'cl.large.none')" -ForegroundColor Gray
    }
}

# ==============================================================================
# SUMMARY
# ==============================================================================
$endFreeGB = Get-FreeSpaceGB
$freedGB   = [math]::Round($endFreeGB - $startFreeGB, 2)

Write-Host ""
Write-Host "  ------------------------------------------------------------" -ForegroundColor DarkGray
Write-Host "  $(T 'cl.sum.title')" -ForegroundColor White
Write-Host "  $(T 'cl.sum.before' $startFreeGB)" -ForegroundColor Gray
Write-Host "  $(T 'cl.sum.after' $endFreeGB)" -ForegroundColor Green
Write-Host "  $(T 'cl.sum.freed' $freedGB)" -ForegroundColor Yellow
Write-Host "  ------------------------------------------------------------" -ForegroundColor DarkGray
Set-LastRun   # also after manual runs -> the reminder cycle restarts
Send-Progress 'DONE' "freed=$freedGB" "free=$endFreeGB"
Stop-Transcript | Out-Null
if ($Progress) { exit }
if ($Auto) {
    Show-Box (T 'cl.sum.box' $startFreeGB $endFreeGB $freedGB) | Out-Null
} else {
    Read-Host "`n$(T 'cl.enter')"
}
