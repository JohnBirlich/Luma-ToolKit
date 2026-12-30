using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

/// <summary>
/// Covers scenarios 12, 13, 14, 16, and 18:
/// - Sequential execution order, verified silent flags vs interactive fallback, own WorkingDirectory
/// - Exit code contract: 0=Succeeded, 3010=RebootRequired, 1602=Cancelled, null=LaunchedUnverified, non-zero=Failed
/// - Graceful queue stop (RequestStopAfterCurrent halts subsequent items, NEVER kills active installer)
/// - Persistent install-history.json saved in Data/Logs/
/// - Async non-blocking execution confirming caller responsiveness during and after long operations
/// </summary>
public sealed class InstallationQueueServiceTests : IDisposable
{
    private readonly string _usbRoot;
    private readonly PortablePathService _paths;
    private readonly FileLoggerService _logger;
    private readonly AppAvailabilityService _availability;

    public InstallationQueueServiceTests()
    {
        _usbRoot = Path.Combine(Path.GetTempPath(), $"hasberd-queue-{Guid.NewGuid():N}");
        string launcher = Path.Combine(_usbRoot, "PortableLauncher");
        Directory.CreateDirectory(launcher);
        _paths = new PortablePathService(launcher);
        _logger = new FileLoggerService(_paths);
        _availability = new AppAvailabilityService(_paths);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ExplicitVersionIsUsedOnceAndNeverSubstituted(bool changeFile, bool mediaChanged)
    {
        string folder = Path.Combine(_paths.ProgramsDirectory, "Browsers", "Example", "Installer");
        Directory.CreateDirectory(folder);
        string v1 = Path.Combine(folder, "Example-v1.exe");
        string v2 = Path.Combine(folder, "Example-v2.exe");
        File.WriteAllText(v1, "version one");
        File.WriteAllText(v2, "version two");
        File.WriteAllText(Path.Combine(folder, "Updater.exe"), "helper");
        var entry = new AppEntry
        {
            Id = "example", Name = "Example", ProgramType = "Installer",
            Path = "../Programs/Browsers/Example/Installer/Example-v1.exe",
            MainExecutable = "../Programs/Browsers/Example/Installer/Example-v1.exe",
            Arguments = "/old", SilentArguments = "/silent", SupportsSilentInstall = true
        };
        var diagnostics = new UsbCatalogDiagnostics(_paths);
        var choices = diagnostics.GetInstallerVersionChoices(entry);
        Assert.Equal(2, choices.Count);
        var selected = Assert.Single(choices, f => f.FullPath == v2);
        Assert.True(diagnostics.TryPrepareVersionInstall(entry, selected, out var prepared));
        Assert.NotNull(prepared);
        Assert.Contains("v1.exe", entry.MainExecutable);
        Assert.Contains("v2.exe", prepared.MainExecutable);
        Assert.False(prepared.SupportsSilentInstall);
        Assert.Empty(prepared.Arguments);
        var item = new InstallQueueItem
        {
            Entry = prepared, ProfileKey = ProfileKeys.Basic, OverrideExecutableRelativePath = selected.FullPath,
            SelectedVersionFile = selected, VersionSelectionInvalidated = mediaChanged
        };
        if (changeFile) File.AppendAllText(v2, "changed");
        var recorded = new List<ProcessRunRequest>();
        var service = new InstallationQueueService(_paths, _availability,
            new FakeProcessRunner(req => { recorded.Add(req); return Task.FromResult(new ProcessRunResult(true, false, 0, null)); }),
            _logger, verification: new TrustedStubVerifier());
        await service.ExecuteQueueAsync([item], new InstallExecutionOptions(true));
        if (changeFile || mediaChanged)
        {
            Assert.Empty(recorded);
            Assert.Equal(InstallItemStatus.SkippedMissing, item.Status);
        }
        else
        {
            Assert.Equal(v2, Assert.Single(recorded).FileName);
            Assert.Empty(recorded[0].Arguments);
            Assert.Equal(InstallItemStatus.Succeeded, item.Status);
        }
    }

    [Fact]
    public void AmbiguousDerivedLdPlayerFolderShowsBothNamedVersionsWithoutHelper()
    {
        string folder = Path.Combine(_paths.ProgramsDirectory, "Emulators", "LDPlayer", "Installer");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "LDPlayer9_ens_1001_ld.exe"), "stub");
        File.WriteAllText(Path.Combine(folder, "LDPlayer14_ens_1397_ld.exe"), "stub");
        File.WriteAllText(Path.Combine(folder, "Updater.exe"), "helper");
        var entry = new AppEntry { Id = "folder-ldplayer", Name = "LDPlayer", ProgramType = "Installer", Path = "../Programs/Emulators/LDPlayer" };
        var service = new UsbCatalogDiagnostics(_paths);
        var choices = service.GetInstallerVersionChoices(entry);
        Assert.Equal(2, choices.Count);
        Assert.DoesNotContain(choices, c => c.FullPath.EndsWith("Updater.exe"));
        Assert.True(service.TryPrepareVersionInstall(entry, choices[0], out var selected));
        Assert.NotNull(selected);
        Assert.Empty(entry.MainExecutable);
    }

    [Fact]
    public async Task ExecuteQueueAsync_RunsSequentiallyAppliesVerifiedSilentFlagsAndWritesHistory()
    {
        string ffDir = Path.Combine(_paths.ProgramsDirectory, "Shared", "Browsers", "Firefox", "Installer");
        string steamDir = Path.Combine(_paths.ProgramsDirectory, "Shared", "Other", "Steam", "Installer");
        string msiDir = Path.Combine(_paths.ProgramsDirectory, "Advanced", "Utilities", "Tool", "Installer");
        Directory.CreateDirectory(ffDir);
        Directory.CreateDirectory(steamDir);
        Directory.CreateDirectory(msiDir);

        string ffExe = Path.Combine(ffDir, "FirefoxSetup.exe");
        string steamExe = Path.Combine(steamDir, "SteamSetup.exe");
        string toolMsi = Path.Combine(msiDir, "tool.msi");
        File.WriteAllBytes(ffExe, [1]);
        File.WriteAllBytes(steamExe, [1]);
        File.WriteAllBytes(toolMsi, [1]);

        var recorded = new List<ProcessRunRequest>();
        var runner = new FakeProcessRunner(req =>
        {
            recorded.Add(req);
            if (req.FileName.EndsWith("FirefoxSetup.exe", StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(new ProcessRunResult(true, false, 0, null));
            if (req.FileName.EndsWith("SteamSetup.exe", StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(new ProcessRunResult(true, false, 3010, null));
            return Task.FromResult(new ProcessRunResult(true, false, null, null)); // delegated unverified
        });

        var service = new InstallationQueueService(
            _paths, _availability, runner, _logger,
            verification: new TrustedStubVerifier());

        var items = new List<InstallQueueItem>
        {
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                UseSilentMode = true,
                Entry = new AppEntry
                {
                    Id = "browser-firefox",
                    Name = "Mozilla Firefox",
                    ProgramType = "Installer",
                    MainExecutable = "../Programs/Shared/Browsers/Firefox/Installer/FirefoxSetup.exe",
                    SilentArguments = "/S",
                    SupportsSilentInstall = true
                }
            },
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                UseSilentMode = true, // must fall back to interactive because SupportsSilentInstall == false
                Entry = new AppEntry
                {
                    Id = "steam",
                    Name = "Steam",
                    ProgramType = "Installer",
                    MainExecutable = "../Programs/Shared/Other/Steam/Installer/SteamSetup.exe",
                    SilentArguments = "",
                    SupportsSilentInstall = false
                }
            },
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                UseSilentMode = false,
                Entry = new AppEntry
                {
                    Id = "missing-app",
                    Name = "Missing App",
                    ProgramType = "Installer",
                    MainExecutable = "../Programs/Basic/Utilities/Missing/Installer/setup.exe"
                }
            },
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                UseSilentMode = false,
                Entry = new AppEntry
                {
                    Id = "msi-tool",
                    Name = "MSI Tool",
                    ProgramType = "Installer",
                    MainExecutable = "../Programs/Advanced/Utilities/Tool/Installer/tool.msi"
                }
            }
        };

        InstallQueueProgress final = await service.ExecuteQueueAsync(
            items,
            new InstallExecutionOptions(PreferSilentWhenSupported: true, SkipMissingInstallers: true));

        Assert.False(final.IsRunning);
        Assert.Equal(3, recorded.Count);

        // 1. Firefox ran with documented /S and own WorkingDirectory
        Assert.Equal(ffExe, recorded[0].FileName);
        Assert.Equal("/S", recorded[0].Arguments);
        Assert.Equal(ffDir, recorded[0].WorkingDirectory);
        Assert.Equal(InstallItemStatus.Succeeded, items[0].Status);

        // 2. Steam fell back to interactive (no invented switch!), exit 3010 => reboot required
        Assert.Equal(steamExe, recorded[1].FileName);
        Assert.Equal(string.Empty, recorded[1].Arguments);
        Assert.Equal(steamDir, recorded[1].WorkingDirectory);
        Assert.Equal(InstallItemStatus.SucceededRebootRequired, items[1].Status);

        // 3. Missing installer skipped cleanly
        Assert.Equal(InstallItemStatus.SkippedMissing, items[2].Status);

        // 4. MSI launched via msiexec.exe; null exit code => LaunchedUnverified (NOT falsely Succeeded!)
        Assert.Contains("msiexec", recorded[2].FileName, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/i", recorded[2].Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(InstallItemStatus.LaunchedUnverified, items[3].Status);

        // Persistent history written in Data/Logs/install-history.json
        var history = service.LoadHistory();
        Assert.Equal(4, history.Count);
        Assert.True(File.Exists(_paths.InstallHistoryPath));
    }

    [Fact]
    public async Task ExecuteQueueAsync_HandlesFailureAndUserCancellationWithoutStoppingQueue()
    {
        string dir = Path.Combine(_paths.ProgramsDirectory, "Basic", "Utilities", "Err", "Installer");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "fail.exe"), [1]);
        File.WriteAllBytes(Path.Combine(dir, "cancel.exe"), [1]);

        int call = 0;
        var runner = new FakeProcessRunner(_ =>
        {
            call++;
            return Task.FromResult(call == 1
                ? new ProcessRunResult(true, false, 1603, "Fatal error")
                : new ProcessRunResult(true, false, 1602, null));
        });

        var service = new InstallationQueueService(
            _paths, _availability, runner, _logger,
            verification: new TrustedStubVerifier());
        var items = new List<InstallQueueItem>
        {
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                Entry = new AppEntry { Id = "a", Name = "FailApp", ProgramType = "Installer", MainExecutable = "../Programs/Basic/Utilities/Err/Installer/fail.exe" }
            },
            new()
            {
                ProfileKey = ProfileKeys.Basic,
                Entry = new AppEntry { Id = "b", Name = "CancelApp", ProgramType = "Installer", MainExecutable = "../Programs/Basic/Utilities/Err/Installer/cancel.exe" }
            }
        };

        await service.ExecuteQueueAsync(items, new InstallExecutionOptions(false));

        Assert.Equal(InstallItemStatus.Failed, items[0].Status);
        Assert.Equal(1603, items[0].ExitCode);
        Assert.Equal(InstallItemStatus.CancelledByUser, items[1].Status);
        Assert.Equal(1602, items[1].ExitCode);
    }

    [Fact]
    public async Task RequestStopAfterCurrent_LetsRunningInstallerFinishAndStopsRemainingNonBlocking()
    {
        string dir = Path.Combine(_paths.ProgramsDirectory, "Shared", "Utilities", "Slow", "Installer");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "first.exe"), [1]);
        File.WriteAllBytes(Path.Combine(dir, "second.exe"), [1]);

        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowFirstExit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int launchedCount = 0;
        bool cancellationTriggeredOnActive = false;

        var runner = new FakeProcessRunner(async (req, ct) =>
        {
            launchedCount++;
            firstStarted.TrySetResult();
            using var reg = ct.Register(() => cancellationTriggeredOnActive = true);
            await allowFirstExit.Task;
            return new ProcessRunResult(true, false, 0, null);
        });

        var service = new InstallationQueueService(
            _paths, _availability, runner, _logger,
            verification: new TrustedStubVerifier());
        var items = new List<InstallQueueItem>
        {
            new()
            {
                ProfileKey = ProfileKeys.Advanced,
                Entry = new AppEntry { Id = "first", Name = "First", ProgramType = "Installer", MainExecutable = "../Programs/Shared/Utilities/Slow/Installer/first.exe" }
            },
            new()
            {
                ProfileKey = ProfileKeys.Advanced,
                Entry = new AppEntry { Id = "second", Name = "Second", ProgramType = "Installer", MainExecutable = "../Programs/Shared/Utilities/Slow/Installer/second.exe" }
            }
        };

        // Start long-running queue asynchronously (must NOT block caller thread!)
        Task<InstallQueueProgress> runTask = service.ExecuteQueueAsync(items, new InstallExecutionOptions(false));
        await firstStarted.Task;

        // Caller stays responsive while installer runs
        Assert.True(service.IsRunning);
        service.RequestStopAfterCurrent();
        Assert.True(service.IsStopRequested);

        // Allow running installer to complete naturally
        allowFirstExit.SetResult();
        InstallQueueProgress done = await runTask;

        Assert.False(service.IsRunning);
        Assert.False(done.IsRunning);
        Assert.False(cancellationTriggeredOnActive); // Never force-killed active installer!
        Assert.Equal(1, launchedCount);
        Assert.Equal(InstallItemStatus.Succeeded, items[0].Status);
        Assert.Equal(InstallItemStatus.StoppedBeforeStart, items[1].Status);
    }

    [Fact]
    public async Task StopCancelsActiveDownloadWithoutLaunchingAnInstaller()
    {
        var downloader = new CancellableDownload();
        int launches = 0;
        var runner = new FakeProcessRunner(req =>
        {
            launches++;
            return Task.FromResult(new ProcessRunResult(true, false, 0, null));
        });
        var service = new InstallationQueueService(_paths, _availability, runner, _logger,
            missingDownloader: downloader, verification: new TrustedStubVerifier());
        var items = new List<InstallQueueItem>
        {
            new() { ProfileKey = ProfileKeys.Basic, Entry = new AppEntry { Id = "missing", Name = "Missing", ProgramType = "Installer", MainExecutable = "../Programs/Diagnostics/NoFile/Installer/missing.exe" } },
            new() { ProfileKey = ProfileKeys.Basic, Entry = new AppEntry { Id = "later", Name = "Later", ProgramType = "Installer", MainExecutable = "../Programs/Diagnostics/NoFile/Installer/later.exe" } }
        };
        Task<InstallQueueProgress> running = service.ExecuteQueueAsync(items,
            new InstallExecutionOptions(false, DownloadMissingFromOfficialSources: true));
        await downloader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        service.RequestStopAfterCurrent();
        var done = await running.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, launches);
        Assert.All(items, item => Assert.Equal(InstallItemStatus.StoppedBeforeStart, item.Status));
        Assert.Equal(2, done.SkippedCount);
        Assert.True(done.StopRequested);
    }

    [Fact]
    public void MalformedInstallationHistoryIsNotReplacedOnAppend()
    {
        var service = new InstallationQueueService(_paths, _availability,
            new FakeProcessRunner(req => Task.FromResult(new ProcessRunResult(true, false, 0, null))), _logger);
        service.AppendHistoryRecord(new InstallHistoryRecord { AppName = "Original" });
        Assert.Single(service.LoadHistory());
        File.WriteAllText(_paths.InstallHistoryPath, "{ broken");
        Assert.Single(service.LoadHistory());
        service.AppendHistoryRecord(new InstallHistoryRecord { AppName = "New" });
        Assert.Equal("{ broken", File.ReadAllText(_paths.InstallHistoryPath));
    }

    [Fact]
    public async Task MissingInstallerDoesNotFallBackToSameNamedPortableVariant()
    {
        string portable = Path.Combine(_paths.ProgramsDirectory, "AndroidTools", "ADB", "Portable", "ADB.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(portable)!);
        File.WriteAllBytes(portable, [1]);
        var entry = new AppEntry
        {
            Id = "adb", Name = "ADB", ProgramType = "Installer", MainExecutable = "../Programs/AndroidTools/ADB/Installer/ADB.exe",
            Variants = [new AppVariant { ProgramType = "Portable", MainExecutable = "../Programs/AndroidTools/ADB/Portable/ADB.exe" }]
        };
        int launches = 0;
        var service = new InstallationQueueService(_paths, _availability,
            new FakeProcessRunner(req => { launches++; return Task.FromResult(new ProcessRunResult(true, false, 0, null)); }), _logger);
        var item = new InstallQueueItem { Entry = entry, ProfileKey = ProfileKeys.Basic };
        await service.ExecuteQueueAsync([item], new InstallExecutionOptions(false));
        Assert.Equal(0, launches);
        Assert.Equal(InstallItemStatus.SkippedMissing, item.Status);
    }

    [Fact]
    public async Task QueueUsesExplicitInstallerVariantMetadataRatherThanPortablePrimary()
    {
        string portable = Path.Combine(_paths.ProgramsDirectory, "Browsers", "Both", "Portable", "Both.exe");
        string installer = Path.Combine(_paths.ProgramsDirectory, "Browsers", "Both", "Installer", "Both.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(portable)!);
        Directory.CreateDirectory(Path.GetDirectoryName(installer)!);
        File.WriteAllBytes(portable, [1]);
        File.WriteAllBytes(installer, [2]);
        var entry = new AppEntry
        {
            Id = "both", Name = "Both", IsBrowser = true, ProgramType = "Portable",
            MainExecutable = "../Programs/Browsers/Both/Portable/Both.exe", Arguments = "/portable",
            Variants = [new AppVariant { ProgramType = "Installer", MainExecutable = "../Programs/Browsers/Both/Installer/Both.exe",
                SilentArguments = "/specific", SupportsSilentInstall = true, RunAsAdmin = false }]
        };
        var launched = new List<ProcessRunRequest>();
        var service = new InstallationQueueService(_paths, _availability,
            new FakeProcessRunner(req => { launched.Add(req); return Task.FromResult(new ProcessRunResult(true, false, 0, null)); }), _logger);
        var item = new InstallQueueItem { Entry = entry, ProfileKey = ProfileKeys.Basic };
        await service.ExecuteQueueAsync([item], new InstallExecutionOptions(true));
        var request = Assert.Single(launched);
        Assert.Equal(installer, request.FileName);
        Assert.Equal("/specific", request.Arguments);
        Assert.False(request.RunAsAdmin);
    }

    [Fact]
    public async Task MultipleAliasesDoNotRunWithoutExplicitSelectionAndForeignOverrideIsRejected()
    {
        string root = Path.Combine(_paths.ProgramsDirectory, "Diagnostics", "Aliases", "Installer");
        string foreign = Path.Combine(_paths.ProgramsDirectory, "Diagnostics", "Foreign", "Installer", "one.exe");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.GetDirectoryName(foreign)!);
        File.WriteAllBytes(Path.Combine(root, "one.exe"), [1]);
        File.WriteAllBytes(Path.Combine(root, "two.exe"), [2]);
        File.WriteAllBytes(foreign, [3]);
        var entry = new AppEntry
        {
            Id = "aliases", Name = "Aliases", ProgramType = "Installer", MainExecutable = "../Programs/Diagnostics/Aliases/Installer/missing.exe",
            AdditionalExecutables = ["../Programs/Diagnostics/Aliases/Installer/one.exe", "../Programs/Diagnostics/Aliases/Installer/two.exe"]
        };
        var launched = new List<ProcessRunRequest>();
        var service = new InstallationQueueService(_paths, _availability,
            new FakeProcessRunner(req => { launched.Add(req); return Task.FromResult(new ProcessRunResult(true, false, 0, null)); }), _logger);
        var item = new InstallQueueItem { Entry = entry, ProfileKey = ProfileKeys.Basic };
        await service.ExecuteQueueAsync([item], new InstallExecutionOptions(false));
        Assert.Empty(launched);
        Assert.Equal(InstallItemStatus.SkippedMissing, item.Status);
        item.OverrideExecutableRelativePath = "../Programs/Diagnostics/Foreign/Installer/one.exe";
        await service.ExecuteQueueAsync([item], new InstallExecutionOptions(false));
        Assert.Empty(launched);
        item.OverrideExecutableRelativePath = "../Programs/Diagnostics/Aliases/Installer/two.exe";
        await service.ExecuteQueueAsync([item], new InstallExecutionOptions(false));
        Assert.Equal(Path.Combine(root, "two.exe"), Assert.Single(launched).FileName);
    }

    private sealed class CancellableDownload : IMissingAppsDownloadService
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<BatchDownloadItemResult> DownloadSingleMissingAsync(AppEntry app, SourceEntry? source,
            BatchDownloadOptions? options = null, IProgress<DownloadProgressInfo>? fileProgress = null,
            CancellationToken cancellationToken = default)
        {
            Entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Download should have been cancelled.");
        }
        public Task<BatchDownloadSummary> DownloadBatchAsync(IReadOnlyList<AppEntry> apps,
            IReadOnlyDictionary<string, SourceEntry> sourcesById, BatchDownloadOptions? options = null,
            IProgress<BatchDownloadProgress>? progress = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    public void Dispose()
    {
        if (Directory.Exists(_usbRoot))
        {
            Directory.Delete(_usbRoot, recursive: true);
        }
    }

    private sealed class FakeProcessRunner : IProcessRunner
    {
        private readonly Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> _handler;

        public FakeProcessRunner(Func<ProcessRunRequest, Task<ProcessRunResult>> handler)
            => _handler = (req, _) => handler(req);

        public FakeProcessRunner(Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> handler)
            => _handler = handler;

        public Task<ProcessRunResult> RunAndWaitAsync(
            ProcessRunRequest request,
            Action<string>? onOutputLine = null,
            CancellationToken waitCancellationToken = default)
            => _handler(request, waitCancellationToken);
    }

    private sealed class TrustedStubVerifier : IFileVerificationService
    {
        public Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
            => Task.FromResult(new string('A', 64));

        public Task<FileVerificationResult> VerifyFileAsync(
            string filePath,
            string? expectedSha256 = null,
            string? expectedPublisher = null,
            CancellationToken cancellationToken = default)
        {
            bool exists = File.Exists(filePath);
            return Task.FromResult(new FileVerificationResult(
                filePath, exists, exists ? new FileInfo(filePath).Length : 0,
                new string('A', 64), expectedSha256,
                string.IsNullOrWhiteSpace(expectedSha256) ? null : true,
                exists ? SignatureStatus.ValidTrusted : SignatureStatus.FileNotFound,
                "CN=Trusted Stub", "CN=Root Stub", true, "Доверенная тестовая подпись"));
        }
    }
}
