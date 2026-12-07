<#
    loaleo PC Tool - app updates
    Runs as the scheduled task "loaleo PC Tool - App updates" (highest privileges),
    from the admin-only folder %ProgramData%\loaleo PC Tool. Because the task already
    runs elevated, installers do not show an admin prompt.
    Runs without a window; the progress goes to the app (see Lang.ps1).
#>
. (Join-Path $PSScriptRoot 'Lang.ps1')

$SecureDir = Join-Path $env:ProgramData 'loaleo PC Tool'
$LogDir    = Join-Path $SecureDir 'logs'
$Host.UI.RawUI.WindowTitle = "loaleo PC Tool - $(T 'upd.title')"

New-Item -ItemType Directory -Path $LogDir -Force -ErrorAction SilentlyContinue | Out-Null
Start-Progress (Join-Path $SecureDir 'progress\updates.txt') ''
Send-Progress 'STEP' 0 0 (T 'upd.searching')
Start-Transcript -Path (Join-Path $LogDir ("app-updates_{0:yyyyMMdd_HHmm}.log" -f (Get-Date))) | Out-Null

Write-Host ''
Write-Host "  loaleo PC Tool - $((T 'upd.title').ToUpper())" -ForegroundColor White
Write-Host '  ------------------------------------------------------------' -ForegroundColor DarkGray
Write-Host ''

# winget is an app alias in the user's WindowsApps folder - find it explicitly
$winget = (Get-Command winget.exe -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (-not $winget) {
    $candidate = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\winget.exe'
    if (Test-Path -LiteralPath $candidate) { $winget = $candidate }
}

if (-not $winget) {
    Write-Host "  $(T 'upd.nowinget')" -ForegroundColor Red
    Send-Progress 'ERROR' (T 'upd.nowinget')
    $code = -1
} else {
    # winget prints "(3/7) <found> Name [Id] ..." before each package, in every language
    [Console]::OutputEncoding = [Text.Encoding]::UTF8
    $count = 0
    & $winget upgrade --all --silent --accept-source-agreements --accept-package-agreements 2>&1 | ForEach-Object {
        $line = "$_"
        Write-Host $line
        if ($line -match '^\((\d+)/(\d+)\)\s+\S+\s+(.+?)\s+\[') {
            $count = [int]$Matches[2]
            Send-Progress 'STEP' $Matches[1] $Matches[2] $Matches[3]
        }
    }
    $code = $LASTEXITCODE
    Send-Progress 'DONE' "apps=$count" "code=$code"
    Write-Host ''
    if ($code -eq 0) { Write-Host "  $(T 'upd.done')" -ForegroundColor Green }
    else { Write-Host "  $(T 'upd.warn' $code)" -ForegroundColor Yellow }
}

"$((Get-Date).ToString('o'));$code" | Set-Content -LiteralPath (Join-Path $SecureDir 'last-app-update.txt') -ErrorAction SilentlyContinue
Stop-Transcript | Out-Null


