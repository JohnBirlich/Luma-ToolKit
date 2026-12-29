using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class ConfigRecoverySafetyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"luma-read-safety-{Guid.NewGuid():N}");
    private readonly PortablePathService _paths;
    private readonly FileLoggerService _logger;

    public ConfigRecoverySafetyTests()
    {
        string launcher = Path.Combine(_root, "PortableLauncher");
        Directory.CreateDirectory(launcher);
        _paths = new PortablePathService(launcher);
        _paths.EnsureLauncherDataDirectories();
        _logger = new FileLoggerService(_paths);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{ broken")]
    public void AppsInvalidDocumentIsNotReplacedByFallback(string malformed)
    {
        var service = new AppsConfigService(_paths, _logger);
        Assert.True(service.Save(new AppsConfig { Applications = [new AppEntry
        {
            Id = "test", Name = "Original", Path = "../Programs/Diagnostics/Test/Installer/test.exe"
        }] }, out _));
        string valid = File.ReadAllText(_paths.AppsConfigPath);
        File.WriteAllText(_paths.AppsConfigPath, malformed);
        ConfigLoadResult loaded = service.Load();
        Assert.False(loaded.Success);
        Assert.Equal("Original", Assert.Single(loaded.Config.Applications).Name);
        // Keep the last known list, but never save it over a damaged document.
        loaded.Config.Applications.Clear();
        Assert.False(service.Save(loaded.Config, out _));
        Assert.Equal(malformed, File.ReadAllText(_paths.AppsConfigPath));
        // A successful explicit reload of restored data makes saving possible again.
        File.WriteAllText(_paths.AppsConfigPath, valid);
        Assert.True(service.Load().Success);
        Assert.True(service.Save(service.Load().Config, out _));
    }

    [Fact]
    public void AppsMissingAfterValidReadDoesNotBecomeNewEmptyCatalog()
    {
        var service = new AppsConfigService(_paths, _logger);
        Assert.True(service.Save(new AppsConfig { Applications = [new AppEntry { Id = "a", Name = "Original", Path = "../Programs/Diagnostics/A/Installer/a.exe" }] }, out _));
        string valid = File.ReadAllText(_paths.AppsConfigPath);
        File.Delete(_paths.AppsConfigPath);
        Assert.False(service.Load().Success);
        Assert.False(service.Save(new AppsConfig(), out _));
        Assert.False(File.Exists(_paths.AppsConfigPath));
        File.WriteAllText(_paths.AppsConfigPath, valid);
        Assert.True(service.Load().Success);
    }

    [Fact]
    public void SettingsTransientReadFailurePreservesLastGoodAndBlocksSave()
    {
        var service = new SettingsService(_paths, _logger);
        Assert.True(service.Save(new LauncherSettings { SortAscending = false }, out _));
        string valid = File.ReadAllText(_paths.SettingsPath);
        // A directory at the JSON path simulates an inaccessible/invalid file, independent of OS ACLs.
        File.Delete(_paths.SettingsPath);
        Directory.CreateDirectory(_paths.SettingsPath);
        Assert.False(service.Load().SortAscending);
        Assert.False(service.Save(new LauncherSettings(), out _));
        Assert.True(Directory.Exists(_paths.SettingsPath));
        Directory.Delete(_paths.SettingsPath);
        File.WriteAllText(_paths.SettingsPath, valid);
        Assert.False(service.Load().SortAscending);
        Assert.True(service.Save(new LauncherSettings(), out _));
    }

    [Fact]
    public void SourcesAndProfilesDisallowSavingAfterParseFailureAndOnDirectSave()
    {
        var sources = new SourcesService(_paths, _logger);
        var profiles = new ProfilesService(_paths, _logger);
        File.WriteAllText(_paths.SourcesConfigPath, "{}");
        File.WriteAllText(_paths.ProfilesConfigPath, "null");
        Assert.False(sources.Save(new SourcesConfig(), out _));
        Assert.False(profiles.Save(profiles.CreateDefaultConfig(), out _));
        Assert.Empty(sources.Load(out string? warning).Sources);
        Assert.NotNull(warning);
        Assert.NotEmpty(profiles.Load().Profiles);
        Assert.False(sources.Save(new SourcesConfig(), out _));
        Assert.False(profiles.Save(profiles.CreateDefaultConfig(), out _));
        Assert.Equal("{}", File.ReadAllText(_paths.SourcesConfigPath));
        Assert.Equal("null", File.ReadAllText(_paths.ProfilesConfigPath));
    }

    [Fact]
    public void AppSavePreservesSeparateInstallerAndPortableVariantsAndTheirMetadata()
    {
        var service = new AppsConfigService(_paths, _logger);
        var input = new AppEntry
        {
            Id = "custom-adb",
            Name = "ADB AppControl",
            ProgramType = "Installer",
            MainExecutable = "../Programs/AndroidTools/ADB AppControl/Installer/ADBAppControl.exe",
            Variants = [new AppVariant
            {
                ProgramType = "portable",
                Path = "..\\Programs\\AndroidTools\\ADB AppControl\\Portable",
                MainExecutable = "..\\Programs\\AndroidTools\\ADB AppControl\\Portable\\ADBAppControl.exe",
                Label = " USB ", Arguments = " /portable ", RunAsAdmin = false
            }]
        };
        Assert.True(service.Save(new AppsConfig { Applications = [input] }, out _));
        var loaded = Assert.Single(service.Load().Config.Applications);
        var variant = Assert.Single(loaded.Variants);
        Assert.Equal("Portable", variant.ProgramType);
        Assert.Equal("../Programs/AndroidTools/ADB AppControl/Portable/ADBAppControl.exe", variant.MainExecutable);
        Assert.Equal("USB", variant.Label);
        Assert.Equal("/portable", variant.Arguments);
        Assert.False(variant.RunAsAdmin);
        Assert.Equal(2, loaded.GetEffectiveVariants().Count);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
