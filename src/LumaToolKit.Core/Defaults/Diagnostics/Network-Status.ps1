# Luma-ToolKit: local read-only network configuration; no external traffic.
try { Get-NetAdapter -ErrorAction Stop | Select-Object Name, InterfaceDescription, Status, LinkSpeed } catch { Write-Warning $_.Exception.Message }
try { Get-DnsClientServerAddress -ErrorAction Stop | Select-Object InterfaceAlias, AddressFamily, ServerAddresses } catch { Write-Warning $_.Exception.Message }
