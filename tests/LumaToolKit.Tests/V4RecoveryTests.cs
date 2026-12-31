using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class V4RecoveryTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    private readonly PortablePathService _paths;
    public V4RecoveryTests()
    {
        _paths = new PortablePathService(_root.CreateSubdirectory("Launcher").FullName);
        _paths.EnsureLauncherDataDirectories();
    }
    public void Dispose() => _root.Delete(true);

    [Fact]
    public void RequiresSameFileAndNeverRestoresRunningOrCompleted()
    {
        var journal = new QueueCheckpoint(_paths);
        string file = Path.Combine(_root.FullName,"test.exe");
        File.WriteAllText(file,"fixture");
        InstallQueueItem item = new() { Entry=new(){Id="test"}, ProfileKey="Basic",ResolvedExecutablePath=file };
        journal.Save([item]);
        var old = journal.Load()!.Steps.Single();
        Assert.True(journal.StillMatches(old,file));
        File.AppendAllText(file,"changed");
        Assert.False(journal.StillMatches(old,file));
        foreach (var stage in new[]{InstallItemStatus.Succeeded,InstallItemStatus.Running,InstallItemStatus.LaunchedUnverified})
        {
            item.Status = stage;
            journal.Save([item]);
            File.WriteAllText(Path.Combine(_paths.DataDirectory,"queue-v1.json"),"{");
            Assert.False(journal.Load()!.Steps.Single().CanRestore);
        }
    }

    private sealed class Server(string scenario) : HttpMessageHandler
    {
        public int Count;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            bool first = Count++ == 0;
            if (!first)
            {
                Assert.Equal("bytes=2-",req.Headers.Range!.ToString());
                Assert.Equal("\"a\"",req.Headers.IfRange!.ToString());
            }
            var response = new HttpResponseMessage(first || scenario=="ignored" ? HttpStatusCode.OK : HttpStatusCode.PartialContent)
                {Content=new ByteArrayContent(first ? [1,2] : [3,4])};
            response.Headers.AcceptRanges.Add("bytes");
            response.Headers.ETag = new(!first && scenario=="changed" ? "\"b\"" : "\"a\"");
            response.Content.Headers.ContentLength = first ? 4 : 2;
            if (!first) response.Content.Headers.ContentRange = new(scenario=="wrong" ? 1 : 2,3,4);
            return Task.FromResult(response);
        }
    }

    [Fact]
    public async Task ForeignPartialAndLockArePreserved()
    {
        var server = new Server("ok");
        using var http = new HttpClient(server);
        using var service = new DownloadService(_paths,new FileLoggerService(_paths),http);
        var sha = new string('A',64);
        var part = Path.Combine(_paths.CacheDirectory,"ltk-"+sha+".part");
        foreach (var file in new[]{part,part+".json",part+".lock"})
        {
            File.WriteAllText(file,"untouched");
            var result = await service.DownloadPinnedAsync("https://example.org/a.exe",
                Path.Combine(_root.FullName,"stage.exe"),sha,null,default);
            Assert.False(result.Success);
            Assert.Equal("untouched",File.ReadAllText(file));
            File.Delete(file);
        }
        Assert.Equal(0,server.Count);
    }

    [Theory]
    [InlineData("ok")]
    [InlineData("changed")]
    [InlineData("ignored")]
    [InlineData("wrong")]
    [InlineData("hash")]
    public async Task ResumesOnlyPinnedExactRanges(string scenario)
    {
        using var http = new HttpClient(new Server(scenario));
        using var service = new DownloadService(_paths,new FileLoggerService(_paths),http);
        string destination = Path.Combine(_root.FullName,"stage.exe");
        string sha = Convert.ToHexString(SHA256.HashData(new byte[]{1,2,3,scenario=="hash" ? (byte)5 : (byte)4}));
        Task<DownloadResult> Run() => service.DownloadPinnedAsync("https://example.org/a.exe",destination,sha,null,default);
        Assert.False((await Run()).Success);
        Assert.Equal(scenario=="ok",(await Run()).Success);
        Assert.Equal(scenario=="ok",File.Exists(destination));
        if (scenario=="ok") Assert.Equal(new byte[]{1,2,3,4},File.ReadAllBytes(destination));
    }
}
