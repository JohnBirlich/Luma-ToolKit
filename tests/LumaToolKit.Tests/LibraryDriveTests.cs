using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public class LibraryDriveTests
{
    [Fact]
    public void RechecksIdentityAndFolderBeforeSwitch()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string id = "usb";
            var drive = new LibraryDrive(new VolumeGuard(dir.FullName, _ => id), "", false, true);
            Assert.False(drive.CanSelect("Tools"));
            Assert.Empty(dir.GetFileSystemInfos());
            var tools = dir.CreateSubdirectory("Tools");
            Assert.True(drive.CanSelect("Tools"));
            Assert.False(drive.CanSelect(tools.FullName));
            Assert.False(drive.CanSelect("../"));
            id = "replacement";
            Assert.False(drive.CanSelect("Tools"));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void LauncherCanUseEmptyLibrary()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var drive = new LibraryDrive(new VolumeGuard(dir.FullName, _ => "local"), "", true, true);
            Assert.True(drive.CanSelect("Programs"));
            Assert.False(drive.CanSelect(".."));
            Assert.Empty(dir.GetFileSystemInfos());
        }
        finally { dir.Delete(); }
    }
}
