# loaleo PC Tool - texts for the PowerShell parts
# Reads lang\de.txt / lang\en.txt next to this file. German is the default;
# the choice is stored as "lang=de|en" in %LOCALAPPDATA%\loaleo PC Tool\settings.ini.

$script:LangSettingsFile = Join-Path $env:LOCALAPPDATA 'loaleo PC Tool\settings.ini'
$script:LangCode  = 'de'
$script:LangTexts = @{}

function Get-LoaleoSetting([string]$Key, [string]$Default = '') {
    try {
        foreach ($line in (Get-Content -LiteralPath $script:LangSettingsFile -Encoding UTF8 -ErrorAction Stop)) {
            if ($line -match "^\s*$([regex]::Escape($Key))\s*=(.*)$") {
                $v = $Matches[1].Trim()
                if ($v) { return $v }
            }
        }
    } catch { }
    return $Default
}

function Set-LoaleoSetting([string]$Key, [string]$Value) {
    $lines = @()
    try { $lines = @(Get-Content -LiteralPath $script:LangSettingsFile -Encoding UTF8 -ErrorAction Stop) } catch { }
    $lines = @($lines | Where-Object { $_ -notmatch "^\s*$([regex]::Escape($Key))\s*=" }) + "$Key=$Value"
    New-Item -ItemType Directory -Path (Split-Path $script:LangSettingsFile) -Force | Out-Null
    [IO.File]::WriteAllLines($script:LangSettingsFile, [string[]]$lines, (New-Object Text.UTF8Encoding($false)))
}

function Import-LangTexts([string]$Code = '') {
    if (-not $Code) { $Code = Get-LoaleoSetting 'lang' 'de' }
    $script:LangCode  = if ($Code -eq 'en') { 'en' } else { 'de' }
    $script:LangTexts = @{}
    foreach ($c in @('en', $script:LangCode) | Select-Object -Unique) {   # English fills gaps
        $file = Join-Path $PSScriptRoot "lang\$c.txt"
        foreach ($line in (Get-Content -LiteralPath $file -Encoding UTF8 -ErrorAction SilentlyContinue)) {
            if ($line -match '^([A-Za-z0-9.]+)=(.*)$') { $script:LangTexts[$Matches[1]] = $Matches[2].Replace('\n', "`n") }
        }
    }
}

# T 'key' [values for {0} {1} ...]
function T([string]$Key) {
    $v = $script:LangTexts[$Key]
    if ($null -eq $v) { $v = $Key }
    if ($args.Count -gt 0) { try { return ($v -f $args) } catch { return $v } }
    return $v
}

Import-LangTexts
