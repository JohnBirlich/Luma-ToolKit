using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class ZipPrimarySelectionTests
{
    [Fact]
    public void ExpectedBasenameMustIdentifyExactlyOnePath()
    {
        Assert.Equal("bin/tool.exe", ZipInstallStaging.SelectUniquePrimary(["helper.exe", "bin/tool.exe"], "TOOL.EXE"));
        Assert.Null(ZipInstallStaging.SelectUniquePrimary(["helper.exe"], "tool.exe", allowSingleWithoutExpected: true));
        Assert.Null(ZipInstallStaging.SelectUniquePrimary(["bin/tool.exe", "other/tool.exe"], "tool.exe"));
    }

    [Fact]
    public void NoExpectedNameAllowsSinglePathOnlyWhenExplicitlyRequested()
    {
        Assert.Null(ZipInstallStaging.SelectUniquePrimary(["helper.exe"], null));
        Assert.Equal("tool.exe", ZipInstallStaging.SelectUniquePrimary(["tool.exe"], null, allowSingleWithoutExpected: true));
        Assert.Null(ZipInstallStaging.SelectUniquePrimary(["tool.exe", "helper.exe"], null, allowSingleWithoutExpected: true));
    }
}
