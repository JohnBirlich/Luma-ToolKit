using System.Net;
using System.Text.Json;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class V4UpdatesTests
{
    private static readonly string Sha = new('b',64);
    private static string Info(string tag = "v4.0.1",bool preview=false)
    {
        string repo = LauncherUpdates.Repository;
        object Asset(string name) => new {name,size=200,browser_download_url=$"{repo}/releases/download/{tag}/{name}",digest="sha256:"+Sha};
        return JsonSerializer.Serialize(new { tag_name=tag, prerelease=preview, draft=false, html_url=$"{repo}/releases/tag/{tag}",
            body="release",published_at=DateTime.UtcNow,assets=new[]{Asset($"Luma-ToolKit-{tag}.exe"),Asset("SHA256SUMS.txt")} });
    }

    [Theory]
    [InlineData("v4.0.1",true)]
    [InlineData("v3.7.1",false)]
    [InlineData("v4.0.0",false)]
    public void ComparesVersions(string tag,bool newer) =>
        Assert.Equal(newer,LauncherUpdates.Parse(Info(tag)).Version > new Version(4,0,0));

    [Fact]
    public void RejectsUntrustedOrAmbiguousMetadata()
    {
        Assert.Throws<InvalidDataException>(()=>LauncherUpdates.Parse(Info(preview:true)));
        Assert.Throws<InvalidDataException>(()=>LauncherUpdates.Parse(Info("v4.1.0-beta")));
        Assert.Throws<InvalidDataException>(()=>LauncherUpdates.Parse(Info().Replace("JohnBirlich","fork")));
        Assert.Throws<InvalidDataException>(()=>LauncherUpdates.Parse(Info().Replace("sha256:","md5:")));
        string line = Sha+"  a.exe";
        Assert.Equal(Sha.ToUpperInvariant(),LauncherUpdates.Checksum(line,"a.exe"));
        foreach (var value in new[]{line+"\n"+line,line+"\n"+line.ToUpperInvariant(),line[1..],line+".bak",line+" "})
            Assert.Throws<InvalidDataException>(()=>LauncherUpdates.Checksum(value,"a.exe"));
    }

    private sealed class Reply(Func<HttpResponseMessage> get) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(get());
        }
    }

    [Fact]
    public async Task DeniesForeignRedirectAndCancelledRequest()
    {
        using var http = new HttpClient(new Reply(()=>new(HttpStatusCode.Redirect){Headers={Location=new Uri("https://example.org/")}}));
        var api = new LauncherUpdates(http);
        await Assert.ThrowsAsync<InvalidDataException>(()=>api.CheckAsync(default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>api.CheckAsync(new CancellationToken(true)));
    }

    [Fact]
    public async Task ForeignVolumeAndShortDownloadPreserveLiveFile()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string id = "usb";
            var guard = new VolumeGuard(dir.FullName,_=>id);
            File.WriteAllText(guard.Child(UpdateSwap.Live),"current");
            Assert.Throws<IOException>(()=>guard.Child("../outside"));
            id="other";
            Assert.Throws<IOException>(()=>guard.Child("Data"));
            id="usb";
            var release = LauncherUpdates.Parse(Info("v6.0.0"));
            using var http = new HttpClient(new Reply(()=>new(HttpStatusCode.OK){Content=new StringContent(Sha+"  "+release.FileName)}));
            await Assert.ThrowsAsync<IOException>(()=>new LauncherUpdates(http,_=>0).StageAsync(guard,release,default));
            await Assert.ThrowsAsync<InvalidDataException>(()=>new LauncherUpdates(http,_=>long.MaxValue).StageAsync(guard,release,default));
            Assert.Equal("current",File.ReadAllText(guard.Child(UpdateSwap.Live)));
            Assert.False(File.Exists(guard.Child(UpdateSwap.Next)));
        }
        finally {dir.Delete(true);}
    }
}
