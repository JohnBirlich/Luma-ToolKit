using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class ProgramsFolderCatalogTests : IDisposable
{
    private readonly string _programsRoot = Path.Combine(Path.GetTempPath(), $"luma-programs-catalog-{Guid.NewGuid():N}");

    [Fact]
    public void DiscoversApplicationFoldersWithoutRequiringAnExeAndKeepsCanonicalCategory()
    {
        string portable = Path.Combine(_programsRoot, "Browsers", "Portable Browser", "Portable");
        string package = Path.Combine(_programsRoot, "AI", "Local Model", "Package");
        Directory.CreateDirectory(portable);
        Directory.CreateDirectory(package);

        IReadOnlyList<AppEntry> result = ProgramsFolderCatalog.DiscoverUnregisteredFolders(
            _programsRoot,
            [],
            path => path,
            path => path);

        Assert.Equal(2, result.Count);
        AppEntry browser = Assert.Single(result, entry => entry.Name == "Portable Browser");
        Assert.Equal("Browsers", browser.Category);
        Assert.Equal("Portable", browser.ProgramType);
        Assert.True(browser.IsBrowser);
        Assert.Equal(Path.Combine(_programsRoot, "Browsers", "Portable Browser"), browser.Path);
        Assert.All(result, entry => Assert.StartsWith("folder-", entry.Id));
    }

    [Fact]
    public void DoesNotDuplicateRegisteredApplicationAndIgnoresUnknownCategoryFolders()
    {
        string app = Path.Combine(_programsRoot, "Archives", "7-Zip");
        Directory.CreateDirectory(app);
        Directory.CreateDirectory(Path.Combine(_programsRoot, "UnknownCategory", "Not a catalog category"));
        var registered = new AppEntry
        {
            Id = "7zip",
            Name = "7-Zip",
            Category = "Archives",
            Path = app
        };

        IReadOnlyList<AppEntry> result = ProgramsFolderCatalog.DiscoverUnregisteredFolders(
            _programsRoot,
            [registered],
            path => path,
            path => path);

        Assert.Empty(result);
    }

    [Fact]
    public void FolderIdentitySurvivesDriveRootChange()
    {
        string first = Path.Combine(_programsRoot, "first", "Programs");
        string second = Path.Combine(_programsRoot, "second", "Programs");
        Directory.CreateDirectory(Path.Combine(first, "Diagnostics", "Unregistered App", "Portable"));
        Directory.CreateDirectory(Path.Combine(second, "Diagnostics", "Unregistered App", "Portable"));
        var a = Assert.Single(ProgramsFolderCatalog.DiscoverUnregisteredFolders(first, [], p => p, p => p));
        var b = Assert.Single(ProgramsFolderCatalog.DiscoverUnregisteredFolders(second, [], p => p, p => p));
        Assert.Equal(a.Id, b.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StockAliasDoesNotDuplicateDeclaredFolderButKeepsIndependentCopies(bool canonicalExists)
    {
        string launcher = Path.Combine(_programsRoot, "PortableLauncher");
        Directory.CreateDirectory(launcher);
        var paths = new PortablePathService(launcher);
        string canonical = Path.Combine(paths.ProgramsDirectory, "Diagnostics", "OCCT", "OCCT.exe");
        string legacy = Path.Combine(paths.ProgramsDirectory, "Benchmarks", "OCCT", "Installer", "OCCT.exe");
        string unrelated = Path.Combine(paths.ProgramsDirectory, "Storage", "OCCT");
        Directory.CreateDirectory(Path.GetDirectoryName(canonical)!);
        Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
        Directory.CreateDirectory(unrelated);
        File.WriteAllBytes(legacy, [0x4D, 0x5A]);
        if (canonicalExists) File.WriteAllBytes(canonical, [0x4D, 0x5A]);
        var entry = new AppEntry
        {
            Id = "occt", Name = "OCCT", Category = "Diagnostics",
            Path = "../Programs/Diagnostics/OCCT/OCCT.exe",
            MainExecutable = "../Programs/Diagnostics/OCCT/OCCT.exe",
            ProgramType = nameof(ProgramType.Portable)
        };
        Assert.Equal(canonicalExists ? canonical : legacy, paths.TryResolvePath(entry.MainExecutable));
        var result = ProgramsFolderCatalog.DiscoverUnregisteredFolders(paths.ProgramsDirectory, [entry],
            paths.TryResolvePath, path => paths.ToPortablePath(path).Path);
        Assert.DoesNotContain(result, item => item.Category == "Diagnostics");
        Assert.Contains(result, item => item.Category == "Storage" && item.Name == "OCCT");
        Assert.Equal(canonicalExists, result.Any(item => item.Category == "Benchmarks" && item.Name == "OCCT"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_programsRoot)) Directory.Delete(_programsRoot, recursive: true);
    }
}
