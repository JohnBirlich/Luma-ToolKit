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

    // Intel 7 Series / C216 PCH specification update, D31:F0 LPC, pp. 12–13.
    public static string? Chipset(IEnumerable<string> presentPciIds)
    {
        string? result = null;
        foreach (var id in presentPciIds)
        {
            const string prefix = @"PCI\VEN_8086&DEV_";
            if (!id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                id.Length <= prefix.Length + 4 || id[prefix.Length + 4] is not ('&' or '\\')) continue;
            string? model = id.Substring(prefix.Length, 4).ToUpperInvariant() switch
            {
                "1E47" => "Q77", "1E48" => "Q75", "1E49" => "B75", "1E44" => "Z77",
                "1E46" => "Z75", "1E4A" => "H77", "1E53" => "C216", "1E55" => "QM77",
                "1E58" => "UM77", "1E57" => "HM77", "1E59" => "HM76", "1E5D" => "HM75",
                "1E5E" => "HM70", "1E56" => "QS77", "1E5F" => "NM70", _ => null
            };
            if (model is null) continue;
            if (result != null && result != model) return null;
            result = model;
        }
        return result is null ? null : $"Intel {result}";
    }

    public static bool IsCoreTemperature(string name)
    {
        // Exclude "CPU Core #1 Distance to TjMax" (thermal headroom).
        foreach (string prefix in new[] { "CPU Core #", "Core #" })
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                name.Length > prefix.Length && name[prefix.Length..].All(char.IsAsciiDigit)) return true;
        return false;
    }

    public static double? UsedPercent(ulong total, ulong available)
        => total == 0 || available > total ? null : (total - available) * 100.0 / total;

    public static double? Rate(ulong previous, ulong current, double elapsedSeconds)
        => current < previous || !double.IsFinite(elapsedSeconds) || elapsedSeconds <= 0
            ? null : (current - previous) / elapsedSeconds;

    public static double? BusiestGpuEngine(IEnumerable<(string Name, double Value)> values, uint high, uint low)
    {
        string prefix = $"luid_0x{high:X8}_0x{low:X8}_phys_";
        var totals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in values)
        {
            if (!double.IsFinite(value) || value < 0 || !name.StartsWith("pid_", StringComparison.OrdinalIgnoreCase)) continue;
            int start = name.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (start < 0) continue;
            string engine = name[start..];
            if (!engine.Contains("_eng_", StringComparison.OrdinalIgnoreCase)) continue;
            // Group processes by the same physical GPU engine; select the busiest engine.
            totals[engine] = totals.GetValueOrDefault(engine) + value;
        }
        return totals.Count > 0 ? Math.Clamp(totals.Values.Max(), 0, 100) : null;
    }

    public static double? DedicatedGpuMemory(IEnumerable<(string Name, double Value)> values, uint high, uint low)
    {
        string prefix = $"luid_0x{high:X8}_0x{low:X8}_phys_";
        var matching = values.Where(v => v.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            double.IsFinite(v.Value) && v.Value >= 0).ToArray();
        return matching.Length == 1 ? matching[0].Value : null;
    }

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
