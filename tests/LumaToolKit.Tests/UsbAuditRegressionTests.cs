using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class UsbAuditRegressionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "luma-usb-audit-" + Guid.NewGuid().ToString("N"));
    private readonly PortablePathService _paths;

    public UsbAuditRegressionTests()
    {
        string launcher = Path.Combine(_root, "PortableLauncher");
        Directory.CreateDirectory(launcher);
        _paths = new PortablePathService(launcher);
    }

    private string Put(string relative)
    {
        string file = Path.Combine(_paths.ActiveStorageRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, [0x4D, 0x5A, 0x01]);
        return file;
    }

    private static AppEntry Entry(string id, string path, ProgramType type) => new()
    {
        Id = id, Name = id, Path = "../" + path, MainExecutable = "../" + path, ProgramType = type.ToString()
    };

    [Fact]
    public void OfficeSetupNeverResolvesOtherApplicationOrOfficeServicePack()
    {
        var entry = Entry("office-pro-plus", "Programs/Productivity/Office Pro Plus 2007/Installer/setup.exe", ProgramType.Package);
        string other = Put("Programs/Storage/MiniTool Partition Wizard/Installer/setup.exe");
        string otherOffice = Put("Programs/Productivity/Office Pro Plus 2016/Installer/setup.exe");
        Put("Programs/Productivity/Office Pro Plus 2007/Installer/office2007sp3-kb2526086-fullfile-en-us.exe");
        string? resolved = _paths.TryResolvePath(entry.MainExecutable);
        Assert.NotEqual(other, resolved);
        Assert.NotEqual(otherOffice, resolved);
        Assert.False(File.Exists(resolved));
        var snap = new AppAvailabilityService(_paths).Inspect(entry, false);
        Assert.False(snap.IsPrimaryAvailable);
        Assert.False(snap.HasInstaller);
        Assert.Null(snap.ResolvedPrimaryExecutable);
        var launch = new ProgramLauncherService(_paths, new FileLoggerService(_paths)).Launch(entry);
        Assert.False(launch.IsSuccess);
        Assert.Equal(LaunchStatus.FileNotFound, launch.Status);
    }

    [Fact]
    public void VersionedInstallerAndIdenticalPortableBasenameStaySeparate()
    {
        var entry = Entry("adb-appcontrol", "Programs/AndroidTools/ADB AppControl/Installer/ADBAppControl.exe", ProgramType.Installer);
        UsbHierarchyCatalog.NormalizeKnownStockPaths(entry);
        string installer = Put("Programs/AndroidTools/ADB AppControl/Installer/ADBAppControl-1.8.6-setup.exe");
        string portable = Put("Programs/AndroidTools/ADB AppControl/Portable/ADBAppControl.exe");
        var service = new AppAvailabilityService(_paths);
        var snap = service.Inspect(entry, false);
        Assert.Equal(installer, snap.InstallerExecutablePath);
        Assert.Equal(portable, snap.PortableExecutablePath);
        Assert.Equal(installer, snap.ResolvedPrimaryExecutable);
        File.Delete(installer);
        snap = service.Inspect(entry, false);
        Assert.Null(snap.ResolvedPrimaryExecutable);
        Assert.Null(snap.InstallerExecutablePath);
        Assert.Equal(portable, snap.PortableExecutablePath);
    }

    [Fact]
    public void MultipleVersionedCandidatesAreNotSilentlyRankedBySize()
    {
        var entry = Entry("gpu-z", "Programs/Diagnostics/GPU-Z/Portable/GPU-Z.exe", ProgramType.Portable);
        Put("Programs/Diagnostics/GPU-Z/Portable/GPU-Z_ASUS_ROG_2.68.0.exe");
        Put("Programs/Diagnostics/GPU-Z/Portable/GPU-Z_2.72.0.exe");
        var service = new AppAvailabilityService(_paths);
        Assert.False(service.Inspect(entry, false).IsPrimaryAvailable);
        string exact = Put("Programs/Diagnostics/GPU-Z/Portable/GPU-Z.exe");
        Assert.Equal(exact, service.Inspect(entry, false).ResolvedPrimaryExecutable);
    }

    [Fact]
    public void RepairUsesSelectedRootAndDoesNotRecreateRetiredStockFolders()
    {
        string selected = Path.Combine(_root, "selected");
        Directory.CreateDirectory(selected);
        _paths.SetExternalStorageRoot(selected);
        var occt = Entry("occt", "Programs/Benchmarks/OCCT/Installer/OCCT.exe", ProgramType.Installer);
        var retired = Entry("cinebench", "Programs/Benchmarks/Cinebench/Portable/Cinebench.exe", ProgramType.Package);
        var custom = Entry("custom-cinebench", "Programs/Benchmarks/Cinebench/Portable/my-custom.exe", ProgramType.Portable);
        var service = new DriveMonitorService(_paths, new FileLoggerService(_paths));
        Assert.False(Directory.Exists(_paths.ProgramsDirectory));
        var initial = service.GetStatus(true);
        Assert.True(initial.IsAvailable);
        Assert.False(Directory.Exists(_paths.ProgramsDirectory));
        Assert.True(service.EnsureUsbFolderStructure(out var error) > 0);
        Assert.Null(error);
        Assert.True(Directory.Exists(Path.Combine(selected, "Programs", "Diagnostics", "OCCT")));
        Assert.False(Directory.Exists(Path.Combine(_root, "Programs")));
        Assert.False(Directory.Exists(Path.Combine(selected, "Programs", "Benchmarks", "OCCT")));
        var expected = _paths.GetExpectedUsbRelativeFolders([occt, retired, custom]);
        Assert.DoesNotContain("Programs/Benchmarks/OCCT/Installer", expected);
        Assert.Contains("Programs/Benchmarks/Cinebench/Portable", expected);
        Assert.DoesNotContain("Programs/Benchmarks/Cinebench/Portable", _paths.GetExpectedUsbRelativeFolders([retired]));
        Assert.Equal(0, service.EnsureUsbFolderStructure(out error));
        Assert.Null(error);
    }

    [Fact]
    public void LegacyStockPathMigrationDoesNotChangeCustomProgramOrFiles()
    {
        string legacy = Put("Programs/Storage/H2testw/Portable/h2testw.exe");
        var app = Entry("h2testw", "Programs/Storage/H2testw/Portable/h2testw.exe", ProgramType.Portable);
        var custom = Entry("custom", "Programs/Storage/H2testw/Portable/h2testw.exe", ProgramType.Portable);
        UsbHierarchyCatalog.NormalizeKnownStockPaths(app);
        UsbHierarchyCatalog.NormalizeKnownStockPaths(custom);
        Assert.Equal("../Programs/Diagnostics/H2testw/Portable/h2testw.exe", app.MainExecutable);
        Assert.Equal("../Programs/Storage/H2testw/Portable/h2testw.exe", custom.MainExecutable);
        Assert.Equal(legacy, _paths.TryResolvePath(app.MainExecutable));
        Assert.True(File.Exists(legacy));
        Assert.False(Directory.Exists(Path.Combine(_paths.ProgramsDirectory, "Diagnostics")));
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }
}
