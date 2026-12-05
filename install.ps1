param([switch]$RemoveOldTerra)
$ErrorActionPreference = 'Stop'
$market = 'tab-prompt-predictor-local'
$selector = "tab-prompt-predictor@$market"

function Find-Codex {
    $command = Get-Command codex -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $running = Get-Process codex -ErrorAction SilentlyContinue | Where-Object Path | Select-Object -First 1
    if ($running) { return $running.Path }
    $package = Get-AppxPackage -Name 'OpenAI.Codex' -ErrorAction SilentlyContinue | Sort-Object Version -Descending | Select-Object -First 1
    if ($package) {
        $packaged = Join-Path $package.InstallLocation 'app\resources\codex.exe'
        if (Test-Path -LiteralPath $packaged) { return $packaged }
    }
    throw 'codex.exe was not found. Start the Codex desktop app (or add the Codex CLI to PATH) and run install again.'
}

function Remove-CompanionShortcuts {
    $startup = [Environment]::GetFolderPath('Startup')
    $shell = New-Object -ComObject WScript.Shell
    Get-ChildItem -LiteralPath $startup -Filter '*.lnk' -ErrorAction SilentlyContinue | ForEach-Object {
        if ($shell.CreateShortcut($_.FullName).TargetPath -like '*\TabPredictor.exe') { Remove-Item -LiteralPath $_.FullName }
    }
}

& (Join-Path $PSScriptRoot 'build.ps1')
$codex = Find-Codex
Write-Output "Using Codex: $codex"
$homeDir = if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $HOME '.codex' }
$cacheRoot = Join-Path $homeDir "plugins\cache\$market\tab-prompt-predictor"

function Stop-PluginProcesses {
    Get-ChildItem -LiteralPath $cacheRoot -Recurse -Filter 'TabPredictor.exe' -ErrorAction SilentlyContinue | ForEach-Object {
        Start-Process -FilePath $_.FullName -ArgumentList '--stop' -Wait -WindowStyle Hidden
    }
    $prefix = (Join-Path $cacheRoot '') 
    Get-Process -Name 'TabPredictor', 'TabPredictorMcp' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) } |
        ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 800
}

function Start-Companion {
    $found = Get-ChildItem -LiteralPath $cacheRoot -Recurse -Filter 'TabPredictor.exe' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    $path = if ($found) { $found.FullName } else { Join-Path $PSScriptRoot 'plugins\tab-prompt-predictor\bin\TabPredictor.exe' }
    if (-not (Get-Process -Name 'TabPredictor' -ErrorAction SilentlyContinue)) { Start-Process -FilePath $path }
    return $path
}

Stop-PluginProcesses
$installedOk = $false
try {
    & $codex plugin marketplace add $PSScriptRoot
    if ($LASTEXITCODE -ne 0) { throw 'Failed to register the local plugin marketplace.' }
    & $codex plugin add $selector
    if ($LASTEXITCODE -ne 0) { throw 'Failed to install the plugin. Close Codex completely and run install again.' }
    $installedOk = $true
} finally {
    if (-not $installedOk) { $null = Start-Companion }
}

$oldStartup = Join-Path ([Environment]::GetFolderPath('Startup')) 'Terra Compose Auto.lnk'
if (Test-Path -LiteralPath $oldStartup) { Remove-Item -LiteralPath $oldStartup }
if ($RemoveOldTerra) {
    & $codex plugin remove 'terra-compose@terra-compose-local'
    & $codex plugin marketplace remove 'terra-compose-local'
}

Remove-CompanionShortcuts
$exe = Start-Companion
$link = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Startup')) 'Tab Prompt Predictor.lnk'))
$link.TargetPath = $exe
$link.WorkingDirectory = Split-Path -Parent $exe
$link.Description = 'Tab Prompt Predictor desktop companion'
$link.Save()
Write-Output ''
Write-Output 'Done. Restart Codex, then right-click the green tray icon > Settings to choose Magpie or your own API and click Test.'
Write-Output 'After a Codex reply finishes, a gray suggestion appears in the empty input box: Tab to accept, Esc to dismiss.'
