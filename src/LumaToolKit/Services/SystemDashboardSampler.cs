using System.Buffers.Binary;
using System.IO;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using LumaToolKit.Core.Utilities;
using Microsoft.Win32;

namespace LumaToolKit.Services;

internal sealed record DashboardInventory(string? Cpu, int? Cores, int? Threads, string? Gpu, ulong? DedicatedVram,
    string? Windows, string? Version, string? MemoryType, string? Board, string? Bios, uint? GpuLuidHigh, uint? GpuLuidLow, string? Chipset);
internal sealed record DashboardLive(DashboardPerformance Performance, ulong? TotalRam, ulong? AvailableRam)
{
    public double? Cpu => Performance.Cpu;
}
internal sealed record DashboardStorage(string? Volume, ulong? Total, ulong? Available);
internal sealed record DashboardNetwork(string Interfaces, ulong Receive, ulong Send, long Timestamp, int? Processes);

internal sealed class SystemDashboardSampler
{
    public DashboardLive ReadLive(DashboardPerformance performance)
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory) || memory.TotalPhys == 0 || memory.AvailPhys > memory.TotalPhys)
            return new DashboardLive(performance, null, null);
        return new DashboardLive(performance, memory.TotalPhys, memory.AvailPhys);
    }

    public static DashboardInventory ReadInventory()
    {
        string? cpu = ReadRegistry(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");
        string? edition = ReadRegistry(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "EditionID");
        string? version = ReadRegistry(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
        int build = Environment.OSVersion.Version.Build;
        uint threads = GetActiveProcessorCount(ushort.MaxValue);
        string os = build >= 22000 ? "Windows 11" : "Windows 10";
        if (!string.IsNullOrWhiteSpace(edition)) os += " " + edition;
        version = string.IsNullOrWhiteSpace(version) ? $"Build {build}" : $"{version} · {build}";
        var gpu = DashboardAdapter.ReadGpu();
        return new DashboardInventory(cpu, PhysicalCores(), threads > 0 && threads <= int.MaxValue ? (int)threads : null,
            gpu.Name, gpu.Memory, os, version, ReadMemoryType(),
            string.Join(" ", new[] { ReadRegistry(@"HARDWARE\DESCRIPTION\System\BIOS", "BaseBoardManufacturer"),
                ReadRegistry(@"HARDWARE\DESCRIPTION\System\BIOS", "BaseBoardProduct") }.Where(s => !string.IsNullOrWhiteSpace(s))),
            ReadRegistry(@"HARDWARE\DESCRIPTION\System\BIOS", "BIOSVersion"), gpu.LuidHigh, gpu.LuidLow, ReadChipset());
    }

    public static IReadOnlyList<DashboardStorage> ReadStorage()
    {
        var volumes = new List<DashboardStorage>();
        DriveInfo[] drives;
        try { drives = DriveInfo.GetDrives(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return volumes; }
        foreach (var disk in drives)
        {
            try
            {
                if (disk.DriveType is not (DriveType.Fixed or DriveType.Removable) || !disk.IsReady) continue;
                long total = disk.TotalSize, available = disk.AvailableFreeSpace;
                if (total > 0 && available >= 0 && available <= total)
                    volumes.Add(new DashboardStorage(disk.Name, (ulong)total, (ulong)available));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return volumes.OrderBy(v => v.Volume, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static DashboardNetwork? ReadNetwork(string? adapterId = null)
    {
        try
        {
            ulong received = 0, sent = 0;
            var ids = new List<string>();
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapterId != null && adapter.Id != adapterId) continue;
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var stats = adapter.GetIPStatistics();
                if (stats.BytesReceived < 0 || stats.BytesSent < 0) continue;
                received = checked(received + (ulong)stats.BytesReceived);
                sent = checked(sent + (ulong)stats.BytesSent);
                ids.Add(adapter.Id);
            }
            int? count = null;
            var processes = Process.GetProcesses();
            try { count = processes.Length; }
            finally { foreach (var process in processes) process.Dispose(); }
            return ids.Count == 0 ? new DashboardNetwork("", 0, 0, Stopwatch.GetTimestamp(), count)
                : new DashboardNetwork(string.Join("|", ids.OrderBy(s => s, StringComparer.Ordinal)), received, sent, Stopwatch.GetTimestamp(), count);
        }
        catch (Exception ex) when (ex is NetworkInformationException or System.ComponentModel.Win32Exception or OverflowException or InvalidOperationException)
        { return null; }
    }

    private static string? ReadChipset()
    {
        const uint presentEnumerator = 0x100 | 0x1; // CM_GETIDLIST_FILTER_PRESENT | ENUMERATOR
        var ids = new char[65536];
        return CM_Get_Device_ID_ListW("PCI", ids, (uint)ids.Length, presentEnumerator) == 0
            ? DashboardMetrics.Chipset(new string(ids).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            : null;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, uint length, uint flags);

    private static string? ReadRegistry(string key, string name)
    {
        try { using var reg = Registry.LocalMachine.OpenSubKey(key, writable: false); return (reg?.GetValue(name) as string)?.Trim(); }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return null; }
    }

    private static int? PhysicalCores()
    {
        uint bytes = 0;
        GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref bytes);
        if (bytes < 8 || bytes > 16 * 1024 * 1024) return null;
        uint capacity = bytes;
        IntPtr buffer = Marshal.AllocHGlobal((int)capacity);
        try
        {
            if (!GetLogicalProcessorInformationEx(0, buffer, ref bytes) || bytes > capacity) return null;
            int cores = 0, offset = 0;
            while (offset < bytes)
            {
                if (bytes - offset < 8) return null;
                int size = Marshal.ReadInt32(buffer, offset + 4);
                if (size < 8 || size > bytes - offset) return null;
                cores++;
                offset += size;
            }
            return cores > 0 ? cores : null;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static string? ReadMemoryType()
    {
        // RSMB RawSMBIOSData header is eight bytes; parse only memory-device type values.
        const uint provider = 0x52534D42;
        uint bytes = GetSystemFirmwareTable(provider, 0, IntPtr.Zero, 0);
        if (bytes < 8 || bytes > 16 * 1024 * 1024) return null;
        IntPtr buffer = Marshal.AllocHGlobal((int)bytes);
        try
        {
            uint read = GetSystemFirmwareTable(provider, 0, buffer, bytes);
            if (read < 8 || read > bytes) return null;
            byte[] raw = new byte[(int)read];
            Marshal.Copy(buffer, raw, 0, raw.Length);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(4, 4));
            if (length > raw.Length - 8) return null;
            return DashboardMetrics.MemoryType(raw.AsSpan(8, (int)length));
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll")] private static extern uint GetActiveProcessorCount(ushort group);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLogicalProcessorInformationEx(int relationship, IntPtr buffer, ref uint length);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetSystemFirmwareTable(uint provider, uint table, IntPtr buffer, uint bufferSize);
}
