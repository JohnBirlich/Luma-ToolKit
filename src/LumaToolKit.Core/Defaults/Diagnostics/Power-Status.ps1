# Luma-ToolKit: read-only power plan and sleep capabilities.
$tool = Join-Path $env:SystemRoot 'System32\powercfg.exe'
if (-not (Test-Path -LiteralPath $tool -PathType Leaf)) { throw 'powercfg is unavailable' }
& $tool /list
& $tool /getactivescheme
& $tool /a
