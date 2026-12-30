using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class InstallerVersionLabelsTests
{
    [Theory]
    [InlineData("LDPlayer9_ens_1001_ld.exe", "9")]
    [InlineData("LDPlayer14_ens_1397_ld.exe", "14")]
    [InlineData("ChromeSetup-131.0.6778.86.exe", "131.0.6778.86")]
    [InlineData("OBS-Studio-33.0.4-Windows-x64-Installer.exe", "33.0.4")]
    [InlineData("CrystalDiskInfo9_9_3.exe", "9.9.3")]
    [InlineData("Example-v2.exe", "2")]
    [InlineData("Example-3.exe", "3")]
    [InlineData("setup-x86_64.exe", null)]
    [InlineData("Example-64.exe", null)]
    [InlineData("Setup.exe", null)]
    [InlineData("Tool-1.2-3.4.exe", null)]
    public void FilenameHintsAreConservative(string filename, string? expected)
        => Assert.Equal(expected, InstallerVersionLabels.FromFileName(filename));

    [Fact]
    public void MajorVersionsSortNumerically()
        => Assert.True(InstallerVersionLabels.SortKey("9") < InstallerVersionLabels.SortKey("14"));
}
