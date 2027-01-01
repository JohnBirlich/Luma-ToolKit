using System.Security.Cryptography;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class PawnIoInstallerTests
{
    [Fact]
    public async Task ValidBytesPassAndTamperedTruncatedOrExtraBytesFail()
    {
        byte[] fixture = [1, 2, 3, 4];
        string digest = Convert.ToHexString(SHA256.HashData(fixture));
        Assert.Equal(fixture, await PawnIoInstallerPackage.ReadVerifiedAsync(new MemoryStream(fixture), 4, digest));
        await Assert.ThrowsAsync<InvalidDataException>(() => PawnIoInstallerPackage.ReadVerifiedAsync(new MemoryStream([1, 2, 3, 5]), 4, digest));
        await Assert.ThrowsAsync<EndOfStreamException>(() => PawnIoInstallerPackage.ReadVerifiedAsync(new MemoryStream([1, 2, 3]), 4, digest));
        await Assert.ThrowsAsync<InvalidDataException>(() => PawnIoInstallerPackage.ReadVerifiedAsync(new MemoryStream([1, 2, 3, 4, 5]), 4, digest));
        await Assert.ThrowsAsync<EndOfStreamException>(() => PawnIoInstallerPackage.ReadOfficialAsync(new MemoryStream(fixture)));
    }

    [Theory]
    [InlineData("https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe", true)]
    [InlineData("https://release-assets.githubusercontent.com/a", true)]
    [InlineData("http://github.com/a", false)]
    [InlineData("https://github.com.evil.example/a", false)]
    [InlineData("https://github.com:8443/a", false)]
    [InlineData("https://user@github.com/a", false)]
    public void AllowsOnlyKnownHttpsHosts(string address, bool allowed) =>
        Assert.Equal(allowed, PawnIoInstallerPackage.IsDownloadHost(new Uri(address)));
}
