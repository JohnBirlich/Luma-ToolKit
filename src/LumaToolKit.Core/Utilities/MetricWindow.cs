using System.Text.Json;

namespace LumaToolKit.Core.Utilities;

public sealed record MetricPoint(DateTimeOffset Utc,double? Cpu,double? Gpu,double? Ram,double? Received,double? Sent);

public sealed class MetricWindow
{
    private readonly Queue<MetricPoint> _points = new();
    public void Add(MetricPoint point)
    {
        if (_points.TryPeek(out var head) && point.Utc < head.Utc) _points.Clear();
        _points.Enqueue(point);
        while (_points.Count > 1024 || point.Utc - _points.Peek().Utc > TimeSpan.FromMinutes(15)) _points.Dequeue();
    }

    public void Clear() => _points.Clear();

    public MetricPoint[] Since(DateTimeOffset now,int seconds) => _points.Where(p=>p.Utc <= now &&
        now-p.Utc <= TimeSpan.FromSeconds(seconds)).ToArray();

    public static string Export(MetricPoint[] points,bool csv) => csv ?
        "utc,cpu_pct,gpu_pct,ram_pct,rx_bytes_s,tx_bytes_s\n" + string.Join("\n",points.Select(p =>
            FormattableString.Invariant($"{p.Utc:O},{p.Cpu},{p.Gpu},{p.Ram},{p.Received},{p.Sent}"))) :
        JsonSerializer.Serialize(points,new JsonSerializerOptions{WriteIndented=true});
}
