<#
    Etsik - admin actions (always started with an admin prompt)
    -Actions  comma-separated list, run in this order:
        install-cleanup  monthly cleanup reminder
        remove-cleanup
        install-updates  silent app updates (on-demand task with highest privileges)
        remove-updates
        refresh          update the files in the admin-only folder (after an app update)
        remove-legacy    tasks and folder of the old name loaleo PC Tool (run first)
        remove-all       everything above + the admin-only folder (used by uninstall)
    Exit code 0 = all actions succeeded.
#>
param([string]$Actions = '')

$AppDir      = $PSScriptRoot
$SecureDir   = Join-Path $env:ProgramData 'Etsik'
$SecureExe   = Join-Path $SecureDir 'etsik.exe'
$CleanupTask = 'Etsik - Cleanup'
$UpdateTask  = 'Etsik - App updates'
$PsExe       = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
# Everything the elevated tasks run - copied into the admin-only folder
$SecureFiles = 'etsik.exe', 'Clean-CDrive.ps1', 'Update-Apps.ps1', 'Lang.ps1', 'lang\de.txt', 'lang\en.txt'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { exit 2 }

# The signed-in user (not a different admin account) owns the tasks
$User = (Get-CimInstance Win32_ComputerSystem).UserName
if (-not $User) { $User = [Security.Principal.WindowsIdentity]::GetCurrent().Name }

function Initialize-SecureDir {
    # Admin-only folder: tasks with highest privileges only ever run files from here,
    # so no normal program can change what runs elevated.
    New-Item -ItemType Directory -Path (Join-Path $SecureDir 'lang') -Force | Out-Null
    $acl = New-Object System.Security.AccessControl.DirectorySecurity
    $acl.SetAccessRuleProtection($true, $false)
    $inherit = [System.Security.AccessControl.InheritanceFlags]'ContainerInherit, ObjectInherit'
    $prop    = [System.Security.AccessControl.PropagationFlags]::None
    foreach ($entry in @(@('S-1-5-32-544', 'FullControl'), @('S-1-5-18', 'FullControl'), @('S-1-5-32-545', 'ReadAndExecute'))) {
        $sid  = New-Object System.Security.Principal.SecurityIdentifier($entry[0])
        $rule = New-Object System.Security.AccessControl.FileSystemAccessRule($sid, $entry[1], $inherit, $prop, 'Allow')
        $acl.AddAccessRule($rule)
    }
    # SetAccessControl writes only the access rules (owner stays untouched)
    (Get-Item -LiteralPath $SecureDir).SetAccessControl($acl)
}

function Copy-SecureFiles {
    Initialize-SecureDir
    foreach ($f in $SecureFiles) {
        Copy-Item -LiteralPath (Join-Path $AppDir $f) -Destination (Join-Path $SecureDir $f) -Force -ErrorAction Stop
        Unblock-File -LiteralPath (Join-Path $SecureDir $f) -ErrorAction SilentlyContinue
    }
    # leftovers of version 3.x
    Remove-Item -LiteralPath (Join-Path $SecureDir 'loaleo-launch.exe') -Force -ErrorAction SilentlyContinue
}

function Install-Cleanup {
    Copy-SecureFiles
    $state = Join-Path $SecureDir 'last-cleanup.txt'
    if (-not (Test-Path -LiteralPath $state)) { (Get-Date).ToString('o') | Set-Content -LiteralPath $state }

    # No window: only the reminder box appears, and only when a cleanup is due
    $action = New-ScheduledTaskAction -Execute $SecureExe -Argument '--run Clean-CDrive.ps1 -Auto -Scheduled' -WorkingDirectory $SecureDir
    # The script decides itself whether a cleanup is due (every 28 days):
    #  1) at every sign-in (2 min delay) -> catches up when the PC was off
    #  2) daily at 18:00                 -> in case the PC runs for weeks
    $tLogon = New-ScheduledTaskTrigger -AtLogOn -User $User
    $tLogon.Delay = 'PT2M'
    $tDaily = New-ScheduledTaskTrigger -Daily -At '18:00'
    $taskPrincipal = New-ScheduledTaskPrincipal -UserId $User -LogonType Interactive -RunLevel Highest
    $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
                -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 2)
    Register-ScheduledTask -TaskName $CleanupTask -Action $action -Trigger @($tLogon, $tDaily) -Principal $taskPrincipal -Settings $settings -Force -ErrorAction Stop | Out-Null
}

function Remove-Cleanup {
    Unregister-ScheduledTask -TaskName $CleanupTask -Confirm:$false -ErrorAction SilentlyContinue
}

function Install-Updates {
    Copy-SecureFiles
    # No window: the app shows the progress
    $action = New-ScheduledTaskAction -Execute $SecureExe -Argument '--run Update-Apps.ps1' -WorkingDirectory $SecureDir
    $taskPrincipal = New-ScheduledTaskPrincipal -UserId $User -LogonType Interactive -RunLevel Highest
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
                -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 2)
    # No trigger: only runs when the app starts it
    Register-ScheduledTask -TaskName $UpdateTask -Action $action -Principal $taskPrincipal -Settings $settings -Force -ErrorAction Stop | Out-Null
}

function Remove-Updates {
    Unregister-ScheduledTask -TaskName $UpdateTask -Confirm:$false -ErrorAction SilentlyContinue
}

$failed = $false
foreach ($a in ($Actions -split '[,\s]+' | Where-Object { $_ })) {
    try {
        switch ($a.ToLower()) {
            'install-cleanup' { Install-Cleanup }
            'remove-cleanup'  { Remove-Cleanup }
            'install-updates' { Install-Updates }
            'remove-updates'  { Remove-Updates }
            'refresh' {
                if (Test-Path -LiteralPath $SecureDir) {
                    Copy-SecureFiles
                    # tasks from older versions -> current action (no window)
                    if (Get-ScheduledTask -TaskName $UpdateTask -ErrorAction SilentlyContinue) { Install-Updates }
                }
            }
            'remove-legacy' {
                # loaleo PC Tool -> Etsik: old tasks and folder go, the date of the last cleanup moves along
                $old = Join-Path $env:ProgramData 'loaleo PC Tool'
                foreach ($n in 'loaleo PC Tool - Cleanup', 'loaleo PC Tool - App updates') { Unregister-ScheduledTask -TaskName $n -Confirm:$false -ErrorAction SilentlyContinue }
                $last = Join-Path $old 'last-cleanup.txt'
                if ((Test-Path -LiteralPath $last) -and -not (Test-Path -LiteralPath (Join-Path $SecureDir 'last-cleanup.txt'))) {
                    New-Item -ItemType Directory -Path $SecureDir -Force | Out-Null
                    Copy-Item -LiteralPath $last -Destination $SecureDir -Force
                }
                Remove-Item -LiteralPath $old -Recurse -Force -ErrorAction SilentlyContinue
            }
            'remove-all' {
                Remove-Cleanup
                Remove-Updates
                Remove-Item -LiteralPath $SecureDir -Recurse -Force -ErrorAction SilentlyContinue
            }
            default { $failed = $true }
        }
    } catch {
        $failed = $true
    }
}
exit $(if ($failed) { 1 } else { 0 })
