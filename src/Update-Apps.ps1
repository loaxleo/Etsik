<#
    loaleo PC Tool - app updates
    Runs as the scheduled task "loaleo PC Tool - App updates" (highest privileges),
    from the admin-only folder %ProgramData%\loaleo PC Tool. Because the task already
    runs elevated, installers do not show an admin prompt.
#>
. (Join-Path $PSScriptRoot 'Lang.ps1')

$SecureDir = Join-Path $env:ProgramData 'loaleo PC Tool'
$LogDir    = Join-Path $SecureDir 'logs'
$Host.UI.RawUI.WindowTitle = "loaleo PC Tool - $(T 'upd.title')"

New-Item -ItemType Directory -Path $LogDir -Force -ErrorAction SilentlyContinue | Out-Null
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
    $code = -1
} else {
    & $winget upgrade --all --silent --accept-source-agreements --accept-package-agreements
    $code = $LASTEXITCODE
    Write-Host ''
    if ($code -eq 0) { Write-Host "  $(T 'upd.done')" -ForegroundColor Green }
    else { Write-Host "  $(T 'upd.warn' $code)" -ForegroundColor Yellow }
}

"$((Get-Date).ToString('o'));$code" | Set-Content -LiteralPath (Join-Path $SecureDir 'last-app-update.txt') -ErrorAction SilentlyContinue
Stop-Transcript | Out-Null

Write-Host ''
Write-Host "  $(T 'upd.closing')" -ForegroundColor DarkGray
$deadline = (Get-Date).AddSeconds(15)
while ((Get-Date) -lt $deadline) {
    try { if ([Console]::KeyAvailable) { break } } catch { }
    Start-Sleep -Milliseconds 200
}
