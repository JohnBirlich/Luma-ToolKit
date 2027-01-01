using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public class ConverterTests
{
    [Fact]
    public void RoutesAreTypedAndPinned()
    {
        Assert.Contains("webp",ConversionEngine.Targets("фото.PNG"));
        Assert.Contains("mp3",ConversionEngine.Targets("movie.mp4"));
        Assert.Contains("pdf", ConversionEngine.Targets("input.docx"));
        Assert.Contains("xlsx", ConversionEngine.Targets("input.csv"));
        Assert.Contains("speech", ConversionEngine.Modules("speech.wav","txt"));
        Assert.Contains("ocr", ConversionEngine.Modules("image.png","txt"));
        Assert.Contains("fb2", ConversionEngine.Targets("book.epub"));
        Assert.Contains("vhd", ConversionEngine.Targets("disk.img"));
        Assert.Contains("glb", ConversionEngine.Targets("mesh.stl"));
        Assert.Contains("woff2", ConversionEngine.Targets("font.ttf"));
        Assert.Contains("7z", ConversionEngine.Targets("input.zip"));
        Assert.Empty(ConversionEngine.Targets("setup.exe"));
        Assert.Throws<NotSupportedException>(()=>ConversionEngine.Modules("file.png","mp3"));
        Assert.All(ConversionEngine.Files,x=>{
            Assert.Equal(x.File,Path.GetFileName(x.File));
            Assert.Equal(64,x.Sha256.Length);
            Assert.StartsWith("https://",x.Url);
            Assert.True(x.Size > 0);
        });
    }

    [Theory]
    [InlineData("doc","docx","legacy")]
    [InlineData("xls","xlsx","legacy")]
    [InlineData("csv","xls","legacy")]
    [InlineData("mobi","epub","office")]
    [InlineData("fbx","glb","fbx")]
    [InlineData("rar","zip","base")]
    [InlineData("img","vhdx","virtual")]
    [InlineData("raw","qcow2","virtual")]
    [InlineData("vmdk","img","virtual")]
    public void AdditionalInputsAreMapped(string ext,string format,string group)
    {
        Assert.Contains(group, ConversionEngine.Modules("example."+ext,format));
        Assert.DoesNotContain("rar",ConversionEngine.Targets("test.zip"));
    }

    [Fact]
    public void ModesMatchInputAndEveryModuleExists()
    {
        Assert.Contains("media",ConversionEngine.Plan("file.mkv","zip","frames"));
        Assert.Contains("pdf",ConversionEngine.Plan("source.pdf","zip","split"));
        Assert.Throws<NotSupportedException>(()=>ConversionEngine.Plan("file.txt","zip","frames"));
        Assert.Throws<NotSupportedException>(()=>ConversionEngine.Plan("file.exe","zip","pack"));
        foreach(var input in new[]{"file.avi","doc.pdf","img.png","text.txt","mesh.obj","book.epub","file.img"})
            foreach(var target in ConversionEngine.Targets(input))
                foreach(var group in ConversionEngine.Modules(input,target))
                    Assert.NotEmpty(ConversionEngine.Required([group]));
    }

    [Fact]
    public async Task DamagedOfflineModulesAreRejected()
    {
        var root=Directory.CreateTempSubdirectory();
        try
        {
            var dir=root.CreateSubdirectory("Modules/Converter");
            var file=ConversionEngine.Required(["base"]).Single();
            File.WriteAllText(Path.Combine(dir.FullName,file.File),"damaged");
            using var engine=new ConversionEngine(root.FullName);
            await Assert.ThrowsAsync<InvalidDataException>(()=>engine.PrepareAsync(["base"],false,null,default));
        }
        finally {root.Delete(true);}
    }

    [Fact]
    public async Task OfflineNeverFetchesMissingFiles()
    {
        var root=Directory.CreateTempSubdirectory();
        try
        {
            root.CreateSubdirectory("Modules");
            File.WriteAllText(Path.Combine(root.FullName,"Modules","Offline.flag"),"");
            using var engine=new ConversionEngine(root.FullName);
            await Assert.ThrowsAsync<FileNotFoundException>(()=>engine.PrepareAsync(["base"],true,null,default));
        }
        finally {root.Delete(true);}
    }
}
