using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using LumaToolKit.Core.Utilities;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace LumaToolKit.Services;

// Open is called only after the user enables this session and confirms the existing driver.
// No installation, elevation, fan controls, SetValue, or sensor parameter changes.
internal sealed class DashboardHardwareSensors : IDisposable
{
    private readonly Computer _computer = new() { IsCpuEnabled = true, IsGpuEnabled = true, IsMotherboardEnabled = true };
    private bool _opened;
    // LHM 0.9.6 caches PawnIo.Version for the lifetime of the process.
    // Probe Windows directly before opening LHM, so first-time setup can be used without restart.
    public static bool DriverInstalled
    {
        get
        {
            try
            {
                using var service = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
                if (service is null) return false;
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                    using var uninstall = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
                    if (Version.TryParse(uninstall?.GetValue("DisplayVersion") as string, out _)) return true;
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { }
            return false;
        }
    }

    internal sealed class PawnAccessDeniedException : UnauthorizedAccessException { }

    // Match LHM 0.9.6 PawnIo.LoadModuleFromResource access flags. No IOCTL or write.
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security,
        uint disposition, uint attributes, IntPtr template);

    public void Open()
    {
        if (!DriverInstalled) throw new InvalidOperationException("PawnIO must already be installed.");
        using (var handle = CreateFileW(@"\\?\GLOBALROOT\Device\PawnIO", 3, 3, IntPtr.Zero, 3, 128, IntPtr.Zero))
        {
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                if (error == 5) throw new PawnAccessDeniedException();
                throw new System.ComponentModel.Win32Exception(error);
            }
        }
        _computer.Open();
        _opened = true;
    }

    public DashboardHardwareReadings Read(string? gpuName)
    {
        if (!_opened) throw new InvalidOperationException("Hardware session is not open.");
        var cpu = _computer.Hardware.Where(h => h.HardwareType == HardwareType.Cpu).ToArray();
        var gpu = _computer.Hardware.Where(h => h.HardwareType is HardwareType.GpuAmd or HardwareType.GpuNvidia or HardwareType.GpuIntel &&
            Normalize(h.Name).Equals(Normalize(gpuName), StringComparison.OrdinalIgnoreCase)).ToArray();
        var board = _computer.Hardware.Where(h => h.HardwareType == HardwareType.Motherboard).ToArray();

        var cpuSensors = cpu.Length == 1 ? ReadSensors(cpu[0]) : [];
        var gpuSensors = gpu.Length == 1 ? ReadSensors(gpu[0]) : [];
        var boardSensors = board.Length == 1 ? ReadSensors(board[0]) : [];
        double? coreTemp = Pick(cpuSensors, SensorType.Temperature, -40, 150, "CPU Package", "Core Max", "CPU (Tctl/Tdie)", "CPU Die (average)", "CPU Core");
        if (!coreTemp.HasValue)
        {
            var temps = cpuSensors.Where(s => s.SensorType == SensorType.Temperature &&
                DashboardMetrics.IsCoreTemperature(s.Name))
                .Select(s => Valid(s, -40, 150)).Where(v => v.HasValue).ToArray();
            if (temps.Length > 0) coreTemp = temps.Max();
        }
        double? cpuVoltage = Pick(cpuSensors, SensorType.Voltage, 0.05, 5, "CPU Core Voltage", "CPU Core (SVI2 TFN)", "CPU Core (SVI3 TFN)", "CPU VCore", "Vcore", "CPU Core")
            ?? Pick(boardSensors, SensorType.Voltage, 0.05, 5, "CPU VCore", "CPU Core Voltage", "Vcore");
        return new DashboardHardwareReadings(
            coreTemp,
            Pick(boardSensors, SensorType.Fan, 0, 100000, "CPU Fan", "CPU Fan 1", "CPU"),
            cpuVoltage,
            Pick(cpuSensors, SensorType.Power, 0.05, 2000, "CPU Package", "Package"),
            Pick(gpuSensors, SensorType.Temperature, -40, 150, "GPU Core", "GPU Temperature"),
            Pick(gpuSensors, SensorType.Clock, 1, 20000, "GPU Core", "GPU Clock", "GPU"),
            Pick(gpuSensors, SensorType.Fan, 0, 100000, "GPU Fan", "GPU Fan 1", "Fan 1"),
            Pick(gpuSensors, SensorType.Voltage, 0.05, 5, "GPU Core", "GPU Core Voltage", "GPU Voltage"),
            Pick(gpuSensors, SensorType.Power, 0.05, 2000, "GPU Total Board Power", "GPU Power", "GPU Package", "GPU Core"),
            Pick(boardSensors, SensorType.Temperature, -40, 150, "Motherboard", "System", "Mainboard"));
    }

    private static ISensor[] ReadSensors(IHardware hardware)
    {
        var result = new List<ISensor>();
        Visit(hardware, result);
        return result.ToArray();

        static void Visit(IHardware h, List<ISensor> output)
        {
            h.Update();
            output.AddRange(h.Sensors);
            foreach (IHardware sub in h.SubHardware) Visit(sub, output);
        }
    }

    private static string Normalize(string? name)
        => string.Concat((name ?? "").Replace("(R)", "", StringComparison.OrdinalIgnoreCase)
            .Replace("(TM)", "", StringComparison.OrdinalIgnoreCase).Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private static double? Pick(IEnumerable<ISensor> sensors, SensorType type, double min, double max, params string[] names)
    {
        foreach (string name in names)
        {
            var found = sensors.Where(s => s.SensorType == type && s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                .Select(s => Valid(s, min, max)).Where(v => v.HasValue).ToArray();
            if (found.Length == 1) return found[0];
        }
        return null;
    }

    private static double? Valid(ISensor sensor, double min, double max)
        => sensor.Value is float value && float.IsFinite(value) && value >= min && value <= max ? value : null;

    public void Dispose()
    {
        if (_opened) _computer.Close();
        _opened = false;
    }
}
