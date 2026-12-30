namespace LumaToolKit.Core.Utilities;

public sealed class DashboardHistory
{
    private readonly Queue<double?> _samples;
    public DashboardHistory(int capacity)
    {
        if (capacity < 2) throw new ArgumentOutOfRangeException(nameof(capacity));
        Capacity = capacity;
        _samples = new Queue<double?>(capacity);
    }

    public int Capacity { get; }
    public double Maximum => _samples.Where(v => v.HasValue).Select(v => v!.Value).DefaultIfEmpty(0).Max();

    public void Add(double? value)
    {
        if (_samples.Count == Capacity) _samples.Dequeue();
        _samples.Enqueue(value is double v && double.IsFinite(v) && v >= 0 ? v : null);
    }

    public double?[] Snapshot() => _samples.ToArray();
    public void Clear() => _samples.Clear();
}

