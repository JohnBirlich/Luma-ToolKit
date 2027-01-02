using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class ProgramScannerServiceTests : IDisposable
{
    private readonly string _usbRoot;
    private readonly PortablePathService _paths;

    public ProgramScannerServiceTests()
    {
        _usbRoot = Path.Combine(Path.GetTempPath(), $"hasberd-scan-test-{Guid.NewGuid():N}");
        string launcherDir = Path.Combine(_usbRoot, "PortableLauncher");
        Directory.CreateDirectory(launcherDir);
        _paths = new PortablePathService(launcherDir);
    }

    [Theory]
    [InlineData(".MSI")]
    [InlineData(".MsIx")]
    [InlineData(".MSIXBUNDLE")]
    [InlineData(".AppInstaller")]
    [InlineData(".appx")]
    [InlineData(".appxbundle")]
    public void WindowsPackages_AreVisibleInPickerScanCatalogAndAvailability(string extension)
    {
        Assert.Contains("*" + extension.ToLowerInvariant(),
            LumaToolKit.Core.Utilities.WindowsProgramFiles.PickerPattern.Split(';'));
        string app = Path.Combine(_paths.ProgramsDirectory, extension == ".MSI" ? "Other" : "Diagnostics", "Sample");
        string file = Path.Combine(app, "Sample" + extension);
        Directory.CreateDirectory(app);
        File.WriteAllText(file, "inert fixture");
        var scanner = new ProgramScannerService(_paths);
        var found = Assert.Single(scanner.ScanProgramsDirectory([]));
        Assert.Equal(ProgramType.Installer, found.SuggestedProgramType);
        Assert.Equal(file, found.FullPath);
        var entry = Assert.Single(ProgramsFolderCatalog.DiscoverUnregisteredFolders(
            _paths.ProgramsDirectory, [], _paths.TryResolvePath, path => _paths.ToPortablePath(path).Path));
        Assert.Equal(ProgramType.Installer, entry.ParsedProgramType);
        var availability = new AppAvailabilityService(_paths);
        Assert.Equal(file, availability.Inspect(entry, false).InstallerExecutablePath);
        Assert.Empty(scanner.ScanProgramsDirectory([entry]));
        string folder = Directory.CreateDirectory(Path.Combine(app, "Installer")).FullName;
        string nested = Path.Combine(folder, Path.GetFileName(file));
        File.Move(file, nested);
        Directory.CreateDirectory(Path.Combine(app, "Portable"));
        entry = Assert.Single(ProgramsFolderCatalog.DiscoverUnregisteredFolders(
            _paths.ProgramsDirectory, [], _paths.TryResolvePath, path => _paths.ToPortablePath(path).Path));
        Assert.Equal(ProgramType.Installer, entry.ParsedProgramType);
        File.WriteAllText(Path.Combine(folder, "Runtime.exe"), "inert fixture");
        Assert.Equal(nested, availability.Inspect(entry, false).InstallerExecutablePath);
        File.WriteAllText(Path.Combine(folder, "Sample.exe"), "inert fixture");
        Assert.False(availability.Inspect(entry, false).IsPrimaryAvailable);
        var diagnostics = new UsbCatalogDiagnostics(_paths);
        var ambiguous = Assert.Single(diagnostics.Scan([entry], false).Matches);
        Assert.Equal(UsbMatchState.NeedsSelection, ambiguous.State);
        Assert.Contains(ambiguous.Candidates, c => c.FullPath == nested);

        // A saved entry has its own ID. Diagnostics rebuilds folder-* entries from disk.
        entry.Id = "user-sample";
        entry.MainExecutable = _paths.ToPortablePath(nested).Path;
        Assert.Equal(nested, availability.Inspect(entry, false).ResolvedPrimaryExecutable);
        var row = Assert.Single(diagnostics.Scan([entry], false).Matches);
        Assert.Equal(UsbMatchState.Exact, row.State);
        File.Delete(nested);
        Assert.False(availability.Inspect(entry, false).IsPrimaryAvailable);
        var replacement = Assert.Single(diagnostics.Scan([entry], false).Matches);
        Assert.Equal(UsbMatchState.NeedsSelection, replacement.State);
        Assert.Contains(replacement.Candidates, c => c.FullPath.EndsWith("Sample.exe"));
    }

    [Fact]
    public void PackageDiscovery_DoesNotIncludeShortcutsScriptsOrPartialFiles()
    {
        string folder = Directory.CreateDirectory(Path.Combine(_paths.ProgramsDirectory, "Diagnostics", "Demo", "Installer")).FullName;
        foreach (var ext in new[] { ".appinstaller.tmp", ".msi.part", ".lnk", ".cmd", ".dll", ".url" })
            File.WriteAllText(Path.Combine(folder, "Demo" + ext), "inert fixture");
        Assert.Empty(new ProgramScannerService(_paths).ScanProgramsDirectory([]));
    }

    [Fact]
    public void ScanProgramsDirectory_FindsNewExesAndSkipsRegisteredAndHelpers()
    {
        string sevenZipDir = Path.Combine(_paths.ProgramsDirectory, "Archives", "7-Zip");
        string cpuzDir = Path.Combine(_paths.ProgramsDirectory, "Diagnostics", "CPU-Z");
        string cacheDir = Path.Combine(_paths.ProgramsDirectory, "Browsers", "Firefox", "cache");

        Directory.CreateDirectory(sevenZipDir);
        Directory.CreateDirectory(cpuzDir);
        Directory.CreateDirectory(cacheDir);

        File.WriteAllBytes(Path.Combine(sevenZipDir, "7zFM.exe"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(sevenZipDir, "uninstall.exe"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(cpuzDir, "cpuz_x64.exe"), [1, 2, 3, 4]);
        File.WriteAllBytes(Path.Combine(cacheDir, "cached.exe"), [1, 2]);

        var existing = new[]
        {
            new AppEntry
            {
                Name = "7-Zip",
                Category = "Archives",
                Path = "../Programs/Archives/7-Zip/7zFM.exe"
            }
        };

        var scanner = new ProgramScannerService(_paths);
        var discovered = scanner.ScanProgramsDirectory(existing);

        Assert.Single(discovered);
        Assert.Equal("Diagnostics", discovered[0].SuggestedCategory);
        Assert.Equal("../Programs/Diagnostics/CPU-Z/cpuz_x64.exe", discovered[0].RelativePath);
        Assert.Equal(4, discovered[0].FileSizeBytes);
    }

    [Fact]
    public void ScanProgramsDirectory_ReturnsEmptyWhenFolderMissing()
    {
        var scanner = new ProgramScannerService(_paths);
        Assert.Empty(scanner.ScanProgramsDirectory([]));
    }

    public void Dispose()
    {
        if (Directory.Exists(_usbRoot))
        {
            Directory.Delete(_usbRoot, recursive: true);
        }
    }
}
