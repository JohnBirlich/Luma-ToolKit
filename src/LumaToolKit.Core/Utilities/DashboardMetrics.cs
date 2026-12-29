namespace LumaToolKit.Core.Utilities;

public readonly record struct DashboardCpuTimes(ulong Idle, ulong Kernel, ulong User);

public static class DashboardMetrics
{
    public static double? CpuPercent(DashboardCpuTimes previous, DashboardCpuTimes current)
    {
        if (current.Idle < previous.Idle || current.Kernel < previous.Kernel || current.User < previous.User) return null;
        double idle = current.Idle - previous.Idle;
        double total = (double)(current.Kernel - previous.Kernel) + (current.User - previous.User);
        if (total <= 0 || idle > total) return null;
        return (total - idle) * 100.0 / total;
    }

    public static double? UsedPercent(ulong total, ulong available)
        => total == 0 || available > total ? null : (total - available) * 100.0 / total;

    // SMBIOS Type 17, Memory Device. Only records for populated sockets are considered.
    // Malformed or unknown firmware values stay unknown; no serial numbers are retained.
    public static string? MemoryType(ReadOnlySpan<byte> table)
    {
        var types = new SortedSet<string>(StringComparer.Ordinal);
        bool unknown = false;
        int offset = 0;
        while (offset + 4 <= table.Length)
        {
            int type = table[offset], length = table[offset + 1];
            if (length < 4 || length > table.Length - offset) return null;
            if (type == 127) break;
            if (type == 17 && length >= 19 && (table[offset + 12] != 0 || table[offset + 13] != 0))
            {
                string? name = table[offset + 18] switch
                {
                    0x0F => "SDRAM", 0x12 => "DDR", 0x13 => "DDR2", 0x18 => "DDR3",
                    0x1A => "DDR4", 0x1B => "LPDDR", 0x1C => "LPDDR2",
                    0x1D => "LPDDR3", 0x1E => "LPDDR4", 0x22 => "DDR5", 0x23 => "LPDDR5",
                    _ => null
                };
                if (name is null) unknown = true;
                else types.Add(name);
            }
            int next = offset + length;
            while (next + 1 < table.Length && (table[next] != 0 || table[next + 1] != 0)) next++;
            if (next + 1 >= table.Length) return null;
            offset = next + 2;
        }
        return unknown || types.Count == 0 ? null : string.Join(" / ", types);
    }
}
