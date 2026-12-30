using System.IO.Pipes;
using System.Security.Principal;
using LumaToolKit.Services;

// No commands, paths, sensor selectors or driver modules are accepted from the caller.
if (args.Length != 1 || !Guid.TryParseExact(args[0], "N", out var session)) return 1;
try
{
    using var pipe = new NamedPipeClientStream(".", $"LTK.Sensors.{session:N}", PipeDirection.Out,
        PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
    await pipe.ConnectAsync(5000);
    using var sensors = new DashboardHardwareSensors();
    sensors.Open();
    string? gpu = DashboardAdapter.ReadGpu().Name;
    var hp = new HpSensors();
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
    do
    {
        var values = hp.Supplement(sensors.Read(gpu));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await pipe.WriteAsync(values.Encode(), timeout.Token);
    }
    while (await timer.WaitForNextTickAsync());
    return 0;
}
catch (IOException) { return 0; } // Dashboard closed the session.
catch (Exception) { return 2; }
