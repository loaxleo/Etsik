<#
    loaleo PC Tool - install, update & uninstall
    Install:   double-click "Install.cmd"
    Update:    started by the app (-Update): no questions, keeps your settings
    Uninstall: Windows Settings > Apps > loaleo PC Tool > Uninstall
#>
param(
    [switch]$Uninstall,
    [switch]$Update,
    [string]$CleanupFolder = ''   # -Update: downloaded release folder to delete afterwards
)

$SourceDir = $PSScriptRoot
. (Join-Path $SourceDir 'Lang.ps1')

$AppName     = 'loaleo PC Tool'
$AppVersion  = '4.0.1'
$InstallDir  = Join-Path $env:LOCALAPPDATA "Programs\$AppName"
$StateDir    = Join-Path $env:LOCALAPPDATA $AppName
$SecureDir   = Join-Path $env:ProgramData $AppName
$UninstKey   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\loaleoPCTool'
$StartLink   = Join-Path ([Environment]::GetFolderPath('Programs')) "$AppName.lnk"
$DesktopLink = Join-Path ([Environment]::GetFolderPath('Desktop'))  "$AppName.lnk"
$HotkeyLinks = @('loaleo Fokusmodus (Strg+Alt+M).lnk', 'loaleo Focus mode (Ctrl+Alt+M).lnk') |
               ForEach-Object { Join-Path ([Environment]::GetFolderPath('Programs')) $_ }
$Exe         = Join-Path $InstallDir 'loaleo-pc-tool.exe'
$CleanupTask = 'loaleo PC Tool - Cleanup'
$UpdateTask  = 'loaleo PC Tool - App updates'
$PsExe       = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
$AppFiles    = 'App.cs', 'Background.ps1', 'Check.ps1', 'Clean-CDrive.ps1', 'Update-Apps.ps1', 'Admin.ps1',
               'Setup.ps1', 'Lang.ps1', 'loaleo.ico', 'lang\de.txt', 'lang\en.txt'

$Host.UI.RawUI.WindowTitle = "$AppName - Setup"

function Write-Header([string]$Title) {
    Clear-Host
    Write-Host ''
    Write-Host "  $Title" -ForegroundColor White
    Write-Host '  ------------------------------------------------------------' -ForegroundColor DarkGray
    Write-Host ''
}
function Write-Step([string]$Text) { Write-Host "  +  $Text" -ForegroundColor Gray }
function Write-Skip([string]$Text) { Write-Host "  -  $Text" -ForegroundColor DarkGray }
function Write-Fail([string]$Text) { Write-Host "  x  $Text" -ForegroundColor Red }

function Read-Key([string]$Question, [string[]]$Allowed) {
    Write-Host "  $Question " -ForegroundColor White -NoNewline
    while ($true) {
        $k = ([string][Console]::ReadKey($true).KeyChar).ToUpper()
        if ($Allowed -contains $k) { Write-Host $k; return $k }
    }
}

function Read-YesNo([string]$Question) {
    $y = T 'key.yes'; $n = T 'key.no'
    $k = Read-Key "$Question [$y/$n]" @('Y', 'J', 'N')
    return ($k -ne 'N')
}

function Wait-AnyKey { Write-Host ''; Write-Host "  $(T 'setup.anykey')" -ForegroundColor DarkGray; [void][Console]::ReadKey($true) }

function Test-Winget {
    if (Get-Command winget.exe -ErrorAction SilentlyContinue) { return $true }
    return (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\winget.exe'))
}

# Silent app updates need winget (Microsoft App Installer). Ask before installing it.
function Confirm-Winget {
    if (Test-Winget) { return $true }
    Write-Host ''
    Write-Host "  $(T 'winget.title')" -ForegroundColor White
    Write-Host "  $(T 'winget.why')" -ForegroundColor Gray
    if (-not (Read-YesNo (T 'setup.ask.winget'))) { Write-Host "  $(T 'setup.winget.no')" -ForegroundColor DarkGray; return $false }
    # often already on the PC but not registered for this user -> no download needed
    try { Add-AppxPackage -RegisterByFamilyName -MainPackage Microsoft.DesktopAppInstaller_8wekyb3d8bbwe -ErrorAction Stop } catch { }
    if (-not (Test-Winget)) {
        Write-Host "  $(T 'setup.winget.store')" -ForegroundColor Gray
        try { Start-Process 'ms-windows-store://pdp/?productid=9NBLGGH4NNS1' } catch { Start-Process 'https://apps.microsoft.com/detail/9NBLGGH4NNS1' }
        Write-Host "  $(T 'setup.winget.wait')" -ForegroundColor DarkGray
        [void][Console]::ReadKey($true)
    }
    if (Test-Winget) { Write-Host "  $(T 'setup.winget.ok')" -ForegroundColor Gray; return $true }
    Write-Host "  $(T 'setup.winget.no')" -ForegroundColor DarkGray
    return $false
}

function Test-TaskExists([string]$Name) { return [bool](Get-ScheduledTask -TaskName $Name -ErrorAction SilentlyContinue) }

function Stop-RunningApp {
    Stop-Process -Name 'loaleo-pc-tool' -Force -ErrorAction SilentlyContinue
    # window of version 3.x (PowerShell)
    Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -like '*loaleo-PC-Tool.ps1*' } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 300
}

function Invoke-Admin([string]$Actions) {
    # One admin prompt for all admin actions
    try {
        Start-Process -FilePath $PsExe -Verb RunAs -Wait -WindowStyle Hidden -ErrorAction Stop `
            -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$InstallDir\Admin.ps1`" -Actions $Actions" | Out-Null
        return $true
    } catch { return $false }   # admin prompt declined
}

function Build-App {
    # Compiles the app on this PC with the C# compiler that comes with Windows (.NET Framework 4)
    $cp = New-Object System.CodeDom.Compiler.CompilerParameters
    $cp.GenerateExecutable = $true
    $cp.GenerateInMemory   = $false
    $cp.OutputAssembly     = $Exe
    $cp.CompilerOptions    = "/target:winexe /platform:anycpu /optimize+ /win32icon:`"$InstallDir\loaleo.ico`""
    foreach ($r in 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll',
                   'Microsoft.CSharp.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll') {
        [void]$cp.ReferencedAssemblies.Add($r)
    }
    Remove-Item -LiteralPath $Exe -Force -ErrorAction SilentlyContinue
    $provider = New-Object Microsoft.CSharp.CSharpCodeProvider
    $result = $provider.CompileAssemblyFromSource($cp, (Get-Content -LiteralPath (Join-Path $InstallDir 'App.cs') -Raw -Encoding UTF8))
    $errors = @($result.Errors | Where-Object { -not $_.IsWarning })
    if ($errors.Count -gt 0) { throw ("{0} (line {1})" -f $errors[0].ErrorText, $errors[0].Line) }
}

function Set-AppShortcut($Lnk) {
    $Lnk.TargetPath       = $Exe
    $Lnk.Arguments        = ''
    $Lnk.WorkingDirectory = $InstallDir
    $Lnk.IconLocation     = "$Exe,0"
    $Lnk.Description      = T 'setup.linkdesc'
    $Lnk.Save()
}

function New-AppShortcut([string]$Path) {
    Set-AppShortcut ((New-Object -ComObject WScript.Shell).CreateShortcut($Path))
}

function Remove-Later([string]$Folder, [string]$File) {
    # Deletes after this window has closed (the setup still runs from that folder)
    $cmd = 'timeout /t 3 /nobreak >nul'
    if ($Folder) { $cmd += " & rd /s /q `"$Folder`"" }
    if ($File)   { $cmd += " & del /f /q `"$File`"" }
    Start-Process -FilePath "$env:WINDIR\System32\cmd.exe" -ArgumentList "/c $cmd" -WindowStyle Hidden
}

function Get-DownloadToDelete {
    # The extracted folder (with Install.cmd) and the ZIP next to it. GitHub ZIPs extract
    # to "name\name\..." - then the outer folder is the one to delete.
    $root = Split-Path $SourceDir -Parent
    if (-not (Test-Path -LiteralPath (Join-Path $root 'Install.cmd'))) { return $null }
    $parent = Split-Path $root -Parent
    if ($parent -and (Split-Path $root -Leaf) -eq (Split-Path $parent -Leaf)) { $root = $parent }
    # Never touch the install folder, a drive root or the user folder
    $blocked = @($InstallDir, $env:USERPROFILE, [Environment]::GetFolderPath('Desktop'),
                 [Environment]::GetFolderPath('MyDocuments'), (Join-Path $env:USERPROFILE 'Downloads'))
    if ($root.Length -le 3 -or ($blocked | Where-Object { $_ -and $root.TrimEnd('\') -ieq $_.TrimEnd('\') })) { return $null }
    $zip = Join-Path (Split-Path $root -Parent) ((Split-Path $root -Leaf) + '.zip')
    return @{ Folder = $root; Zip = $(if (Test-Path -LiteralPath $zip) { $zip } else { '' }) }
}

# ==============================================================================
# UNINSTALL
# ==============================================================================
if ($Uninstall) {
    Write-Header (T 'setup.uninstall.title')
    if (-not (Read-YesNo (T 'setup.uninstall.ask'))) { exit }
    Write-Host ''
    Set-Location $env:TEMP   # so the program folder can be deleted
    Stop-RunningApp

    Remove-Item -LiteralPath $HotkeyLinks -ErrorAction SilentlyContinue
    & $PsExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $InstallDir 'Background.ps1') -Remove
    Write-Step (T 'setup.removed.user')

    if ((Test-TaskExists $CleanupTask) -or (Test-TaskExists $UpdateTask) -or (Test-Path -LiteralPath $SecureDir)) {
        Write-Host "  $(T 'setup.adminprompt')" -ForegroundColor DarkGray
        if (Invoke-Admin 'remove-all') { Write-Step (T 'setup.removed.admin') }
        else { Write-Fail (T 'setup.removed.adminfail' $SecureDir) }
    }

    Remove-Item -LiteralPath $StartLink, $DesktopLink -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $UninstKey -Recurse -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $StateDir -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $InstallDir -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $InstallDir) { Write-Fail (T 'setup.removed.folderfail' $InstallDir) }
    else { Write-Step (T 'setup.removed.files') }

    Write-Host ''
    Write-Host "  $(T 'setup.uninstalled')" -ForegroundColor White
    Wait-AnyKey
    exit
}

# ==============================================================================
# INSTALL / UPDATE
# ==============================================================================
$isUpdate = Test-Path -LiteralPath $UninstKey

if ($Update) {
    # started by the app: keep everything as it is
    $wantDesktop  = Test-Path -LiteralPath $DesktopLink
    $wantHotkey   = [bool]($HotkeyLinks | Where-Object { Test-Path -LiteralPath $_ })
    $wantSchedule = Test-TaskExists $CleanupTask
    $wantUpdates  = Test-TaskExists $UpdateTask
    $updateMode   = Get-LoaleoSetting 'update' 'notify'
    $deleteDownload = $false
    Write-Header (T 'setup.title.update' $AppName $AppVersion)
} else {
    # Language first (German is the default)
    Clear-Host
    Write-Host ''
    Write-Host '  loaleo PC Tool' -ForegroundColor White
    Write-Host '  ------------------------------------------------------------' -ForegroundColor DarkGray
    Write-Host ''
    $lang = Read-Key 'Sprache / Language:  [D] Deutsch   [E] English' @('D', 'E', "`r")
    $langCode = if ($lang -eq 'E') { 'en' } else { 'de' }
    Import-LangTexts $langCode

    Write-Header $(if ($isUpdate) { T 'setup.title.update' $AppName $AppVersion } else { T 'setup.title.install' $AppName $AppVersion })
    Write-Host "  $(T 'setup.f.focus')" -ForegroundColor Gray
    Write-Host "  $(T 'setup.f.rules')" -ForegroundColor Gray
    Write-Host "  $(T 'setup.f.check')" -ForegroundColor Gray
    Write-Host "  $(T 'setup.f.cleanup')" -ForegroundColor Gray
    Write-Host ''
    Write-Host "  $(T 'setup.folder' $InstallDir)" -ForegroundColor DarkGray
    Write-Host ''
    if (-not (Read-YesNo $(if ($isUpdate) { T 'setup.ask.update' } else { T 'setup.ask.install' }))) { exit }

    $wantDesktop  = Read-YesNo (T 'setup.ask.desktop')
    $wantHotkey   = Read-YesNo (T 'setup.ask.hotkey')
    $wantSchedule = Read-YesNo (T 'setup.ask.reminder')
    $wantUpdates  = Read-YesNo (T 'setup.ask.silent')
    if ($wantUpdates) { $wantUpdates = Confirm-Winget }
    $m = Read-Key (T 'setup.ask.updates') @('1', '2', '3')
    $updateMode   = @{ '1' = 'auto'; '2' = 'notify'; '3' = 'off' }[$m]
    $download     = Get-DownloadToDelete
    $deleteDownload = $false
    if ($download) { $deleteDownload = Read-YesNo (T 'setup.ask.delete') }
    Write-Host ''
}

# --- Files & app -----------------------------------------------------------------
try {
    Stop-RunningApp
    New-Item -ItemType Directory -Path (Join-Path $InstallDir 'lang') -Force | Out-Null
    foreach ($f in $AppFiles) {
        Copy-Item -LiteralPath (Join-Path $SourceDir $f) -Destination (Join-Path $InstallDir $f) -Force -ErrorAction Stop
    }
    Get-ChildItem -LiteralPath $InstallDir -File -Recurse | Unblock-File -ErrorAction SilentlyContinue
    # leftovers of older versions
    Remove-Item -LiteralPath (Join-Path $InstallDir 'loaleo.ico.old'), (Join-Path $InstallDir 'loaleo-2.ico'),
        (Join-Path $InstallDir 'loaleo-3.ico') -Force -ErrorAction SilentlyContinue
    Write-Step (T 'setup.s.files')

    Build-App
    Write-Step (T 'setup.s.built')

    if (-not $Update) { Set-LoaleoSetting 'lang' $script:LangCode }
    Set-LoaleoSetting 'update' $updateMode

    New-AppShortcut $StartLink
    if ($wantDesktop) { New-AppShortcut $DesktopLink; Write-Step (T 'setup.s.links2') }
    else { Remove-Item -LiteralPath $DesktopLink -ErrorAction SilentlyContinue; Write-Step (T 'setup.s.links1') }

    # Shortcuts pinned to the taskbar keep their own copy -> point them to the app too
    $pinned = Join-Path $env:APPDATA 'Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar'
    $shell  = New-Object -ComObject WScript.Shell
    Get-ChildItem -LiteralPath $pinned -Filter '*.lnk' -ErrorAction SilentlyContinue | ForEach-Object {
        $l = $shell.CreateShortcut($_.FullName)
        $isOurs = ($l.TargetPath -like "$InstallDir*") -or ($l.Arguments -like '*loaleo-PC-Tool.ps1*')
        if ($isOurs -and $l.Arguments -notlike '*-Mode*' -and $l.Arguments -notlike '*--toggle*') { Set-AppShortcut $l }
    }
    Start-Process -FilePath "$env:WINDIR\System32\ie4uinit.exe" -ArgumentList '-show' -WindowStyle Hidden -ErrorAction SilentlyContinue

    # Entry under Windows Settings > Apps (for uninstalling)
    New-Item -Path $UninstKey -Force | Out-Null
    $sizeKB = [int]((Get-ChildItem -LiteralPath $InstallDir -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
    $props = @{
        DisplayName     = $AppName
        DisplayVersion  = $AppVersion
        Publisher       = 'loaleo'
        DisplayIcon     = "$Exe,0"
        InstallLocation = $InstallDir
        UninstallString = "`"$PsExe`" -NoProfile -ExecutionPolicy Bypass -File `"$InstallDir\Setup.ps1`" -Uninstall"
        InstallDate     = (Get-Date -Format 'yyyyMMdd')
    }
    foreach ($p in $props.GetEnumerator()) { Set-ItemProperty -Path $UninstKey -Name $p.Key -Value $p.Value }
    Set-ItemProperty -Path $UninstKey -Name EstimatedSize -Value $sizeKB -Type DWord
    Set-ItemProperty -Path $UninstKey -Name NoModify      -Value 1 -Type DWord
    Set-ItemProperty -Path $UninstKey -Name NoRepair      -Value 1 -Type DWord
    Write-Step (T 'setup.s.listed')
} catch {
    Write-Fail (T 'setup.failed' $_.Exception.Message)
    Wait-AnyKey; exit 1
}

# --- Ctrl+Alt+M, Wi-Fi rules, update check ------------------------------------------
Remove-Item -LiteralPath $HotkeyLinks -ErrorAction SilentlyContinue
if ($wantHotkey) {
    $p = Start-Process -FilePath $Exe -ArgumentList '--hotkey on' -Wait -PassThru
    if ($p.ExitCode -eq 0) { Write-Step (T 'setup.s.hotkey') } else { Write-Fail (T 'setup.s.hotkeyfail') }
} else { Write-Skip (T 'setup.s.nohotkey') }

& $PsExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $InstallDir 'Background.ps1') -Sync -Apply
Write-Step (T 'setup.s.background')

# --- Admin part: one prompt for everything -----------------------------------------------
$actions = @()
if ($wantSchedule) { $actions += 'install-cleanup' } elseif (Test-TaskExists $CleanupTask) { $actions += 'remove-cleanup' }
if ($wantUpdates)  { $actions += 'install-updates' } elseif (Test-TaskExists $UpdateTask)  { $actions += 'remove-updates' }
if ((Test-Path -LiteralPath $SecureDir) -and -not ($wantSchedule -or $wantUpdates)) { $actions += 'refresh' }
if ($actions.Count -gt 0) {
    Write-Host "  $(T 'setup.adminprompt')" -ForegroundColor DarkGray
    [void](Invoke-Admin ($actions -join ','))
}
if ($wantSchedule) {
    if (Test-TaskExists $CleanupTask) { Write-Step (T 'setup.s.reminder') } else { Write-Fail (T 'setup.s.reminderfail') }
} else { Write-Skip (T 'setup.s.noreminder') }
if ($wantUpdates) {
    if (Test-TaskExists $UpdateTask) { Write-Step (T 'setup.s.silent') } else { Write-Fail (T 'setup.s.silentfail') }
} else { Write-Skip (T 'setup.s.nosilent') }

# --- Done ---------------------------------------------------------------------------------
Write-Host ''
Write-Host "  $(T 'setup.done' $AppName)" -ForegroundColor White

if ($Update) {
    if ($CleanupFolder -and $CleanupFolder -like "$env:TEMP*") { Remove-Later $CleanupFolder '' }
    Start-Process -FilePath $Exe -WorkingDirectory $InstallDir
    Start-Sleep -Seconds 2
    exit
}

if ($deleteDownload -and $download) {
    Remove-Later $download.Folder $download.Zip
    Write-Host "  $(T 'setup.deleting')" -ForegroundColor DarkGray
}
Write-Host ''
if (Read-YesNo (T 'setup.ask.start' $AppName)) {
    Start-Process -FilePath $Exe -WorkingDirectory $InstallDir
}
