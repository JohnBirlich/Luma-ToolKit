using System.Text.Json;
using System.Text.Json.Serialization;
using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

public sealed record TweakGoal(string Id, [property:JsonRequired] bool Enabled);
public sealed record TweakProfile(int SchemaVersion,string Name,string Description,TweakGoal[] Goals);

public static class TweakProfiles
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase, UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties=false, RespectRequiredConstructorParameters=true, WriteIndented=true, MaxDepth=6
    };

    // Deliberately narrow: no services, command handlers, boot, protection, cleanup or hidden registry input.
    private static readonly string[] SafeIds =
    [
        "ads_recommendations","delivery_optimization_p2p","xbox_game_dvr","bing_search_suggestions","show_file_extensions",
        "explorer_open_this_pc","menu_show_delay","dark_mode","minimize_animation","show_hidden_files","hide_recent_files",
        "disable_transparency","taskbar_animations","full_path_title","aero_peek","recent_docs_jumplists",
        "sync_provider_notifications","hide_search_box","search_highlights","news_interests","copilot_button"
    ];

    public static IReadOnlyDictionary<string,TweakerDefinition> Allowed { get; } = TweakerCatalog.Tweaks
        .Where(d=>SafeIds.Contains(d.Id) && d is { Kind:TweakerKind.Registry, BulkApply:true, DangerLevel:TweakerDangerLevel.Normal })
        .ToDictionary(d=>d.Id);

    public static TweakGoal[] Recommended() => SafeIds.Take(5).Where(Allowed.ContainsKey).Select(id=>new TweakGoal(id,true)).ToArray();

    public static TweakProfile Parse(string json)
    {
        if (json.Length > 65536) throw new InvalidDataException();
        var profile = JsonSerializer.Deserialize<TweakProfile>(json,Options);
        if (profile is not { SchemaVersion:1, Goals.Length:>0 and <=128, Name.Length:>0 and <=80, Description.Length:<=400 } ||
            string.IsNullOrWhiteSpace(profile.Name) || profile.Name.Any(char.IsControl) ||
            profile.Goals.Any(g=>g == null || string.IsNullOrEmpty(g.Id) || !Allowed.ContainsKey(g.Id)) ||
            profile.Goals.DistinctBy(g=>g.Id).Count() != profile.Goals.Length) throw new InvalidDataException();
        var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var goal in profile.Goals)
        foreach (var entry in Allowed[goal.Id].RegistryEntries)
            if (!values.Add(entry.Path+"\0"+entry.Name)) throw new InvalidDataException();
        return profile;
    }

    public static string Export(TweakProfile profile)
    {
        var json = JsonSerializer.Serialize(profile,Options);
        Parse(json);
        return json;
    }
}
