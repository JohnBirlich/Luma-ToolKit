using System.Text.Json;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class V4SwapRecoveryTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    private readonly UpdateSwap _swap;
    private readonly string _old, _new;
    private string _device = "original";
    private string FileAt(string path) => Path.Combine(_root.FullName,path);
    private string Journal => FileAt("Data/Cache/ltk-swap.json");
    private string Live => FileAt(UpdateSwap.Live);

    public V4SwapRecoveryTests()
    {
        _root.CreateSubdirectory("Data/Cache");
        _root.CreateSubdirectory("Data/Backups");
        _swap = new(new VolumeGuard(_root.FullName,_=>_device));
        File.WriteAllText(FileAt(UpdateSwap.Backup),"prior");
        File.WriteAllText(FileAt(UpdateSwap.Helper),"prior");
        File.WriteAllText(FileAt(UpdateSwap.Next),"candidate");
        _old = UpdateSwap.Hash(FileAt(UpdateSwap.Backup));
        _new = UpdateSwap.Hash(FileAt(UpdateSwap.Next));
    }

    private void Stage(string stage) => File.WriteAllText(Journal,JsonSerializer.Serialize(
        new UpdateSwap.State(_device,_old,_new,stage,"4.0.0",false)));
    public void Dispose() => _root.Delete(true);

    [Theory]
    [InlineData("prepared")]
    [InlineData("backed-up")]
    [InlineData("complete")]
    [InlineData("restored")]
    public void RestoreOnlyMissingWithExternalDigest(string stage)
    {
        Stage(stage);
        if (stage=="prepared") File.Delete(FileAt(UpdateSwap.Backup));
        Assert.Throws<InvalidDataException>(()=>_swap.Recover());
        Assert.Throws<InvalidDataException>(()=>_swap.Recover(_new));
        Assert.False(File.Exists(Live));
        Assert.Equal("restored",_swap.Recover(_old)!.Stage);
        Assert.Equal("restored",_swap.Recover()!.Stage);
        Assert.Equal(_old,UpdateSwap.Hash(Live));
        Assert.Equal(_new,UpdateSwap.Hash(FileAt(UpdateSwap.Next)));
    }

    [Theory]
    [InlineData("prepared","prior","restored")]
    [InlineData("backed-up","prior","restored")]
    [InlineData("backed-up","candidate","complete")]
    [InlineData("complete","candidate","complete")]
    public void ReconcileWithoutReplacingLive(string stage,string contents,string expected)
    {
        Stage(stage);
        File.WriteAllText(Live,contents);
        using var locked = File.OpenRead(Live);
        Assert.Equal(expected,_swap.Recover()!.Stage);
        Assert.Equal(expected,_swap.Read()!.Stage);
        Assert.Equal(contents,File.ReadAllText(Live));
    }

    [Theory]
    [InlineData("prepared")]
    [InlineData("backed-up")]
    [InlineData("complete")]
    public void ChangedLiveOrBackupBlocksRecovery(string stage)
    {
        Stage(stage);
        File.WriteAllText(Live,"changed");
        Assert.Throws<InvalidDataException>(()=>_swap.Recover(_old));
        Assert.Equal("changed",File.ReadAllText(Live));
        File.Delete(Live);
        File.WriteAllText(FileAt(UpdateSwap.Helper),"bad");
        File.WriteAllText(FileAt(UpdateSwap.Backup),"bad");
        Assert.Throws<InvalidDataException>(()=>_swap.Recover(_old));
        Assert.False(File.Exists(Live));
        Assert.Equal(stage,_swap.Read()!.Stage);
    }

    [Fact]
    public void RejectsUnknownStageDuplicateFieldsBusyHelperAndReplacedMedia()
    {
        Stage("invalid");
        Assert.Throws<InvalidDataException>(()=>_swap.Recover(_old));
        Stage("backed-up");
        File.WriteAllText(Journal,File.ReadAllText(Journal).Replace("{","{\"Stage\":\"complete\","));
        Assert.Throws<InvalidDataException>(()=>_swap.Recover(_old));
        Stage("prepared");
        using (var locked = File.Open(Journal+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            Assert.Throws<IOException>(()=>_swap.Recover(_old));
        _device = "other";
        Assert.Throws<IOException>(()=>_swap.Recover(_old));
        Assert.False(File.Exists(Live));
    }
}
