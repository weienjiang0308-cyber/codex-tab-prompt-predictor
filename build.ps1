$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'csc.exe from .NET Framework 4.x was not found.' }
$src = Join-Path $PSScriptRoot 'src'
$bin = Join-Path $PSScriptRoot 'plugins\tab-prompt-predictor\bin'
[IO.Directory]::CreateDirectory($bin) | Out-Null
$common = @('/nologo', '/codepage:65001', '/optimize+', '/platform:x64', '/r:System.Web.Extensions.dll')
$desktopRefs = @('/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Xaml.dll',
    "/r:$framework\WPF\UIAutomationClient.dll", "/r:$framework\WPF\UIAutomationTypes.dll", "/r:$framework\WPF\WindowsBase.dll")
$desktopOut = Join-Path $bin 'TabPredictor.new.exe'
$mcpOut = Join-Path $bin 'TabPredictorMcp.new.exe'
& $csc @common @desktopRefs '/target:winexe' "/out:$desktopOut" (Join-Path $src 'Core.cs') (Join-Path $src 'GhostWindow.cs') (Join-Path $src 'SettingsForm.cs') (Join-Path $src 'Desktop.cs')
if ($LASTEXITCODE -ne 0) { throw 'Failed to compile the desktop companion.' }
& $csc @common '/target:exe' "/out:$mcpOut" (Join-Path $src 'Core.cs') (Join-Path $src 'Mcp.cs')
if ($LASTEXITCODE -ne 0) { throw 'Failed to compile the MCP server.' }
$desktop = Join-Path $bin 'TabPredictor.exe'
if (Test-Path -LiteralPath $desktop) { Start-Process -FilePath $desktop -ArgumentList '--stop' -Wait -WindowStyle Hidden; Start-Sleep -Milliseconds 800 }
Move-Item -LiteralPath $desktopOut -Destination $desktop -Force
Move-Item -LiteralPath $mcpOut -Destination (Join-Path $bin 'TabPredictorMcp.exe') -Force
Write-Output "Built to $bin"
