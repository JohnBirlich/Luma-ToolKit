using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LumaToolKit.Core.Services;

public sealed record InstalledProduct(string Key, string Name, string Publisher, string Version, string Source,
    string Architecture, string Date, string Kind, string? DetectionId = null);
public sealed record InstallerInfo(string Id,string Name,string Publisher,string? Version,bool Available,string[] Detect);
public enum InventoryState { Unmatched, Missing, Unknown, Current, Update }
public sealed record InventoryMatch(InstalledProduct Product, InstallerInfo? Installer, InventoryState State, bool Manual);

public static class InstalledInventory
{
    private static string Clean(string text) => Regex.Replace(text.Trim(),@"\s+"," ").ToUpperInvariant();
    private static string Publisher(string value) => Clean(value) switch
    {
        "КОРПОРАЦИЯ МАЙКРОСОФТ" => "MICROSOFT CORPORATION",
        var other => other
    };

    public static bool Newer(string? installed,string? local,out bool comparable)
    {
        static Version? Parse(string? value)
        {
            if (value is null || !Regex.IsMatch(value,@"\A[0-9]+(?:\.[0-9]+){1,3}\z") || !Version.TryParse(value,out var v)) return null;
            return new(v.Major,v.Minor,Math.Max(v.Build,0),Math.Max(v.Revision,0));
        }
        var a = Parse(installed);
        var b = Parse(local);
        comparable = a != null && b != null;
        return comparable && b > a;
    }

    public static InventoryMatch Match(InstalledProduct p, IReadOnlyList<InstallerInfo> cards, string? binding)
    {
        var matches = cards.Where(c => binding != null ? c.Id == binding : p.DetectionId != null ? c.Id == p.DetectionId :
            Clean(p.Name) == Clean(c.Name) && !string.IsNullOrWhiteSpace(p.Publisher) &&
            Publisher(c.Publisher) == Publisher(p.Publisher)).ToArray();
        var card = matches.Length == 1 ? matches[0] : null;
        var state = card == null ? InventoryState.Unmatched : !card.Available ? InventoryState.Missing :
            Newer(p.Version,card.Version,out var comparable) ? InventoryState.Update :
            comparable ? InventoryState.Current : InventoryState.Unknown;
        return new(p,card,state,binding != null);
    }

    [SupportedOSPlatform("windows")]
    public static InstalledProduct[] Read(InstallerInfo[] cards,CancellationToken token)
    {
        var items = new Dictionary<string,InstalledProduct>(StringComparer.OrdinalIgnoreCase);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sub in new[]{"Uninstall","App Paths"})
        foreach (var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})
        foreach (var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive,view);
                using var group = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\"+sub);
                if (group == null) continue;
                string scope = hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM";
                foreach (string key in group.GetSubKeyNames())
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        using var k = group.OpenSubKey(key);
                        if (k == null) continue;
                        string Get(string name) => k.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString()?.Trim() ?? "";
                        string source = $"{scope} • {sub} • {(view == RegistryView.Registry64 ? "64" : "32")}";
                        if (sub == "App Paths") { AddFile(Get(""),source,null); continue; }
                        string name = Get("DisplayName");
                        if (name.Length == 0 || Get("SystemComponent") == "1" || Get("ParentKeyName").Length > 0) continue;
                        bool msi = Get("WindowsInstaller") == "1";
                        string date = DateTime.TryParseExact(Get("InstallDate"),"yyyyMMdd",CultureInfo.InvariantCulture,
                            DateTimeStyles.None,out var when) && when <= DateTime.Today ? when.ToString("yyyy-MM-dd") : "—";
                        var version = Get("DisplayVersion");
                        string id = $"{scope}/{key}/{(msi ? "MSI" : Clean(name))}";
                        if (items.TryGetValue(id,out var previous) && previous.Version != version) id += "/" + view;
                        string arch = Regex.IsMatch(name,@"\bx64\b",RegexOptions.IgnoreCase) ? "x64" :
                            Regex.IsMatch(name,@"\bx86\b",RegexOptions.IgnoreCase) ? "x86" : "—";
                        items.TryAdd(id,new(id,name,Get("Publisher"),version,source,arch,date,
                            msi ? "MSI" : Get("UninstallString").Contains(".exe",StringComparison.OrdinalIgnoreCase) ? "EXE" : "—"));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException) { }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
        foreach (var card in cards)
        foreach (string path in card.Detect)
        {
            token.ThrowIfCancellationRequested();
            AddFile(path,"installedDetectPaths",card.Id);
        }
        return items.Values.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();

        void AddFile(string raw,string source,string? detection)
        {
            try
            {
                string path = Environment.ExpandEnvironmentVariables(raw.Trim('"'));
                if (!Regex.IsMatch(path,@"^[A-Za-z]:\\") || !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileName(path).Equals("Luma-ToolKit.exe",StringComparison.OrdinalIgnoreCase)
                    || new DriveInfo(path[..3]).DriveType != DriveType.Fixed || !File.Exists(path)) return;
                new VolumeGuard(path[..3]).Check(path);
                if (!paths.Add(path)) return;
                var file = FileVersionInfo.GetVersionInfo(path);
                string name = file.ProductName?.Trim() ?? "";
                if (name.Length == 0 || items.Values.Any(x => Clean(x.Name) == Clean(name) &&
                    Publisher(x.Publisher) == Publisher(file.CompanyName ?? "") && x.Version == file.ProductVersion)) return;
                string id = "exe/"+path;
                items.TryAdd(id,new(id,name,file.CompanyName ?? "",file.ProductVersion ?? "",source,"—","—","EXE",detection));
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
        }
    }
}
