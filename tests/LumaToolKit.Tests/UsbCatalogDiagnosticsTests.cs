using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class UsbCatalogDiagnosticsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ltk-usb-diagnostics-" + Guid.NewGuid().ToString("N"));
    private PortablePathService Paths => new(Path.Combine(_root, "PortableLauncher"));
    private string Put(string relative, string data = "fixture")
    {
        string file = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, data);
        return file;
    }
    private static AppEntry Entry(string id, string relative, ProgramType type = ProgramType.Installer) => new()
    { Id = id, Name = id, Category = "Diagnostics", Path = "../Programs/" + relative, MainExecutable = "../Programs/" + relative, ProgramType = type.ToString() };

    [Fact]
    public void SameBytesInDifferentVersionFoldersRemainSeparateCards()
    {
        Put("Programs/Emulators/LDPlayer9/Installer/LDPlayer9_ens_1001_ld.exe");
        Put("Programs/Emulators/LDPlayer14/Installer/LDPlayer14_ens_1397_ld.exe");
        var report = new UsbCatalogDiagnostics(Paths).Scan([], true);
        Assert.Equal(2, report.Matches.Count);
        Assert.Equal(2, report.Matches.Select(m => m.Id).Distinct().Count());
        Assert.All(report.Matches, m => Assert.Equal(UsbMatchState.Resolved, m.State));
        Assert.Empty(report.DuplicateAppFolders);
        Assert.Equal(2, Assert.Single(report.DuplicateFiles).Paths.Count);
        Assert.All(report.Matches, row => Assert.False(row.CanBind));
    }

    [Fact]
    public void MatchingIsScopedToAppAndStorageVariantAndRequiresSelection()
    {
        var app = Entry("example", "Diagnostics/Example/Installer/expected.exe");
        string correct = Put("Programs/Diagnostics/Example/Installer/Example-v2.5.exe");
        string other = Put("Programs/Diagnostics/Example/Portable/expected.exe");
        Put("Programs/Diagnostics/Other/Installer/expected.exe");
        var service = new UsbCatalogDiagnostics(Paths);
        var row = Assert.Single(service.Scan([app], false).Matches, m => m.Id == app.Id);
        Assert.Equal(UsbMatchState.NeedsSelection, row.State);
        Assert.True(row.CanBind);
        var candidate = Assert.Single(row.Candidates);
        Assert.Equal(correct, candidate.FullPath);
        Assert.False(service.TryCreateBinding(app, candidate with { FullPath = other }, out _));
        app.SilentArguments = "/quiet"; app.SupportsSilentInstall = true; app.RunAsAdmin = true;
        Assert.True(service.TryCreateBinding(app, candidate, out var updated));
        Assert.NotNull(updated);
        Assert.Equal(app.Id, updated.Id);
        Assert.Equal("../Programs/Diagnostics/Example/Installer/Example-v2.5.exe", updated.MainExecutable);
        Assert.False(updated.SupportsSilentInstall);
        Assert.True(updated.RunAsAdmin);
        Assert.Equal("../Programs/Diagnostics/Example/Installer/expected.exe", app.MainExecutable);
        Assert.Equal("fixture", File.ReadAllText(correct));
    }

    [Fact]
    public void DiscoveredPortableCanBeExplicitlyBoundWithoutLaunchingOrChangingFiles()
    {
        var paths = Paths;
        const string app = "Programs/Automation/Natro Macro/Portable/";
        string start = Put(app + "START.bat", "echo fixture");
        string helper = Put(app + "lib/AutoHotkey64.exe");
        string other = Put("Programs/Automation/Other/Portable/START.bat", "echo other");
        string otherVariant = Put("Programs/Automation/Natro Macro/Installer/START.bat", "echo other variant");
        var service = new UsbCatalogDiagnostics(paths);
        AppEntry entry = Assert.Single(ProgramsFolderCatalog.DiscoverUnregisteredFolders(paths.ProgramsDirectory,
            [], paths.TryResolvePath, path => paths.ToPortablePath(path).Path), item => item.Name == "Natro Macro");
        var row = Assert.Single(service.Scan([], false).Matches, item => item.Id == entry.Id);
        Assert.Equal(UsbMatchState.NeedsSelection, row.State);
        Assert.True(row.CanBind);
        var candidate = Assert.Single(row.Candidates);
        Assert.Equal(start, candidate.FullPath);
        Assert.False(service.TryCreateBinding(entry, candidate with { FullPath = helper }, out _));
        Assert.False(service.TryCreateBinding(entry, candidate with { FullPath = other }, out _));
        Assert.False(service.TryCreateBinding(entry, candidate with { FullPath = otherVariant }, out _));
        Assert.True(service.TryCreateBinding(entry, candidate, out var updated));
        Assert.Equal("../Programs/Automation/Natro Macro/Portable/START.bat", updated!.MainExecutable);
        Assert.Equal(start, new AppAvailabilityService(paths).Inspect(updated, false).ResolvedPrimaryExecutable);
        Assert.Empty(entry.MainExecutable);
        Assert.Equal("echo fixture", File.ReadAllText(start));
        File.AppendAllText(start, "changed");
        Assert.False(service.TryCreateBinding(entry, candidate, out _));
    }

    [Fact]
    public void ChangedOrAlreadyResolvedFileCannotBeRebound()
    {
        var app = Entry("example", "Diagnostics/Example/Installer/expected.exe");
        string path = Put("Programs/Diagnostics/Example/Installer/actual.exe");
        var service = new UsbCatalogDiagnostics(Paths);
        var candidate = Assert.Single(Assert.Single(service.Scan([app], false).Matches).Candidates);
        File.AppendAllText(path, "changed");
        Assert.False(service.TryCreateBinding(app, candidate, out _));
        var fresh = Assert.Single(Assert.Single(service.Scan([app], false).Matches).Candidates);
        Put("Programs/Diagnostics/Example/Installer/expected.exe");
        Assert.False(service.TryCreateBinding(app, fresh, out _));
        Assert.Equal(UsbMatchState.Exact, Assert.Single(service.Scan([app], false).Matches).State);
    }

    [Fact]
    public void MultipleVersionsInSameFolderCanBeExplicitlySelectedWithoutChangingFiles()
    {
        var app = Entry("example", "Diagnostics/Example/Installer/Example-v1.exe");
        const string folder = "Programs/Diagnostics/Example/Installer/";
        string first = Put(folder + "Example-v1.exe", "version 1");
        string second = Put(folder + "Example-v2.exe", "version 2");
        string wrong = Put("Programs/Diagnostics/Example/Portable/Example-v2.exe");
        string anotherApp = Put("Programs/Diagnostics/Other/Installer/Example-v2.exe");
        string helper = Put(folder + "nested/Example-v2.exe");
        Put(folder + "Example-v3.msi");
        string sameFolderHelper = Put(folder + "Updater.exe");
        var service = new UsbCatalogDiagnostics(Paths);
        var row = Assert.Single(service.Scan([app], false).Matches, m => m.Id == app.Id);
        Assert.Equal(first, row.Resolved);
        Assert.False(row.CanBind);
        Assert.True(row.CanChooseVersion);
        var choice = Assert.Single(row.Candidates, f => f.FullPath == second);
        Assert.True(row.CanSelect(choice));
        Assert.False(row.CanSelect(Assert.Single(row.Candidates, f => f.FullPath == first)));
        Assert.False(row.CanSelect(Assert.Single(row.Candidates, f => f.FullPath.EndsWith(".msi"))));
        Assert.False(row.CanSelect(Assert.Single(row.Candidates, f => f.FullPath == sameFolderHelper)));
        Assert.Equal(2, row.DisplayedCandidates.Count);
        Assert.DoesNotContain(row.DisplayedCandidates, f => f.FullPath == sameFolderHelper);
        Assert.False(service.TryCreateBinding(app, choice, out _));
        Assert.False(service.TryCreateVersionBinding(app, choice, second, out _));
        Assert.False(service.TryCreateVersionBinding(app, choice with { FullPath = wrong }, first, out _));
        Assert.False(service.TryCreateVersionBinding(app, choice with { FullPath = anotherApp }, first, out _));
        Assert.False(service.TryCreateVersionBinding(app, choice with { FullPath = helper }, first, out _));
        app.SupportsSilentInstall = true;
        app.SilentArguments = "/silent";
        Assert.True(service.TryCreateVersionBinding(app, choice, first, out var updated));
        Assert.NotNull(updated);
        Assert.Equal(app.Id, updated.Id);
        Assert.False(updated.SupportsSilentInstall);
        Assert.Equal(second, new AppAvailabilityService(Paths).Inspect(updated, false).ResolvedPrimaryExecutable);
        Assert.Equal(first, new AppAvailabilityService(Paths).Inspect(app, false).ResolvedPrimaryExecutable);
        Assert.Equal("version 1", File.ReadAllText(first));
        Assert.Equal("version 2", File.ReadAllText(second));
        var after = Assert.Single(service.Scan([updated], false).Matches, m => m.Id == app.Id);
        Assert.True(after.CanChooseVersion);
        Assert.True(after.CanSelect(Assert.Single(after.Candidates, f => f.FullPath == first)));
        app.Sha256 = new string('A', 64);
        Assert.False(service.TryCreateVersionBinding(app, choice, first, out _));
        Assert.False(Assert.Single(service.Scan([app], false).Matches, m => m.Id == app.Id).CanChooseVersion);
        app.Sha256 = "";
        File.AppendAllText(second, "changed");
        Assert.False(service.TryCreateVersionBinding(app, choice, first, out _));
    }

    [Theory]
    [InlineData("Ventoy2Disk.exe", "VentoyPlugson.exe", false)]
    [InlineData("AyuGram.exe", "Updater.exe", false)]
    [InlineData("SystemInformer.exe", "peview.exe", false)]
    [InlineData("Example-32.exe", "Example-64.exe", false)]
    [InlineData("Example.exe", "Example-v2.1.exe", true)]
    [InlineData("OBS-Studio-33.0.3-Windows-x64-Installer.exe", "OBS-Studio-33.0.4-Windows-x64-Installer.exe", true)]
    [InlineData("CrystalDiskInfo9_9_2.exe", "CrystalDiskInfo9_9_3.exe", true)]
    public void AlternativesDoNotTreatHelperOrDifferentArchitectureAsVersions(string oldName, string newName, bool expected)
    {
        const string relative = "Diagnostics/Example/Installer/";
        string first = Put("Programs/" + relative + oldName);
        string second = Put("Programs/" + relative + newName);
        var app = Entry("example", relative + oldName);
        var service = new UsbCatalogDiagnostics(Paths);
        var row = Assert.Single(service.Scan([app], false).Matches, m => m.Id == app.Id);
        Assert.Equal(expected, row.CanChooseVersion);
        var candidate = Assert.Single(row.Candidates, f => f.FullPath == second);
        Assert.Equal(expected, row.CanSelect(candidate));
        Assert.Equal(expected, service.TryCreateVersionBinding(app, candidate, first, out _));
    }

    [Fact]
    public void LdPlayerNamedStubsInOneFolderAreSelectableEvenWithIdenticalBytes()
    {
        const string folder = "Emulators/LDPlayer/Installer/";
        string first = Put("Programs/" + folder + "LDPlayer9_ens_1001_ld.exe", "identical stub");
        string second = Put("Programs/" + folder + "LDPlayer14_ens_1397_ld.exe", "identical stub");
        Put("Programs/" + folder + "Updater.exe");
        string other = Put("Programs/Emulators/LDPlayer14/Installer/LDPlayer14_ens_1397_ld.exe", "identical stub");
        var app = Entry("ldplayer", folder + "LDPlayer9_ens_1001_ld.exe");
        var service = new UsbCatalogDiagnostics(Paths);
        var row = Assert.Single(service.Scan([app], false).Matches, m => m.Id == app.Id);
        Assert.True(row.CanChooseVersion);
        Assert.Equal(2, row.DisplayedCandidates.Count);
        var candidate = Assert.Single(row.DisplayedCandidates, f => f.FullPath == second);
        Assert.True(service.TryCreateVersionBinding(app, candidate, first, out var updated));
        Assert.Equal(second, new AppAvailabilityService(Paths).Inspect(updated!, false).ResolvedPrimaryExecutable);
        Assert.False(service.TryCreateVersionBinding(app, candidate with { FullPath = other }, first, out _));

        var report = service.Scan([updated!], true);
        Assert.Contains(report.Matches, m => m.Name == "LDPlayer14" && m.Id != app.Id);
        Assert.Equal(3, Assert.Single(report.DuplicateFiles, g => g.Paths.Any(p => p.Contains("LDPlayer9_ens"))).Paths.Count);
    }

    [Fact]
    public void EmptyResourceFoldersAreNotFlaggedAsEmptyApplicationsAndQuickScanDoesNotHash()
    {
        Put("Programs/Diagnostics/Victoria/Portable/Victoria.exe");
        Directory.CreateDirectory(Path.Combine(_root, "Programs/Diagnostics/Victoria/Portable/Help/Espanol"));
        Directory.CreateDirectory(Path.Combine(_root, "Programs/Network/Telegram/Installer"));
        Put("Programs/Communication/Telegram/Portable/Telegram.exe");
        var report = new UsbCatalogDiagnostics(Paths).Scan([], false);
        Assert.False(report.ComparedContent);
        Assert.Empty(report.DuplicateFiles);
        Assert.Single(report.EmptyAppFolders);
        Assert.EndsWith(Path.Combine("Network", "Telegram"), report.EmptyAppFolders[0]);
        Assert.Single(report.DuplicateAppFolders);
        Assert.Single(report.EmptyVariantFolders);
        Assert.EndsWith(Path.Combine("Network", "Telegram", "Installer"), report.EmptyVariantFolders[0]);
    }

    [Fact]
    public void AHashPinnedCardCannotBeSilentlyRebound()
    {
        var app = Entry("example", "Diagnostics/Example/Installer/expected.exe");
        app.Sha256 = new string('A', 64);
        Put("Programs/Diagnostics/Example/Installer/actual.exe");
        var service = new UsbCatalogDiagnostics(Paths);
        var row = Assert.Single(service.Scan([app], false).Matches);
        Assert.False(row.CanBind);
        Assert.False(service.TryCreateBinding(app, Assert.Single(row.Candidates), out _));
    }

    [Fact]
    public void CancelledScanStopsBeforeReadingFiles()
    {
        Put("Programs/Diagnostics/Example/Installer/actual.exe");
        using var cts = new CancellationTokenSource(); cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => new UsbCatalogDiagnostics(Paths).Scan([], true, cts.Token));
    }

    [Fact]
    public void LegacyOcctIsResolvedWithoutRewritingItsCanonicalMetadata()
    {
        string actual = Put("Programs/Benchmarks/OCCT/Installer/OCCT.exe");
        var app = Entry("occt", "Diagnostics/OCCT/OCCT.exe", ProgramType.Portable);
        var row = Assert.Single(new UsbCatalogDiagnostics(Paths).Scan([app], false).Matches, m => m.Id == "occt");
        Assert.Equal(UsbMatchState.Resolved, row.State);
        Assert.Equal(actual, row.Resolved);
        Assert.False(row.CanBind);
        Assert.Equal("../Programs/Diagnostics/OCCT/OCCT.exe", app.MainExecutable);
    }

    [Fact]
    public void ExternalStorageBindingRemainsPortableAndDoesNotInspectLauncherStorage()
    {
        var paths = Paths;
        string external = Path.Combine(_root, "external");
        paths.SetExternalStorageRoot(external);
        Put("Programs/Diagnostics/Example/Installer/expected.exe", "wrong drive");
        Put("external/Programs/Diagnostics/Example/Installer/actual.exe");
        var service = new UsbCatalogDiagnostics(paths);
        var app = Entry("example", "Diagnostics/Example/Installer/expected.exe");
        var row = Assert.Single(service.Scan([app], false).Matches);
        Assert.Equal(UsbMatchState.NeedsSelection, row.State);
        Assert.True(service.TryCreateBinding(app, Assert.Single(row.Candidates), out var updated));
        Assert.Equal("../Programs/Diagnostics/Example/Installer/actual.exe", updated!.MainExecutable);
    }

    [Fact]
    public void OfficeServicePackAndUninstallerAreNotPrimaryInstallerCandidates()
    {
        var office = Entry("office-pro-plus", "Productivity/Office Pro Plus 2007/Installer/setup.exe", ProgramType.Package);
        string sp = Put("Programs/Productivity/Office Pro Plus 2007/Installer/office2007sp3-kb2526086-fullfile-en-us.exe");
        Put("Programs/Productivity/Office Pro Plus 2007/Installer/unins000.exe");
        var diagnostics = new UsbCatalogDiagnostics(Paths);
        var row = Assert.Single(diagnostics.Scan([office], false).Matches);
        Assert.Equal(UsbMatchState.Missing, row.State);
        Assert.Empty(row.Candidates);
        Assert.NotNull(row.Notice);
        var file = new FileInfo(sp);
        Assert.False(diagnostics.TryCreateBinding(office, new(sp, file.Name, file.Length, file.LastWriteTimeUtc), out _));
    }

    [Fact]
    public void LinkedSubtreeIsNotScannedOrOfferedForBinding()
    {
        if (OperatingSystem.IsWindows()) return; // Windows CI may not grant symbolic-link creation.
        var app = Entry("example", "Diagnostics/Example/Installer/expected.exe");
        string outside = Put("outside/actual.exe");
        string parent = Path.Combine(_root, "Programs/Diagnostics/Example");
        Directory.CreateDirectory(parent);
        Directory.CreateSymbolicLink(Path.Combine(parent, "Installer"), Path.GetDirectoryName(outside)!);
        var result = new UsbCatalogDiagnostics(Paths).Scan([app], true);
        Assert.Empty(Assert.Single(result.Matches).Candidates);
        Assert.Empty(result.EmptyAppFolders);
        Assert.NotEmpty(result.Warnings);
        Assert.Equal(0, result.FileCount);
    }

    [Fact]
    public void FilterFindsVersionedCandidatesAndDoesNotHideMissingEntries()
    {
        var rows = new UsbMatchRow[]
        {
            new("ld9", "LDPlayer 9", "Emulators/LDPlayer9", "9.exe", UsbMatchState.Resolved, [], false),
            new("ld14", "LDPlayer 14", "Emulators/LDPlayer14", null, UsbMatchState.NeedsSelection,
                [new("path", "Emulators/LDPlayer14/Installer/version14.exe", 1, DateTime.UnixEpoch)], true),
            new("office", "Office", "Productivity/Office/setup.exe", null, UsbMatchState.Missing, [], false)
        };
        Assert.Equal(new[] { "ld14", "office" }, UsbMatchFilter.Apply(rows, " ", true).Select(row => row.Id));
        Assert.Equal("ld14", Assert.Single(UsbMatchFilter.Apply(rows, " VERSION14.EXE ", false)).Id);
        Assert.Empty(UsbMatchFilter.Apply(rows, "LDPlayer 9", true));
        Assert.Equal("ld9", Assert.Single(UsbMatchFilter.Apply(rows, "9.exe", false)).Id);
        Assert.Equal(3, UsbMatchFilter.Apply(rows, null, false).Count);
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
}
