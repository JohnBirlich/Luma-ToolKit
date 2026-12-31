using System.Security.Cryptography;
using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

public enum UsbMatchState { Exact, Resolved, NeedsSelection, Missing, OutsideLibrary, System }
public sealed record UsbFileCandidate(string FullPath, string RelativePath, long Bytes, DateTime ModifiedUtc);
public sealed record UsbMatchRow(string Id, string Name, string Configured, string? Resolved, UsbMatchState State,
    IReadOnlyList<UsbFileCandidate> Candidates, bool CanBind, string? Notice = null, bool CanChooseVersion = false)
{
    public bool CanSelect(UsbFileCandidate candidate) => Candidates.Contains(candidate) &&
        (CanBind || CanChooseVersion && UsbCatalogDiagnostics.IsAlternativeVersion(Resolved, candidate.FullPath));

    public IReadOnlyList<UsbFileCandidate> DisplayedCandidates => CanChooseVersion
        ? Candidates.Where(file => string.Equals(file.FullPath, Resolved, StringComparison.OrdinalIgnoreCase) || CanSelect(file)).ToArray()
        : Candidates;

    public string StateLabel => CanChooseVersion ? "Несколько версий" : State switch
    {
        UsbMatchState.Exact => "Точное совпадение", UsbMatchState.Resolved => "Найден другим путём",
        UsbMatchState.NeedsSelection => "Требует выбора", UsbMatchState.Missing => "Файл не найден",
        UsbMatchState.OutsideLibrary => "Вне Programs", _ => "Системная программа"
    };
}
public static class UsbMatchFilter
{
    public static IReadOnlyList<UsbMatchRow> Apply(IEnumerable<UsbMatchRow> rows, string? query, bool issuesOnly)
    {
        string term = (query ?? string.Empty).Trim();
        bool Contains(string? value) => value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
        return rows.Where(row => (!issuesOnly || row.State is UsbMatchState.NeedsSelection or UsbMatchState.Missing)
                && (term.Length == 0 || Contains(row.Name) || Contains(row.Configured) || Contains(row.Resolved)
                    || row.Candidates.Any(candidate => Contains(candidate.RelativePath))))
            .OrderBy(row => row.State == UsbMatchState.NeedsSelection ? 0 : row.State == UsbMatchState.Missing ? 1 : 2)
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
}

public sealed record UsbDuplicateGroup(string Sha256, long Bytes, IReadOnlyList<string> Paths);
public sealed record UsbDiagnosticReport(string ProgramsRoot, int FileCount, int DirectoryCount, long Bytes,
    IReadOnlyList<UsbMatchRow> Matches, IReadOnlyList<string> EmptyAppFolders, IReadOnlyList<string> EmptyVariantFolders, IReadOnlyList<string> MissingFolders,
    IReadOnlyList<IReadOnlyList<string>> DuplicateAppFolders, IReadOnlyList<UsbDuplicateGroup> DuplicateFiles,
    IReadOnlyList<string> Warnings, bool ComparedContent)
{
    public IReadOnlyList<UsbUsage> Usage { get; init; } = [];
    public DateTimeOffset Scanned { get; init; }
    public long Milliseconds { get; init; }
    public long? Capacity { get; init; }
    public long? Free { get; init; }
    public IReadOnlyList<string> UpdatesOnly { get; init; } = [];
}

/// <summary>Explicit, read-only inventory. Program identity is the category + app folder, not a file hash.</summary>
public sealed class UsbCatalogDiagnostics
{
    private static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private static readonly HashSet<string> Executables = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".msi", ".msix" };
    private static readonly HashSet<string> KnownLeaves = new(StringComparer.OrdinalIgnoreCase) { "Installer", "Portable", "Package" };
    private readonly IPathService _paths;
    private readonly IAppAvailabilityService _availability;

    public UsbCatalogDiagnostics(IPathService paths, IAppAvailabilityService? availability = null)
    {
        _paths = paths;
        _availability = availability ?? new AppAvailabilityService(paths);
    }

    public UsbDiagnosticReport Scan(IReadOnlyList<AppEntry> entries, bool compareContent, CancellationToken token = default, IProgress<int>? hashed = null)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var media = new VolumeGuard(_paths.ActiveStorageRoot);
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_paths.ProgramsDirectory));
        if (!Directory.Exists(root) || !IsUnlinkedPath(root)) throw new IOException("Programs отсутствует или является ссылкой.");
        media.Check(root);
        var files = new Dictionary<string, UsbFileCandidate>(Paths);
        var directories = new HashSet<string>(Paths) { root };
        var warnings = new List<string>();
        var incompleteApps = new HashSet<string>(Paths);
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out string? dir))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (!IsUnlinkedPath(dir)) { warnings.Add($"Пропущена недоступная папка или ссылка: {dir}"); MarkIncomplete(dir); continue; }
                foreach (string path in Directory.EnumerateFileSystemEntries(dir))
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        FileAttributes attr = File.GetAttributes(path);
                        if ((attr & FileAttributes.ReparsePoint) != 0)
                        {
                            warnings.Add($"Пропущена ссылка: {path}");
                            MarkIncomplete(path);
                            continue;
                        }
                        if ((attr & FileAttributes.Directory) != 0)
                        {
                            directories.Add(path);
                            pending.Push(path);
                        }
                        else
                        {
                            var info = new FileInfo(path);
                            files[path] = new UsbFileCandidate(path, Path.GetRelativePath(root, path), info.Length, info.LastWriteTimeUtc);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { warnings.Add($"Не удалось прочитать {path}: {ex.Message}"); MarkIncomplete(path); }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { warnings.Add($"Не удалось прочитать {dir}: {ex.Message}"); MarkIncomplete(dir); }
        }
        void MarkIncomplete(string path)
        {
            string? app = AppFolder(root, path);
            if (app is not null) incompleteApps.Add(app);
        }

        var appFolders = directories.Where(d => RelativeParts(root, d)?.Length == 2).OrderBy(d => d, Paths).ToArray();
        var filesByApp = files.Values.Where(f => AppFolder(root, f.FullPath) is not null)
            .ToLookup(f => AppFolder(root, f.FullPath)!, Paths);
        var empty = appFolders.Where(d => !filesByApp[d].Any() && !incompleteApps.Contains(d))
            .Select(d => Path.GetRelativePath(root, d)).ToArray();
        var emptyVariants = directories.Where(d => RelativeParts(root, d) is { Length: 3 } parts && KnownLeaves.Contains(parts[2]))
            .Where(d => AppFolder(root, d) is { } app && !incompleteApps.Contains(app) &&
                !filesByApp[app].Any(f => IsWithin(d, f.FullPath)))
            .Select(d => Path.GetRelativePath(root, d)).OrderBy(d => d, Paths).ToArray();
        var duplicateFolders = appFolders.GroupBy(d => NormalizeName(Path.GetFileName(d)), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Key.Length > 0 && g.Count() > 1)
            .Select(g => (IReadOnlyList<string>)g.Select(d => Path.GetRelativePath(root, d)).ToArray()).ToArray();
        var missing = _paths.GetExpectedUsbRelativeFolders(entries.Where(e => !IsDerived(e)))
            .Select(p => Path.GetFullPath(Path.Combine(_paths.ActiveStorageRoot, p)))
            .Where(p => IsWithin(root, p) && !directories.Contains(p))
            .Select(p => Path.GetRelativePath(root, p)).ToArray();

        var discovered = ProgramsFolderCatalog.DiscoverUnregisteredFolders(root, entries.Where(e => !IsDerived(e)),
            _paths.TryResolvePath, p => _paths.ToPortablePath(p).Path);
        var matches = new List<UsbMatchRow>();
        var updates = new List<string>();
        foreach (AppEntry entry in entries.Where(e => !IsDerived(e)).Concat(discovered))
        {
            token.ThrowIfCancellationRequested();
            string configured = entry.EffectiveExecutablePath;
            if (entry.ParsedProgramType == ProgramType.System)
            { matches.Add(new(entry.Id, entry.Name, configured, null, UsbMatchState.System, [], false)); continue; }
            string? literal = LiteralPath(configured);
            string? app = literal is null ? null : AppFolder(root, literal);
            if (app is null)
            { matches.Add(new(entry.Id, entry.Name, configured, null, UsbMatchState.OutsideLibrary, [], false)); continue; }
            var candidates = filesByApp[app].Where(f => IsCandidate(root, entry, literal!, f.FullPath))
                .OrderBy(f => f.RelativePath, Paths).ToArray();
            string? resolved = null;
            // Avoid probing unknown/link-backed locations, and validate that the result exists in the inventory.
            if (IsUnlinkedPath(app, allowMissing: true) && IsUnlinkedPath(literal!, allowMissing: true))
            {
                try
                {
                    var snapshot = _availability.Inspect(entry, includeFileVersion: false);
                    if (snapshot.State == ProgramState.UpdateOnly) updates.Add(entry.Id);
                    var found = snapshot.ResolvedPrimaryExecutable;
                    if (found is not null && files.ContainsKey(found)) resolved = found;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { warnings.Add($"{entry.Name}: {ex.Message}"); }
            }
            UsbMatchState state = resolved is not null ? (Paths.Equals(literal, resolved) ? UsbMatchState.Exact : UsbMatchState.Resolved)
                : candidates.Length > 0 ? UsbMatchState.NeedsSelection : UsbMatchState.Missing;
            bool canBind = state == UsbMatchState.NeedsSelection && string.IsNullOrWhiteSpace(entry.Sha256) && !incompleteApps.Contains(app);
            string? notice = entry.Id.Equals("office-pro-plus", StringComparison.OrdinalIgnoreCase) &&
                filesByApp[app].Any(f => IsOfficeUpdate(f.FullPath))
                ? "Пакет обновления Office/SP/KB не является полным установщиком Office; он исключён из кандидатов." : null;
            if (canBind && IsDerived(entry)) notice = "Выбранный файл будет сохранён как постоянная карточка. Скрипты BAT/CMD могут выполнять команды Windows; выбирайте только доверенный файл.";
            bool canChooseVersion = resolved is not null && string.IsNullOrWhiteSpace(entry.Sha256) &&
                !incompleteApps.Contains(app) && candidates.Any(f => Paths.Equals(f.FullPath, resolved)) &&
                candidates.Any(f => IsAlternativeVersion(resolved, f.FullPath));
            if (canChooseVersion) notice = "Обнаружены файлы с совпадающим названием и разными версиями. Выберите нужный файл вручную.";
            matches.Add(new(entry.Id, entry.Name, configured, resolved, state, candidates, canBind, notice, canChooseVersion));
        }
        var duplicates = new List<UsbDuplicateGroup>();
        if (compareContent)
        {
            int checkedFiles = 0;
            byte[] buffer = new byte[128 * 1024];
            foreach (var group in files.Values.Where(f => f.Bytes > 0).GroupBy(f => f.Bytes).Where(g => g.Count() > 1))
            {
                var hashes = new List<(UsbFileCandidate File, string Hash)>();
                foreach (var file in group)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if (!StillSameFile(file)) throw new IOException("файл изменился после инвентаризации");
                        using var stream = File.Open(media.Check(file.FullPath), FileMode.Open, FileAccess.Read, FileShare.Read);
                        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                        int n;
                        while ((n = stream.Read(buffer)) > 0) { token.ThrowIfCancellationRequested(); hash.AppendData(buffer, 0, n); }
                        if (!StillSameFile(file)) throw new IOException("файл изменился при чтении");
                        hashed?.Report(++checkedFiles);
                        hashes.Add((file, Convert.ToHexString(hash.GetHashAndReset())));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { warnings.Add($"SHA-256 {file.RelativePath}: {ex.Message}"); }
                }
                duplicates.AddRange(hashes.GroupBy(h => h.Hash).Where(g => g.Count() > 1)
                    .Select(g => new UsbDuplicateGroup(g.Key, group.Key, g.Select(h => h.File.RelativePath).ToArray())));
            }
        }
        token.ThrowIfCancellationRequested();
        media.Check(root);
        long? capacity = null, free = null;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(root)!);
            capacity = drive.TotalSize;
            free = drive.AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { warnings.Add(ex.Message); }
        var usage = files.Values.GroupBy(file=>Path.GetRelativePath(root,AppFolder(root,file.FullPath) ?? root),Paths)
            .Select(g=>new UsbUsage(g.Key.Split(Path.DirectorySeparatorChar)[0],g.Key,g.Count(),g.Sum(f=>f.Bytes)))
            .OrderByDescending(u=>u.Bytes).ToArray();
        return new(root, files.Count, directories.Count - 1, files.Values.Sum(f => f.Bytes), matches, empty, emptyVariants, missing,
            duplicateFolders, duplicates.OrderByDescending(g => g.Bytes * (g.Paths.Count - 1)).ToArray(), warnings, compareContent)
        {
            Usage = usage, Scanned = DateTimeOffset.UtcNow, Milliseconds = watch.ElapsedMilliseconds,
            Capacity = capacity, Free = free, UpdatesOnly = updates
        };
    }

    // Revalidate the exact file and scope immediately before the user-approved config write.
    public bool TryCreateBinding(AppEntry entry, UsbFileCandidate candidate, out AppEntry? updated)
    {
        updated = null;
        string root = Path.GetFullPath(_paths.ProgramsDirectory);
        string? literal = LiteralPath(entry.EffectiveExecutablePath);
        if (literal is null || entry.ParsedProgramType == ProgramType.System ||
            !string.IsNullOrWhiteSpace(entry.Sha256) || !IsCandidate(root, entry, literal, candidate.FullPath) ||
            !StillSameFile(candidate) || !IsUnlinkedPath(root)) return false;
        // Never replace a live primary through this missing-path workflow.
        if (_availability.Inspect(entry, includeFileVersion: false).IsPrimaryAvailable) return false;
        updated = CreateBinding(entry, candidate);
        return true;
    }

    // Card installation needs only this application's top-level Installer directory,
    // never a full USB inventory or expensive executable version metadata.
    public IReadOnlyList<UsbFileCandidate> GetInstallerVersionChoices(AppEntry entry)
    {
        if (entry.ParsedProgramType != ProgramType.Installer || !string.IsNullOrWhiteSpace(entry.Sha256)) return [];
        try
        {
            string root = Path.GetFullPath(_paths.ProgramsDirectory);
            string? literal = LiteralPath(entry.EffectiveExecutablePath);
            string? app = literal is null ? null : AppFolder(root, literal);
            if (literal is null || app is null || !IsUnlinkedPath(root) || !IsUnlinkedPath(app)) return [];
            string? resolved = _availability.Inspect(entry, includeFileVersion: false).ResolvedPrimaryExecutable;
            string folder = Path.Combine(app, "Installer");
            if (Path.HasExtension(literal) && Paths.Equals(Path.GetDirectoryName(literal), app)) folder = app;
            if (!Directory.Exists(folder) || !IsUnlinkedPath(folder)) return [];

            string anchor = resolved is not null && Paths.Equals(Path.GetDirectoryName(resolved), folder) ? resolved :
                Path.HasExtension(literal) ? literal : Path.Combine(folder, Path.GetFileName(app) + ".exe");
            // An unresolved default filename is not a license to pick arbitrary helpers.
            // Compare against the exact configured filename or app folder name.
            var result = new List<UsbFileCandidate>();
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly))
            {
                if (!IsCandidate(root, entry, literal, file) || !IsUnlinkedPath(file) ||
                    (!Paths.Equals(file, anchor) && !IsAlternativeVersion(anchor, file))) continue;
                var info = new FileInfo(file);
                if (info.Exists) result.Add(new(file, Path.GetRelativePath(root, file), info.Length, info.LastWriteTimeUtc));
            }
            return result.Count >= 2 ? result.OrderBy(x => x.RelativePath, Paths).ToArray() : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }

    public bool TryPrepareVersionInstall(AppEntry entry, UsbFileCandidate selected, out AppEntry? prepared)
    {
        prepared = null;
        if (!GetInstallerVersionChoices(entry).Contains(selected) || !StillSameFile(selected)) return false;
        // An ephemeral execution copy, never written into apps.json.
        var clone = CreateBinding(entry, selected);
        clone.Variants = [];
        clone.AdditionalExecutables = [];
        prepared = clone;
        return true;
    }

    public static bool IsCurrentVersionFile(UsbFileCandidate file) => StillSameFile(file);

    // Explicit alternative-file selection is separate from missing-path recovery.
    // Revalidate the previously displayed primary and the selected file on the same media.
    public bool TryCreateVersionBinding(AppEntry entry, UsbFileCandidate candidate, string expectedPrimary, out AppEntry? updated)
    {
        updated = null;
        string root = Path.GetFullPath(_paths.ProgramsDirectory);
        string? literal = LiteralPath(entry.EffectiveExecutablePath);
        if (literal is null || entry.ParsedProgramType == ProgramType.System ||
            !string.IsNullOrWhiteSpace(entry.Sha256) || !IsCandidate(root, entry, literal, candidate.FullPath) ||
            !IsCandidate(root, entry, literal, expectedPrimary) || !IsAlternativeVersion(expectedPrimary, candidate.FullPath) ||
            !StillSameFile(candidate) || !IsUnlinkedPath(root) || !IsUnlinkedPath(expectedPrimary)) return false;
        var snapshot = _availability.Inspect(entry, includeFileVersion: false);
        if (!snapshot.IsPrimaryAvailable || !Paths.Equals(snapshot.ResolvedPrimaryExecutable, expectedPrimary)) return false;

        updated = CreateBinding(entry, candidate);
        return true;
    }

    internal static bool IsAlternativeVersion(string? primary, string candidate)
    {
        if (primary is null || Paths.Equals(primary, candidate) ||
            !Paths.Equals(Path.GetDirectoryName(primary), Path.GetDirectoryName(candidate)) ||
            !Paths.Equals(Path.GetExtension(primary), Path.GetExtension(candidate))) return false;

        // A folder may contain several different executables (VentoyPlugson,
        // Updater, peview, etc.). A shared folder alone is not version identity.
        string Family(string path, out bool versioned)
        {
            string stem = Path.GetFileNameWithoutExtension(path);
            // LDPlayer's named download stubs encode the major version directly
            // after the product name. Recognize this exact family only in its
            // own emulator Installer folder, never across separate app folders.
            string? parent = Path.GetDirectoryName(path);
            string? appFolder = parent is null ? null : Path.GetDirectoryName(parent);
            string? categoryFolder = appFolder is null ? null : Path.GetDirectoryName(appFolder);
            bool ldPlayerFolder = string.Equals(Path.GetFileName(parent), "Installer", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetFileName(categoryFolder), "Emulators", StringComparison.OrdinalIgnoreCase) &&
                System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(appFolder) ?? "", @"^LDPlayer\d*$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                    TimeSpan.FromMilliseconds(50));
            if (ldPlayerFolder && System.Text.RegularExpressions.Regex.IsMatch(stem, @"^LDPlayer\d+_ens_\d+_ld$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                    TimeSpan.FromMilliseconds(50)))
            {
                versioned = true;
                return "LDPlayer";
            }
            // Preserve explicit architecture names while removing numeric version tokens.
            stem = System.Text.RegularExpressions.Regex.Replace(stem, @"\b(x86|win)[_-](32|64)\b", "$1$2",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                TimeSpan.FromMilliseconds(50));
            string family = System.Text.RegularExpressions.Regex.Replace(stem,
                @"(?:[-_.\s]v\d+(?:[._]\d+)*|[-_.\s]\d+(?:[._]\d+)+|(?<=[A-Za-z])\d+(?:[._]\d+)+|[-_.\s](?!(?:32|64|86)(?:$|[-_.\s]))\d+)(?=$|[-_.\s])",
                "", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                TimeSpan.FromMilliseconds(50));
            versioned = !string.Equals(stem, family, StringComparison.Ordinal);
            return new string(family.Where(char.IsLetterOrDigit).ToArray());
        }
        string a = Family(primary, out bool aVersioned);
        string b = Family(candidate, out bool bVersioned);
        return (aVersioned || bVersioned) && a.Length >= 3 &&
            string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    private AppEntry CreateBinding(AppEntry entry, UsbFileCandidate candidate)
    {
        var clone = entry.Clone();
        string relative = _paths.ToPortablePath(candidate.FullPath).Path;
        clone.Path = relative;
        clone.MainExecutable = relative;
        // Old command-line flags may not be valid for a different installer; require reconfiguration.
        clone.Arguments = string.Empty;
        clone.SilentArguments = string.Empty;
        clone.SupportsSilentInstall = false;
        clone.WorkingDirectory = string.Empty;
        return clone;
    }

    private string? LiteralPath(string configured)
    {
        if (string.IsNullOrWhiteSpace(configured) || configured.Contains('%')) return null;
        try
        {
            string normalized = configured.Replace('\\', '/');
            if (normalized.StartsWith("../", StringComparison.Ordinal))
                return Path.GetFullPath(Path.Combine(_paths.ActiveStorageRoot, normalized[3..]));
            return Path.GetFullPath(Path.Combine(_paths.BaseDirectory, normalized));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return null; }
    }
    private static string NormalizeName(string name) => new(name.Where(char.IsLetterOrDigit).ToArray());
    private static bool IsDerived(AppEntry e) => e.Id.StartsWith("folder-", StringComparison.OrdinalIgnoreCase);
    private static bool IsWithin(string root, string path) => RelativeParts(root, path) is { Length: > 0 };
    private static string[]? RelativeParts(string root, string path)
    {
        string rel = Path.GetRelativePath(root, path);
        if (rel == ".") return [];
        if (Path.IsPathRooted(rel) || rel == ".." || rel.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return null;
        return rel.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
    }
    private static string? AppFolder(string root, string path) => RelativeParts(root, path) is { Length: >= 2 } p
        ? Path.Combine(root, p[0], p[1]) : null;
    internal bool HasOfficeUpdateFile(AppEntry entry)
    {
        if (!entry.Id.Equals("office-pro-plus", StringComparison.OrdinalIgnoreCase)) return false;
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_paths.ProgramsDirectory));
        string? literal = LiteralPath(entry.EffectiveExecutablePath);
        if (literal is null || AppFolder(root, literal) is not { } app) return false;
        string directory = Path.Combine(app, "Installer");
        try
        {
            if (!Directory.Exists(directory) || !IsUnlinkedPath(directory)) return false;
            return Directory.EnumerateFiles(directory).Any(file =>
                Executables.Contains(Path.GetExtension(file)) && IsOfficeUpdate(file) &&
                IsUnlinkedPath(file) && new FileInfo(file).Length > 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal bool HasSelectablePrimaryCandidate(AppEntry entry)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_paths.ProgramsDirectory));
        string? literal = LiteralPath(entry.EffectiveExecutablePath);
        if (literal is null || AppFolder(root, literal) is not { } app || !Directory.Exists(app)) return false;
        // Limit this lightweight inspection to the exact app and its immediate storage leaf.
        foreach (string directory in new[] { app, Path.Combine(app, "Installer"), Path.Combine(app, "Portable"), Path.Combine(app, "Package") })
        {
            try
            {
                if (!Directory.Exists(directory) || !IsUnlinkedPath(directory)) continue;
                foreach (string file in Directory.EnumerateFiles(directory))
                    if (IsCandidate(root, entry, literal, file) && IsUnlinkedPath(file) && new FileInfo(file).Length > 0) return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return false;
    }

    private static bool IsCandidate(string root, AppEntry entry, string literal, string candidate)
    {
        string? app = AppFolder(root, literal);
        if (app is null || !Paths.Equals(app, AppFolder(root, candidate))) return false;
        string extension = Path.GetExtension(candidate);
        bool explicitlySelectableScript = IsDerived(entry) && entry.ParsedProgramType == ProgramType.Portable &&
            (extension.Equals(".bat", StringComparison.OrdinalIgnoreCase) || extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase));
        if (!Executables.Contains(extension) && !explicitlySelectableScript) return false;
        // A transient discovery may be promoted only from its own application folder.
        if (IsDerived(entry) && !Paths.Equals(literal, app)) return false;
        if (entry.Id.Equals("office-pro-plus", StringComparison.OrdinalIgnoreCase) && IsOfficeUpdate(candidate)) return false;
        string stem = Path.GetFileNameWithoutExtension(candidate);
        if (stem.Equals("uninstall", StringComparison.OrdinalIgnoreCase) || stem.Equals("uninst", StringComparison.OrdinalIgnoreCase) ||
            System.Text.RegularExpressions.Regex.IsMatch(stem, @"^unins\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return false;
        var parts = RelativeParts(app, candidate);
        if (parts is null || parts.Length == 0) return false;
        var expected = RelativeParts(app, literal) ?? [];
        if (expected.Length > 0 && KnownLeaves.Contains(expected[0]))
            return parts.Length == 2 && Paths.Equals(parts[0], expected[0]);
        string leaf = entry.ParsedProgramType.ToString();
        // For a direct-root configured file, do not silently cross to another storage variant.
        return expected.Length == 1 && Executables.Contains(Path.GetExtension(literal))
            ? parts.Length == 1 : parts.Length == 1 || (parts.Length == 2 && Paths.Equals(parts[0], leaf));
    }
    private static bool IsOfficeUpdate(string path) => System.Text.RegularExpressions.Regex.IsMatch(
        Path.GetFileNameWithoutExtension(path), @"(^office.*(?:sp\d+|[-_]kb\d+)|^kb\d+)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static bool StillSameFile(UsbFileCandidate f)
    {
        try
        {
            if (!IsUnlinkedPath(f.FullPath)) return false;
            var info = new FileInfo(f.FullPath);
            return info.Exists && info.Length == f.Bytes && info.LastWriteTimeUtc == f.ModifiedUtc;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
    private static bool IsUnlinkedPath(string path, bool allowMissing = false)
    {
        try
        {
            for (string? p = Path.GetFullPath(path); p is not null; p = Path.GetDirectoryName(p))
            {
                try { if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return false; }
                catch (Exception ex) when (allowMissing && ex is FileNotFoundException or DirectoryNotFoundException) { }
                string? parent = Path.GetDirectoryName(p);
                if (parent is null || Paths.Equals(parent, p)) break;
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
