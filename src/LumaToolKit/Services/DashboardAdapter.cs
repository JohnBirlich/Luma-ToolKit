using System.Runtime.InteropServices;

namespace LumaToolKit.Services;

internal static class DashboardAdapter
{
    internal sealed record Gpu(string Name, ulong Memory, uint High, uint Low)
    {
        public override string ToString() => $"{Name} • {Low:X}";
    }

    // IDXGIFactory1::EnumAdapters1 (slot 12), IDXGIAdapter1::GetDesc1 (slot 10).
    // Only read-only adapter inventory; do not aggregate shared memory as dedicated VRAM.
    internal static (string? Name, ulong? Memory, uint? LuidHigh, uint? LuidLow) ReadGpu()
    {
        var first = Enumerate().FirstOrDefault();
        return first == null ? (null,null,null,null) : (first.Name,first.Memory,first.High,first.Low);
    }

    internal static IReadOnlyList<Gpu> Enumerate()
    {
        var devices = new List<Gpu>();
        IntPtr factory = IntPtr.Zero;
        try
        {
            Guid iid = new("770AAE78-F26F-4DBA-A829-253C83D1B387");
            if (CreateDXGIFactory1(ref iid, out factory) < 0 || factory == IntPtr.Zero) return devices;
            var enumerate = Method<EnumAdapters1>(factory, 12);
            for (uint i = 0; i < 32; i++)
            {
                IntPtr adapter = IntPtr.Zero;
                try
                {
                    if (enumerate(factory, i, out adapter) < 0 || adapter == IntPtr.Zero) break;
                    if (Method<GetDesc1>(adapter, 10)(adapter, out AdapterDesc1 desc) < 0 || (desc.Flags & 3) != 0) continue;
                    if (string.IsNullOrWhiteSpace(desc.Description)) continue;
                    devices.Add(new(desc.Description.TrimEnd('\0', ' '), (ulong)desc.DedicatedVideoMemory, unchecked((uint)desc.LuidHigh), desc.LuidLow));
                }
                finally { if (adapter != IntPtr.Zero) Marshal.Release(adapter); }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or COMException or ArgumentException) { }
        finally { if (factory != IntPtr.Zero) Marshal.Release(factory); }
        return devices;
    }

    private static T Method<T>(IntPtr obj, int slot) where T : Delegate
        => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size));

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
}
