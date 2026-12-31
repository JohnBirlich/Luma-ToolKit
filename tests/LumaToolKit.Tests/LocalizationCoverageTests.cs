using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class LocalizationCoverageTests
{
    private static string AppRoot
    {
        get
        {
            DirectoryInfo? path = new(AppContext.BaseDirectory);
            while (path is not null)
            {
                string app = Path.Combine(path.FullName, "src", "LumaToolKit");
                if (File.Exists(Path.Combine(app, "Services", "LocalizationService.cs"))) return app;
                path = path.Parent;
            }
            throw new DirectoryNotFoundException("LumaToolKit source tree");
        }
    }

    [Fact]
    public void ProfilePageOnlyReadsWindowsOnApplyAndRequiresConsentBeforeWriting()
    {
        var path = Path.Combine(AppRoot,"Views","Pages","TweakProfilesPage.xaml");
        var page = XDocument.Load(path);
        var actions = page.Descendants().Attributes("Click").Select(a=>a.Value).ToList();
        Assert.Contains("Apply", actions);
        Assert.DoesNotContain("Preview", actions);
        Assert.DoesNotContain("Проверить цели", File.ReadAllText(path));
        var code = File.ReadAllText(path+".cs");
        int apply = code.IndexOf("private async void Apply(",StringComparison.Ordinal);
        int confirm = code.IndexOf("if (!Confirm(prompt",StringComparison.Ordinal);
        Assert.True(apply > 0 && code.IndexOf("service.GetState(",StringComparison.Ordinal) > apply);
        Assert.True(confirm > apply && code.IndexOf("service.Apply(",StringComparison.Ordinal) > confirm);
        Assert.True(code.IndexOf("service.Restore(",StringComparison.Ordinal) > confirm);
    }

    private static HashSet<string> Keys()
    {
        string code = File.ReadAllText(Path.Combine(AppRoot, "Services", "LocalizationService.cs"));
        return Regex.Matches(code, @"\[\s*(?<key>""(?:\\.|[^""\\])*"")\s*\]\s*=")
            .Select(m => JsonSerializer.Deserialize<string>(m.Groups["key"].Value)!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void AllRussianStaticUiStringsAndFormattedBindingsHaveEnglishTranslations()
    {
        var keys = Keys();
        var missing = new List<string>();
        var attributes = new HashSet<string>(StringComparer.Ordinal)
        { "Text", "Content", "Header", "Title", "ToolTip", "Name", "HelpText", "Tag" };
        foreach (string file in Directory.EnumerateFiles(Path.Combine(AppRoot, "Views"), "*.xaml", SearchOption.AllDirectories))
        {
            foreach (XAttribute a in XDocument.Load(file).Descendants().Attributes())
            {
                if (!attributes.Contains(a.Name.LocalName.Split('.').Last())) continue;
                string value = a.Value;
                if (value.StartsWith('{'))
                {
                    Match format = Regex.Match(value, @"ConverterParameter='(?<format>[^']+)'");
                    if (!format.Success) continue;
                    value = format.Groups["format"].Value;
                    if (value.StartsWith("{}")) value = value[2..];
                }
                if (Regex.IsMatch(value, "[А-Яа-яЁё]") && !keys.Contains(value))
                    missing.Add($"{Path.GetFileName(file)}: {value}");
            }
        }
        Assert.Empty(missing.Distinct());
    }

    [Fact]
    public void BuiltInTweakerNamesAndWarningsHaveEnglishTranslations()
    {
        var keys = Keys();
        string catalog = File.ReadAllText(Path.GetFullPath(Path.Combine(AppRoot, "..", "LumaToolKit.Core", "Services", "TweakerCatalog.cs")));
        var pairs = Regex.Matches(catalog, @"\w+\(\s*""[^""]+""\s*,\s*""(?<name>[^""]+)""\s*,\s*""(?<hint>[^""]+)""\s*,\s*""[^""]+""\s*,\s*TweakerProfileScope")
            .Cast<Match>().Concat(Regex.Matches(catalog, @"Id\s*=\s*""[^""]+""\s*,\s*Name\s*=\s*""(?<name>[^""]+)""\s*,\s*Hint\s*=\s*""(?<hint>[^""]+)""").Cast<Match>()).ToArray();
        Assert.True(pairs.Length >= 123);
        Assert.Empty(pairs.SelectMany(m => new[] { m.Groups["name"].Value, m.Groups["hint"].Value })
            .Where(s => Regex.IsMatch(s, "[А-Яа-яЁё]") && !keys.Contains(s)).Distinct());
    }

    [Fact]
    public void BundledRussianAppAndSourceDescriptionsHaveEnglishTranslations()
    {
        var keys = Keys();
        var missing = new List<string>();
        foreach (var (file, array, fields) in new[]
        {
            ("apps.json", "applications", new[] { "description" }),
            ("sources.json", "sources", new[] { "notes", "distributionNote" })
        })
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppRoot, "Defaults", file)));
            foreach (var entry in json.RootElement.GetProperty(array).EnumerateArray())
                foreach (string field in fields)
                    if (entry.TryGetProperty(field, out JsonElement text) && text.ValueKind == JsonValueKind.String &&
                        text.GetString() is { } value && Regex.IsMatch(value, "[А-Яа-яЁё]") && !keys.Contains(value))
                        missing.Add($"{file}: {value}");
        }
        Assert.Empty(missing);
    }

    [Fact]
    public void RecommendedAppsUseResponsiveCardWidth()
    {
        var overview = XDocument.Load(Path.Combine(AppRoot, "Views", "Pages", "OverviewPage.xaml"));
        var items = overview.Descendants().Single(e => e.Name.LocalName == "ItemsControl" &&
            (string?)e.Attribute("ItemsSource") == "{Binding RecommendedApps}");
        var panel = items.Descendants().Single(e => e.Name.LocalName == "ItemsPanelTemplate").Descendants().Single(e => e.Name.LocalName == "WrapPanel");
        Assert.Contains("ResponsiveCardWidthConverter", (string?)panel.Attribute("ItemWidth"));
        var card = items.Descendants().First(e => e.Name.LocalName == "Border");
        Assert.Null(card.Attribute("Width"));
    }
}
