using System.Management;
using Microsoft.Win32;
using LumaToolKit.Services;

internal sealed class HpSensors
{
    private bool _enabled = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS",
        "BaseBoardManufacturer", null) is "HP" or "Hewlett-Packard";
    private Task<(double? Fan, double? Board)>? _pending;
    private long _started;
    private (double? Fan, double? Board) _last;

    public DashboardHardwareReadings Supplement(DashboardHardwareReadings sample)
    {
        if (!_enabled || (sample.CpuFan.HasValue && sample.BoardTemperature.HasValue)) return sample;
        long now = Environment.TickCount64;
        if (_pending is { IsCompleted: true } result)
        {
            _pending = null;
            if (!result.IsCompletedSuccessfully)
            {
                _ = result.Exception;
                _enabled = false;
                return sample;
            }
            _last = result.Result;
        }
        if (now - _started > 5000) _last = default;
        if (_pending is null && (_started == 0 || now - _started >= 3000))
        {
            _started = now;
            _pending = Task.Run(Read);
        }
        return sample with { CpuFan = sample.CpuFan ?? _last.Fan, BoardTemperature = sample.BoardTemperature ?? _last.Board };
    }

    private static (double?, double?) Read()
    {
        using var search = new ManagementObjectSearcher(@"root\HP\InstrumentedBIOS",
            "SELECT Name, SensorType, BaseUnits, CurrentReading, UnitModifier, OperationalStatus FROM HP_BIOSNumericSensor");
        search.Options.Timeout = TimeSpan.FromSeconds(2);
        using var rows = search.Get();
        var fans = new List<double>();
        var boards = new List<double>();
        foreach (ManagementBaseObject row in rows)
        {
            using (row)
            {
                if (row["OperationalStatus"] is not 2u || row["CurrentReading"] is not uint raw ||
                    row["UnitModifier"] is not int scale || scale is < -6 or > 6) continue;
                double value = raw * Math.Pow(10, scale);
                string? name = (row["Name"] as string)?.Trim().ToUpperInvariant();
                // HP_BIOSNumericSensor ValueMap: tachometer/RPM = 5/19, temperature/Celsius = 2/2.
                if (row["SensorType"] is 5u && row["BaseUnits"] is 19u &&
                    name is "CPU FAN" or "CPU FAN SPEED" or "PROCESSOR FAN" or "CPU FAN 1" &&
                    value is > 0 and <= 100000) fans.Add(value);
                if (row["SensorType"] is 2u && row["BaseUnits"] is 2u &&
                    name is "SYSTEM BOARD" or "SYSTEM BOARD TEMPERATURE" or "MOTHERBOARD" or "BOARD TEMPERATURE" &&
                    value is > 0 and <= 150) boards.Add(value);
            }
        }
        return (fans.Count == 1 ? fans[0] : null, boards.Count == 1 ? boards[0] : null);
    }
}
