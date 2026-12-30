using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class BundledDiagnosticScriptsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ltk-diagnostics-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void DeployOnlyOnRequestAndNeverOverwriteUserScripts()
    {
        Assert.False(Directory.Exists(_root));
        Assert.Equal(7, BundledDiagnosticScripts.Names.Count);
        foreach (string name in BundledDiagnosticScripts.Names) Assert.NotEmpty(BundledDiagnosticScripts.Read(name));
        var first = BundledDiagnosticScripts.Deploy(_root);
        Assert.Equal(7, first.Copied);
        Assert.Equal(0, first.AlreadyExists);
        string file = Path.Combine(_root, "LTK-Diagnostics", BundledDiagnosticScripts.Names[0]);
        File.WriteAllText(file, "user-owned script");
        var second = BundledDiagnosticScripts.Deploy(_root);
        Assert.Equal(0, second.Copied);
        Assert.Equal(7, second.AlreadyExists);
        Assert.Equal("user-owned script", File.ReadAllText(file));
    }

    [Fact]
    public void MediaChangeStopsBeforeWriting()
    {
        Assert.Throws<IOException>(() => BundledDiagnosticScripts.Deploy(_root, () => false));
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public void NoArbitraryEmbeddedResourceNameCanBeSelected()
    {
        Assert.Throws<ArgumentException>(() => BundledDiagnosticScripts.Read("../other.ps1"));
        Assert.Throws<ArgumentException>(() => BundledDiagnosticScripts.Read("Win10Tweaker.cmd"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
