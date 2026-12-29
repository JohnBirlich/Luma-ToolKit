using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using LumaToolKit.Core.Utilities;
using Microsoft.Win32;

namespace LumaToolKit.Services;

internal sealed record DashboardInventory(string? Cpu, int? Cores, int? Threads, string? Gpu, ulong? DedicatedVram,
    string? Windows, string? Version, string? MemoryType);
internal sealed record DashboardLive(double? Cpu, ulong? TotalRam, ulong? AvailableRam);
internal sealed record DashboardStorage(string? Volume, ulong? Total, ulong? Available);

internal sealed class SystemDashboardSampler
{
    private DashboardCpuTimes? _previousCpu;
    private readonly uint _threads = GetActiveProcessorCount(ushort.MaxValue);

    public DashboardLive ReadLive()
    {
        double? cpu = null;
        // GetSystemTimes is scoped to the calling processor group on >64 CPUs.
        if (_threads is > 0 and <= 64 && GetSystemTimes(out long idle, out long kernel, out long user) && idle >= 0 && kernel >= 0 && user >= 0)
        {
            var latest = new DashboardCpuTimes((ulong)idle, (ulong)kernel, (ulong)user);
            if (_previousCpu is { } previous) cpu = DashboardMetrics.CpuPercent(previous, latest);
            _previousCpu = latest;
        }
        else _previousCpu = null;

        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory) || memory.TotalPhys == 0 || memory.AvailPhys > memory.TotalPhys)
            return new DashboardLive(cpu, null, null);
        return new DashboardLive(cpu, memory.TotalPhys, memory.AvailPhys);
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
        var gpu = ReadGpu();
        return new DashboardInventory(cpu, PhysicalCores(), threads > 0 && threads <= int.MaxValue ? (int)threads : null,
            gpu.Name, gpu.Memory, os, version, ReadMemoryType());
    }

    public static DashboardStorage ReadStorage()
    {
        try
        {
            string? root = Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrEmpty(root)) return new DashboardStorage(null, null, null);
            var disk = new DriveInfo(root);
            if (!disk.IsReady) return new DashboardStorage(root, null, null);
            long total = disk.TotalSize, available = disk.AvailableFreeSpace;
            return total > 0 && available >= 0 && available <= total
                ? new DashboardStorage(root, (ulong)total, (ulong)available)
                : new DashboardStorage(root, null, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { return new DashboardStorage(null, null, null); }
    }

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

    // IDXGIFactory1::EnumAdapters1 (slot 12), IDXGIAdapter1::GetDesc1 (slot 10).
    // Only read-only adapter inventory; do not aggregate shared memory as dedicated VRAM.
    private static (string? Name, ulong? Memory) ReadGpu()
    {
        IntPtr factory = IntPtr.Zero;
        try
        {
            Guid iid = new("770AAE78-F26F-4DBA-A829-253C83D1B387");
            if (CreateDXGIFactory1(ref iid, out factory) < 0 || factory == IntPtr.Zero) return (null, null);
            var enumerate = Method<EnumAdapters1>(factory, 12);
            for (uint i = 0; i < 32; i++)
            {
                IntPtr adapter = IntPtr.Zero;
                try
                {
                    if (enumerate(factory, i, out adapter) < 0 || adapter == IntPtr.Zero) break;
                    if (Method<GetDesc1>(adapter, 10)(adapter, out AdapterDesc1 desc) < 0 || (desc.Flags & 2) != 0) continue;
                    if (string.IsNullOrWhiteSpace(desc.Description)) continue;
                    return (desc.Description.TrimEnd('\0', ' '), (ulong)desc.DedicatedVideoMemory);
                }
                finally { if (adapter != IntPtr.Zero) Marshal.Release(adapter); }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or COMException or ArgumentException) { }
        finally { if (factory != IntPtr.Zero) Marshal.Release(factory); }
        return (null, null);
    }

    private static T Method<T>(IntPtr obj, int slot) where T : Delegate
        => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size));

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string? Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int EnumAdapters1(IntPtr self, uint index, out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetDesc1(IntPtr self, out AdapterDesc1 desc);
    [DllImport("dxgi.dll", ExactSpelling = true)] private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);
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
