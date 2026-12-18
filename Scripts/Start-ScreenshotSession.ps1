<#
.SYNOPSIS
    Opens JsonDiff the way Docs/Screenshot.png was taken: the package samples as left.json and right.json, in a
    1200 x 700 window with the default view options.

.DESCRIPTION
    The app has no command line options for its window or view, but it restores them from
    %APPDATA%\JsonDiff\Settings.json. This script backs that file up, writes the screenshot settings, starts the app,
    waits for it to close and puts the original file back, so your own settings are left as they were.

    The samples are copied to a temporary folder as left.json and right.json, so the pane headers read as in the
    screenshot. Docs/Screenshot.png combines a Dark and a Light shot; run the script once per theme.

    At 150% display scaling a 1200 x 700 window captures (e.g. with Alt+PrintScreen) as 1782 x 1041 pixels, the size
    of Docs/Screenshot.png: Windows leaves out the invisible resize borders.

    Works in Windows PowerShell 5.1 and PowerShell 7.

.PARAMETER Theme
    Dark, Light or System. Default: Dark.

.PARAMETER ExePath
    JsonDiff.exe to start. Default: the newest build under Source/JsonDiff/bin.

.PARAMETER Width
    Window width in device-independent pixels. Default: 1200, the size of Docs/Screenshot.png.

.PARAMETER Height
    Window height in device-independent pixels. Default: 700.

.PARAMETER Left
    Window position from the left of the primary screen. Default: 100.

.PARAMETER Top
    Window position from the top of the primary screen. Default: 100.

.EXAMPLE
    .\Scripts\Start-ScreenshotSession.ps1 -Theme Light
#>
[CmdletBinding()]
param(
    [ValidateSet('Dark', 'Light', 'System')]
    [string]$Theme = 'Dark',
    [string]$ExePath,
    [double]$Width = 1200,
    [double]$Height = 700,
    [double]$Left = 100,
    [double]$Top = 100
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

if (-not $ExePath) {
    $exe = Get-ChildItem -Path (Join-Path $repoRoot 'Source/JsonDiff/bin') -Filter 'JsonDiff.exe' -Recurse `
        -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $exe) {
        throw "No JsonDiff.exe under Source/JsonDiff/bin. Build the app first, or pass -ExePath."
    }
    $ExePath = $exe.FullName
}
if (-not (Test-Path -LiteralPath $ExePath)) {
    throw "Not found: $ExePath"
}

$running = Get-Process -Name 'JsonDiff' -ErrorAction SilentlyContinue
if ($running) {
    throw "JsonDiff is running. Close it first: it saves its settings on close and would overwrite the screenshot settings."
}

# The sample files, named as the screenshot shows them.
$sampleDir = Join-Path ([System.IO.Path]::GetTempPath()) 'JsonDiff-Screenshot'
New-Item -ItemType Directory -Path $sampleDir -Force | Out-Null
$leftFile = Join-Path $sampleDir 'left.json'
$rightFile = Join-Path $sampleDir 'right.json'
Copy-Item -LiteralPath (Join-Path $repoRoot 'Samples/package-left.json') -Destination $leftFile -Force
Copy-Item -LiteralPath (Join-Path $repoRoot 'Samples/package-right.json') -Destination $rightFile -Force

$settingsDir = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'JsonDiff'
$settingsPath = Join-Path $settingsDir 'Settings.json'
$backupPath = "$settingsPath.screenshot-backup"
if (Test-Path -LiteralPath $backupPath) {
    throw "$backupPath exists from an earlier run that did not finish. Check it, restore it to Settings.json if it is yours, and delete it."
}
$hadSettings = Test-Path -LiteralPath $settingsPath

$settings = [ordered]@{
    WindowLeft      = $Left
    WindowTop       = $Top
    WindowWidth     = $Width
    WindowHeight    = $Height
    WindowMaximized = $false
    ShowChangesOnly = $false
    ContextLines    = 2
    ShowOverview    = $true
    ShowSourceLines = $false
    Theme           = $Theme
}

New-Item -ItemType Directory -Path $settingsDir -Force | Out-Null
if ($hadSettings) {
    Copy-Item -LiteralPath $settingsPath -Destination $backupPath
}
try {
    # UTF-8 without BOM, as the app writes it; Windows PowerShell's Set-Content would add one.
    [System.IO.File]::WriteAllText($settingsPath, ($settings | ConvertTo-Json), (New-Object System.Text.UTF8Encoding $false))

    Write-Host "Starting $ExePath ($Theme, $Width x $Height). Close the window to restore your settings."
    $process = Start-Process -FilePath $ExePath -ArgumentList "`"$leftFile`"", "`"$rightFile`"" -PassThru
    $process.WaitForExit()
}
finally {
    if ($hadSettings) {
        Move-Item -LiteralPath $backupPath -Destination $settingsPath -Force
    }
    else {
        Remove-Item -LiteralPath $settingsPath -ErrorAction SilentlyContinue
    }
    Write-Host 'Settings restored.'
}
