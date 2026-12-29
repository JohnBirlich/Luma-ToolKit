using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

// Read-only comparison of the actual Core catalog code. No config service, logging,
// installer, hash verification of program files, downloads, or WPF process is invoked.
string? Arg(string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i < args.Length - 1 ? args[i + 1] : null;
}
string? baselinePath = Arg("--baseline");
string? candidatePath = Arg("--candidate");
string? launcher = Arg("--launcher");
bool synthetic = args.Contains("--synthetic");
if (baselinePath is null || candidatePath is null || (synthetic == (launcher is not null)))
{
    Console.Error.WriteLine("Usage: CatalogBenchmark --baseline <Core.dll> --candidate <Core.dll> (--synthetic | --launcher <PortableLauncher>) [--rounds 3]");
    return 2;
}
int rounds = int.TryParse(Arg("--rounds"), out int n) ? Math.Clamp(n, 1, 15) : 3;
string? syntheticRoot = null;
try
{
    if (synthetic)
    {
        syntheticRoot = Path.Combine(Path.GetTempPath(), "luma-catalog-benchmark-" + Guid.NewGuid().ToString("N"));
        launcher = Fixture.Create(syntheticRoot);
    }
    launcher = Path.GetFullPath(launcher!);
    string root = Path.GetDirectoryName(launcher) ?? throw new ArgumentException("Launcher must have a parent directory.");
    string appsJson = File.ReadAllText(Path.Combine(launcher, "apps.json"));
    string? settingsPath = Path.Combine(launcher, "Data", "Settings.json");
    string? settingsJson = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
    var baseline = new CoreFacade(baselinePath, launcher, appsJson, settingsJson);
    var candidate = new CoreFacade(candidatePath, launcher, appsJson, settingsJson);
    if (!candidate.SupportsFast) throw new InvalidOperationException("Candidate has no initial catalog inspection mode.");
    if (!PathEquals(baseline.ProgramsDirectory, candidate.ProgramsDirectory))
        throw new InvalidOperationException("Core versions resolved different Programs roots; comparison is invalid.");
    if (!Directory.Exists(baseline.ProgramsDirectory)) throw new DirectoryNotFoundException(baseline.ProgramsDirectory);
    // Inventory once, before the timed runs. This deliberately does not claim cold OS cache.
    string programs = baseline.ProgramsDirectory;
    if ((File.GetAttributes(programs) & FileAttributes.ReparsePoint) != 0)
        throw new InvalidOperationException("Refusing to benchmark a linked Programs root.");
    // The historical resolver recursively enumerates the whole tree. Refuse linked entries rather
    // than accidentally reading paths beyond the selected device. Count only the selected tree.
    int fileCount = 0, directoryCount = 0, appParents = 0;
    var pending = new Stack<(string Directory, int Depth)>();
    pending.Push((programs, 0));
    while (pending.TryPop(out var directory))
    {
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory.Directory))
        {
            FileAttributes attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Refusing to benchmark a tree containing links/reparse points.");
            if ((attributes & FileAttributes.Directory) != 0)
            {
                directoryCount++;
                if (directory.Depth == 1) appParents++;
                pending.Push((entry, directory.Depth + 1));
            }
            else fileCount++;
        }
    }
    var modes = new[] { ("baseline-full", baseline, false), ("candidate-full", candidate, false), ("candidate-initial", candidate, true) };
    var measurements = new List<Sample>();
    // One warmup per mode. Real media can be slow; pass --rounds 1 for a preliminary pass.
    foreach (var (name, core, fast) in modes)
    {
        Console.Error.WriteLine($"Warmup {name} ...");
        core.Measure(name, 0, fast);
    }
    for (int i = 0; i < rounds; i++)
    {
        // Rotate order to avoid always giving one version the immediately warmer filesystem cache.
        for (int j = 0; j < modes.Length; j++)
        {
            var (name, core, fast) = modes[(i + j) % modes.Length];
            Console.Error.WriteLine($"Round {i + 1}/{rounds}: {name} ...");
            measurements.Add(core.Measure(name, i + 1, fast));
        }
    }
    var firstOld = measurements.First(s => s.Mode == "baseline-full");
    var firstNew = measurements.First(s => s.Mode == "candidate-full");
    var firstInitial = measurements.First(s => s.Mode == "candidate-initial");
    var oldById = firstOld.Registered.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
    var newById = firstNew.Registered.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
    var differences = oldById.Keys.Union(newById.Keys, StringComparer.OrdinalIgnoreCase)
        .Select(id => new { id, baseline = oldById.GetValueOrDefault(id), candidate = newById.GetValueOrDefault(id) })
        .Where(d => d.baseline != d.candidate).ToArray();
    var aggregates = measurements.GroupBy(m => m.Mode).Select(g => new
    {
        mode = g.Key,
        totalMedianMs = Median(g.Select(s => s.TotalMs)),
        registeredMedianMs = Median(g.Select(s => s.RegisteredMs)),
        discoveryMedianMs = Median(g.Select(s => s.DiscoveryMs)),
        discoveredInspectMedianMs = Median(g.Select(s => s.DiscoveredInspectMs)),
        allocatedMedianBytes = Median(g.Select(s => (double)s.AllocatedBytes)),
        discoveredCounts = g.Select(s => s.DiscoveredCount).Distinct().ToArray()
    }).ToArray();
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        methodology = "Actual Core methods only: inspect registered, discover unregistered, inspect discovered. Candidate stock mapping normalized in memory; no configuration service writes. Baseline-full and candidate-full include metadata; candidate-initial excludes version reads. Rotating warm-cache order, no WPF render or first-frame measurement. Synthetic files are inert small text fixtures, not PE installers. No program hashes read.",
        os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
        runtime = Environment.Version.ToString(),
        synthetic,
        rounds,
        fixtures = new { appParents, directoryCount, fileCount, registered = firstOld.Registered.Length },
        baseline = baseline.Identity,
        candidate = candidate.Identity,
        aggregates,
        initialVsFullPathEquivalent = firstInitial.Registered.Select(s => s with { State = "" }).SequenceEqual(firstNew.Registered.Select(s => s with { State = "" })),
        initialVsFullStateEquivalent = firstInitial.Registered.SequenceEqual(firstNew.Registered),
        registeredIdentityDifferences = differences,
        samples = measurements.Select(s => new { s.Mode, s.Round, s.RegisteredMs, s.DiscoveryMs, s.DiscoveredInspectMs, s.TotalMs, s.AllocatedBytes, s.DiscoveredCount })
    }, new JsonSerializerOptions { WriteIndented = true }));
    if (!firstInitial.Registered.Select(s => s with { State = "" }).SequenceEqual(firstNew.Registered.Select(s => s with { State = "" }))) return 3;
    return 0;
}
finally
{
    // Only the uniquely named fixture created by this invocation is removed.
    if (syntheticRoot is not null && Directory.Exists(syntheticRoot)) Directory.Delete(syntheticRoot, recursive: true);
}

static bool PathEquals(string a, string b) => string.Equals(a, b, OperatingSystem.IsWindows()
    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
static double Median(IEnumerable<double> numbers)
{
    double[] data = numbers.Order().ToArray();
    return data.Length % 2 == 0 ? (data[data.Length / 2 - 1] + data[data.Length / 2]) / 2 : data[data.Length / 2];
}

internal sealed record AppChoice(string Id, string? Primary, string? Installer, string? Portable, string State);
internal sealed record Sample(string Mode, int Round, double RegisteredMs, double DiscoveryMs, double DiscoveredInspectMs,
    double TotalMs, long AllocatedBytes, AppChoice[] Registered, int DiscoveredCount);

internal sealed class CoreFacade
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };
    private readonly object _paths;
    private readonly object _availability;
    private readonly object _apps;
    private readonly MethodInfo _inspect;
    private readonly MethodInfo? _inspectFast;
    private readonly MethodInfo _discover;
    private readonly Func<string?, string?> _resolve;
    private readonly Func<string, string> _toPortable;
    private readonly string _root;
    public string ProgramsDirectory { get; }
    public bool SupportsFast => _inspectFast is not null;
    public object Identity { get; }

    public CoreFacade(string dll, string launcher, string appsJson, string? settingsJson)
    {
        string full = Path.GetFullPath(dll);
        var context = new AssemblyLoadContext("catalog-" + Guid.NewGuid().ToString("N"), isCollectible: false);
        Assembly asm = context.LoadFromAssemblyPath(full);
        string version = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? asm.GetName().Version!.ToString();
        Identity = new { version, coreDllSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(full))) };
        Type Core(string name) => asm.GetType("LumaToolKit.Core." + name, throwOnError: true)!;
        var appType = Core("Models.AppEntry");
        var configType = Core("Models.AppsConfig");
        var settingsType = Core("Models.LauncherSettings");
        var pathsType = Core("Services.PortablePathService");
        var availabilityType = Core("Services.AppAvailabilityService");
        var config = JsonSerializer.Deserialize(appsJson, configType, ReadOptions) ?? throw new InvalidDataException("Invalid apps.json.");
        _apps = configType.GetProperty("Applications")!.GetValue(config) ?? throw new InvalidDataException("Missing applications.");
        // Mirror the candidate's stock normalization in memory only. Do not call AppsConfigService.Load (it can write).
        MethodInfo? normalize = Core("Utilities.UsbHierarchyCatalog").GetMethod("NormalizeKnownStockPaths");
        if (normalize is not null)
            foreach (object app in (IEnumerable)_apps) normalize.Invoke(null, [app]);
        object? overrides = settingsJson is null ? null : settingsType.GetProperty("FolderPaths")!
            .GetValue(JsonSerializer.Deserialize(settingsJson, settingsType, ReadOptions));
        _paths = Activator.CreateInstance(pathsType, launcher, overrides)!;
        _root = Path.GetDirectoryName(launcher)!;
        ProgramsDirectory = (string)pathsType.GetProperty("ProgramsDirectory")!.GetValue(_paths)!;
        _availability = Activator.CreateInstance(availabilityType, _paths)!;
        _inspect = availabilityType.GetMethod("Inspect", [appType])!;
        _inspectFast = availabilityType.GetMethod("Inspect", [appType, typeof(bool)]);
        _discover = Core("Services.ProgramsFolderCatalog").GetMethod("DiscoverUnregisteredFolders")!;
        _resolve = (Func<string?, string?>)pathsType.GetMethod("TryResolvePath")!.CreateDelegate(typeof(Func<string?, string?>), _paths);
        var toPortable = (Func<string, ValueTuple<string, bool>>)pathsType.GetMethod("ToPortablePath")!
            .CreateDelegate(typeof(Func<string, ValueTuple<string, bool>>), _paths);
        _toPortable = path => toPortable(path).Item1;
    }

    public Sample Measure(string mode, int round, bool fast)
    {
        object Snapshot(object entry) => fast ? _inspectFast!.Invoke(_availability, [entry, false])! : _inspect.Invoke(_availability, [entry])!;
        long before = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        var selected = new List<AppChoice>();
        foreach (object app in (IEnumerable)_apps)
        {
            object snap = Snapshot(app);
            string? RelativeProperty(string name)
            {
                string? value = (string?)snap.GetType().GetProperty(name)!.GetValue(snap);
                return value is null ? null : Path.GetRelativePath(_root, value).Replace('\\', '/');
            }
            selected.Add(new AppChoice((string)app.GetType().GetProperty("Id")!.GetValue(app)!,
                RelativeProperty("ResolvedPrimaryExecutable"), RelativeProperty("InstallerExecutablePath"),
                RelativeProperty("PortableExecutablePath"), snap.GetType().GetProperty("State")!.GetValue(snap)!.ToString()!));
        }
        double registered = clock.Elapsed.TotalMilliseconds;
        object found = _discover.Invoke(null, [ProgramsDirectory, _apps, _resolve, _toPortable])!;
        double discovery = clock.Elapsed.TotalMilliseconds - registered;
        int discovered = 0;
        foreach (object app in (IEnumerable)found)
        {
            Snapshot(app);
            discovered++;
        }
        double total = clock.Elapsed.TotalMilliseconds;
        return new Sample(mode, round, registered, discovery, total - registered - discovery, total,
            GC.GetAllocatedBytesForCurrentThread() - before, selected.ToArray(), discovered);
    }
}

internal static class Fixture
{
    public static string Create(string root)
    {
        string launcher = Path.Combine(root, "PortableLauncher");
        Directory.CreateDirectory(launcher);
        string programs = Path.Combine(root, "Programs");
        string[] categories = ["Diagnostics", "Development", "Documents", "Utilities", "Storage", "Gaming", "Archives", "Browsers"];
        var entries = new List<object>();
        for (int i = 0; i < 135; i++)
        {
            string category = categories[i % categories.Length];
            string name = $"Fixture{i:D3}";
            string id = $"fixture-{i:D3}";
            string type = i % 4 == 2 ? "Portable" : "Installer";
            string expected = $"Tool{i:D3}.exe";
            string actual = i < 12 ? expected : $"Tool{i:D3}-1.2.exe";
            string actualType = type;
            if (i == 0)
            {
                category = "Productivity"; name = "Office Pro Plus 2007"; id = "office-pro-plus";
                expected = "setup.exe"; actual = "office2007sp3-kb2526086-fullfile-en-us.exe"; type = "Installer"; actualType = type;
            }
            if (i == 1)
            {
                category = "AndroidTools"; name = "ADB AppControl"; id = "adb-appcontrol";
                expected = actual = "ADBAppControl.exe"; type = "Installer"; actualType = "Portable";
            }
            if (i == 2)
            {
                category = "Diagnostics"; name = "MissingGeneric"; id = "missing-generic";
                expected = "setup.exe"; actual = "unrelated-servicepack.exe"; type = "Installer"; actualType = type;
            }
            if (i == 55)
            {
                category = "Storage"; name = "MiniTool Partition Wizard"; id = "foreign-setup";
                actual = "setup.exe"; type = "Installer"; actualType = type;
            }
            string app = Path.Combine(programs, category, name);
            string dir = Path.Combine(app, actualType);
            Directory.CreateDirectory(dir);
            if (actualType != type) Directory.CreateDirectory(Path.Combine(app, type));
            File.WriteAllText(Path.Combine(dir, actual), "inert, non-executable benchmark fixture");
            for (int f = 0; f < (i < 15 ? 15 : 16); f++)
                File.WriteAllText(Path.Combine(dir, $"resource-{f:D2}.dat"), "fixture data");
            if (i < 55)
            {
                string path = $"../Programs/{category}/{name}/{type}/{expected}";
                entries.Add(new { id, name, category, programType = type, path, mainExecutable = path,
                    profiles = new[] { "Basic", "Advanced" }, variants = Array.Empty<object>() });
            }
        }
        File.WriteAllText(Path.Combine(launcher, "apps.json"), JsonSerializer.Serialize(new { schemaVersion = 2, applications = entries }));
        return launcher;
    }
}
