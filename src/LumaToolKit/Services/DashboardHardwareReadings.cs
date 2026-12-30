namespace LumaToolKit.Services;

internal sealed record DashboardHardwareReadings(double? CpuTemperature, double? CpuFan, double? CpuVoltage,
    double? CpuPower, double? GpuTemperature, double? GpuClock, double? GpuFan, double? GpuVoltage,
    double? GpuPower, double? BoardTemperature)
{
    public bool HasReadings => new[] { CpuTemperature, CpuFan, CpuVoltage, CpuPower, GpuTemperature,
        GpuClock, GpuFan, GpuVoltage, GpuPower, BoardTemperature }.Any(value => value.HasValue);

    // Fixed-size local protocol. NaN represents an absent reading, including during warm-up.
    public const int FrameSize = 10 * sizeof(double);

    public byte[] Encode()
    {
        double?[] values = [CpuTemperature, CpuFan, CpuVoltage, CpuPower, GpuTemperature,
            GpuClock, GpuFan, GpuVoltage, GpuPower, BoardTemperature];
        var frame = new byte[FrameSize];
        for (int i = 0; i < values.Length; i++)
            BitConverter.TryWriteBytes(frame.AsSpan(i * sizeof(double)), values[i] ?? double.NaN);
        return frame;
    }

    public static DashboardHardwareReadings Decode(byte[] frame)
    {
        if (frame.Length != FrameSize) throw new ArgumentException(nameof(frame));
        double? Get(int index, double min, double max)
        {
            double value = BitConverter.ToDouble(frame, index * sizeof(double));
            return value >= min && value <= max ? value : null;
        }
        return new(Get(0, -40, 150), Get(1, 0, 100000), Get(2, 0.05, 5), Get(3, 0.05, 2000),
            Get(4, -40, 150), Get(5, 1, 20000), Get(6, 0, 100000), Get(7, 0.05, 5),
            Get(8, 0.05, 2000), Get(9, -40, 150));
    }
}
