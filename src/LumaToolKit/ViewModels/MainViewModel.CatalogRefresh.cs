using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;

namespace LumaToolKit.ViewModels;

public sealed partial class MainViewModel
{
    private long _catalogGeneration;
    private CancellationTokenSource? _catalogRefreshCts;
    private CancellationTokenSource? _metadataLoadCts;
    private bool _driveProbeInProgress;
    private bool _catalogReloadPending;
    private bool _hasDriveStatus;
    private string? _lastMediaStamp;
    private DispatcherTimer? _searchFilterTimer;
    private long _scriptInspectionGeneration;

    private bool StorageOperationActive =>
        IsQueueRunning || IsBatchDownloading || VcIsRunning || IsTweakerBusy ||
        _downloadCts is not null || _activeLaunchKeys.Count != 0 ||
        IsOnlineSearching || Sources.Any(s => s.IsBusy) || _allCards.Any(c => c.IsVerifying) ||
        _onlineDownloadInProgress || _driveAuditInProgress || _bundledTweakerRunning || _diagnosticScriptsDeploying;

    private bool CanReloadOrSwitchStorage() =>
        !_disposed && !IsRefreshing && !IsStorageSwitching && !StorageOperationActive;

    private bool CanStartStorageOperation() =>
        CanReloadOrSwitchStorage() && IsDriveAvailable && !_catalogReloadPending;

    private bool CanUseCard(AppCardViewModel? card) =>
        !_disposed && !IsRefreshing && !IsStorageSwitching && card is not null &&
        _allCards.Contains(card) && (card.IsSystemApp || IsDriveAvailable && !_catalogReloadPending);

    public void Initialize() => _ = InitializeCatalogAsync();

    private async Task InitializeCatalogAsync()
    {
        try
        {
            int retention = _settings.LogRetentionDays;
            _ = Task.Run(() => _logger.CleanupOldLogs(retention));
            await RefreshAllAsync(showToast: false, reloadIcons: true);
            if (!_disposed && UsbStructureAutomationPolicy.ShouldAuditDrivesAtStartup(_settings))
                await RunMultiDriveProgramsAuditAsync(autoCreate: false, showToast: false);
        }
        catch (Exception ex)
        {
            _logger.Error("Catalog", "Не удалось инициализировать каталог.", ex);
        }
    }

    public void RefreshAll(bool showToast, bool reloadIcons)
    {
        if (CanReloadOrSwitchStorage()) _ = RefreshAllAsync(showToast, reloadIcons);
    }

    private Task RefreshAllAsync(bool showToast, bool reloadIcons) =>
        RefreshCatalogAsync(reloadConfig: true, showToast, reloadIcons);

    private Task ReinspectAllCardsAsync(bool reloadIcons) =>
        RefreshCatalogAsync(reloadConfig: false, showToast: false, reloadIcons);

    private async Task RefreshStorageContextAsync(bool reloadIcons)
    {
        if (IsRefreshing || IsStorageSwitching) return;
        IsStorageSwitching = true;
        try
        {
            InvalidateMediaSnapshots();
            _hasDriveStatus = false;
            UpdateActiveStorageIndicators();
            await RefreshCatalogAsync(reloadConfig: false, showToast: false, reloadIcons);
        }
        finally
        {
            IsStorageSwitching = false;
            UpdateActiveStorageIndicators();
            RelayCommand.RaiseCanExecuteChanged();
        }
    }

    // One coordinator owns catalog snapshots. Root/override changes are gated on the UI
    // thread; volume eject/reconnect invalidates the generation immediately and discards
    // any scan that was in progress. No I/O-heavy inspection is done constructing cards.
    private async Task RefreshCatalogAsync(bool reloadConfig, bool showToast, bool reloadIcons)
    {
        if (_disposed) return;
        if (IsRefreshing)
        {
            _catalogReloadPending = true;
            return;
        }

        IsRefreshing = true;
        _catalogReloadPending = false;
        CancelDeferredCardLoading();
        using var cts = new CancellationTokenSource();
        _catalogRefreshCts = cts;
        long generation = _catalogGeneration;
        var token = cts.Token;
        string expectedRoot = _paths.ActiveStorageRoot;
        ProfilesConfig profiles = _profilesConfig;
        AppsConfig apps = _appsConfig;
        SourcesConfig sources = _sourcesConfig;
        var existingEntries = _allCards.Where(c => !c.IsFolderDerived)
            .Select(c => c.Entry.Clone()).ToArray();
        Stopwatch stopwatch = Stopwatch.StartNew();

        try
        {
            var result = await Task.Run(() =>
            {
                DriveStatusInfo startStatus = _driveMonitor.GetStatus(includeDetails: false);
                var warnings = new List<string>();
                ProfilesConfig nextProfiles = reloadConfig ? _profilesService.Load() : profiles;
                token.ThrowIfCancellationRequested();
                AppsConfig nextApps = apps;
                SourcesConfig nextSources = sources;
                if (reloadConfig)
                {
                    ConfigLoadResult loaded = _configService.Load();
                    nextApps = !loaded.Success && apps.Applications.Count > 0 ? apps : loaded.Config;
                    if (!string.IsNullOrWhiteSpace(loaded.WarningMessage)) warnings.Add(loaded.WarningMessage);
                    token.ThrowIfCancellationRequested();
                    nextSources = _sourcesService.Load(out string? sourceWarning);
                    if (!string.IsNullOrWhiteSpace(sourceWarning)) warnings.Add(sourceWarning);
                }

                token.ThrowIfCancellationRequested();
                // Preserve genuine registered entries (not the ephemeral folder-derived cards).
                AppEntry[] registered = reloadConfig
                    ? nextApps.Applications.ToArray()
                    : existingEntries.Length != 0 ? existingEntries : nextApps.Applications.Select(e => e.Clone()).ToArray();
                var folderEntries = startStatus.IsAvailable
                    ? ProgramsFolderCatalog.DiscoverUnregisteredFolders(_paths.ProgramsDirectory,
                        registered, _paths.TryResolvePath, p => _paths.ToPortablePath(p).Path)
                    : Array.Empty<AppEntry>();
                token.ThrowIfCancellationRequested();
                var snapshots = new List<(AppEntry Entry, AppAvailabilitySnapshot Snapshot)>();
                foreach (AppEntry entry in registered.Concat(folderEntries))
                {
                    token.ThrowIfCancellationRequested();
                    snapshots.Add((entry, _availability.Inspect(entry, includeFileVersion: false)));
                }

                string[] categoryFolders = startStatus.IsAvailable && Directory.Exists(_paths.ProgramsDirectory)
                    ? Directory.EnumerateDirectories(_paths.ProgramsDirectory)
                        .Select(p => Path.GetFileName(p) ?? string.Empty).ToArray()
                    : Array.Empty<string>();
                token.ThrowIfCancellationRequested();
                DriveStatusInfo endStatus = _driveMonitor.GetStatus(includeDetails: false);
                return (Profiles: nextProfiles, Apps: nextApps, Sources: nextSources, Warnings: warnings,
                    Snapshots: snapshots, Folders: categoryFolders, Discovered: folderEntries.Count,
                    StartStatus: startStatus, EndStatus: endStatus);
            }, token);

            if (_disposed || token.IsCancellationRequested || generation != _catalogGeneration ||
                !string.Equals(expectedRoot, _paths.ActiveStorageRoot, StringComparison.OrdinalIgnoreCase)) return;

            if (!string.Equals(MediaStamp(result.StartStatus), MediaStamp(result.EndStatus), StringComparison.Ordinal))
            {
                HandleMediaStatus(result.EndStatus);
                _catalogReloadPending = result.EndStatus.IsAvailable;
                return;
            }

            // The collections and WPF notifications are published only on the dispatcher.
            _hasDriveStatus = true;
            _lastMediaStamp = MediaStamp(result.EndStatus);
            RefreshDriveStatusFromInfo(result.EndStatus);
            _profilesConfig = result.Profiles;
            if (reloadConfig)
            {
                _appsConfig = result.Apps;
                _sourcesConfig = result.Sources;
                WarningBanner = string.Join(" ", result.Warnings);
            }

            var previousCards = reloadConfig ? null :
                _allCards.Where(c => !c.IsFolderDerived).ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
            _allCards.Clear();
            foreach (var (entry, snapshot) in result.Snapshots)
            {
                AppCardViewModel card;
                if (previousCards is not null && previousCards.TryGetValue(entry.Id, out var existing))
                {
                    card = existing;
                    card.ApplyAvailabilitySnapshot(snapshot);
                }
                else
                {
                    card = CreateCard(entry, snapshot);
                }
                if (!result.EndStatus.IsAvailable) card.InvalidateStorage();
                _allCards.Add(card);
            }

            if (reloadConfig)
            {
                Sources.Clear();
                foreach (SourceEntry source in _sourcesConfig.Sources)
                    Sources.Add(new SourceItemViewModel(source, _settings.AllowAlternativeSources));
            }

            RefreshCategorySidebar(result.Folders);
            ApplyActiveProfileState();
            SyncSourcesLinkedCards();
            ApplySourcesFilter();
            ApplyManageFilter();
            OnPropertyChanged(nameof(TotalCatalogCount));
            _logger.Info("Catalog", $"Из активной папки Programs добавлены новые каталожные папки: {result.Discovered}.");
            _logger.Info("Performance", $"Catalog ready in {stopwatch.ElapsedMilliseconds} ms (cards: {_allCards.Count}; metadata deferred).");

            // These sections are not needed to make the initial catalog interactive.
            if (ActiveSection == AppSection.InstallHistory) RefreshHistory();
            // Overview presents the runtime readiness and script count; fetch both asynchronously.
            if (ActiveSection is AppSection.VcRuntimes or AppSection.Overview) RefreshVcRuntimes();
            if (ActiveSection is AppSection.Scripts or AppSection.Overview) RefreshScripts();
            if (ActiveSection == AppSection.Tweaker) RefreshTweaker();
            // Refresh cancels the previous worker, even for metadata-only rescans.
            // Resume it for all new/unloaded cards; already loaded icons are retained.
            StartAsyncIconLoading();

            if (showToast)
                ShowToast($"Обновлено: {ProfileAvailableCount} из {ProfileTotalCount} доступно ({ActiveProfileShortLabel}).", "#10B981");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _logger.Error("Catalog", $"Не удалось прочитать каталог {expectedRoot}.", ex);
            if (!_disposed && generation == _catalogGeneration)
            {
                WarningBanner = $"Не удалось обновить каталог: {ex.Message}";
                if (showToast) ShowToast(WarningBanner, "#EF4444");
            }
        }
        finally
        {
            if (ReferenceEquals(_catalogRefreshCts, cts)) _catalogRefreshCts = null;
            IsRefreshing = false;
            if (!_disposed && _catalogReloadPending && IsDriveAvailable && !StorageOperationActive)
            {
                _catalogReloadPending = false;
                // Queue on the dispatcher so a storage-switch owner's finally can release its gate.
                Application.Current?.Dispatcher.BeginInvoke(new Action(() => _ = RefreshAllAsync(false, true)),
                    DispatcherPriority.Background);
            }
        }
    }

    private void RefreshCategorySidebar(IEnumerable<string> physicalFolders)
    {
        var categoryKeys = physicalFolders
            .Where(folder => UsbHierarchyCatalog.KnownCategorySubfolders.Contains(folder, StringComparer.OrdinalIgnoreCase))
            .Select(CategoryCatalog.NormalizeAssignableKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Keep registered categories visible even if a USB folder does not yet exist.
        categoryKeys.UnionWith(_allCards.Select(c => c.CategoryKey));
        Categories.Clear();
        Categories.Add(new CategoryItemViewModel(CategoryCatalog.GetDefinition("All")));
        foreach (string key in CategoryCatalog.AssignableCategories.Select(c => c.Key).Where(categoryKeys.Contains))
            Categories.Add(new CategoryItemViewModel(CategoryCatalog.GetDefinition(key)));

        if (!Categories.Any(category => string.Equals(category.Key, SelectedCategoryKey, StringComparison.OrdinalIgnoreCase)))
            SelectedCategoryKey = "All";
    }

    private static string MediaStamp(DriveStatusInfo status) =>
        status.IsAvailable
            ? $"{status.DriveRoot}|{status.VolumeLabel}|{status.FileSystem}|{status.TotalBytes}|{status.MediaIdentity}"
            : $"{status.DriveRoot}|unavailable";

    public void RefreshDriveStatus(bool checkAvailabilityOnReconnect) =>
        _ = RefreshDriveStatusAsync();

    private async Task RefreshDriveStatusAsync()
    {
        if (_disposed || _driveProbeInProgress || IsStorageSwitching) return;
        _driveProbeInProgress = true;
        string root = _paths.ActiveStorageRoot;
        long generation = _catalogGeneration;
        try
        {
            DriveStatusInfo status = await Task.Run(() => _driveMonitor.GetStatus(includeDetails: false));
            if (_disposed || generation != _catalogGeneration ||
                !string.Equals(root, _paths.ActiveStorageRoot, StringComparison.OrdinalIgnoreCase)) return;
            // Even a manually requested status may reveal a removed or replaced volume.
            HandleMediaStatus(status);
        }
        catch (Exception ex)
        {
            _logger.Warn("USB", $"Не удалось прочитать состояние накопителя: {ex.Message}");
        }
        finally { _driveProbeInProgress = false; }
    }

    private bool MediaStillMatches()
    {
        if (!_hasDriveStatus || !IsDriveAvailable || _catalogReloadPending) return false;
        DriveStatusInfo status = _driveMonitor.GetStatus(includeDetails: false);
        if (!status.IsAvailable || !string.Equals(MediaStamp(status), _lastMediaStamp, StringComparison.Ordinal))
        {
            HandleMediaStatus(status);
            ShowToast("Накопитель изменился. Дождитесь обновления каталога.", "#F59E0B");
            return false;
        }
        return true;
    }

    private void HandleMediaStatus(DriveStatusInfo status)
    {
        string stamp = MediaStamp(status);
        bool changed = _hasDriveStatus && !string.Equals(stamp, _lastMediaStamp, StringComparison.Ordinal);
        _hasDriveStatus = true;
        _lastMediaStamp = stamp;
        RefreshDriveStatusFromInfo(status);
        if (changed)
        {
            InvalidateMediaSnapshots();
            _catalogReloadPending = true;
        }
        if (_catalogReloadPending && status.IsAvailable && !IsRefreshing && !StorageOperationActive)
        {
            _catalogReloadPending = false;
            _ = RefreshAllAsync(showToast: false, reloadIcons: true);
        }
    }

    // WM_DEVICECHANGE volume notifications invalidate before the slower deferred status
    // probe; an eject followed by immediate reinsertion between polls cannot keep old paths.
    public void OnStorageVolumeChanged(uint unitMask)
    {
        if (_disposed) return;
        static bool IsAffected(string path, uint mask)
        {
            string? drive = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(drive) || drive.Length < 2 || drive[1] != ':') return false;
            int bit = char.ToUpperInvariant(drive[0]) - 'A';
            return bit >= 0 && bit <= 25 && (mask & (1u << bit)) != 0;
        }
        if (!IsAffected(_paths.ActiveStorageRoot, unitMask) && !IsAffected(_paths.BaseDirectory, unitMask)) return;
        InvalidateMediaSnapshots();
        IsDriveAvailable = false;
        _hasDriveStatus = false;
        _catalogReloadPending = true;
    }

    private void InvalidateMediaSnapshots()
    {
        _catalogGeneration++;
        _catalogRefreshCts?.Cancel();
        CancelDeferredCardLoading();
        _iconExtractor.ClearCache();
        _knownPortableCopies.Clear();
        foreach (CancellationTokenSource copy in _activePortableCopies.Values) copy.Cancel();
        _vcInspectionGeneration++;
        _scriptInspectionGeneration++;
        VcRuntimeStatus = null;
        ApplyScriptCatalog(new ScriptCatalogResult([], []));
        foreach (var card in _allCards) card.InvalidateStorage();
        foreach (var item in QueueItems.Where(item => item.Model.SelectedVersionFile is not null))
            item.Model.VersionSelectionInvalidated = true;
        _downloadCts?.Cancel();
        _batchDownloadCts?.Cancel();
        if (IsQueueRunning && !IsQueueStopRequested) RequestStopQueue();
        RebuildProfileViews();
        ApplyManageFilter();
        SyncSourcesLinkedCards();
        RelayCommand.RaiseCanExecuteChanged();
    }

    private IEnumerable<AppCardViewModel> PrioritizedCards()
    {
        IEnumerable<AppCardViewModel> prioritized = ActiveSection switch
        {
            AppSection.Catalog => FilteredApps,
            AppSection.ManageApps => ManageApps,
            AppSection.Browsers => SelectableBrowsers.Concat(SystemBrowsers),
            AppSection.InstallCenter => InstallableApps,
            _ => RecommendedApps,
        };
        return prioritized.Concat(_allCards).Distinct();
    }

    private void StartAsyncIconLoading(bool restartVersions = true)
    {
        if (_disposed) return;
        // Keep one reader alive across navigation/search; recompute priorities at each item.
        if (_iconLoadCts is null)
        {
            var cts = new CancellationTokenSource();
            _iconLoadCts = cts;
            _ = LoadIconsAsync(cts);
        }
        if (restartVersions) StartDeferredVersionLoading();
    }

    private async Task LoadIconsAsync(CancellationTokenSource cts)
    {
        var token = cts.Token;
        var attempted = new HashSet<(AppCardViewModel Card, long Revision)>();
        var sw = Stopwatch.StartNew();
        int loaded = 0, missing = 0;
        long readMs = 0, dispatchMs = 0;
        try
        {
            while (!token.IsCancellationRequested && !_disposed)
            {
                var card = PrioritizedCards().FirstOrDefault(c =>
                    !c.HasIcon && c.HasIconCandidate && attempted.Add((c, c.IconRevision)));
                if (card is null) break;
                try
                {
                    var timing = await card.LoadIconAsync(_iconExtractor, token);
                    readMs += timing.ReadMs;
                    dispatchMs += timing.DispatchMs;
                    if (card.HasIcon) loaded++; else missing++;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex)
                {
                    missing++;
                    _logger.Warn("Catalog", $"Не удалось прочитать иконку «{card.Name}»: {ex.Message}");
                }
                // I/O is asynchronous already. A short periodic timer yield leaves
                // input/render space without requiring the dispatcher to reach idle priority
                // for every single file (which can delay an entire catalog by minutes).
                if (attempted.Count % 8 == 0) await Task.Delay(1);
            }
            if (!token.IsCancellationRequested && !_disposed)
            {
                _logger.Info("Performance", $"Icons ready in {sw.ElapsedMilliseconds} ms (loaded: {loaded}; no embedded icon: {missing}; total with icons: {_allCards.Count(c => c.HasIcon)}/{_allCards.Count}).");
                _logger.Info("Performance", $"Icon loading stages: extraction {readMs} ms; binding dispatch {dispatchMs} ms.");
            }
        }
        finally
        {
            if (ReferenceEquals(_iconLoadCts, cts))
            {
                _iconLoadCts = null;
                cts.Dispose();
            }
        }
    }

    private void StartDeferredVersionLoading()
    {
        _metadataLoadCts?.Cancel();
        _metadataLoadCts?.Dispose();
        if (_disposed) return;
        var cts = new CancellationTokenSource();
        _metadataLoadCts = cts;
        _ = LoadVersionsAsync(PrioritizedCards().ToArray(), cts.Token);
    }

    private async Task LoadVersionsAsync(AppCardViewModel[] cards, CancellationToken token)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        int processed = 0;
        foreach (AppCardViewModel card in cards)
        {
            if (token.IsCancellationRequested) return;
            try { await card.LoadVersionsAsync(_availability, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception ex) { _logger.Warn("Catalog", $"Не удалось прочитать версию «{card.Name}»: {ex.Message}"); }
            // Async reads already yield; batch the extra fairness delay rather than starving on Background.
            if (++processed % 8 == 0) await Task.Delay(1);
        }
        if (!token.IsCancellationRequested && !_disposed)
            _logger.Info("Performance", $"Deferred file versions ready in {stopwatch.ElapsedMilliseconds} ms.");
    }

    private void CancelDeferredCardLoading()
    {
        _iconLoadCts?.Cancel();
        _iconLoadCts?.Dispose();
        _iconLoadCts = null;
        _metadataLoadCts?.Cancel();
        _metadataLoadCts?.Dispose();
        _metadataLoadCts = null;
    }

    private void ScheduleSearchFilter()
    {
        _searchFilterTimer ??= new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(150),
        };
        _searchFilterTimer.Tick -= OnSearchFilterTimer;
        _searchFilterTimer.Tick += OnSearchFilterTimer;
        _searchFilterTimer.Stop();
        _searchFilterTimer.Start();
    }

    private void OnSearchFilterTimer(object? sender, EventArgs e)
    {
        _searchFilterTimer?.Stop();
        if (_disposed) return;
        ApplyCatalogFilter();
        if (!IsRefreshing) StartAsyncIconLoading(restartVersions: false);
    }

    private bool TryEnsureAppFolder(AppEntry entry, out List<string> createdFolders)
    {
        createdFolders = [];
        string? relative = UsbHierarchyCatalog.TryExtractRootRelativeFolder(entry, _paths.CurrentFolderOverrides);
        if (!string.IsNullOrWhiteSpace(relative))
        {
            string root = Path.GetFullPath(_paths.ActiveStorageRoot);
            string? current = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            while (current is not null && current.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !Directory.Exists(current))
            {
                // Record deepest path first, for non-recursive rollback on a failed save.
                createdFolders.Add(current);
                current = Path.GetDirectoryName(current);
            }
        }
        if (_programsStructure.EnsureAppFolder(entry, out _, out string? error)) return true;
        RollBackEmptyFolders(createdFolders);
        _dialogs.ShowMessage("Ошибка папки программы", $"Не удалось создать папку для «{entry.Name}».", error, DialogTone.Error);
        return false;
    }

    private void RollBackEmptyFolders(IEnumerable<string> folders)
    {
        // Never try to clean up paths on a replacement volume.
        if (!MediaStillMatches()) return;
        foreach (string folder in folders)
        {
            try
            {
                if (Directory.Exists(folder) &&
                    (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0 &&
                    !Directory.EnumerateFileSystemEntries(folder).Any())
                    Directory.Delete(folder, recursive: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Warn("Structure", $"Пустая папка сохранена после ошибки конфигурации: {folder}: {ex.Message}");
            }
        }
    }

    private async Task RefreshScriptsAsync()
    {
        long generation = ++_scriptInspectionGeneration;
        try
        {
            ScriptCatalogResult result = await Task.Run(_scriptCatalog.ListScripts);
            if (!_disposed && generation == _scriptInspectionGeneration) ApplyScriptCatalog(result);
        }
        catch (Exception ex)
        {
            _logger.Warn("Scripts", $"Не удалось прочитать скрипты: {ex.Message}");
        }
    }

    private void ApplyScriptCatalog(ScriptCatalogResult result)
    {
        ScriptFiles.Clear();
        foreach (var script in result.Files) ScriptFiles.Add(script);
        ScriptCatalogWarnings.Clear();
        foreach (string warning in result.Warnings) ScriptCatalogWarnings.Add(warning);
        HasScriptCatalogWarnings = ScriptCatalogWarnings.Count != 0;
        ScriptFilesCount = ScriptFiles.Count;
        OnPropertyChanged(nameof(IsScriptsEmpty));
        OnPropertyChanged(nameof(ActiveSectionSubtitle));
    }
}
