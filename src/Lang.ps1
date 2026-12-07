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

# ------------------------------------------------------------------------------
# Progress for the app: the scripts run without a window and write one line per
# event into a small file; the app reads it and shows the progress itself.
#   START | STEP|n|total|text | ITEM|level|label|value | HINT|text | LIST|text
#   ASK|id|yesno|question  or  ASK|id|choice|question|KEY=label|...
#   DONE|key=value|...  | ERROR|text
# Answers (and "cancel") come back in a second file written by the app.
# ------------------------------------------------------------------------------
$script:ProgressFile = $null
$script:AnswerFile   = $null
$script:AskId        = 0

function Start-Progress([string]$Path, [string]$Answers) {
    $script:ProgressFile = $Path
    if ($Answers -and [IO.Path]::IsPathRooted($Answers)) { $script:AnswerFile = $Answers }
    New-Item -ItemType Directory -Path (Split-Path $Path -Parent) -Force -ErrorAction SilentlyContinue | Out-Null
    [IO.File]::WriteAllText($Path, "START`r`n", (New-Object Text.UTF8Encoding($false)))
}

function Send-Progress {
    if (-not $script:ProgressFile) { return }
    $line = ($args | ForEach-Object { ([string]$_) -replace '[|\r\n]+', ' ' }) -join '|'
    for ($i = 0; $i -lt 10; $i++) {
        try { [IO.File]::AppendAllText($script:ProgressFile, "$line`r`n", (New-Object Text.UTF8Encoding($false))); return }
        catch { Start-Sleep -Milliseconds 50 }
    }
}

function Read-Answers {
    if (-not $script:AnswerFile -or -not (Test-Path -LiteralPath $script:AnswerFile)) { return @() }
    try { return @(Get-Content -LiteralPath $script:AnswerFile -Encoding UTF8 -ErrorAction Stop) } catch { return @() }
}

function Test-Cancel { return [bool]((Read-Answers) -contains 'cancel') }

# Ask the app and wait for the answer; returns the answer, 'cancel', or $null after 30 minutes
function Wait-Answer {
    param([string]$Kind, [string]$Question, [string[]]$Options = @())
    $script:AskId++
    $id = "q$($script:AskId)"
    $parts = @('ASK', $id, $Kind, $Question) + $Options
    Send-Progress @parts
    $deadline = (Get-Date).AddMinutes(30)
    while ((Get-Date) -lt $deadline) {
        foreach ($l in (Read-Answers)) {
            if ($l -eq 'cancel') { return 'cancel' }
            if ($l -like "$id|*") { return $l.Substring($id.Length + 1) }
        }
        Start-Sleep -Milliseconds 250
    }
    return $null
}
