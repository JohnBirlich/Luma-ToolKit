# Luma-ToolKit: read-only summary of local Windows System events, without event messages.
try { Get-WinEvent -FilterHashtable @{ LogName='System'; Level=2,3; StartTime=(Get-Date).AddDays(-7) } -MaxEvents 50 -ErrorAction Stop | Select-Object TimeCreated, Id, LevelDisplayName, ProviderName } catch { Write-Warning $_.Exception.Message }
