# Luma-ToolKit: read-only startup listing; executable arguments and user identities are not printed.
try { Get-CimInstance Win32_StartupCommand -ErrorAction Stop | Select-Object Name, Location } catch { Write-Warning $_.Exception.Message }
