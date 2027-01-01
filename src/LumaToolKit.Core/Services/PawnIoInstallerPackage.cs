using System.Security.Cryptography;

namespace LumaToolKit.Core.Services;

// A fixed official installer, not an arbitrary executable or an untrusted latest-release URL.
public static class PawnIoInstallerPackage
{
    public const string Version = "2.2.0";
    public const int Size = 3410960;
    public const string Sha256 = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";
    public const string SignerThumbprint = "F380DCC9F706E2756A5047B832FFE719E1BC35F5";
    public static readonly Uri DownloadUri = new("https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe");

    public static Task<byte[]> ReadOfficialAsync(Stream source, CancellationToken token = default) =>
        ReadVerifiedAsync(source, Size, Sha256, token);

    public static async Task<byte[]> ReadVerifiedAsync(Stream source, int expectedSize, string sha256, CancellationToken token = default)
    {
        if (expectedSize <= 0 || expectedSize > 16 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(expectedSize));
        var bytes = new byte[expectedSize];
        await source.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        var extra = new byte[1];
        if (await source.ReadAsync(extra, token).ConfigureAwait(false) != 0 ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(sha256)))
            throw new InvalidDataException("PawnIO installer size or SHA-256 does not match.");
        return bytes;
    }

    public static bool IsDownloadHost(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps &&
        uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo) &&
        uri.IdnHost is "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github-releases.githubusercontent.com";
}
