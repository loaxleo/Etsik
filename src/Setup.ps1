<#
    Etsik (formerly loaleo PC Tool) - install, update & uninstall. Runs without a window and asks nothing:
    Install:   double-click "Install.cmd" - the app opens at the end, that is the confirmation
    Update:    started by the app (-Update), keeps your settings
    Uninstall: Windows Settings > Apps > Etsik > Uninstall
    An installed loaleo PC Tool is moved over: settings, Wi-Fi rules, battery history, tasks.
    Anything that needs admin rights (reminder, silent app updates) is turned on in the app.
#>
param(
    [switch]$Uninstall,
    [switch]$Update,
    [string]$CleanupFolder = ''   # -Update: downloaded release folder to delete afterwards
)

$SourceDir = $PSScriptRoot

# --- the old name: loaleo PC Tool -> Etsik. Data first, so the texts find the settings.
$Legacy = @{
    Install = Join-Path $env:LOCALAPPDATA 'Programs\loaleo PC Tool'
    State   = Join-Path $env:LOCALAPPDATA 'loaleo PC Tool'
    Secure  = Join-Path $env:ProgramData 'loaleo PC Tool'
    Key     = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\loaleoPCTool'
    Links   = @((Join-Path ([Environment]::GetFolderPath('Programs')) 'loaleo PC Tool.lnk'),
                (Join-Path ([Environment]::GetFolderPath('Desktop'))  'loaleo PC Tool.lnk'),
                (Join-Path ([Environment]::GetFolderPath('Programs')) 'loaleo Fokusmodus (Strg+Alt+M).lnk'),
                (Join-Path ([Environment]::GetFolderPath('Programs')) 'loaleo Focus mode (Ctrl+Alt+M).lnk'))
    Tasks   = @('loaleo PC Tool - Cleanup', 'loaleo PC Tool - App updates')
}
$NewState = Join-Path $env:LOCALAPPDATA 'Etsik'
if ((Test-Path -LiteralPath $Legacy.State) -and -not (Test-Path -LiteralPath $NewState) -and -not $Uninstall) {
    Stop-Process -Name 'loaleo-pc-tool' -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500
    try { Move-Item -LiteralPath $Legacy.State -Destination $NewState -ErrorAction Stop }
    catch { Copy-Item -LiteralPath $Legacy.State -Destination $NewState -Recurse -Force -ErrorAction SilentlyContinue }
}

. (Join-Path $SourceDir 'Lang.ps1')

$AppName     = 'Etsik'
$AppVersion  = [regex]::Match((Get-Content -LiteralPath (Join-Path $SourceDir 'App.cs') -Raw -ErrorAction SilentlyContinue), 'const string Version = "([0-9.]+)"').Groups[1].Value
$InstallDir  = Join-Path $env:LOCALAPPDATA "Programs\$AppName"
$StateDir    = Join-Path $env:LOCALAPPDATA $AppName
$SecureDir   = Join-Path $env:ProgramData $AppName
$UninstKey   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Etsik'
$StartLink   = Join-Path ([Environment]::GetFolderPath('Programs')) "$AppName.lnk"
$DesktopLink = Join-Path ([Environment]::GetFolderPath('Desktop'))  "$AppName.lnk"
$HotkeyLinks = @('Etsik Fokusmodus (Strg+Alt+M).lnk', 'Etsik Focus mode (Ctrl+Alt+M).lnk') |
               ForEach-Object { Join-Path ([Environment]::GetFolderPath('Programs')) $_ }
$Exe         = Join-Path $InstallDir 'etsik.exe'
$CleanupTask = 'Etsik - Cleanup'
$UpdateTask  = 'Etsik - App updates'
$PsExe       = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
$AppFiles    = 'App.cs', 'Zeiten.cs', 'Background.ps1', 'Check.ps1', 'Clean-CDrive.ps1', 'Update-Apps.ps1', 'Admin.ps1',
               'Setup.ps1', 'Lang.ps1', 'etsik.ico', 'lang\de.txt', 'lang\en.txt'

try { $Host.UI.RawUI.WindowTitle = "$AppName - Setup" } catch { }

# first install: the language of Windows (German or English); later the one chosen in the app
if (-not (Get-LoaleoSetting 'lang' '')) {
    Import-LangTexts $(if ((Get-UICulture).TwoLetterISOLanguageName -eq 'de') { 'de' } else { 'en' })
}

function Show-Box([string]$Text, [string]$Buttons = 'OK', [string]$Icon = 'Information') {
    if ($env:LOALEO_CI) { Write-Host "[box] $Text"; return 'No' }   # automatic test on GitHub: nobody to click
    # the setup has no window - messages come as a normal Windows box in front of everything
    Add-Type -AssemblyName System.Windows.Forms
    $owner = New-Object System.Windows.Forms.Form -Property @{ TopMost = $true }
    try { return [System.Windows.Forms.MessageBox]::Show($owner, $Text, $AppName, $Buttons, $Icon) }
    finally { $owner.Dispose() }
}

function Write-Step([string]$Text) { Write-Host "  +  $Text" -ForegroundColor Gray }
function Write-Skip([string]$Text) { Write-Host "  -  $Text" -ForegroundColor DarkGray }
function Write-Fail([string]$Text) { Write-Host "  x  $Text" -ForegroundColor Red }

function Test-TaskExists([string]$Name) { return [bool](Get-ScheduledTask -TaskName $Name -ErrorAction SilentlyContinue) }

function Stop-RunningApp {
    Stop-Process -Name 'etsik', 'loaleo-pc-tool' -Force -ErrorAction SilentlyContinue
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
    $cp.CompilerOptions    = "/target:winexe /platform:anycpu /optimize+ /win32icon:`"$InstallDir\etsik.ico`""
    foreach ($r in 'System.dll', 'System.Core.dll', 'System.Xml.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll',
                   'Microsoft.CSharp.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll') {
        [void]$cp.ReferencedAssemblies.Add($r)
    }
    Remove-Item -LiteralPath $Exe -Force -ErrorAction SilentlyContinue
    $provider = New-Object Microsoft.CSharp.CSharpCodeProvider
    # Zeiten.cs is the same file as in Xifez: times shared by both apps
    $sources = [string[]]@('App.cs', 'Zeiten.cs' | ForEach-Object { Get-Content -LiteralPath (Join-Path $InstallDir $_) -Raw -Encoding UTF8 })
    $result = $provider.CompileAssemblyFromSource($cp, $sources)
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
    # Deletes once this setup (and the Install.cmd window around it) has closed -
    # until then the folder is in use and only its content could be removed.
    $ids = @($PID)
    try {
        # the Install.cmd window (cmd.exe) also holds the folder - wait for it too
        $parentId = [int](Get-CimInstance Win32_Process -Filter "ProcessId=$PID" -ErrorAction Stop).ParentProcessId
        $parentProc = Get-Process -Id $parentId -ErrorAction Stop
        if ($parentProc.ProcessName -ieq 'cmd') { $ids += $parentId }
    } catch { }
    $q = { param($s) "'" + ($s -replace "'", "''") + "'" }
    $script = @"
foreach (`$i in @($($ids -join ','))) { try { Wait-Process -Id `$i -Timeout 3600 -ErrorAction Stop } catch { } }
`$folder = $(& $q $Folder); `$zip = $(& $q $File)
# only what came with the download; a folder only when it is empty afterwards
`$own = 'Install.cmd', 'README.md', 'LICENSE', '.gitattributes', '.gitignore', 'src', 'docs', '.github'
for (`$n = 0; `$n -lt 10; `$n++) {
    Start-Sleep -Seconds 1
    if (`$zip) { Remove-Item -LiteralPath `$zip -Force -ErrorAction SilentlyContinue }
    if ((`$folder -like (Join-Path `$env:TEMP 'etsik-update-*')) -or (`$folder -like (Join-Path `$env:TEMP 'loaleo-update-*'))) { Remove-Item -LiteralPath `$folder -Recurse -Force -ErrorAction SilentlyContinue }   # our own update download
    elseif (`$folder -and (Test-Path -LiteralPath `$folder)) {
        `$inner = @(Get-ChildItem -LiteralPath `$folder -Directory -Force -ErrorAction SilentlyContinue | Where-Object { Test-Path -LiteralPath (Join-Path `$_.FullName 'Install.cmd') })
        foreach (`$d in @(`$inner | ForEach-Object { `$_.FullName }) + `$folder) {
            foreach (`$o in `$own) { Remove-Item -LiteralPath (Join-Path `$d `$o) -Recurse -Force -ErrorAction SilentlyContinue }
            if (-not (Get-ChildItem -LiteralPath `$d -Force -ErrorAction SilentlyContinue)) { Remove-Item -LiteralPath `$d -Force -ErrorAction SilentlyContinue }
        }
    }
    if (-not ((`$zip -and (Test-Path -LiteralPath `$zip)) -or (`$folder -and (Test-Path -LiteralPath `$folder)))) { break }
}
"@
    $enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($script))
    Start-Process -FilePath $PsExe -ArgumentList "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand $enc" `
        -WorkingDirectory $env:TEMP -WindowStyle Hidden
}

function Test-LoaleoZip([string]$Path) {
    # a ZIP of this app: contains Install.cmd and src/Setup.ps1
    try {
        Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction Stop
        $z = [IO.Compression.ZipFile]::OpenRead($Path)
        try {
            $names = @($z.Entries | ForEach-Object { $_.FullName -replace '\\', '/' })
            return [bool](($names -match '(^|/)Install\.cmd$') -and ($names -match '(^|/)src/Setup\.ps1$'))
        } finally { $z.Dispose() }
    } catch { return $false }
}

function Get-DownloadToDelete {
    # The extracted folder (with Install.cmd) and the ZIP it came from.
    $root = Split-Path $SourceDir -Parent
    if (-not (Test-Path -LiteralPath (Join-Path $root 'Install.cmd'))) { return $null }
    if (Test-Path -LiteralPath (Join-Path $root '.git')) { return $null }   # a clone of the source: never delete
    # Never touch the install folder, a drive root or a user folder
    $blocked = @($InstallDir, $env:USERPROFILE, [Environment]::GetFolderPath('Desktop'),
                 [Environment]::GetFolderPath('MyDocuments'), (Join-Path $env:USERPROFILE 'Downloads')) |
               Where-Object { $_ } | ForEach-Object { $_.TrimEnd('\') }
    $isBlocked = { param($d) ($d.Length -le 3) -or ($blocked -contains $d.TrimEnd('\')) }
    if (& $isBlocked $root) { return $null }
    # "Extract all" puts GitHub's folder into another folder ("x\loaleo_pc_tool-4.0.1\...").
    # Go up as long as the folder above holds nothing else.
    for ($n = 0; $n -lt 2; $n++) {
        $parent = Split-Path $root -Parent
        if (-not $parent -or (& $isBlocked $parent)) { break }
        $items = @(Get-ChildItem -LiteralPath $parent -Force -ErrorAction SilentlyContinue)
        if ($items.Count -eq 1 -and $items[0].FullName.TrimEnd('\') -ieq $root.TrimEnd('\')) { $root = $parent } else { break }
    }
    # The ZIP: same name, or a renamed download ("... (1).zip") of this app - next to the folder or in Downloads
    $leaf = Split-Path $root -Leaf
    $plain = { param($s) ($s -replace '\s*\(\d+\)$', '').Trim() }
    $dirs = @((Split-Path $root -Parent), (Join-Path $env:USERPROFILE 'Downloads')) | Select-Object -Unique
    $zip = ''
    foreach ($d in $dirs) {
        $exact = Join-Path $d "$leaf.zip"
        if ((Test-Path -LiteralPath $exact) -and (Test-LoaleoZip $exact)) { $zip = $exact; break }
    }
    if (-not $zip) {
        $all = @(foreach ($d in $dirs) { Get-ChildItem -LiteralPath $d -Filter '*.zip' -File -ErrorAction SilentlyContinue }) |
               Where-Object { Test-LoaleoZip $_.FullName } | Sort-Object LastWriteTime -Descending
        $match = @($all | Where-Object { (& $plain $_.BaseName) -ieq (& $plain $leaf) })
        if ($match.Count -gt 0) { $zip = $match[0].FullName }
        elseif ($all.Count -gt 0) { $zip = $all[0].FullName }
    }
    return @{ Folder = $root; Zip = $zip }
}

# ==============================================================================
# UNINSTALL
# ==============================================================================
if ($Uninstall) {
    # Windows already asked "uninstall?" - no second question
    Set-Location $env:TEMP   # so the program folder can be deleted
    Stop-RunningApp

    Remove-Item -LiteralPath $HotkeyLinks -ErrorAction SilentlyContinue
    & $PsExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $InstallDir 'Background.ps1') -Remove
    Write-Step (T 'setup.removed.user')

    if ((Test-TaskExists $CleanupTask) -or (Test-TaskExists $UpdateTask) -or (Test-Path -LiteralPath $SecureDir)) {
        if (-not (Invoke-Admin 'remove-all')) { [void](Show-Box (T 'setup.removed.adminfail' $SecureDir) 'OK' 'Warning') }
    }

    Remove-Item -LiteralPath $StartLink, $DesktopLink -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $UninstKey -Recurse -ErrorAction SilentlyContinue
    # collected data (battery history, settings) stays unless the user wants it gone
    $keep = @('battery-history.txt', 'settings.ini')
    $hasData = Test-Path -LiteralPath (Join-Path $StateDir 'battery-history.txt')
    if ($hasData -and (Show-Box (T 'setup.uninstall.keep') 'YesNo' 'Question') -eq 'Yes') {
        Get-ChildItem -LiteralPath $StateDir -Force -ErrorAction SilentlyContinue |
            Where-Object { $keep -notcontains $_.Name } |
            Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    } else {
        Remove-Item -LiteralPath $StateDir -Recurse -Force -ErrorAction SilentlyContinue
        # times shared with Xifez: only gone if Xifez is not installed
        if (-not (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Programs\Xifez\Xifez.exe'))) {
            Remove-Item -LiteralPath (Join-Path $env:LOCALAPPDATA 'loaleo\zeiten.ini') -Force -ErrorAction SilentlyContinue
        }
    }
    Remove-Item -LiteralPath $InstallDir -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $InstallDir) { [void](Show-Box (T 'setup.removed.folderfail' $InstallDir) 'OK' 'Warning') }
    exit
}

# ==============================================================================
# INSTALL / UPDATE
# ==============================================================================
$fromLegacy = Test-Path -LiteralPath $Legacy.Key   # loaleo PC Tool is installed
$isUpdate   = (Test-Path -LiteralPath $UninstKey) -or $fromLegacy

# no questions: a new install gets the defaults, a reinstall or update keeps what is there
$wantDesktop  = (-not $isUpdate) -or (Test-Path -LiteralPath $DesktopLink) -or (Test-Path -LiteralPath $Legacy.Links[1])
$wantHotkey   = (-not $isUpdate) -or [bool](($HotkeyLinks + $Legacy.Links[2..3]) | Where-Object { Test-Path -LiteralPath $_ })
$wantSchedule = (Test-TaskExists $CleanupTask) -or (Test-TaskExists $Legacy.Tasks[0])   # turned on in the app (needs admin)
$wantUpdates  = (Test-TaskExists $UpdateTask) -or (Test-TaskExists $Legacy.Tasks[1])
$legacyAdmin  = (Test-TaskExists $Legacy.Tasks[0]) -or (Test-TaskExists $Legacy.Tasks[1]) -or (Test-Path -LiteralPath $Legacy.Secure)
$updateMode   = Get-LoaleoSetting 'update' 'notify'
$download     = if ($Update) { $null } else { Get-DownloadToDelete }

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

    if (-not (Get-LoaleoSetting 'lang' '')) { Set-LoaleoSetting 'lang' $script:LangCode }
    Set-LoaleoSetting 'update' $updateMode

    New-AppShortcut $StartLink
    if ($wantDesktop) { New-AppShortcut $DesktopLink; Write-Step (T 'setup.s.links2') }
    else { Remove-Item -LiteralPath $DesktopLink -ErrorAction SilentlyContinue; Write-Step (T 'setup.s.links1') }

    # Shortcuts pinned to the taskbar keep their own copy -> point them to the app too
    $pinned = Join-Path $env:APPDATA 'Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar'
    $shell  = New-Object -ComObject WScript.Shell
    Get-ChildItem -LiteralPath $pinned -Filter '*.lnk' -ErrorAction SilentlyContinue | ForEach-Object {
        $l = $shell.CreateShortcut($_.FullName)
        $isOurs = ($l.TargetPath -like "$InstallDir*") -or ($l.TargetPath -like "$($Legacy.Install)*") -or ($l.Arguments -like '*loaleo-PC-Tool.ps1*')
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
        UninstallString = "`"$PsExe`" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$InstallDir\Setup.ps1`" -Uninstall"
        InstallDate     = (Get-Date -Format 'yyyyMMdd')
    }
    foreach ($p in $props.GetEnumerator()) { Set-ItemProperty -Path $UninstKey -Name $p.Key -Value $p.Value }
    Set-ItemProperty -Path $UninstKey -Name EstimatedSize -Value $sizeKB -Type DWord
    Set-ItemProperty -Path $UninstKey -Name NoModify      -Value 1 -Type DWord
    Set-ItemProperty -Path $UninstKey -Name NoRepair      -Value 1 -Type DWord
    Write-Step (T 'setup.s.listed')

    # the old name: entry, shortcuts and program folder go (data has already moved)
    if ($fromLegacy -or (Test-Path -LiteralPath $Legacy.Install)) {
        Remove-Item -LiteralPath $Legacy.Key -Recurse -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $Legacy.Links -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $Legacy.Install -Recurse -Force -ErrorAction SilentlyContinue
    }
} catch {
    [void](Show-Box (T 'setup.failed' $_.Exception.Message) 'OK' 'Error')
    exit 1
}

# --- Ctrl+Alt+M, Wi-Fi rules, update check ------------------------------------------
Remove-Item -LiteralPath $HotkeyLinks -ErrorAction SilentlyContinue
if ($wantHotkey) {
    $p = Start-Process -FilePath $Exe -ArgumentList '--hotkey on' -Wait -PassThru
    if ($p.ExitCode -eq 0) { Write-Step (T 'setup.s.hotkey') } else { Write-Fail (T 'setup.s.hotkeyfail') }
} else { Write-Skip (T 'setup.s.nohotkey') }

& $PsExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $InstallDir 'Background.ps1') -Sync -Apply
Write-Step (T 'setup.s.background')

# --- Admin part: one prompt for everything, and only when something there really changes ---------
# The elevated tasks only run "etsik.exe --run <script>" from the admin-only folder. If those scripts and
# their texts are the same, nothing needs admin rights - so an update asks nothing (like Xifez).
function Test-SecureCurrent {
    if (-not (Test-Path -LiteralPath (Join-Path $SecureDir 'etsik.exe'))) { return $false }
    foreach ($f in 'Clean-CDrive.ps1', 'Update-Apps.ps1', 'Lang.ps1') {
        $a = Join-Path $SecureDir $f
        if (-not (Test-Path -LiteralPath $a)) { return $false }
        if ((Get-FileHash -LiteralPath $a).Hash -ne (Get-FileHash -LiteralPath (Join-Path $InstallDir $f)).Hash) { return $false }
    }
    foreach ($f in 'lang\de.txt', 'lang\en.txt') {
        # only the texts of cleanup and app updates count
        $old = @(Get-Content -LiteralPath (Join-Path $SecureDir $f) -Encoding UTF8 -ErrorAction SilentlyContinue | Where-Object { $_ -match '^(cl|key|upd)\.' })
        $new = @(Get-Content -LiteralPath (Join-Path $InstallDir $f) -Encoding UTF8 -ErrorAction SilentlyContinue | Where-Object { $_ -match '^(cl|key|upd)\.' })
        if ($new.Count -eq 0 -or ($old -join "`n") -ne ($new -join "`n")) { return $false }
    }
    return $true
}
$current = Test-SecureCurrent
$updatesOk = $false
try { $updatesOk = (Get-ScheduledTask -TaskName $UpdateTask -ErrorAction Stop).Actions[0].Arguments -eq '--run Update-Apps.ps1' } catch { }
$actions = @()
if ($legacyAdmin) { $actions += 'remove-legacy' }   # first: old tasks out, date of the last cleanup over
if ($wantSchedule) { if (-not ($current -and (Test-TaskExists $CleanupTask))) { $actions += 'install-cleanup' } }
elseif (Test-TaskExists $CleanupTask) { $actions += 'remove-cleanup' }
if ($wantUpdates) { if (-not ($current -and $updatesOk)) { $actions += 'install-updates' } }
elseif (Test-TaskExists $UpdateTask) { $actions += 'remove-updates' }
# nothing turned on: an old admin-only folder is never run, so it is left alone (no prompt)
if ($actions.Count -gt 0) { [void](Invoke-Admin ($actions -join ',')) }

# --- Done: the app opens - that is the confirmation ---------------------------------------
if ($Update -and $CleanupFolder -and $CleanupFolder -like "$env:TEMP*") { Remove-Later $CleanupFolder '' }
if ($download) { Remove-Later $download.Folder $download.Zip }   # the downloaded ZIP and folder, nothing else
if (-not $env:LOALEO_NO_START) { Start-Process -FilePath $Exe -WorkingDirectory $InstallDir }
