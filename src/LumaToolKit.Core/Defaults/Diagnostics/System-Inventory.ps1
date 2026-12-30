# Luma-ToolKit: read-only local system inventory. No network request or setting changes.
$ErrorActionPreference = 'Stop'
try {
    Get-CimInstance Win32_OperatingSystem | Select-Object Caption, Version, BuildNumber, OSArchitecture
    Get-CimInstance Win32_Processor | Select-Object Name, NumberOfCores, NumberOfLogicalProcessors
    Get-CimInstance Win32_VideoController | Select-Object Name, DriverVersion, Status
    Get-CimInstance Win32_PhysicalMemory | Select-Object Capacity, ConfiguredClockSpeed, SMBIOSMemoryType
} catch { Write-Warning $_.Exception.Message }
