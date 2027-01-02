using LumaToolKit.Core.Utilities;
using System.Diagnostics;
using System.Linq;
using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Passive inspector for application and browser availability across USB subfolders and Windows install paths.
/// </summary>
public sealed class AppAvailabilityService : IAppAvailabilityService
{
    private static readonly string[] IgnoredHelperNames =
    [
        "unins000", "uninst", "uninstall", "crashpad", "crashreporter",
        "elevate", "updater", "notification_helper", "createdump"
    ];

    private readonly IPathService _paths;

    public AppAvailabilityService(IPathService paths)
    {
        _paths = paths;
    }

    public AppAvailabilitySnapshot Inspect(AppEntry entry) => Inspect(entry, includeFileVersion: true);

    public AppAvailabilitySnapshot Inspect(AppEntry entry, bool includeFileVersion)
    {
        ArgumentNullException.ThrowIfNull(entry);

        ProgramType type = entry.ParsedProgramType;

        // 1. Probe read-only Windows installed paths (for Browsers, Installers, and System apps like Edge).
        string? installedExe = FindInstalledWindowsExecutable(entry);
        bool isInstalled = installedExe is not null;
        Version? installedVer = isInstalled && includeFileVersion ? TryReadFileVersion(installedExe!) : null;
        string? installedVerText = installedVer?.ToString();

        // System built-in Windows entry (e.g. Microsoft Edge)
        if (type == ProgramType.System)
        {
            string? explicitSys = !string.IsNullOrWhiteSpace(entry.MainExecutable)
                ? _paths.TryResolveEnvironmentPath(entry.MainExecutable)
                : null;
            string? targetSys = (explicitSys is not null && File.Exists(explicitSys))
                ? explicitSys
                : installedExe;

            bool available = targetSys is not null && File.Exists(targetSys);
            long size = available ? SafeFileLength(targetSys!) : 0;
            Version? sysVer = available && includeFileVersion ? (targetSys == installedExe ? installedVer : TryReadFileVersion(targetSys!)) : null;

            return new AppAvailabilitySnapshot(
                State: available ? ProgramState.SystemAvailable : ProgramState.SystemMissing,
                IsPrimaryAvailable: available,
                IsPortablePath: false,
                ResolvedPrimaryExecutable: targetSys,
                ResolvedProgramFolder: available ? Path.GetDirectoryName(targetSys) : null,
                ResolvedWorkingDirectory: available ? Path.GetDirectoryName(targetSys) : null,
                PrimaryFileSizeBytes: size,
                PrimaryFileVersion: sysVer?.ToString(),
                HasInstaller: false,
                InstallerExecutablePath: null,
                InstallerRelativePath: null,
                HasPortable: false,
                PortableExecutablePath: null,
                PortableRelativePath: null,
                HasPackage: false,
                PackageFolderPath: null,
                DiscoveredPackageExecutables: [],
                IsInstalledOnWindows: available,
                InstalledExecutablePath: targetSys,
                InstalledVersion: sysVer?.ToString(),
                CanUpdate: false);
        }

        // 2. Resolve configured program root folder and primary executable on USB.
        string? resolvedPath = _paths.TryResolvePath(entry.Path);
        string? resolvedMainExe = !string.IsNullOrWhiteSpace(entry.MainExecutable)
            ? _paths.TryResolvePath(entry.MainExecutable)
            : null;

        bool isPortablePath = _paths.IsOnSameDrive(resolvedMainExe ?? resolvedPath);

        string? programFolder = DetermineProgramFolder(resolvedPath, resolvedMainExe);
        string? configuredFile = IsExecutablePath(resolvedMainExe) ? resolvedMainExe :
            IsExecutablePath(resolvedPath) ? resolvedPath : null;
        string? configuredLeaf = configuredFile is null ? null : Path.GetFileName(Path.GetDirectoryName(configuredFile));
        bool configuredInstaller = string.Equals(configuredLeaf, "Installer", StringComparison.OrdinalIgnoreCase);
        bool configuredPortable = string.Equals(configuredLeaf, "Portable", StringComparison.OrdinalIgnoreCase);
        bool configuredPackage = string.Equals(configuredLeaf, "Package", StringComparison.OrdinalIgnoreCase);
        string? expectedName = configuredFile is null ? null : Path.GetFileName(configuredFile);

        string? explicitFile = resolvedMainExe is not null && File.Exists(resolvedMainExe)
            ? resolvedMainExe
            : string.IsNullOrWhiteSpace(entry.MainExecutable) && resolvedPath is not null && File.Exists(resolvedPath)
                ? resolvedPath : null;

        // 3. Probe standard v2 subfolders (Installer/, Portable/, Package/) if programFolder exists.
        string? installerExe = null;
        string? portableExe = null;
        string? packageFolder = null;
        var packageExecutables = new List<string>();

        if (!string.IsNullOrWhiteSpace(programFolder) && Directory.Exists(programFolder))
        {
            string instDir = Path.Combine(programFolder, "Installer");
            if (Directory.Exists(instDir))
            {
                installerExe = configuredInstaller && explicitFile is not null ? explicitFile :
                    FindBestExecutableInFolder(instDir, preferInstaller: true, maxDepth: 2, configuredInstaller ? expectedName : null, discoveredInstallerName: type == ProgramType.Installer && configuredFile is null && entry.Id.StartsWith("folder-", StringComparison.OrdinalIgnoreCase) ? Path.GetFileName(programFolder) : null);
            }

            string portDir = Path.Combine(programFolder, "Portable");
            if (Directory.Exists(portDir))
            {
                portableExe = configuredPortable && explicitFile is not null ? explicitFile :
                    FindBestExecutableInFolder(portDir, preferInstaller: false, maxDepth: 2, configuredPortable ? expectedName : null,
                        discoveredPortableName: type == ProgramType.Portable && configuredFile is null &&
                            entry.Id.StartsWith("folder-", StringComparison.OrdinalIgnoreCase) ? Path.GetFileName(programFolder) : null);
            }

            string pkgDir = Path.Combine(programFolder, "Package");
            if (Directory.Exists(pkgDir))
            {
                packageFolder = pkgDir;
                packageExecutables.AddRange(EnumerateCandidateExecutables(pkgDir, maxDepth: 3));
            }
        }

        // Also include explicit AdditionalExecutables if present on disk.
        foreach (string extraRel in entry.AdditionalExecutables)
        {
            string? resolvedExtra = _paths.TryResolvePath(extraRel);
            if (resolvedExtra is not null && File.Exists(resolvedExtra))
            {
                string portableRel = _paths.ToPortablePath(resolvedExtra).Path;
                if (!packageExecutables.Contains(portableRel, StringComparer.OrdinalIgnoreCase))
                {
                    packageExecutables.Add(portableRel);
                }
            }
        }

        if (explicitFile is not null)
        {
            if (configuredInstaller || (type == ProgramType.Installer && !configuredPortable && !configuredPackage))
            {
                installerExe = explicitFile;
            }
            else if (configuredPortable || (type == ProgramType.Portable && !configuredInstaller && !configuredPackage))
            {
                portableExe = explicitFile;
            }
            if (type == ProgramType.Package || configuredPackage)
            {
                packageFolder ??= Path.GetDirectoryName(explicitFile);
                string rel = _paths.ToPortablePath(explicitFile).Path;
                if (!packageExecutables.Contains(rel, StringComparer.OrdinalIgnoreCase))
                {
                    packageExecutables.Insert(0, rel);
                }
            }
        }

        // Probe alternative variants (Installer/Portable/etc.) for the same app.
        foreach (AppVariant variant in entry.GetEffectiveVariants().Skip(1))
        {
            string? vMain = !string.IsNullOrWhiteSpace(variant.MainExecutable)
                ? _paths.TryResolvePath(variant.MainExecutable)
                : null;
            string? vPath = !string.IsNullOrWhiteSpace(variant.Path)
                ? _paths.TryResolvePath(variant.Path)
                : null;
            string? vFile = (vMain is not null && File.Exists(vMain)) ? vMain
                : (vPath is not null && File.Exists(vPath)) ? vPath
                : null;

            if (vFile is null)
            {
                // Try to find by folder + variant type.
                string? vFolder = DetermineProgramFolder(vPath, vMain);
                if (!string.IsNullOrWhiteSpace(vFolder) && Directory.Exists(vFolder))
                {
                    ProgramType vType = variant.ParsedProgramType;
                    string? expected = IsExecutablePath(vMain) ? vMain : IsExecutablePath(vPath) ? vPath : null;
                    string variantFolder = vType switch
                    {
                        ProgramType.Installer => Path.Combine(vFolder, "Installer"),
                        ProgramType.Portable => Path.Combine(vFolder, "Portable"),
                        _ => Path.Combine(vFolder, "Package")
                    };
                    if (expected is not null)
                        variantFolder = Path.GetDirectoryName(expected) ?? variantFolder;
                    vFile = FindBestExecutableInFolder(variantFolder, vType == ProgramType.Installer, 2,
                        expected is null ? null : Path.GetFileName(expected));
                }
            }

            if (vFile is null || !File.Exists(vFile)) continue;

            ProgramType vt = variant.ParsedProgramType;
            if (vt == ProgramType.Installer && !configuredInstaller) installerExe = vFile;
            if (vt == ProgramType.Portable && !configuredPortable) portableExe = vFile;
            if (vt == ProgramType.Package)
            {
                packageFolder ??= Path.GetDirectoryName(vFile);
                string rel = _paths.ToPortablePath(vFile).Path;
                if (!packageExecutables.Contains(rel, StringComparer.OrdinalIgnoreCase))
                    packageExecutables.Add(rel);
            }

            if (configuredFile is null && vt == type) explicitFile ??= vFile;
        }

        // A missing explicitly configured executable must never silently use another
        // storage variant (or, for Office, an unrelated service pack).
        string? primaryExe = explicitFile;
        if (primaryExe is null && configuredFile is not null)
        {
            primaryExe = configuredInstaller ? installerExe : configuredPortable ? portableExe :
                FindBestExecutableInFolder(Path.GetDirectoryName(configuredFile)!, type == ProgramType.Installer, 2, expectedName);
        }
        else if (primaryExe is null)
        {
            primaryExe = type switch
            {
                ProgramType.Installer => installerExe,
                ProgramType.Package => packageExecutables.Count == 1 ? FirstResolved(packageExecutables) : null,
                _ => portableExe
            };
            if (primaryExe is null && programFolder is not null && Directory.Exists(programFolder))
            {
                // Direct-root legacy layout: never descend into another variant.
                primaryExe = FindBestExecutableInFolder(programFolder, type == ProgramType.Installer, maxDepth: 0);
                if (primaryExe is not null)
                {
                    if (type == ProgramType.Installer) installerExe ??= primaryExe;
                    if (type == ProgramType.Portable) portableExe ??= primaryExe;
                }
            }
        }

        // Resolve working directory: explicit override if valid, otherwise executable's own directory.
        string? resolvedWorkDir = null;
        if (!string.IsNullOrWhiteSpace(entry.WorkingDirectory))
        {
            string? candidateWork = _paths.TryResolvePath(entry.WorkingDirectory);
            if (candidateWork is not null && Directory.Exists(candidateWork))
            {
                resolvedWorkDir = candidateWork;
            }
        }

        resolvedWorkDir ??= primaryExe is not null
            ? Path.GetDirectoryName(primaryExe)
            : (programFolder is not null && Directory.Exists(programFolder) ? programFolder : null);

        bool hasInstaller = installerExe is not null && File.Exists(installerExe);
        bool hasPortable = portableExe is not null && File.Exists(portableExe);
        bool hasPackage = packageFolder is not null && Directory.Exists(packageFolder) &&
                          (packageExecutables.Count > 0 || (explicitFile is not null && type == ProgramType.Package));

        // Reliable update check: ONLY when both USB installer and installed Windows EXE expose valid parseable versions
        // and the local USB installer version is strictly newer than the installed version.
        bool canUpdate = false;
        Version? installerVersion = null;
        if (isInstalled && hasInstaller && installedVer is not null)
        {
            installerVersion = TryReadFileVersion(installerExe!);
            if (installerVersion is not null && CompareNormalizedVersions(installerVersion, installedVer) > 0)
            {
                canUpdate = true;
            }
        }

        bool isPrimaryAvailable = primaryExe is not null && File.Exists(primaryExe);
        long primarySize = isPrimaryAvailable ? SafeFileLength(primaryExe!) : 0;
        string? primaryVer = isPrimaryAvailable && includeFileVersion
            ? (primaryExe == installedExe ? installedVer :
                primaryExe == installerExe && installedVer is not null ? installerVersion : TryReadFileVersion(primaryExe!))?.ToString()
            : null;

        ProgramState state = ComputeState(
            entry,
            type,
            isInstalled,
            canUpdate,
            hasInstaller,
            hasPortable,
            hasPackage,
            isPrimaryAvailable);

        if (!isPrimaryAvailable && !isInstalled)
        {
            var diagnostics = new UsbCatalogDiagnostics(_paths, this);
            if (diagnostics.HasSelectablePrimaryCandidate(entry))
                state = ProgramState.NeedsSelection;
            else if (diagnostics.HasOfficeUpdateFile(entry))
                state = ProgramState.UpdateOnly;
        }

        return new AppAvailabilitySnapshot(
            State: state,
            IsPrimaryAvailable: isPrimaryAvailable || (entry.IsBrowser && isInstalled),
            IsPortablePath: isPortablePath,
            ResolvedPrimaryExecutable: primaryExe ?? (entry.IsBrowser ? installedExe : null),
            ResolvedProgramFolder: programFolder,
            ResolvedWorkingDirectory: resolvedWorkDir,
            PrimaryFileSizeBytes: primarySize,
            PrimaryFileVersion: primaryVer,
            HasInstaller: hasInstaller,
            InstallerExecutablePath: hasInstaller ? installerExe : null,
            InstallerRelativePath: hasInstaller ? _paths.ToPortablePath(installerExe!).Path : null,
            HasPortable: hasPortable,
            PortableExecutablePath: hasPortable ? portableExe : null,
            PortableRelativePath: hasPortable ? _paths.ToPortablePath(portableExe!).Path : null,
            HasPackage: hasPackage,
            PackageFolderPath: packageFolder,
            DiscoveredPackageExecutables: packageExecutables,
            IsInstalledOnWindows: isInstalled,
            InstalledExecutablePath: installedExe,
            InstalledVersion: installedVerText,
            CanUpdate: canUpdate);
    }

    public Version? TryReadFileVersion(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        string ext = Path.GetExtension(filePath);
        if (!ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".dll", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            var fvi = FileVersionInfo.GetVersionInfo(filePath);
            if (fvi.FileMajorPart == 0 && fvi.FileMinorPart == 0 && fvi.FileBuildPart == 0 && fvi.FilePrivatePart == 0)
            {
                if (!string.IsNullOrWhiteSpace(fvi.ProductVersion))
                {
                    return TryParseVersionPrefix(fvi.ProductVersion);
                }

                return null;
            }

            return new Version(
                Math.Max(0, fvi.FileMajorPart),
                Math.Max(0, fvi.FileMinorPart),
                Math.Max(0, fvi.FileBuildPart),
                Math.Max(0, fvi.FilePrivatePart));
        }
        catch
        {
            return null;
        }
    }

    private static ProgramState ComputeState(
        AppEntry entry,
        ProgramType type,
        bool isInstalled,
        bool canUpdate,
        bool hasInstaller,
        bool hasPortable,
        bool hasPackage,
        bool isPrimaryAvailable)
    {
        if (canUpdate)
        {
            return ProgramState.UpdateAvailable;
        }

        if (entry.IsBrowser)
        {
            if (isInstalled) return ProgramState.Installed;
            if (hasPortable) return ProgramState.PortableFound;
            if (hasInstaller) return ProgramState.InstallerFound;
            return ProgramState.NotDownloaded;
        }

        if (type == ProgramType.Installer)
        {
            if (isInstalled) return ProgramState.Installed;
            if (hasInstaller) return ProgramState.InstallerFound;
            if (hasPortable) return ProgramState.PortableFound;
            return ProgramState.NotDownloaded;
        }

        if (type == ProgramType.Package)
        {
            if (hasPackage || isPrimaryAvailable) return ProgramState.PackageFound;
            if (isInstalled) return ProgramState.Installed;
            return ProgramState.NotDownloaded;
        }

        // Portable default
        if (hasPortable || isPrimaryAvailable) return ProgramState.PortableFound;
        if (hasInstaller) return ProgramState.InstallerFound;
        if (isInstalled) return ProgramState.Installed;
        return ProgramState.Missing;
    }

    private string? FindInstalledWindowsExecutable(AppEntry entry)
    {
        if (entry.InstalledDetectPaths is null || entry.InstalledDetectPaths.Count == 0)
        {
            return null;
        }

        foreach (string template in entry.InstalledDetectPaths)
        {
            string? resolved = _paths.TryResolveEnvironmentPath(template);
            if (resolved is not null && File.Exists(resolved))
            {
                return resolved;
            }
        }

        return null;
    }

    private string? DetermineProgramFolder(string? resolvedPath, string? resolvedMainExe)
    {
        if (!string.IsNullOrWhiteSpace(resolvedPath))
        {
            if (Directory.Exists(resolvedPath))
            {
                return resolvedPath;
            }

            string ext = Path.GetExtension(resolvedPath);
            if (!string.IsNullOrEmpty(ext) && WindowsProgramFiles.IsLauncher(ext))
            {
                string? dir = Path.GetDirectoryName(resolvedPath);
                return UnwrapStorageSubfolder(dir);
            }

            // Directory path that doesn't exist yet on USB.
            return resolvedPath;
        }

        if (!string.IsNullOrWhiteSpace(resolvedMainExe))
        {
            return UnwrapStorageSubfolder(Path.GetDirectoryName(resolvedMainExe));
        }

        return null;
    }

    private static string? UnwrapStorageSubfolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        string leaf = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (leaf.Equals("Installer", StringComparison.OrdinalIgnoreCase) ||
            leaf.Equals("Portable", StringComparison.OrdinalIgnoreCase) ||
            leaf.Equals("Package", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetDirectoryName(folder) ?? folder;
        }

        return folder;
    }

    private string? FirstResolved(List<string> relativePaths)
    {
        foreach (string rel in relativePaths)
        {
            string? full = _paths.TryResolvePath(rel);
            if (full is not null && File.Exists(full))
            {
                return full;
            }
        }

        return null;
    }

    private List<string> EnumerateCandidateExecutables(string rootFolder, int maxDepth)
    {
        var results = new List<string>();
        CollectFiles(rootFolder, 0, maxDepth, results);
        return results
            .OrderBy(p => p.Count(c => c == '/'))
            .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void CollectFiles(string dir, int depth, int maxDepth, List<string> results)
    {
        if (depth > maxDepth)
        {
            return;
        }

        try
        {
            foreach (string file in Directory.EnumerateFiles(dir))
            {
                string ext = Path.GetExtension(file);
                if (!WindowsProgramFiles.IsLauncher(ext))
                {
                    continue;
                }

                string stem = Path.GetFileNameWithoutExtension(file);
                if (IsIgnoredHelper(stem))
                {
                    continue;
                }

                string rel = _paths.ToPortablePath(file).Path;
                if (!results.Contains(rel, StringComparer.OrdinalIgnoreCase))
                {
                    results.Add(rel);
                }
            }

            if (depth < maxDepth)
            {
                foreach (string sub in Directory.EnumerateDirectories(dir))
                {
                    if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) == 0) CollectFiles(sub, depth + 1, maxDepth, results);
                }
            }
        }
        catch
        {
            // Ignore unreadable folders.
        }
    }

    private static bool IsExecutablePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && WindowsProgramFiles.IsLauncher(Path.GetExtension(path));

    private string? FindBestExecutableInFolder(string folder, bool preferInstaller, int maxDepth, string? expectedName = null,
        string? discoveredPortableName = null, string? discoveredInstallerName = null)
    {
        var candidates = new List<string>();
        CollectCandidateFiles(folder, 0, maxDepth, candidates);
        if (!string.IsNullOrWhiteSpace(expectedName))
        {
            // A replacement must keep the configured launch mechanism and argument semantics.
            string extension = Path.GetExtension(expectedName);
            candidates.RemoveAll(c => !Path.GetExtension(c).Equals(extension, StringComparison.OrdinalIgnoreCase));
            expectedName = Path.GetFileNameWithoutExtension(expectedName);
            string key = IdentityStem(expectedName);
            // Common unqualified setup names require an exact explicitly declared alias.
            bool canMatchStem = key.Length >= 3 && key is not ("setup" or "install" or "installer" or "app" or "update");
            candidates = candidates.Where(c =>
            {
                string name = IdentityStem(Path.GetFileNameWithoutExtension(c));
                return (canMatchStem && name.StartsWith(key, StringComparison.OrdinalIgnoreCase)) ||
                    IsKnownScopedExecutable(folder, expectedName, c);
            }).ToList();
        }

        // A discovered Portable folder may include private helper binaries (for example
        // DISM++ ships bcdboot.exe under Config). Only an unambiguous top-level EXE
        // whose identity matches the app folder may outrank nested executables.
        if (discoveredPortableName is not null && string.IsNullOrWhiteSpace(expectedName))
        {
            var direct = candidates.Where(c => string.Equals(Path.GetDirectoryName(c), folder,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)).ToArray();
            if (candidates.Count == 1)
            {
                // Keep the existing unique top-level file behaviour. A sole nested
                // helper must not become the primary if the real EXE is removed.
                return direct.Length == 1 || MatchesFolderIdentity(discoveredPortableName, candidates[0])
                    ? candidates[0] : null;
            }
            if (direct.Length == 1 && MatchesFolderIdentity(discoveredPortableName, direct[0]))
                return direct[0];
            return null;
        }

        // A discovered installer folder may contain runtime helpers. Prefer one exact
        // top-level app-name executable or installer, never a helper or a merely similar branded filename.
        if (discoveredInstallerName is not null && string.IsNullOrWhiteSpace(expectedName))
        {
            var matching = candidates.Where(c => string.Equals(Path.GetDirectoryName(c), folder,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) &&
                MatchesFolderIdentity(discoveredInstallerName, c, installer: true)).ToArray();
            if (matching.Length == 1) return matching[0];
            if (candidates.Count == 1 && string.Equals(Path.GetDirectoryName(candidates[0]), folder,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                return candidates[0];
            return null;
        }
        // Do not guess between two binaries; the user can select the desired file.
        return candidates.Count == 1 ? candidates[0] : null;
    }

    private static bool MatchesFolderIdentity(string appName, string file, bool installer = false)
    {
        string ext = Path.GetExtension(file);
        if (!ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
            !(installer && WindowsProgramFiles.IsPackage(ext))) return false;
        static string Key(string value) => new(value.Where(c => !char.IsWhiteSpace(c) && c is not ('-' or '_' or '.')).ToArray());
        string app = Key(appName);
        string executable = Key(Path.GetFileNameWithoutExtension(file));
        if (app.Length < 3) return false;
        return (installer ? new[] { "", "x64", "win64" } : new[] { "", "x64", "win64", "portable", "portablex64", "x64portable" })
            .Any(suffix => executable.Equals(app + suffix, StringComparison.OrdinalIgnoreCase));
    }

    // Stock setup filenames vary by version/vendor. These narrowly scoped aliases are
    // limited to an exact expected basename, category, application, and Installer leaf.
    // They never select a foreign app, Portable variant, helper, or arbitrary .exe.
    private static readonly (string Category, string App, string ExpectedStem, string Pattern)[] VersionedInstallerAliases =
    [
        ("DriverManagement", "DDU", "Display Driver Uninstaller", @"^DDU-v[0-9]+(?:\.[0-9]+){2,4}_setup\.exe$"),
        ("Diagnostics", "CrystalDiskInfo", "DiskInfo64", @"^CrystalDiskInfo[0-9]+(?:[_.][0-9]+){1,4}\.exe$"),
        ("FileManagement", "TotalCommander", "TOTALCMD64", @"^tcmd[0-9]{3,8}(?:x32_64|x64|x32)?\.exe$"),
        ("Diagnostics", "HWiNFO", "HWiNFO", @"^hwi64_[0-9]{3,6}\.exe$"),
        ("Emulators", "MuMuPlayer", "MuMuPlayerSetup", @"^MuMu_[0-9]+(?:\.[0-9]+){1,4}_[A-Za-z0-9]{4,16}\.exe$"),
        ("Multimedia", "OBS Studio", "OBS-Studio-Windows-x64-Installer", @"^OBS-Studio-[0-9]+(?:\.[0-9]+){1,4}-Windows-x64-Installer\.exe$"),
        ("Multimedia", "HandBrake", "HandBrake-x86_64-Win_GUI", @"^HandBrake-[0-9]+(?:\.[0-9]+){1,4}-x86_64-Win_GUI\.exe$")
    ];

    private static bool IsKnownScopedExecutable(string folder, string expectedName, string candidate)
    {
        if (!string.Equals(Path.GetDirectoryName(candidate), folder, StringComparison.OrdinalIgnoreCase)) return false;
        DirectoryInfo directory = new(folder);
        if (directory.Parent?.Parent is null)
            return false;
        // Explicit vendor filename aliases, scoped to the exact app, category and storage leaf.
        // Never infer that Revo Uninstaller Free is Pro or that an Office service pack is setup.
        foreach (var alias in new (string Category, string App, string Leaf, string Expected, string Actual)[]
        {
            ("Diagnostics", "Speccy", "Installer", "spsetup", "Speccy.exe"),
            ("Recovery", "Recuva", "Installer", "rcsetup", "recuva.exe"),
            ("Security", "DrWeb", "Portable", "cureit", "drwebcureit.exe"),
            ("Virtualization", "OracleVirtualBox", "Installer", "VirtualBox-win", "OracleVirtualBox.exe")
        })
        {
            if (directory.Name.Equals(alias.Leaf, StringComparison.OrdinalIgnoreCase) &&
                directory.Parent.Name.Equals(alias.App, StringComparison.OrdinalIgnoreCase) &&
                directory.Parent.Parent.Name.Equals(alias.Category, StringComparison.OrdinalIgnoreCase) &&
                expectedName.Equals(alias.Expected, StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(candidate).Equals(alias.Actual, StringComparison.OrdinalIgnoreCase)) return true;
        }
        if (!directory.Name.Equals("Installer", StringComparison.OrdinalIgnoreCase)) return false;
        foreach (var alias in VersionedInstallerAliases)
        {
            if (!directory.Parent.Name.Equals(alias.App, StringComparison.OrdinalIgnoreCase) ||
                !directory.Parent.Parent.Name.Equals(alias.Category, StringComparison.OrdinalIgnoreCase) ||
                !expectedName.Equals(alias.ExpectedStem, StringComparison.OrdinalIgnoreCase)) continue;
            return System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(candidate), alias.Pattern,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                TimeSpan.FromMilliseconds(50));
        }
        return false;
    }

    private static string IdentityStem(string name)
    {
        string key = new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        foreach (string suffix in new[] { "x64installer", "win64setup", "x64setup", "installer", "setup", "x64", "win64" })
            if (key.EndsWith(suffix, StringComparison.Ordinal) && key.Length > suffix.Length + 2)
                return key[..^suffix.Length];
        return key;
    }

    private static void CollectCandidateFiles(string dir, int depth, int maxDepth, List<string> results)
    {
        if (depth > maxDepth) return;
        try
        {
            if (!Directory.Exists(dir) || (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return;
            foreach (string file in Directory.EnumerateFiles(dir))
            {
                if (!WindowsProgramFiles.IsLauncher(Path.GetExtension(file)) ||
                    IsIgnoredHelper(Path.GetFileNameWithoutExtension(file))) continue;
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0) results.Add(file);
            }
            if (depth < maxDepth)
                foreach (string sub in Directory.EnumerateDirectories(dir))
                    CollectCandidateFiles(sub, depth + 1, maxDepth, results);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static bool IsIgnoredHelper(string stem)
    {
        foreach (string token in IgnoredHelperNames)
        {
            if (stem.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static long SafeFileLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch { return 0; }
    }

    private static int CompareNormalizedVersions(Version a, Version b)
    {
        int maj = a.Major.CompareTo(b.Major);
        if (maj != 0) return maj;
        int min = a.Minor.CompareTo(b.Minor);
        if (min != 0) return min;
        int bld = Math.Max(0, a.Build).CompareTo(Math.Max(0, b.Build));
        if (bld != 0) return bld;
        return Math.Max(0, a.Revision).CompareTo(Math.Max(0, b.Revision));
    }

    private static Version? TryParseVersionPrefix(string raw)
    {
        string cleaned = raw.Trim();
        int end = 0;
        while (end < cleaned.Length && (char.IsDigit(cleaned[end]) || cleaned[end] == '.'))
        {
            end++;
        }

        string token = cleaned[..end].Trim('.');
        return Version.TryParse(token, out Version? ver) ? ver : null;
    }
}
