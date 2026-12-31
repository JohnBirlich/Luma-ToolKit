using System.Management;

namespace LumaToolKit.Services;

internal static class DashboardDisks
{
    internal sealed record Disk(string Model,ushort? Health,int? Celsius);
    internal static Disk[] Read()
    {
        const string scope = @"root\Microsoft\Windows\Storage";
        var temperatures = new Dictionary<string,int>();
        try
        {
            using var search = new ManagementObjectSearcher(scope,"SELECT DeviceId,Temperature FROM MSFT_StorageReliabilityCounter");
            search.Options.Timeout = TimeSpan.FromSeconds(4);
            using var rows = search.Get();
            foreach (ManagementBaseObject row in rows)
            using (row)
                if (row["DeviceId"] is string key && int.TryParse(row["Temperature"]?.ToString(),out int t) && t is > 0 and < 130)
                    temperatures[key] = t;
        }
        catch (Exception) { /* Many non-admin storage providers hide reliability counters. */ }
        var result = new List<Disk>();
        using var models = new ManagementObjectSearcher(scope,"SELECT DeviceId,FriendlyName,HealthStatus FROM MSFT_PhysicalDisk");
        models.Options.Timeout = TimeSpan.FromSeconds(4);
        using var disks = models.Get();
        foreach (ManagementBaseObject disk in disks)
        using (disk)
        {
            int? heat = disk["DeviceId"] is string key && temperatures.TryGetValue(key,out var t) ? t : null;
            result.Add(new(disk["FriendlyName"]?.ToString() ?? "—",disk["HealthStatus"] as ushort?,heat));
        }
        return result.ToArray();
    }
}
