using System.Runtime.InteropServices;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Services;

internal sealed record DashboardPerformance(double? Cpu, double? CpuClockMhz, double? Gpu, double? GpuMemoryUsed, long Sequence = 0);

internal sealed class DashboardPerformanceCounters : IDisposable
{
    private const uint FormatDouble = 0x200;
    private const uint NoCap = 0x8000;
    private const uint MoreData = 0x800007D2;
    private const int MaxBuffer = 16 * 1024 * 1024;
    private IntPtr _cpuQuery, _gpuQuery;
    private IntPtr _utility, _frequency, _gpuEngine, _gpuMemory;
    private long _sequence;
    private bool _warmCpu, _warmGpu;

    public DashboardPerformanceCounters()
    {
        if (PdhOpenQueryW(null, UIntPtr.Zero, out _cpuQuery) == 0)
        {
            _utility = Add(_cpuQuery, @"\Processor Information(_Total)\% Processor Utility");
            _frequency = Add(_cpuQuery, @"\Processor Information(_Total)\Processor Frequency");
        }
        else _cpuQuery = IntPtr.Zero;
        if (PdhOpenQueryW(null, UIntPtr.Zero, out _gpuQuery) == 0)
        {
            _gpuEngine = Add(_gpuQuery, @"\GPU Engine(*)\Utilization Percentage");
            _gpuMemory = Add(_gpuQuery, @"\GPU Adapter Memory(*)\Dedicated Usage");
        }
        else _gpuQuery = IntPtr.Zero;
    }

    public DashboardPerformance Sample(uint? luidHigh, uint? luidLow)
    {
        double? cpu = null, clock = null, gpu = null, gpuMemory = null;
        if (_cpuQuery != IntPtr.Zero && PdhCollectQueryData(_cpuQuery) == 0)
        {
            if (_warmCpu) cpu = Read(_utility, NoCap);
            clock = Read(_frequency, NoCap);
            _warmCpu = true;
        }
        else _warmCpu = false;

        if (_gpuQuery != IntPtr.Zero && PdhCollectQueryData(_gpuQuery) == 0)
        {
            if (luidHigh.HasValue && luidLow.HasValue)
            {
                if (_warmGpu)
                    gpu = DashboardMetrics.BusiestGpuEngine(ReadArray(_gpuEngine, NoCap), luidHigh.Value, luidLow.Value);
                gpuMemory = DashboardMetrics.DedicatedGpuMemory(ReadArray(_gpuMemory, NoCap), luidHigh.Value, luidLow.Value);
            }
            _warmGpu = true;
        }
        else _warmGpu = false;

        return new DashboardPerformance(cpu is >= 0 ? Math.Min(cpu.Value, 100) : null,
            clock is > 0 and < 20000 ? clock : null, gpu, gpuMemory, ++_sequence);
    }

    private static IntPtr Add(IntPtr query, string path)
        => PdhAddEnglishCounterW(query, path, UIntPtr.Zero, out IntPtr counter) == 0 ? counter : IntPtr.Zero;

    private static double? Read(IntPtr counter, uint extra)
    {
        if (counter == IntPtr.Zero || PdhGetFormattedCounterValue(counter, FormatDouble | extra, out _, out Value value) != 0)
            return null;
        return Valid(value) ? value.Number : null;
    }

    private static bool Valid(Value value)
        => value.Status is 0 or 1 && double.IsFinite(value.Number) && value.Number >= 0;

    private static IReadOnlyList<(string Name, double Value)> ReadArray(IntPtr counter, uint extra)
    {
        if (counter == IntPtr.Zero) return [];
        for (int attempt = 0; attempt < 2; attempt++)
        {
            uint bytes = 0;
            if (PdhGetFormattedCounterArrayW(counter, FormatDouble | extra, ref bytes, out _, IntPtr.Zero) != MoreData ||
                bytes == 0 || bytes > MaxBuffer) return [];
            uint capacity = bytes;
            IntPtr buffer = Marshal.AllocHGlobal((int)capacity);
            try
            {
                uint status = PdhGetFormattedCounterArrayW(counter, FormatDouble | extra, ref bytes, out uint count, buffer);
                if (status == MoreData) continue;
                int itemSize = Marshal.SizeOf<Item>();
                if (status != 0 || bytes > capacity || count > capacity / itemSize) return [];
                var items = new List<(string, double)>((int)count);
                for (int i = 0; i < count; i++)
                {
                    Item item = Marshal.PtrToStructure<Item>(IntPtr.Add(buffer, i * itemSize));
                    if (!Valid(item.Data)) continue;
                    long offset = item.Name.ToInt64() - buffer.ToInt64();
                    if (offset < 0 || offset >= capacity || offset % sizeof(char) != 0) continue;
                    int length = 0;
                    while (offset + (length + 1L) * sizeof(char) <= capacity &&
                           Marshal.ReadInt16(item.Name, length * sizeof(char)) != 0) length++;
                    if (offset + (length + 1L) * sizeof(char) > capacity) continue;
                    string? name = Marshal.PtrToStringUni(item.Name, length);
                    if (!string.IsNullOrEmpty(name)) items.Add((name, item.Data.Number));
                }
                return items;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        return [];
    }

    public void Dispose()
    {
        if (_cpuQuery != IntPtr.Zero) PdhCloseQuery(_cpuQuery);
        if (_gpuQuery != IntPtr.Zero) PdhCloseQuery(_gpuQuery);
        _cpuQuery = _gpuQuery = IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Value { public uint Status; public double Number; }
    [StructLayout(LayoutKind.Sequential)] private struct Item { public IntPtr Name; public Value Data; }
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, UIntPtr data, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, UIntPtr data, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
    [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out Value value);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bytes, out uint count, IntPtr buffer);
}
