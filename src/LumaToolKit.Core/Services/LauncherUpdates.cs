using System.Diagnostics;
using System.Net;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

public sealed record LauncherRelease(Version Version, DateTimeOffset Published, string Notes, long Bytes, string? Digest)
{
    public string FileName => $"Luma-ToolKit-v{Version}.exe";
    public string Asset(string name) => $"{LauncherUpdates.Repository}/releases/download/v{Version}/{name}";
}

public sealed class LauncherUpdates
{
    public const string Repository = "https://github.com/JohnBirlich/Luma-ToolKit";
    private const string Api = "https://api.github.com/repos/JohnBirlich/Luma-ToolKit/releases/latest";
    private static readonly HttpClient Client = new(new HttpClientHandler
        { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(30) };
    private readonly HttpClient _client;
    private readonly Func<string,long> _free;
    public LauncherUpdates(HttpClient? client = null, Func<string,long>? free = null)
    {
        _client = client ?? Client;
        _free = free ?? (p => new DriveInfo(Path.GetPathRoot(p)!).AvailableFreeSpace);
    }

    public static LauncherRelease Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        string tag = r.GetProperty("tag_name").GetString()!;
        if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean()
            || !Regex.IsMatch(tag, @"\Av[0-9]+\.[0-9]+\.[0-9]+\z") || !Version.TryParse(tag[1..], out var v)
            || tag != "v" + v || r.GetProperty("html_url").GetString() != $"{Repository}/releases/tag/{tag}")
            throw new InvalidDataException();
        var info = new LauncherRelease(v, r.GetProperty("published_at").GetDateTimeOffset(),
            r.GetProperty("body").GetString() ?? "", 0, null);
        JsonElement Asset(string name)
        {
            var rows = r.GetProperty("assets").EnumerateArray().Where(a =>
                string.Equals(a.GetProperty("name").GetString(), name, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (rows.Length != 1 || rows[0].GetProperty("browser_download_url").GetString() != info.Asset(name))
                throw new InvalidDataException();
            return rows[0];
        }
        var exe = Asset(info.FileName);
        long size = exe.GetProperty("size").GetInt64();
        if (size is <= 0 or > 536870912 || Asset("SHA256SUMS.txt").GetProperty("size").GetInt64() is <= 0 or > 65536)
            throw new InvalidDataException();
        string? digest = exe.TryGetProperty("digest", out var d) ? d.GetString() : null;
        if (digest != null && !Regex.IsMatch(digest, @"\Asha256:[A-Fa-f0-9]{64}\z")) throw new InvalidDataException();
        return info with { Bytes = size, Digest = digest?[7..] };
    }

    public static string Checksum(string text, string expected)
    {
        var entries = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in text.TrimStart('\uFEFF').Replace("\r\n","\n").TrimEnd('\n').Split('\n'))
        {
            var m = Regex.Match(line, @"\A([a-fA-F0-9]{64}) [ *]([a-zA-Z0-9_.-]+)\z");
            if (!m.Success || !entries.TryAdd(m.Groups[2].Value, m.Groups[1].Value)) throw new InvalidDataException();
        }
        if (!entries.Keys.Contains(expected, StringComparer.Ordinal)) throw new InvalidDataException();
        return entries[expected].ToUpperInvariant();
    }

    private async Task Get(string url, Stream target, long limit, CancellationToken token)
    {
        var uri = new Uri(url);
        for (int i = 0; i < 5; i++)
        {
            if (uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                uri.Host is not ("api.github.com" or "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                throw new InvalidDataException();
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd(AppVersionInfo.UserAgent);
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.RequestMessage?.RequestUri is Uri final && final != uri) throw new InvalidDataException();
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is Uri next)
            {
                uri = new Uri(uri, next);
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > limit) throw new InvalidDataException();
            await using var input = await response.Content.ReadAsStreamAsync(token);
            byte[] buffer = new byte[81920];
            int n;
            while ((n = await input.ReadAsync(buffer, token)) > 0)
            {
                if (target.Length + n > limit) throw new InvalidDataException();
                await target.WriteAsync(buffer.AsMemory(0,n), token);
            }
            if (response.Content.Headers.ContentLength is long length && target.Length != length) throw new EndOfStreamException();
            return;
        }
        throw new InvalidDataException();
    }

    private async Task<string> Text(string url, int limit, CancellationToken token)
    {
        using var result = new MemoryStream();
        await Get(url, result, limit, token);
        return Encoding.UTF8.GetString(result.ToArray());
    }

    public async Task<LauncherRelease> CheckAsync(CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        return Parse(await Text(Api, 1048576, timeout.Token));
    }

    public async Task<string> StageAsync(VolumeGuard volume, LauncherRelease release, CancellationToken token)
    {
        if (release.Version <= Version.Parse(AppVersionInfo.Version) || release.Bytes is <= 0 or > 536870912)
            throw new InvalidDataException();
        var cache = volume.Child("Data/Cache");
        if (_free(cache) < release.Bytes + new FileInfo(volume.Child(UpdateSwap.Live)).Length * 2 + 16777216)
            throw new IOException("Space");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        var sha = Checksum(await Text(release.Asset("SHA256SUMS.txt"),65536,timeout.Token), release.FileName);
        if (release.Digest != null && !sha.Equals(release.Digest, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
        Directory.CreateDirectory(volume.Check(cache));
        string part = volume.Child($"Data/Cache/{Guid.NewGuid():N}.part");
        try
        {
            await using (var file = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await Get(release.Asset(release.FileName),file,release.Bytes,timeout.Token);
                if (file.Length != release.Bytes) throw new InvalidDataException();
                file.Flush(true);
            }
            if (UpdateSwap.Hash(volume.Check(part)) != sha) throw new InvalidDataException();
            UpdateSwap.ValidateImage(part, release.Version);
            timeout.Token.ThrowIfCancellationRequested();
            File.Move(volume.Check(part),volume.Child(UpdateSwap.Next),true);
            return sha;
        }
        finally { File.Delete(volume.Check(part)); }
    }
}
