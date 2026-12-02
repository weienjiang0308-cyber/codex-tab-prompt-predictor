param([switch]$RemoveOldTerra)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$market = 'tab-prompt-predictor-local'
$selector = "tab-prompt-predictor@$market"

function Find-Codex {
    $command = Get-Command codex -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $running = Get-Process codex -ErrorAction SilentlyContinue | Where-Object Path | Select-Object -First 1
    if ($running) { return $running.Path }
    $packaged = Get-ChildItem 'C:\Program Files\WindowsApps' -Directory -Filter 'OpenAI.Codex_*' -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending | ForEach-Object { Join-Path $_.FullName 'app\resources\codex.exe' } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if ($packaged) { return $packaged }
    throw '找不到 codex.exe；请先启动 Codex 桌面版或把 Codex CLI 加入 PATH。'
}

& (Join-Path $PSScriptRoot 'build.ps1')
$codex = Find-Codex
$homeDir = if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $HOME '.codex' }
$cacheRoot = Join-Path $homeDir "plugins\cache\$market\tab-prompt-predictor"
Get-ChildItem -LiteralPath $cacheRoot -Recurse -Filter 'TabPredictor.exe' -ErrorAction SilentlyContinue | ForEach-Object {
    Start-Process -FilePath $_.FullName -ArgumentList '--stop' -Wait -WindowStyle Hidden
}
Start-Sleep -Milliseconds 800
& $codex plugin marketplace add $PSScriptRoot
if ($LASTEXITCODE -ne 0) { throw '注册本地插件市场失败。' }
& $codex plugin add $selector
if ($LASTEXITCODE -ne 0) { throw '安装插件失败。' }

$oldStartup = Join-Path ([Environment]::GetFolderPath('Startup')) 'Terra Compose Auto.lnk'
if (Test-Path -LiteralPath $oldStartup) {
    Remove-Item -LiteralPath $oldStartup
    Write-Output '已移除旧版 Terra Compose 失效的开机启动项。'
}
if ($RemoveOldTerra) {
    & $codex plugin remove 'terra-compose@terra-compose-local'
    & $codex plugin marketplace remove 'terra-compose-local'
}

$installed = Get-ChildItem -LiteralPath $cacheRoot -Recurse -Filter 'TabPredictor.exe' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
$exe = if ($installed) { $installed.FullName } else { Join-Path $PSScriptRoot 'plugins\tab-prompt-predictor\bin\TabPredictor.exe' }
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Startup')) 'Tab 提示词预测.lnk'))
$link.TargetPath = $exe
$link.WorkingDirectory = Split-Path -Parent $exe
$link.Description = 'Tab 提示词预测桌面助手'
$link.Save()
Start-Process -FilePath $exe
Write-Output '安装完成：Codex 回复结束后，空输入框会出现灰字建议；Tab 填入，Esc 忽略。重启 Codex 后可使用 MCP 工具。'
