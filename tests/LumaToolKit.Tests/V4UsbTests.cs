using LumaToolKit.Core.Services;
using Xunit;
namespace LumaToolKit.Tests;

public class V4UsbTests
{
    [Fact]
    public void ReportsAreEscapedAndReadOnly()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new PortablePathService(temp.CreateSubdirectory("Launcher").FullName);
            string folder = Path.Combine(paths.ProgramsDirectory,"Tools","Тест & A","Installer");
            Directory.CreateDirectory(folder);
            for (int i=0;i<1000;i++) File.WriteAllText(Path.Combine(folder,i+".txt"),"AA");
            var report = new UsbCatalogDiagnostics(paths).Scan([],false);
            Assert.Equal(2000,report.Usage.Single().Bytes);
            Assert.Contains("&amp;",UsbReportExport.Render(report,"html",false));
            Assert.Contains("2000",UsbReportExport.Render(report,"json",true));
            Assert.StartsWith("\"'=",UsbReportExport.Cell("=A1"));
            Assert.Contains("\"\"",UsbReportExport.Cell("a\"b"));
            Assert.Equal(1000,Directory.GetFiles(folder).Length);
        }
        finally { temp.Delete(true); }
    }
}
