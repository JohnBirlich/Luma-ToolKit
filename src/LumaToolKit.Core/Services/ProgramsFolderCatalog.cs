using System.Security.Cryptography;
using System.Text;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Builds transient catalog entries from the canonical Programs/{Category}/{Application}
/// directory tree. The filesystem is the source of newly discovered applications; apps.json
/// remains the source of user-authored metadata for entries that are already registered.
/// </summary>
public static class ProgramsFolderCatalog
{
    private static readonly HashSet<string> StorageFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Installer", "Portable", "Package"
    };

    public static IReadOnlyList<AppEntry> DiscoverUnregisteredFolders(
        string programsDirectory,
        IEnumerable<AppEntry> registeredEntries,
        Func<string?, string?> resolvePath,
        Func<string, string> toPortablePath)
    {
        ArgumentNullException.ThrowIfNull(registeredEntries);
        ArgumentNullException.ThrowIfNull(resolvePath);
        ArgumentNullException.ThrowIfNull(toPortablePath);
        if (string.IsNullOrWhiteSpace(programsDirectory) || !Directory.Exists(programsDirectory)) return [];

        string root = Path.GetFullPath(programsDirectory);
        var registeredFolders = new HashSet<string>(PathComparer);
        foreach (AppEntry entry in registeredEntries)
        {
            if (entry is null) continue;
            string configuredPath = entry.Path;
            string? resolved = resolvePath(configuredPath);
            if (string.IsNullOrWhiteSpace(resolved))
            {
                configuredPath = entry.MainExecutable;
                resolved = resolvePath(configuredPath);
            }
            if (string.IsNullOrWhiteSpace(resolved)) continue;
            string candidate = Path.GetFullPath(resolved);
            RegisterDeclaredStockFolder(root, configuredPath, candidate, registeredFolders);
            if (File.Exists(candidate) ||
                (!Directory.Exists(candidate) && WindowsProgramFiles.IsLauncher(Path.GetExtension(candidate))))
            {
                candidate = Path.GetDirectoryName(candidate) ?? candidate;
            }
            if (StorageFolders.Contains(Path.GetFileName(candidate) ?? string.Empty))
            {
                candidate = Path.GetDirectoryName(candidate) ?? candidate;
            }
            registeredFolders.Add(Normalize(candidate));
        }

        var discovered = new List<AppEntry>();
        IEnumerable<string> categories;
        try { categories = Directory.EnumerateDirectories(root, "*", SafeDirectories()).ToArray(); }
        catch { return []; }

        foreach (string categoryDirectory in categories)
        {
            string categoryFolder = Path.GetFileName(categoryDirectory) ?? string.Empty;
            if (!UsbHierarchyCatalog.KnownCategorySubfolders.Contains(categoryFolder, StringComparer.OrdinalIgnoreCase))
                continue;

            string categoryKey = CategoryCatalog.NormalizeAssignableKey(categoryFolder);
            IEnumerable<string> appDirectories;
            try { appDirectories = Directory.EnumerateDirectories(categoryDirectory, "*", SafeDirectories()).ToArray(); }
            catch { continue; }

            foreach (string appDirectory in appDirectories)
            {
                string fullAppDirectory = Path.GetFullPath(appDirectory);
                if (registeredFolders.Contains(Normalize(fullAppDirectory)) ||
                    RetiredBuiltInCatalog.IsRetiredFolder(categoryFolder, Path.GetFileName(fullAppDirectory))) continue;

                HashSet<string> children;
                try
                {
                    children = Directory.EnumerateDirectories(fullAppDirectory, "*", SafeDirectories())
                        .Select(path => Path.GetFileName(path) ?? string.Empty)
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                }
                catch { children = new HashSet<string>(StringComparer.OrdinalIgnoreCase); }

                string programType = children.Contains("Portable") ? nameof(ProgramType.Portable)
                    : children.Contains("Installer") ? nameof(ProgramType.Installer)
                    : children.Contains("Package") ? nameof(ProgramType.Package)
                    : nameof(ProgramType.Portable);

                // An empty Portable placeholder must not mask a populated Installer folder.
                if (children.Contains("Portable") && children.Contains("Installer"))
                {
                    try
                    {
                        if (!Directory.EnumerateFileSystemEntries(Path.Combine(fullAppDirectory, "Portable"), "*", SafeDirectories()).Any() &&
                            Directory.EnumerateFiles(Path.Combine(fullAppDirectory, "Installer"), "*", SafeDirectories())
                                .Any(file => WindowsProgramFiles.IsApplication(Path.GetExtension(file))))
                            programType = nameof(ProgramType.Installer);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }

                // A single package in the program root needs no Installer subfolder.
                if (programType == nameof(ProgramType.Portable) && !children.Contains("Portable"))
                {
                    try
                    {
                        var files = Directory.EnumerateFiles(fullAppDirectory, "*", SafeDirectories())
                            .Where(file => WindowsProgramFiles.IsLauncher(Path.GetExtension(file))).Take(2).ToArray();
                        if (files.Length == 1 && WindowsProgramFiles.IsPackage(Path.GetExtension(files[0])))
                            programType = nameof(ProgramType.Installer);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }

                string name = Path.GetFileName(fullAppDirectory) ?? string.Empty;
                string id = CreateStableId(categoryKey, name, Path.GetRelativePath(root, fullAppDirectory));
                discovered.Add(new AppEntry
                {
                    Id = id,
                    Name = name,
                    Category = categoryKey,
                    Profiles = [ProfileKeys.Basic, ProfileKeys.Advanced],
                    ProgramType = programType,
                    Path = toPortablePath(fullAppDirectory),
                    MainExecutable = string.Empty,
                    SourceId = id,
                    IsBrowser = string.Equals(categoryKey, "Browsers", StringComparison.OrdinalIgnoreCase)
                });
            }
        }

        return discovered
            .OrderBy(entry => entry.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    private static void RegisterDeclaredStockFolder(string root, string configuredPath, string resolved,
        HashSet<string> registeredFolders)
    {
        const string prefix = "../Programs/";
        string relative = configuredPath.Replace('\\', '/');
        if (!relative.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(resolved))
            return;

        string libraryPath = relative[3..];
        // The resolver chose a known, exact legacy executable. The originally configured
        // folder still belongs to this registered card, even when it is empty.
        // Do not collapse other copies or applications sharing the same display name.
        if (!UsbHierarchyCatalog.GetCompatibleStockPaths(libraryPath).Any(alias =>
                PathComparer.Equals(Path.GetFullPath(Path.Combine(root, alias["Programs/".Length..])), resolved)))
            return;

        string[] segments = relative[prefix.Length..].Split('/');
        if (segments.Length >= 3)
            registeredFolders.Add(Normalize(Path.Combine(root, segments[0], segments[1])));
    }

    private static EnumerationOptions SafeDirectories() => new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = true,
        RecurseSubdirectories = false
    };

    private static StringComparer PathComparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static string CreateStableId(string category, string name, string relativePath)
    {
        string slug = string.Join("-", (category + "-" + name)
            .ToLowerInvariant()
            .Split(new[] { ' ', '-', '_', '.', '(', ')', '[', ']' }, StringSplitOptions.RemoveEmptyEntries));
        slug = new string(slug.Where(character => char.IsLetterOrDigit(character) || character == '-').ToArray());
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(relativePath.Replace('\\', '/').ToLowerInvariant())))[..8].ToLowerInvariant();
        return $"folder-{slug}-{hash}";
    }
}
