using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;

namespace LumaToolKit.ViewModels;

/// <summary>
/// ViewModel backing each application or browser card across Catalog, Browsers, Install Center, and Management views.
/// </summary>
public sealed class AppCardViewModel : ObservableObject
{
    private readonly Action<AppCardViewModel>? _onBrowserSelectionChanged;
    private readonly Action<AppCardViewModel>? _onInstallSelectionChanged;

    private CategoryDefinition _categoryDef;
    private AppAvailabilitySnapshot _snapshot;
    private ImageSource? _icon;
    private long _snapshotRevision;
    private bool _hasLoadedVersions;
    private bool _isBrowserSelected;
    private bool _isInstallSelected;
    private string? _selectedPackageExecutable;
    private string _verificationSummary = string.Empty;
    private bool _isVerifying;

    public AppCardViewModel(
        AppEntry entry,
        IPathService paths,
        IAppAvailabilityService availability,
        Action<AppCardViewModel>? onBrowserSelectionChanged = null,
        Action<AppCardViewModel>? onInstallSelectionChanged = null,
        AppAvailabilitySnapshot? initialSnapshot = null)
    {
        Entry = entry;
        _onBrowserSelectionChanged = onBrowserSelectionChanged;
        _onInstallSelectionChanged = onInstallSelectionChanged;
        _categoryDef = CategoryCatalog.GetDefinition(entry.Category);
        _snapshot = initialSnapshot ?? availability.Inspect(entry, includeFileVersion: false);
        SyncPackageExecutables();
    }

    public AppEntry Entry { get; }
    public ObservableCollection<string> PackageExecutables { get; } = [];

    public string Id => Entry.Id;
    public bool IsFolderDerived => Id.StartsWith("folder-", StringComparison.OrdinalIgnoreCase);
    public string EditActionTooltip => LocalizationService.Translate(IsFolderDerived
        ? "Добавить найденную программу в apps.json" : "Редактировать");
    public string DeleteActionTooltip => LocalizationService.Translate(IsFolderDerived
        ? "Автоматически найденная папка. Сначала добавьте запись в apps.json."
        : "Удалить карточку (файлы на USB сохраняются)");
    public string Name => Entry.Id.Equals("office-pro-plus", StringComparison.OrdinalIgnoreCase) &&
        Entry.Name.Equals("Office Pro Plus", StringComparison.OrdinalIgnoreCase) &&
        Entry.EffectiveExecutablePath.Replace('\\', '/').Contains("/Office Pro Plus 2007/", StringComparison.OrdinalIgnoreCase)
        ? "Office Pro Plus 2007" : Entry.Name;
    public string Description => Entry.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Entry.Description);
    public string DisplayDescription => LocalizationService.Translate(State == ProgramState.UpdateOnly
        ? "Найден пакет обновления Office. Для установки нужен исходный установщик."
        : HasDescription ? Entry.Description : "Приложение Luma-ToolKit");

    public string CategoryKey => _categoryDef.Key;
    public string CategoryDisplayName => LocalizationService.Translate(_categoryDef.DisplayName);

    public void RefreshLocalizedProperties()
    {
        OnPropertyChanged(nameof(CategoryDisplayName));
        OnPropertyChanged(nameof(DisplayDescription));
        OnPropertyChanged(nameof(ProgramTypeLabel));
        OnPropertyChanged(nameof(ProfileScopeLabel));
        OnPropertyChanged(nameof(FileSizeText));
        OnPropertyChanged(nameof(StateDisplayName));
        OnPropertyChanged(nameof(DisplayDescription));
        OnPropertyChanged(nameof(SilentModeLabel));
        OnPropertyChanged(nameof(ArgumentsTooltip));
        OnPropertyChanged(nameof(VersionInfoText));
        OnPropertyChanged(nameof(PrimaryActionLabel));
        OnPropertyChanged(nameof(LaunchButtonTooltip));
        OnPropertyChanged(nameof(PathTooltip));
        OnPropertyChanged(nameof(EditActionTooltip));
        OnPropertyChanged(nameof(DeleteActionTooltip));
    }
    public string CategoryAccentHex => _categoryDef.AccentHex;
    public string CategoryBadgeBackgroundHex => _categoryDef.BadgeBackgroundHex;
    public string CategoryIconKey => _categoryDef.IconKey;

    public ProgramType ProgramType => Entry.ParsedProgramType;
    public string ProgramTypeLabel => LocalizationService.ProgramTypeLabel(ProgramType);
    public string ProgramTypeAccentHex => ProgramTypeHelper.GetBadgeHex(ProgramType);
    public string ProgramTypeBgHex => ProgramTypeHelper.GetBadgeBgHex(ProgramType);

    public bool IsBrowser => Entry.IsBrowser;
    public bool IsRuntime => Entry.IsRuntime;
    public bool IsRecommended => Entry.IsRecommended;
    public bool IsSystemApp => ProgramType == ProgramType.System;
    public bool IsPackageApp => ProgramType == ProgramType.Package;
    public bool IsShared => Entry.IsShared;
    public bool IsSelectableBrowser => IsBrowser && !IsSystemApp;

    public string ProfileScopeKey
    {
        get
        {
            if (Entry.IsShared) return "Shared";
            bool hasBasic = Entry.BelongsToProfile(ProfileKeys.Basic);
            return hasBasic ? "Basic" : "Advanced";
        }
    }

    public string ProfileScopeLabel => LocalizationService.Translate(ProfileScopeKey switch { "Shared" => "Общий", "Basic" => "Базовый", _ => "Продвинутый" });

    public string ProfileScopeAccentHex => ProfileScopeKey switch
    {
        "Shared" => "#60A5FA",
        "Basic" => "#A78BFA",
        "Advanced" => "#22D3EE",
        _ => "#94A3B8"
    };

    public string ProfileScopeBgHex => ProfileScopeKey switch
    {
        "Shared" => "#223B82F6",
        "Basic" => "#228B5CF6",
        "Advanced" => "#2206B6D4",
        _ => "#2294A3B8"
    };

    public string RelativePath => Entry.EffectiveExecutablePath;
    public string FolderRelativePath => Entry.Path;
    public string Arguments => Entry.Arguments;
    public bool HasArguments => !string.IsNullOrWhiteSpace(Entry.Arguments);
    public string ArgumentsTooltip => LocalizationService.Translate($"Аргументы запуска: {Entry.Arguments}");

    public bool SupportsSilentInstall => Entry.SupportsSilentInstall && !string.IsNullOrWhiteSpace(Entry.SilentArguments);
    public string SilentModeLabel => LocalizationService.Translate(SupportsSilentInstall ? $"Тихая: {Entry.SilentArguments}" : "Интерактивная");
    public string Architecture => Entry.Architecture;
    public bool RunAsAdmin => Entry.RunAsAdmin;

    public ProgramState State => _snapshot.State;
    public string StateDisplayName => LocalizationService.Translate(ProgramTypeHelper.GetStateDisplayName(_snapshot.State));
    public string StateAccentHex => ProgramTypeHelper.GetStateAccentHex(_snapshot.State);
    public string StateBgHex => ProgramTypeHelper.GetStateBgHex(_snapshot.State);

    public bool IsAvailable => _snapshot.IsPrimaryAvailable;
    public bool NeedsFileSelection => State == ProgramState.NeedsSelection;
    public bool IsMissing => !IsAvailable && !NeedsFileSelection;
    public bool IsPortablePath => _snapshot.IsPortablePath;
    public string? ResolvedPath => _snapshot.ResolvedPrimaryExecutable;
    public string? ResolvedProgramFolder => _snapshot.ResolvedProgramFolder;
    public string WorkingDirectory => _snapshot.ResolvedWorkingDirectory ?? string.Empty;
    public string FileSizeText => _snapshot.PrimaryFileSizeBytes > 0
        ? LocalizationService.FormatBytes(_snapshot.PrimaryFileSizeBytes)
        : string.Empty;

    public bool HasInstaller => _snapshot.HasInstaller;
    public string? InstallerExecutablePath => _snapshot.InstallerExecutablePath;
    public string? InstallerRelativePath => _snapshot.InstallerRelativePath;
    public bool HasPortable => _snapshot.HasPortable;
    public string? PortableExecutablePath => _snapshot.PortableExecutablePath;
    public bool HasPackage => _snapshot.HasPackage;
    public bool HasMultiplePackageExecutables => PackageExecutables.Count > 1;
    public bool IsInstalledOnWindows => _snapshot.IsInstalledOnWindows;
    public string? InstalledExecutablePath => _snapshot.InstalledExecutablePath;
    public string? InstalledVersion => _snapshot.InstalledVersion;
    public string? PrimaryFileVersion => _snapshot.PrimaryFileVersion;
    public bool CanUpdate => _snapshot.CanUpdate;
    public bool CanQueueForInstall => !IsSystemApp && !NeedsFileSelection &&
        (ProgramType is ProgramType.Installer or ProgramType.Package || IsBrowser || IsRuntime || HasInstaller ||
         ProgramType == ProgramType.Portable && HasPortable);

    public string VersionInfoText
    {
        get
        {
            if (CanUpdate && !string.IsNullOrEmpty(InstalledVersion) && !string.IsNullOrEmpty(PrimaryFileVersion))
            {
                return LocalizationService.IsEnglish
                    ? $"Installed {InstalledVersion} → available {PrimaryFileVersion}"
                    : $"Установлено {InstalledVersion} → доступно {PrimaryFileVersion}";
            }

            if (!string.IsNullOrEmpty(InstalledVersion))
            {
                return LocalizationService.IsEnglish ? $"Windows version: {InstalledVersion}" : $"Версия в Windows: {InstalledVersion}";
            }

            if (!string.IsNullOrEmpty(PrimaryFileVersion))
            {
                return LocalizationService.IsEnglish ? $"File version: {PrimaryFileVersion}" : $"Версия файла: {PrimaryFileVersion}";
            }

            return string.Empty;
        }
    }

    public bool HasVersionInfo => !string.IsNullOrWhiteSpace(VersionInfoText);

    public string PrimaryActionLabel => LocalizationService.Translate(GetPrimaryActionLabel());

    private string GetPrimaryActionLabel()
    {
            if (State == ProgramState.UpdateOnly) return "Нет установщика";
            if (NeedsFileSelection) return "Выбрать файл";
            if (IsRuntime) return "Открыть пакет";
            if (IsSystemApp) return IsAvailable ? "Запустить" : "Не найден";
            if (IsBrowser)
            {
                if (IsInstalledOnWindows) return "Открыть";
                if (HasPortable) return "Запустить";
                if (HasInstaller) return "Установить";
                return "Не загружен";
            }

            return ProgramType switch
            {
                ProgramType.Installer => HasInstaller ? "Установить" : (IsInstalledOnWindows ? "Открыть" : "Нет файла"),
                ProgramType.Package => IsAvailable ? "Запустить" : "Нет пакета",
                _ => IsAvailable ? "Запустить" : "Нет файла"
            };
    }

    public string? SelectedPackageExecutable
    {
        get => _selectedPackageExecutable;
        set => SetProperty(ref _selectedPackageExecutable, value);
    }

    public bool IsBrowserSelected
    {
        get => _isBrowserSelected;
        set
        {
            if (SetProperty(ref _isBrowserSelected, value))
            {
                _onBrowserSelectionChanged?.Invoke(this);
            }
        }
    }

    public void SetBrowserSelectedSilent(bool value)
    {
        SetProperty(ref _isBrowserSelected, value, nameof(IsBrowserSelected));
    }

    public bool IsInstallSelected
    {
        get => _isInstallSelected;
        set
        {
            if (SetProperty(ref _isInstallSelected, value))
            {
                _onInstallSelectionChanged?.Invoke(this);
            }
        }
    }

    public void SetInstallSelectedSilent(bool value)
    {
        SetProperty(ref _isInstallSelected, value, nameof(IsInstallSelected));
    }

    public string VerificationSummary
    {
        get => _verificationSummary;
        set
        {
            if (SetProperty(ref _verificationSummary, value))
            {
                OnPropertyChanged(nameof(HasVerificationSummary));
            }
        }
    }

    public bool HasVerificationSummary => !string.IsNullOrWhiteSpace(VerificationSummary);

    public bool IsVerifying
    {
        get => _isVerifying;
        set => SetProperty(ref _isVerifying, value);
    }

    public ImageSource? Icon
    {
        get => _icon;
        private set
        {
            if (SetProperty(ref _icon, value))
            {
                OnPropertyChanged(nameof(HasIcon));
            }
        }
    }

    public bool HasIcon => Icon is not null;
    internal long IconRevision => _snapshotRevision;
    internal bool HasIconCandidate => AppIconCandidates.GetPaths(_snapshot).Count != 0;

    public string LaunchButtonTooltip
    {
        get
        {
            if (State == ProgramState.UpdateOnly)
                return LocalizationService.Translate("Найден пакет обновления Office. Для установки нужен исходный установщик.");
            if (NeedsFileSelection) return LocalizationService.Translate("Требуется выбор файла");
            if (IsMissing)
            {
                return LocalizationService.Translate($"Файл не найден: {RelativePath}");
            }

            if (IsSystemApp)
            {
                return LocalizationService.Translate($"Запустить встроенный в Windows «{Name}»");
            }

            return LocalizationService.Translate(RunAsAdmin
                ? $"Запустить «{Name}» от имени администратора"
                : $"Запустить «{Name}» ({ProgramTypeLabel})");
        }
    }

    public string PathTooltip
    {
        get
        {
            string baseInfo = LocalizationService.IsEnglish
                ? $"Path: {RelativePath}\nType: {ProgramTypeLabel} · Profile: {ProfileScopeLabel}\nStatus: {StateDisplayName}"
                : $"Путь: {RelativePath}\nТип: {ProgramTypeLabel} · Профиль: {ProfileScopeLabel}\nСтатус: {StateDisplayName}";
            if (!string.IsNullOrEmpty(ResolvedPath))
            {
                string size = string.IsNullOrEmpty(FileSizeText)
                    ? string.Empty
                    : LocalizationService.IsEnglish ? $"\nSize: {FileSizeText}" : $"\nРазмер: {FileSizeText}";
                string fileLine = LocalizationService.IsEnglish ? $"\nFile: {ResolvedPath}" : $"\nФайл: {ResolvedPath}";
                return $"{baseInfo}{fileLine}{size}";
            }

            return baseInfo;
        }
    }

    public void ApplyUpdatedEntry(AppEntry updated, IPathService paths, IAppAvailabilityService availability)
    {
        Entry.Id = updated.Id;
        Entry.Name = updated.Name;
        Entry.Description = updated.Description;
        Entry.Category = CategoryCatalog.NormalizeAssignableKey(updated.Category);
        Entry.Profiles = ProfileKeys.NormalizeProfileList(updated.Profiles);
        Entry.ProgramType = updated.ProgramType;
        Entry.Path = updated.Path;
        Entry.MainExecutable = updated.MainExecutable;
        Entry.AdditionalExecutables = [.. updated.AdditionalExecutables];
        Entry.Arguments = updated.Arguments;
        Entry.SilentArguments = updated.SilentArguments;
        Entry.SupportsSilentInstall = updated.SupportsSilentInstall;
        Entry.WorkingDirectory = updated.WorkingDirectory;
        Entry.RunAsAdmin = updated.RunAsAdmin;
        Entry.SourceId = updated.SourceId;
        Entry.Architecture = updated.Architecture;
        Entry.Sha256 = updated.Sha256;
        Entry.IsBrowser = updated.IsBrowser || string.Equals(Entry.Category, "Browsers", StringComparison.OrdinalIgnoreCase);
        Entry.IsRuntime = updated.IsRuntime;
        Entry.IsRecommended = updated.IsRecommended;
        Entry.InstalledDetectPaths = [.. updated.InstalledDetectPaths];
        Entry.Variants = updated.Variants.Select(variant => variant.Clone()).ToList();

        _categoryDef = CategoryCatalog.GetDefinition(Entry.Category);
        Icon = null;
        VerificationSummary = string.Empty;
        RefreshAvailability(availability);

        OnPropertyChanged(string.Empty);
    }

    public void RefreshAvailability(IAppAvailabilityService availability) =>
        ApplyAvailabilitySnapshot(availability.Inspect(Entry, includeFileVersion: false));

    public void ApplyAvailabilitySnapshot(AppAvailabilitySnapshot snapshot)
    {
        bool identityChanged = !string.Equals(_snapshot.ResolvedPrimaryExecutable, snapshot.ResolvedPrimaryExecutable, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(_snapshot.InstalledExecutablePath, snapshot.InstalledExecutablePath, StringComparison.OrdinalIgnoreCase)
            || _snapshot.PrimaryFileSizeBytes != snapshot.PrimaryFileSizeBytes
            || !AppIconCandidates.GetPaths(_snapshot).SequenceEqual(AppIconCandidates.GetPaths(snapshot), StringComparer.OrdinalIgnoreCase);
        _snapshot = snapshot;
        _snapshotRevision++;
        _hasLoadedVersions = false;
        if (identityChanged)
        {
            Icon = null;
            VerificationSummary = string.Empty;
        }
        Entry.State = _snapshot.State.ToString();
        SyncPackageExecutables();

        if (!HasIconCandidate)
        {
            Icon = null;
        }

        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StateDisplayName));
        OnPropertyChanged(nameof(DisplayDescription));
        OnPropertyChanged(nameof(StateAccentHex));
        OnPropertyChanged(nameof(StateBgHex));
        OnPropertyChanged(nameof(IsAvailable));
        OnPropertyChanged(nameof(IsMissing));
        OnPropertyChanged(nameof(NeedsFileSelection));
        OnPropertyChanged(nameof(IsPortablePath));
        OnPropertyChanged(nameof(ResolvedPath));
        OnPropertyChanged(nameof(ResolvedProgramFolder));
        OnPropertyChanged(nameof(WorkingDirectory));
        OnPropertyChanged(nameof(FileSizeText));
        OnPropertyChanged(nameof(HasInstaller));
        OnPropertyChanged(nameof(InstallerExecutablePath));
        OnPropertyChanged(nameof(InstallerRelativePath));
        OnPropertyChanged(nameof(HasPortable));
        OnPropertyChanged(nameof(PortableExecutablePath));
        OnPropertyChanged(nameof(HasPackage));
        OnPropertyChanged(nameof(HasMultiplePackageExecutables));
        OnPropertyChanged(nameof(IsInstalledOnWindows));
        OnPropertyChanged(nameof(InstalledExecutablePath));
        OnPropertyChanged(nameof(InstalledVersion));
        OnPropertyChanged(nameof(PrimaryFileVersion));
        OnPropertyChanged(nameof(CanUpdate));
        OnPropertyChanged(nameof(CanQueueForInstall));
        OnPropertyChanged(nameof(VersionInfoText));
        OnPropertyChanged(nameof(HasVersionInfo));
        OnPropertyChanged(nameof(PrimaryActionLabel));
        OnPropertyChanged(nameof(LaunchButtonTooltip));
        OnPropertyChanged(nameof(PathTooltip));
    }

    private void SyncPackageExecutables()
    {
        string? prev = _selectedPackageExecutable;
        PackageExecutables.Clear();
        foreach (string rel in _snapshot.DiscoveredPackageExecutables)
        {
            PackageExecutables.Add(rel);
        }

        if (PackageExecutables.Count > 0)
        {
            if (!string.IsNullOrEmpty(prev) && PackageExecutables.Contains(prev, StringComparer.OrdinalIgnoreCase))
            {
                _selectedPackageExecutable = prev;
            }
            else if (!string.IsNullOrWhiteSpace(Entry.MainExecutable) &&
                     PackageExecutables.Contains(Entry.MainExecutable, StringComparer.OrdinalIgnoreCase))
            {
                _selectedPackageExecutable = Entry.MainExecutable;
            }
            else
            {
                _selectedPackageExecutable = PackageExecutables[0];
            }
        }
        else
        {
            _selectedPackageExecutable = null;
        }

        OnPropertyChanged(nameof(SelectedPackageExecutable));
    }

    // A media change invalidates every cached USB path before commands may use it.
    public void InvalidateStorage()
    {
        if (IsSystemApp) return;
        ApplyAvailabilitySnapshot(_snapshot with
        {
            State = ProgramState.Unknown,
            IsPrimaryAvailable = false,
            IsPortablePath = false,
            ResolvedPrimaryExecutable = null,
            ResolvedProgramFolder = null,
            ResolvedWorkingDirectory = null,
            PrimaryFileSizeBytes = 0,
            PrimaryFileVersion = null,
            HasInstaller = false,
            InstallerExecutablePath = null,
            InstallerRelativePath = null,
            HasPortable = false,
            PortableExecutablePath = null,
            PortableRelativePath = null,
            HasPackage = false,
            PackageFolderPath = null,
            DiscoveredPackageExecutables = [],
            IsInstalledOnWindows = false,
            InstalledExecutablePath = null,
            InstalledVersion = null,
            CanUpdate = false,
        });
        VerificationSummary = string.Empty;
    }

    // Only metadata is published after the initial cheap availability scan. Never let a late
    // FileVersionInfo read restore a previous drive's executable, size or package choices.
    public async Task LoadVersionsAsync(IAppAvailabilityService availability, CancellationToken token)
    {
        if (_hasLoadedVersions || token.IsCancellationRequested) return;
        long revision = _snapshotRevision;
        AppAvailabilitySnapshot snapshot = _snapshot;
        static Version? Read(IAppAvailabilityService service, string? path) =>
            string.IsNullOrEmpty(path) ? null : service.TryReadFileVersion(path);
        static Version Normalize(Version v) =>
            new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

        var result = await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            Version? primary = Read(availability, snapshot.ResolvedPrimaryExecutable);
            token.ThrowIfCancellationRequested();
            Version? installed = string.Equals(snapshot.InstalledExecutablePath,
                snapshot.ResolvedPrimaryExecutable, StringComparison.OrdinalIgnoreCase)
                ? primary : Read(availability, snapshot.InstalledExecutablePath);
            token.ThrowIfCancellationRequested();
            Version? installer = snapshot.IsInstalledOnWindows && snapshot.HasInstaller
                ? (string.Equals(snapshot.InstallerExecutablePath, snapshot.ResolvedPrimaryExecutable, StringComparison.OrdinalIgnoreCase)
                    ? primary : Read(availability, snapshot.InstallerExecutablePath)) : null;
            bool canUpdate = installer is not null && installed is not null &&
                Normalize(installer).CompareTo(Normalize(installed)) > 0;
            return (Primary: primary?.ToString(), Installed: installed?.ToString(), CanUpdate: canUpdate);
        }, token);

        if (token.IsCancellationRequested || revision != _snapshotRevision) return;
        _hasLoadedVersions = true;
        _snapshot = snapshot with
        {
            PrimaryFileVersion = result.Primary,
            InstalledVersion = result.Installed,
            CanUpdate = result.CanUpdate,
            State = result.CanUpdate ? ProgramState.UpdateAvailable : snapshot.State,
        };
        Entry.State = _snapshot.State.ToString();
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StateDisplayName));
        OnPropertyChanged(nameof(DisplayDescription));
        OnPropertyChanged(nameof(StateAccentHex));
        OnPropertyChanged(nameof(StateBgHex));
        OnPropertyChanged(nameof(PrimaryFileVersion));
        OnPropertyChanged(nameof(InstalledVersion));
        OnPropertyChanged(nameof(CanUpdate));
        OnPropertyChanged(nameof(VersionInfoText));
        OnPropertyChanged(nameof(HasVersionInfo));
    }

    public async Task<(long ReadMs, long DispatchMs)> LoadIconAsync(IIconExtractorService iconExtractor, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        long revision = _snapshotRevision;
        var iconSources = AppIconCandidates.GetPaths(_snapshot);
        ImageSource? extracted = null;
        foreach (string iconSource in iconSources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            extracted = await iconExtractor.ExtractIconAsync(iconSource, preferredSize: 48, cancellationToken)
                .ConfigureAwait(false);
            if (extracted is not null) break;
        }

        long readMs = stopwatch.ElapsedMilliseconds;
        if (cancellationToken.IsCancellationRequested) return (readMs, 0);
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return (readMs, 0);
        // This is a tiny binding update, not background I/O. Background-priority
        // publication can starve behind input/render and leave a placeholder visible.
        await dispatcher.InvokeAsync(() =>
        {
            if (!cancellationToken.IsCancellationRequested && revision == _snapshotRevision)
                Icon = extracted;
        }, System.Windows.Threading.DispatcherPriority.DataBind);
        return (readMs, stopwatch.ElapsedMilliseconds - readMs);
    }
}
