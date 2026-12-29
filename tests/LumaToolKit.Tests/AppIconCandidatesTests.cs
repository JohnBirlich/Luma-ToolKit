using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class AppIconCandidatesTests
{
    private static AppAvailabilitySnapshot Snapshot => new(ProgramState.Unknown, false, false,
        null, null, null, 0, null, false, null, null, false, null, null, false, null, [], false, null, null, false);

    [Fact]
    public void MissingPrimaryCanStillUseInstalledOrPortableIconWithoutChangingLaunchState()
    {
        var snapshot = Snapshot with { InstalledExecutablePath = "installed.exe", PortableExecutablePath = "portable.EXE",
            InstallerExecutablePath = "setup.msi" };
        Assert.Equal(new[] { "installed.exe", "portable.EXE", "setup.msi" }, AppIconCandidates.GetPaths(snapshot));
        Assert.False(snapshot.IsPrimaryAvailable);
    }

    [Fact]
    public void MsiPrimaryAndDuplicateAliasesAreHandledWithoutGuessingOtherFiles()
    {
        var snapshot = Snapshot with { ResolvedPrimaryExecutable = "Setup.MSI", InstallerExecutablePath = "setup.msi",
            InstalledExecutablePath = "readme.txt", DiscoveredPackageExecutables = ["unrelated.exe"] };
        Assert.Equal(new[] { "Setup.MSI" }, AppIconCandidates.GetPaths(snapshot));
        Assert.Empty(AppIconCandidates.GetPaths(Snapshot));
    }

    [Fact]
    public void InvalidMsiIsNotInstalledOrModified()
    {
        string path = Path.Combine(Path.GetTempPath(), $"ltk-icon-{Guid.NewGuid():N}.msi");
        byte[] bytes = [1, 2, 3, 4, 5, 6];
        try
        {
            File.WriteAllBytes(path, bytes);
            Assert.Null(MsiProductIconReader.Read(path));
            Assert.Equal(bytes, File.ReadAllBytes(path));
        }
        finally { File.Delete(path); }
    }
}
