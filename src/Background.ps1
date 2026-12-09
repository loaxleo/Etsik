<#
    Etsik - background work (always started without a window)
    -Apply   apply / undo the Wi-Fi rules for the current network
    -Sync    create or remove this user's background tasks to match the settings
             (Wi-Fi rules, update check) and tidy up older versions
    -Remove  remove everything this user set up (used by uninstall)
#>
param([switch]$Apply, [switch]$Sync, [switch]$Remove)

. (Join-Path $PSScriptRoot 'Lang.ps1')

$AppDir       = $PSScriptRoot
$Exe          = Join-Path $AppDir 'etsik.exe'
$StateDir     = Join-Path $env:LOCALAPPDATA 'Etsik'
$RulesFile    = Join-Path $StateDir 'wifi-rules.txt'
$RuleStateDir = Join-Path $StateDir 'rule-state'
$ErrorLog     = Join-Path $StateDir 'error.log'
$RulesTask    = 'Etsik - Wi-Fi rules'
$CheckTask    = 'Etsik - Update check'
$OldTasks     = @('loaleo PC Tool - Campus Wi-Fi', 'loaleo PC Tool - Wi-Fi rules', 'loaleo PC Tool - Update check')   # older versions and names
$RuleKeys     = @('mute', 'volume', 'saver', 'btoff', 'bton')
$TimesToken   = '@zeiten'                                                   # "My times" instead of a Wi-Fi
$TimesFile    = Join-Path $env:LOCALAPPDATA 'loaleo\zeiten.ini'             # shared with Xifez (Zeiten.cs)
New-Item -ItemType Directory -Path $StateDir -Force | Out-Null

function Write-ErrorLog([string]$Where, $Err) {
    try { "$(Get-Date -Format s)  [$Where]  $Err" | Add-Content -LiteralPath $ErrorLog } catch { }
}

function Show-Notice([string]$Title, [string]$Text) {
    # Small notice at the bottom right, in the app's own look
    if (Test-Path -LiteralPath $Exe) { Start-Process -FilePath $Exe -ArgumentList @('--notice', "`"$Title`"", "`"$Text`"") }
}

# ------------------------------------------------------------------------------
# Wi-Fi rules file: "action<TAB>network<TAB>network..."
# ------------------------------------------------------------------------------
function Get-Rules {
    $rules = @{}
    foreach ($k in $RuleKeys) { $rules[$k] = @() }
    foreach ($line in (Get-Content -LiteralPath $RulesFile -Encoding UTF8 -ErrorAction SilentlyContinue)) {
        $parts = $line -split "`t"
        if ($parts.Count -ge 2 -and $rules.ContainsKey($parts[0])) {
            $rules[$parts[0]] = @($parts[1..($parts.Count - 1)] | Where-Object { $_ })
        }
    }
    return $rules
}

# Is it one of "my times" right now? Calendar day first, otherwise the week (48 half hours per day)
function Test-InTimes {
    $d = @{}
    foreach ($l in (Get-Content -LiteralPath $TimesFile -Encoding UTF8 -ErrorAction SilentlyContinue)) {
        $i = $l.IndexOf('=')
        if ($i -gt 0 -and -not $l.StartsWith('#')) { $d[$l.Substring(0, $i).Trim()] = $l.Substring($i + 1).Trim() }
    }
    $now = Get-Date
    $s = $null
    if ($d['kalender']) { $s = $d['tag-' + $now.ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)] }
    if (-not $s) { $s = $d['woche' + (([int]$now.DayOfWeek + 6) % 7)] }
    if (-not $s -or $s.Length -ne 48) { return $false }
    return $s[[int][math]::Floor(($now.Hour * 60 + $now.Minute) / 30)] -eq '1'
}

function Test-TimesUsed {
    $r = Get-Rules
    foreach ($k in $RuleKeys) { if (@($r[$k]) -contains $TimesToken) { return $true } }
    return $false
}

function Test-RulesActive {
    $r = Get-Rules
    foreach ($k in $RuleKeys) { if ($r[$k].Count -gt 0) { return $true } }
    return $false
}

# ------------------------------------------------------------------------------
# Sound & Bluetooth
# ------------------------------------------------------------------------------
$audioCode = @'
using System.Runtime.InteropServices;
[Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolume {
  int f(); int g(); int h(); int i();
  int SetMasterVolumeLevelScalar(float fLevel, System.Guid pguidEventContext);
  int j();
  int GetMasterVolumeLevelScalar(out float pfLevel);
  int k(); int l(); int m(); int n();
  int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, System.Guid pguidEventContext);
  int GetMute(out bool pbMute);
}
[Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice {
  int Activate(ref System.Guid id, int clsCtx, int activationParams, out IAudioEndpointVolume aev);
}
[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator {
  int f();
  int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
}
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorComObject { }
public class LoaleoAudio {
  static IAudioEndpointVolume Vol() {
    var enumerator = new MMDeviceEnumeratorComObject() as IMMDeviceEnumerator;
    IMMDevice dev = null;
    Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(0, 1, out dev));
    IAudioEndpointVolume epv = null;
    var epvid = typeof(IAudioEndpointVolume).GUID;
    Marshal.ThrowExceptionForHR(dev.Activate(ref epvid, 23, 0, out epv));
    return epv;
  }
  public static float Volume {
    get { float v; Marshal.ThrowExceptionForHR(Vol().GetMasterVolumeLevelScalar(out v)); return v; }
    set { Marshal.ThrowExceptionForHR(Vol().SetMasterVolumeLevelScalar(value, System.Guid.Empty)); }
  }
  public static bool Mute {
    get { bool mute; Marshal.ThrowExceptionForHR(Vol().GetMute(out mute)); return mute; }
    set { Marshal.ThrowExceptionForHR(Vol().SetMute(value, System.Guid.Empty)); }
  }
}
'@

function Initialize-Audio {
    if ('LoaleoAudio' -as [type]) { return }
    $dll = Join-Path $StateDir 'LoaleoAudio-v1.dll'   # compiled once, then reused
    try {
        if (-not (Test-Path -LiteralPath $dll)) { Add-Type -TypeDefinition $audioCode -OutputAssembly $dll -OutputType Library }
        if (-not ('LoaleoAudio' -as [type])) { Add-Type -Path $dll }
    } catch {
        if (-not ('LoaleoAudio' -as [type])) { Add-Type -TypeDefinition $audioCode }
    }
}

function Get-MuteState { try { return [LoaleoAudio]::Mute } catch { return $null } }

$script:AsTaskGeneric = $null
$script:BtRadio = $null

function Wait-WinRt($Operation, [Type]$ResultType) {
    if (-not $script:AsTaskGeneric) {
        Add-Type -AssemblyName System.Runtime.WindowsRuntime
        $script:AsTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
            $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and
            $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
    }
    $task = $script:AsTaskGeneric.MakeGenericMethod($ResultType).Invoke($null, @($Operation))
    [void]$task.Wait(10000)
    return $task.Result
}

function Get-BluetoothRadio {
    if ($script:BtRadio) { return $script:BtRadio }
    $null = [Windows.Devices.Radios.Radio, Windows.System.Devices, ContentType = WindowsRuntime]
    $null = [Windows.Devices.Radios.RadioAccessStatus, Windows.System.Devices, ContentType = WindowsRuntime]
    $null = [Windows.Devices.Radios.RadioState, Windows.System.Devices, ContentType = WindowsRuntime]
    [void](Wait-WinRt ([Windows.Devices.Radios.Radio]::RequestAccessAsync()) ([Windows.Devices.Radios.RadioAccessStatus]))
    $radios = Wait-WinRt ([Windows.Devices.Radios.Radio]::GetRadiosAsync()) ([System.Collections.Generic.IReadOnlyList[Windows.Devices.Radios.Radio]])
    $script:BtRadio = $radios | Where-Object { $_.Kind -eq 'Bluetooth' } | Select-Object -First 1
    return $script:BtRadio
}

function Get-BluetoothOn {
    try { $r = Get-BluetoothRadio; if ($r) { return ($r.State.ToString() -eq 'On') } }
    catch { Write-ErrorLog 'bluetooth' $_ }
    return $null
}

function Set-BluetoothOn([bool]$On) {
    $r = Get-BluetoothRadio
    if (-not $r) { return }
    $target = if ($On) { [Windows.Devices.Radios.RadioState]::On } else { [Windows.Devices.Radios.RadioState]::Off }
    [void](Wait-WinRt ($r.SetStateAsync($target)) ([Windows.Devices.Radios.RadioAccessStatus]))
}

# Energy saver: Windows turns it on below a battery level. 100 % = always on battery power.
function Get-SaverThreshold {
    $out = (& powercfg.exe /q SCHEME_CURRENT SUB_ENERGYSAVER ESBATTTHRESHOLD 2>$null) -join "`n"
    $hex = @([regex]::Matches($out, '0x([0-9a-fA-F]{8})') | ForEach-Object { $_.Groups[1].Value })
    if ($hex.Count -lt 2) { return $null }
    return [Convert]::ToInt32($hex[-1], 16)   # last value = on battery (DC)
}

function Set-SaverThreshold([int]$Value) {
    & powercfg.exe /setdcvalueindex SCHEME_CURRENT SUB_ENERGYSAVER ESBATTTHRESHOLD $Value | Out-Null
    & powercfg.exe /setactive SCHEME_CURRENT | Out-Null
}

# ------------------------------------------------------------------------------
# -Apply: run / undo the rules for the networks connected right now
# ------------------------------------------------------------------------------
function Invoke-Rules {
    $rules = Get-Rules
    # Connected networks - also without a number Windows may add ("eduroam 2" -> "eduroam")
    $names = @(Get-NetConnectionProfile -ErrorAction SilentlyContinue | ForEach-Object {
        [string]$_.Name
        ([string]$_.Name -replace '\s+\d+$', '')
    } | Select-Object -Unique)
    New-Item -ItemType Directory -Path $RuleStateDir -Force | Out-Null
    $inv = [Globalization.CultureInfo]::InvariantCulture
    $applied = @(); $undone = @()
    if (Test-InTimes) { $names += $TimesToken }
    Initialize-Audio

    foreach ($key in $RuleKeys) {
        $want   = [bool](@($rules[$key]) | Where-Object { $names -contains $_ })
        $file   = Join-Path $RuleStateDir "$key.txt"
        $active = Test-Path -LiteralPath $file
        try {
            if ($want -and -not $active) {
                $prev = $null
                switch ($key) {
                    'mute'   { $prev = Get-MuteState; if ($null -ne $prev) { [LoaleoAudio]::Mute = $true } }
                    'volume' { $prev = ([double][LoaleoAudio]::Volume).ToString($inv); [LoaleoAudio]::Volume = 0.25 }
                    'saver'  { $prev = Get-SaverThreshold; if ($null -ne $prev) { Set-SaverThreshold 100 } }
                    'btoff'  { $prev = Get-BluetoothOn; if ($null -ne $prev) { Set-BluetoothOn $false } }
                    'bton'   { $prev = Get-BluetoothOn; if ($null -ne $prev) { Set-BluetoothOn $true } }
                }
                if ($null -ne $prev) {
                    [string]$prev | Set-Content -LiteralPath $file
                    $applied += T "rule.$key.short"
                }
            } elseif (-not $want -and $active) {
                # Undo - but only if nobody changed it in the meantime
                $prev = [string](Get-Content -LiteralPath $file -ErrorAction SilentlyContinue | Select-Object -First 1)
                switch ($key) {
                    'mute'   { if ($prev -eq 'False' -and (Get-MuteState) -eq $true) { [LoaleoAudio]::Mute = $false } }
                    'volume' {
                        $v = 0.0
                        if ([double]::TryParse($prev, [Globalization.NumberStyles]::Float, $inv, [ref]$v) -and
                            [math]::Abs([LoaleoAudio]::Volume - 0.25) -lt 0.02) { [LoaleoAudio]::Volume = [float]$v }
                    }
                    'saver'  {
                        $v = 0
                        if ([int]::TryParse($prev, [ref]$v) -and $v -ne 100 -and (Get-SaverThreshold) -eq 100) { Set-SaverThreshold $v }
                    }
                    'btoff'  { if ($prev -eq 'True'  -and (Get-BluetoothOn) -eq $false) { Set-BluetoothOn $true } }
                    'bton'   { if ($prev -eq 'False' -and (Get-BluetoothOn) -eq $true)  { Set-BluetoothOn $false } }
                }
                Remove-Item -LiteralPath $file -Force
                $undone += T "rule.$key.short"
            }
        } catch { Write-ErrorLog "rule-$key" $_ }
    }

    $parts = @()
    if ($applied) { $parts += (T 'bg.applied' ($applied -join ', ')) }
    if ($undone)  { $parts += (T 'bg.undone'  ($undone -join ', ')) }
    if ($parts)   { Show-Notice (T 'bg.title') ($parts -join ' · ') }
}

# ------------------------------------------------------------------------------
# -Sync: background tasks of this user
# ------------------------------------------------------------------------------
function New-HiddenAction([string]$Arguments) {
    return New-ScheduledTaskAction -Execute $Exe -Argument $Arguments -WorkingDirectory $AppDir
}

function Invoke-Sync {
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited

    # Tidy up older versions (3.x)
    foreach ($t in $OldTasks) { Unregister-ScheduledTask -TaskName $t -Confirm:$false -ErrorAction SilentlyContinue }
    Remove-Item -LiteralPath (Join-Path $AppDir 'loaleo-launch.exe'), (Join-Path $AppDir 'Launcher.cs'),
        (Join-Path $AppDir 'loaleo-PC-Tool.ps1'), (Join-Path $StateDir 'Audio-v1.dll'), (Join-Path $StateDir 'Audio-v2.dll'),
        (Join-Path $StateDir 'campus-muted'), (Join-Path $StateDir 'theme.txt'), (Join-Path $StateDir 'window.txt'),
        (Join-Path $StateDir 'wifi-rules-state.json') -Force -ErrorAction SilentlyContinue
    $oldJson = Join-Path $StateDir 'wifi-rules.json'
    if ((Test-Path -LiteralPath $oldJson) -and -not (Test-Path -LiteralPath $RulesFile)) {
        try {
            $o = Get-Content -LiteralPath $oldJson -Raw | ConvertFrom-Json
            $lines = foreach ($k in $RuleKeys) { (@($k) + @($o.$k | Where-Object { $_ })) -join "`t" }
            [IO.File]::WriteAllLines($RulesFile, [string[]]$lines, (New-Object Text.UTF8Encoding($false)))
        } catch { Write-ErrorLog 'migrate-rules' $_ }
    }
    Remove-Item -LiteralPath $oldJson -Force -ErrorAction SilentlyContinue

    # Wi-Fi rules: on every network connect / disconnect and at sign-in
    Unregister-ScheduledTask -TaskName $RulesTask -Confirm:$false -ErrorAction SilentlyContinue
    if (Test-RulesActive) {
        $cls = Get-CimClass -Namespace 'Root/Microsoft/Windows/TaskScheduler' -ClassName 'MSFT_TaskEventTrigger'
        $tNet = New-CimInstance -CimClass $cls -ClientOnly
        $tNet.Enabled      = $true
        $tNet.Delay        = 'PT5S'
        $tNet.Subscription = '<QueryList><Query Id="0" Path="Microsoft-Windows-NetworkProfile/Operational"><Select Path="Microsoft-Windows-NetworkProfile/Operational">*[System[(EventID=10000 or EventID=10001)]]</Select></Query></QueryList>'
        $tLogon = New-ScheduledTaskTrigger -AtLogOn -User $user
        $tLogon.Delay = 'PT30S'
        $triggers = @($tNet, $tLogon)
        $action = '--run Background.ps1 -Apply'
        if (Test-TimesUsed) {
            # "My times": every half hour (times come in half hours), fetching the calendar when due
            $tTimes = New-ScheduledTaskTrigger -Daily -At '00:00'
            $tTimes.Repetition = (New-ScheduledTaskTrigger -Once -At '00:00' -RepetitionInterval (New-TimeSpan -Minutes 30) -RepetitionDuration (New-TimeSpan -Days 1)).Repetition
            $triggers += $tTimes
            $action = '--zeiten'
        }
        $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances Queue -ExecutionTimeLimit (New-TimeSpan -Minutes 2)
        Register-ScheduledTask -TaskName $RulesTask -Action (New-HiddenAction $action) `
            -Trigger $triggers -Principal $principal -Settings $settings -Force | Out-Null
    }

    # Update check: once a day (also catches up after the PC was off)
    Unregister-ScheduledTask -TaskName $CheckTask -Confirm:$false -ErrorAction SilentlyContinue
    if ((Get-LoaleoSetting 'update' 'notify') -ne 'off') {
        $tDaily = New-ScheduledTaskTrigger -Daily -At '12:00'
        $tLogon = New-ScheduledTaskTrigger -AtLogOn -User $user
        $tLogon.Delay = 'PT5M'
        $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RunOnlyIfNetworkAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 30)
        Register-ScheduledTask -TaskName $CheckTask -Action (New-HiddenAction '--check-update') `
            -Trigger @($tDaily, $tLogon) -Principal $principal -Settings $settings -Force | Out-Null
    }
}

function Invoke-Remove {
    foreach ($t in @($RulesTask, $CheckTask) + $OldTasks) {
        Unregister-ScheduledTask -TaskName $t -Confirm:$false -ErrorAction SilentlyContinue
    }
}

try {
    if ($Remove) { Invoke-Remove }
    if ($Sync)   { Invoke-Sync }
    if ($Apply)  { Invoke-Rules }
} catch { Write-ErrorLog 'background' $_ }
