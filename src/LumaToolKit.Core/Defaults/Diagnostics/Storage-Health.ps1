# Luma-ToolKit: read-only storage health. No repair, cleanup, mount or format operations.
try { Get-PhysicalDisk -ErrorAction Stop | Select-Object FriendlyName, MediaType, BusType, HealthStatus, OperationalStatus, Size } catch { Write-Warning $_.Exception.Message }
try { Get-Volume -ErrorAction Stop | Select-Object DriveLetter, FileSystem, HealthStatus, Size, SizeRemaining } catch { Write-Warning $_.Exception.Message }
