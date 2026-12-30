using Xunit;
namespace LumaToolKit.Tests;

public sealed class DashboardHardwareConsentTests
{
    [Fact]
    public void AutomaticSensorStartRequiresInstalledDriverAndIsAttemptedOnlyOnce()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "LumaToolKit"))) root = root.Parent;
        Assert.NotNull(root);
        string app = Path.Combine(root!.FullName, "src", "LumaToolKit");
        string service = File.ReadAllText(Path.Combine(app, "Services", "DashboardHardwareSensors.cs"));
        string dashboard = File.ReadAllText(Path.Combine(app, "Views", "Pages", "SystemDashboard.xaml.cs"));
        Assert.Contains("if (!DriverInstalled) throw", service);
        Assert.Contains("if (!DashboardHardwareSensors.DriverInstalled)", dashboard);
        Assert.Contains("if (!_hardwareAutoStartAttempted)", dashboard);
        Assert.Contains("_hardwareAutoStartAttempted = true;", dashboard);
        Assert.Contains("StartHardware(automatic: true);", dashboard);
        Assert.Contains("if (automatic) return;", dashboard);
        Assert.DoesNotContain("MessageBoxResult.Yes", dashboard);
        string pause = dashboard[dashboard.IndexOf("private void Stop()", StringComparison.Ordinal)..
            dashboard.IndexOf("private void EnsureSamplingWorker()", StringComparison.Ordinal)];
        Assert.DoesNotContain("StopHardware();", pause);
        Assert.Contains("_owner.Closed += OnOwnerClosed;", dashboard);
        Assert.Contains("StopHardware();", dashboard);
        Assert.Contains("throw new PawnAccessDeniedException()", service);
        Assert.True(service.IndexOf("throw new PawnAccessDeniedException()", StringComparison.Ordinal)
            < service.IndexOf("_computer.Open()", StringComparison.Ordinal));
        Assert.Contains("catch (DashboardHardwareSensors.PawnAccessDeniedException)", dashboard);
        string session = File.ReadAllText(Path.Combine(app, "Services", "DashboardSensorSession.cs"));
        string helper = File.ReadAllText(Path.Combine(root.FullName, "src", "LTK.Sensors", "Program.cs"));
        Assert.Contains("PipeDirection.In", session);
        Assert.Contains("PipeOptions.CurrentUserOnly", session);
        Assert.Contains("IsExpectedImage(pid, secureImage)", session);
        Assert.Contains("QueryFullProcessImageName", session);
        Assert.Contains("SpecialFolder.ProgramFiles", session);
        Assert.Contains("DOTNET_BUNDLE_EXTRACT_BASE_DIR", session);
        Assert.Contains("SetAccessRuleProtection($true, $false)", session);
        Assert.Contains("ComputeHash($stream)", session);
        Assert.Contains("-NoLogo -NoProfile -NonInteractive", session);
        Assert.Contains("PipeDirection.Out", helper);
        Assert.Contains("TokenImpersonationLevel.Anonymous", helper);
        Assert.DoesNotContain("Process.Start(", helper);
        Assert.DoesNotContain("runas", dashboard);
        Assert.Contains("SetHardwareReadings(null);", dashboard);
        Assert.DoesNotContain("SensorType.Power, 0,", service);
        Assert.DoesNotContain("SensorType.Clock, 0,", service);
        Assert.DoesNotContain("Process.Start(", service);
        Assert.DoesNotContain(".SetValue(", service);
    }
}
