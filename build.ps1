$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw '找不到 .NET Framework 4.x 编译器 csc.exe。' }
$src = Join-Path $PSScriptRoot 'src'
$bin = Join-Path $PSScriptRoot 'plugins\tab-prompt-predictor\bin'
[IO.Directory]::CreateDirectory($bin) | Out-Null
$common = @('/nologo', '/codepage:65001', '/optimize+', '/platform:x64', '/r:System.Web.Extensions.dll')
$desktopRefs = @('/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Xaml.dll',
    "/r:$framework\WPF\UIAutomationClient.dll", "/r:$framework\WPF\UIAutomationTypes.dll", "/r:$framework\WPF\WindowsBase.dll")
$desktopOut = Join-Path $bin 'TabPredictor.new.exe'
$mcpOut = Join-Path $bin 'TabPredictorMcp.new.exe'
& $csc @common @desktopRefs '/target:winexe' "/out:$desktopOut" (Join-Path $src 'Core.cs') (Join-Path $src 'GhostWindow.cs') (Join-Path $src 'SettingsForm.cs') (Join-Path $src 'Desktop.cs')
if ($LASTEXITCODE -ne 0) { throw '桌面助手编译失败。' }
& $csc @common '/target:exe' "/out:$mcpOut" (Join-Path $src 'Core.cs') (Join-Path $src 'Mcp.cs')
if ($LASTEXITCODE -ne 0) { throw 'MCP 服务端编译失败。' }
$desktop = Join-Path $bin 'TabPredictor.exe'
if (Test-Path -LiteralPath $desktop) { Start-Process -FilePath $desktop -ArgumentList '--stop' -Wait -WindowStyle Hidden; Start-Sleep -Milliseconds 800 }
Move-Item -LiteralPath $desktopOut -Destination $desktop -Force
Move-Item -LiteralPath $mcpOut -Destination (Join-Path $bin 'TabPredictorMcp.exe') -Force
Write-Output "已编译到 $bin"
