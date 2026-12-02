$ErrorActionPreference = 'Continue'
$homeDir = if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $HOME '.codex' }
Get-ChildItem -LiteralPath (Join-Path $homeDir 'plugins\cache\tab-prompt-predictor-local') -Recurse -Filter 'TabPredictor.exe' -ErrorAction SilentlyContinue |
    ForEach-Object { Start-Process -FilePath $_.FullName -ArgumentList '--stop' -Wait -WindowStyle Hidden }
$local = Join-Path $PSScriptRoot 'plugins\tab-prompt-predictor\bin\TabPredictor.exe'
if (Test-Path -LiteralPath $local) { Start-Process -FilePath $local -ArgumentList '--stop' -Wait -WindowStyle Hidden }
Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath('Startup')) 'Tab 提示词预测.lnk') -ErrorAction SilentlyContinue
$codex = (Get-Command codex -ErrorAction SilentlyContinue).Source
if (-not $codex) { $codex = (Get-Process codex -ErrorAction SilentlyContinue | Where-Object Path | Select-Object -First 1).Path }
if ($codex) {
    & $codex plugin remove 'tab-prompt-predictor@tab-prompt-predictor-local'
    & $codex plugin marketplace remove 'tab-prompt-predictor-local'
}
Write-Output "已卸载。设置和日志保留在 $env:LOCALAPPDATA\TabPromptPredictor，可手动删除。"
