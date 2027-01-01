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
