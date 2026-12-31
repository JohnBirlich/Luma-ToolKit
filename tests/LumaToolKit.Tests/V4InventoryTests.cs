using LumaToolKit.Core.Services;
using Xunit;
namespace LumaToolKit.Tests;

public class V4InventoryTests
{
    [Theory]
    [InlineData("LDPlayer 14","Acme",InventoryState.Unmatched)]
    [InlineData("LDPlayer 9","Other",InventoryState.Unmatched)]
    [InlineData("LDPlayer 9","Acme",InventoryState.Update)]
    [InlineData("LDPlayer 9","",InventoryState.Unmatched)]
    public void Identity(string name,string publisher,InventoryState result)
    {
        InstalledProduct p = new("id",name,publisher,"1.2","HKCU","x86","—","MSI");
        InstallerInfo c = new("ld9","LDPlayer 9","Acme","2.0",true,[]);
        Assert.Equal(result,InstalledInventory.Match(p,[c],null).State);
        Assert.Equal(InventoryState.Missing,InstalledInventory.Match(p,[c with {Available=false}],c.Id).State);
        Assert.Equal(InventoryState.Unmatched,InstalledInventory.Match(p,[c,c],null).State);
        Assert.Equal(InventoryState.Unknown,InstalledInventory.Match(p with {Version="2026 beta"},[c],c.Id).State);
    }
}
