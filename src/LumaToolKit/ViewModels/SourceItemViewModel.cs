using LumaToolKit.Services;
using LumaToolKit.Core.Models;

namespace LumaToolKit.ViewModels;

/// <summary>
/// Observable wrapper for a SourceEntry in sources.json linked with optional local USB/drive status
/// and online lookup metadata (GitHub Releases / Microsoft winget-pkgs / Portable availability).
/// </summary>
public sealed class SourceItemViewModel : ObservableObject
{
    private bool _isBusy;
    private double _downloadPercent;
    private string _statusMessage = string.Empty;
    private string _localFileState = "Локальный файл не проверен";
    private string _localStateAccentHex = "#94A3B8";
    private string _targetRelativeFolder = string.Empty;
    private bool _hasLocalFile;
    private bool _allowAlternativeSources;

    public SourceItemViewModel(SourceEntry entry, bool allowAlternativeSources)
    {
        Entry = entry;
        _allowAlternativeSources = allowAlternativeSources;
    }

    public void RefreshLocalizedProperties()
    {
        OnPropertyChanged(nameof(Publisher));
        OnPropertyChanged(nameof(LicenseType));
        OnPropertyChanged(nameof(DistributionNote));
        OnPropertyChanged(nameof(Notes));
        OnPropertyChanged(nameof(DistributionBadgeText));
        OnPropertyChanged(nameof(PriorityLabel));
        OnPropertyChanged(nameof(StatusMessage));
        OnPropertyChanged(nameof(LocalFileState));
    }

    public SourceEntry Entry { get; }
    public string Id => Entry.Id;
    public string Name => Entry.Name;
    public string Publisher => string.IsNullOrWhiteSpace(Entry.Publisher) ? LocalizationService.Translate("Не указан") : Entry.Publisher;
    public string LicenseType => LocalizationService.IsEnglish ? Entry.LicenseType : Entry.LicenseType switch
    {
        "Commercial" => "Коммерческая",
        "Commercial (Demo)" => "Коммерческая (демо)",
        "Commercial (Trial)" => "Коммерческая (пробная)",
        "Freemium" => "Условно-бесплатная",
        "Freeware" => "Бесплатная",
        "Freeware (Basic)" => "Бесплатная (базовая)",
        "Freeware (Legacy)" => "Бесплатная (устаревшая)",
        "Freeware (Personal)" => "Бесплатная (личная)",
        "Freeware (home use)" => "Бесплатная (домашняя)",
        "Freeware (non-commercial)" => "Бесплатная (некоммерческая)",
        "Freeware / MIT Core" => "Бесплатная / ядро MIT",
        "Freeware / Open-source mods" => "Бесплатная / открытые модификации",
        "GPLv3 (Personal Use)" => "GPLv3 (личное использование)",
        "Open Source" => "Открытый код",
        "Shareware" => "Условно-бесплатная",
        "Trial / Commercial" => "Пробная / коммерческая",
        _ => Entry.LicenseType
    };
    public string Architecture => Entry.Architecture;
    public bool RequiresAdmin => Entry.RequiresAdmin;
    public string OfficialWebsite => Entry.OfficialWebsite;
    public bool HasOfficialWebsite => !string.IsNullOrWhiteSpace(Entry.OfficialWebsite);
    public string DirectDownloadUrl => Entry.DirectDownloadUrl;
    public bool HasDirectDownloadUrl => !string.IsNullOrWhiteSpace(Entry.DirectDownloadUrl);
    public bool HasFallbackDownloadUrls => Entry.FallbackDownloadUrls.Count > 0;
    public bool IsUserFile => Entry.IsUserFile;
    public string GitHubRepo => Entry.GitHubRepo;
    public bool HasGitHubRepo => !string.IsNullOrWhiteSpace(Entry.GitHubRepo);
    public string WingetId => Entry.WingetId;
    public bool HasWingetId => !string.IsNullOrWhiteSpace(Entry.WingetId);
    public bool CanResolveOnline => !IsUserFile && (HasDirectDownloadUrl || HasFallbackDownloadUrls || HasGitHubRepo || HasWingetId);
    public bool? HasPortableVersion => Entry.HasPortableVersion;
    public string DistributionNote => LocalizationService.Translate(Entry.DistributionNote);
    public bool HasDistributionNote => !string.IsNullOrWhiteSpace(Entry.DistributionNote);
    public string AlternativeSource => Entry.AlternativeSource;
    public string AlternativeSourceName => Entry.AlternativeSourceName;
    public bool HasAlternativeSource => !string.IsNullOrWhiteSpace(Entry.AlternativeSource);
    public bool CanUseAlternativeSource => HasAlternativeSource && _allowAlternativeSources;
    public string Sha256 => Entry.Sha256;
    public bool HasExpectedSha256 => !string.IsNullOrWhiteSpace(Entry.Sha256);
    public string Notes => LocalizationService.Translate(Entry.Notes);
    public bool HasNotes => !string.IsNullOrWhiteSpace(Entry.Notes);

    public bool HasDistributionBadge => Entry.HasPortableVersion.HasValue;
    public string DistributionBadgeText => LocalizationService.Translate(Entry.HasPortableVersion switch
    {
        true => "Есть портативная версия",
        false => "Только установщик",
        null => string.Empty
    });
    public string DistributionBadgeHex => Entry.HasPortableVersion == true ? "#22D3EE" : "#FBBF24";
    public string DistributionBadgeBgHex => Entry.HasPortableVersion == true ? "#2206B6D4" : "#26F59E0B";

    public string TargetRelativeFolder
    {
        get => _targetRelativeFolder;
        private set
        {
            if (SetProperty(ref _targetRelativeFolder, value))
            {
                OnPropertyChanged(nameof(HasTargetRelativeFolder));
            }
        }
    }

    public bool HasTargetRelativeFolder => !string.IsNullOrWhiteSpace(TargetRelativeFolder);

    public string PriorityLabel
    {
        get
        {
            if (IsUserFile) return "Пользовательский файл (вручную)";
            if (HasDirectDownloadUrl) return LocalizationService.Translate("Официальный (прямой URL)");
            if (HasGitHubRepo && HasWingetId) return "GitHub + winget-pkgs";
            if (HasGitHubRepo) return "GitHub Releases (онлайн)";
            if (HasWingetId) return "Microsoft winget-pkgs";
            if (HasOfficialWebsite) return LocalizationService.Translate("Официальный сайт");
            if (CanUseAlternativeSource) return LocalizationService.Format("Альтернатива ({0})", AlternativeSourceName);
            return LocalizationService.Translate("Локальный файл");
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public double DownloadPercent
    {
        get => _downloadPercent;
        set => SetProperty(ref _downloadPercent, value);
    }

    public string StatusMessage
    {
        get => LocalizationService.Translate(_statusMessage);
        set
        {
            if (SetProperty(ref _statusMessage, value))
            {
                OnPropertyChanged(nameof(HasStatusMessage));
            }
        }
    }

    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);

    public bool HasLocalFile
    {
        get => _hasLocalFile;
        private set => SetProperty(ref _hasLocalFile, value);
    }

    public string LocalFileState
    {
        get => LocalizationService.Translate(_localFileState);
        private set => SetProperty(ref _localFileState, value);
    }

    public string LocalStateAccentHex
    {
        get => _localStateAccentHex;
        private set => SetProperty(ref _localStateAccentHex, value);
    }

    public void UpdateLinkedCard(AppCardViewModel? card, bool allowAlternativeSources)
    {
        _allowAlternativeSources = allowAlternativeSources;
        if (card is not null)
        {
            HasLocalFile = card.IsAvailable || card.HasInstaller || card.HasPortable;
            LocalFileState = ProgramTypeHelper.GetStateDisplayName(card.State);
            LocalStateAccentHex = card.StateAccentHex;
            TargetRelativeFolder = card.RelativePath;
        }
        else
        {
            HasLocalFile = false;
            LocalFileState = "Нет карточки в apps.json";
            LocalStateAccentHex = "#64748B";
            TargetRelativeFolder = string.Empty;
        }

        OnPropertyChanged(nameof(CanUseAlternativeSource));
        OnPropertyChanged(nameof(PriorityLabel));
    }

    public void ApplyUpdatedEntry(SourceEntry updated)
    {
        Entry.Id = updated.Id;
        Entry.Name = updated.Name;
        Entry.OfficialWebsite = updated.OfficialWebsite;
        Entry.DirectDownloadUrl = updated.DirectDownloadUrl;
        Entry.FallbackDownloadUrls = [.. updated.FallbackDownloadUrls];
        Entry.IsUserFile = updated.IsUserFile;
        Entry.AlternativeSource = updated.AlternativeSource;
        Entry.AlternativeSourceName = updated.AlternativeSourceName;
        Entry.Publisher = updated.Publisher;
        Entry.LicenseType = updated.LicenseType;
        Entry.Architecture = updated.Architecture;
        Entry.Sha256 = updated.Sha256;
        Entry.RequiresAdmin = updated.RequiresAdmin;
        Entry.GitHubRepo = updated.GitHubRepo;
        Entry.WingetId = updated.WingetId;
        Entry.HasPortableVersion = updated.HasPortableVersion;
        Entry.DistributionNote = updated.DistributionNote;
        Entry.Notes = updated.Notes;
        OnPropertyChanged(string.Empty);
    }
}
