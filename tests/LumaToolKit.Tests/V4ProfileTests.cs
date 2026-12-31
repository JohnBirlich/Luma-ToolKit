using LumaToolKit.Core.Services;
using Xunit;
namespace LumaToolKit.Tests;

public class V4ProfileTests
{
    [Fact]
    public void OnlyApprovedGoalsRoundTrip()
    {
        var goals = TweakProfiles.Recommended();
        Assert.Equal(5,goals.Length);
        string json = TweakProfiles.Export(new(1,"Тест","",goals));
        Assert.Equal(goals,TweakProfiles.Parse(json).Goals);
        Assert.DoesNotContain("HKCU",json);
        foreach (string invalid in new[]{json.Replace("ads_recommendations","obsolete"),json.Replace("\"schemaVersion\": 1","\"schemaVersion\": 2"),
            json.Replace("\"name\":","\"script\":\"cmd\",\"name\":"),json.Replace("show_file_extensions","ads_recommendations"),
            json.Replace("\"enabled\": true","\"enabled\": true,\"enabled\": false")})
            Assert.ThrowsAny<Exception>(()=>TweakProfiles.Parse(invalid));
    }
}
