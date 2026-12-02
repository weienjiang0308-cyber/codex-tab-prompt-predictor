$ErrorActionPreference = 'Continue'
$homeDir = if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $HOME '.codex' }
Get-ChildItem -LiteralPath (Join-Path $homeDir 'plugins\cache\tab-prompt-predictor-local') -Recurse -Filter 'TabPredictor.exe' -ErrorAction SilentlyContinue |
    ForEach-Object { Start-Process -FilePath $_.FullName -ArgumentList '--stop' -Wait -WindowStyle Hidden }
$local = Join-Path $PSScriptRoot 'plugins\tab-prompt-predictor\bin\TabPredictor.exe'
if (Test-Path -LiteralPath $local) { Start-Process -FilePath $local -ArgumentList '--stop' -Wait -WindowStyle Hidden }
$shell = New-Object -ComObject WScript.Shell
Get-ChildItem -LiteralPath ([Environment]::GetFolderPath('Startup')) -Filter '*.lnk' -ErrorAction SilentlyContinue | ForEach-Object {
    if ($shell.CreateShortcut($_.FullName).TargetPath -like '*\TabPredictor.exe') { Remove-Item -LiteralPath $_.FullName }
}
$codex = (Get-Command codex -ErrorAction SilentlyContinue).Source
if (-not $codex) { $codex = (Get-Process codex -ErrorAction SilentlyContinue | Where-Object Path | Select-Object -First 1).Path }
if (-not $codex) {
    $package = Get-AppxPackage -Name 'OpenAI.Codex' -ErrorAction SilentlyContinue | Sort-Object Version -Descending | Select-Object -First 1
    if ($package) { $codex = Join-Path $package.InstallLocation 'app\resources\codex.exe' }
}
if ($codex -and (Test-Path -LiteralPath $codex)) {
    & $codex plugin remove 'tab-prompt-predictor@tab-prompt-predictor-local'
    & $codex plugin marketplace remove 'tab-prompt-predictor-local'
}
Write-Output "Uninstalled. Settings and logs remain in $env:LOCALAPPDATA\TabPromptPredictor."
