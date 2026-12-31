using LumaToolKit.Services;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.ViewModels;

/// <summary>
/// ViewModel displaying detailed USB / Ventoy storage status, detected ISO images,
/// and the expected directory structure status.
/// </summary>
public sealed class UsbInfoViewModel : ObservableObject
{
    private readonly IDriveMonitorService _driveMonitor;
    private readonly IPathService _paths;
    private readonly IProgramLauncherService _launcher;
    private readonly Action? _onFoldersCreated;

    private bool _isAvailable;
    private string _driveRoot = string.Empty;
    private string _volumeLabel = string.Empty;
    private string _fileSystem = string.Empty;
    private string _driveTypeLabel = string.Empty;
    private string _totalSpaceText = "—";
    private string _usedSpaceText = "—";
    private string _freeSpaceText = "—";
    private double _usedPercent;
    private string _percentSummary = string.Empty;
    private bool _isLowSpace;
    private bool _isCriticalSpace;
    private string _errorMessage = string.Empty;
    private string _feedbackText = string.Empty;
    private int _missingFoldersCount;
    private string? _mediaStamp;
    private bool _isLoading;

    public UsbInfoViewModel(
        IDriveMonitorService driveMonitor,
        IPathService paths,
        IProgramLauncherService launcher,
        Action? onFoldersCreated = null)
    {
        _driveMonitor = driveMonitor;
        _paths = paths;
        _launcher = launcher;
        _onFoldersCreated = onFoldersCreated;

        RefreshCommand = new AsyncRelayCommand(LoadStatusAsync, () => !_isLoading);
        CreateMissingFoldersCommand = new AsyncRelayCommand(CreateMissingFoldersAsync, () => HasMissingFolders && IsAvailable && !_isLoading);
        OpenUsbRootCommand = new RelayCommand(() => OpenFolder(_paths.ActiveStorageRoot));
        OpenProgramsCommand = new RelayCommand(() => OpenFolder(_paths.ProgramsDirectory));
        OpenRufusCommand = new RelayCommand(() => { if (_rufusPath != null) _launcher.OpenFolderInExplorer(Path.GetDirectoryName(_rufusPath) ?? _paths.UsbContainerDirectory, _rufusPath, out _); }, () => HasRufus);
        OpenVentoyCommand = new RelayCommand(() => { if (_ventoyPath != null) _launcher.OpenFolderInExplorer(Path.GetDirectoryName(_ventoyPath) ?? _paths.UsbContainerDirectory, _ventoyPath, out _); }, () => HasVentoy);
        LaunchRufusCommand = new RelayCommand(() => LaunchTool(_rufusPath, "Rufus"), () => HasRufus);
        LaunchVentoyCommand = new RelayCommand(() => LaunchTool(_ventoyPath, "Ventoy"), () => HasVentoy);
        CloseCommand = new RelayCommand(() => CloseRequested?.Invoke());

        _ = LoadStatusAsync();
    }

    public event Action? CloseRequested;

    public ObservableCollection<IsoImageInfo> IsoImages { get; } = [];
    public ObservableCollection<UsbFolderStatus> ExpectedFolders { get; } = [];

    private string _rufusStatus = "Не найден";
    private string _ventoyStatus = "Не найден";
    private string? _rufusPath;
    private string? _ventoyPath;

    public string RufusStatus { get => _rufusStatus; private set => SetProperty(ref _rufusStatus, value); }
    public string VentoyStatus { get => _ventoyStatus; private set => SetProperty(ref _ventoyStatus, value); }
    public bool HasRufus => !string.IsNullOrWhiteSpace(_rufusPath);
    public bool HasVentoy => !string.IsNullOrWhiteSpace(_ventoyPath);

    public ICommand OpenRufusCommand { get; private set; } = null!;
    public ICommand OpenVentoyCommand { get; private set; } = null!;
    public ICommand LaunchRufusCommand { get; private set; } = null!;
    public ICommand LaunchVentoyCommand { get; private set; } = null!;

    public string LauncherPath => _paths.BaseDirectory;
    public string ProgramsPath => _paths.ProgramsDirectory;

    public bool IsAvailable
    {
        get => _isAvailable;
        private set => SetProperty(ref _isAvailable, value);
    }

    public string DriveRoot
    {
        get => _driveRoot;
        private set => SetProperty(ref _driveRoot, value);
    }

    public string VolumeLabel
    {
        get => _volumeLabel;
        private set => SetProperty(ref _volumeLabel, value);
    }

    public string FileSystem
    {
        get => _fileSystem;
        private set => SetProperty(ref _fileSystem, value);
    }

    public string DriveTypeLabel
    {
        get => _driveTypeLabel;
        private set => SetProperty(ref _driveTypeLabel, value);
    }

    public string TotalSpaceText
    {
        get => _totalSpaceText;
        private set => SetProperty(ref _totalSpaceText, value);
    }

    public string UsedSpaceText
    {
        get => _usedSpaceText;
        private set => SetProperty(ref _usedSpaceText, value);
    }

    public string FreeSpaceText
    {
        get => _freeSpaceText;
        private set => SetProperty(ref _freeSpaceText, value);
    }

    public double UsedPercent
    {
        get => _usedPercent;
        private set => SetProperty(ref _usedPercent, value);
    }

    public string PercentSummary
    {
        get => _percentSummary;
        private set => SetProperty(ref _percentSummary, value);
    }

    public bool IsLowSpace
    {
        get => _isLowSpace;
        private set => SetProperty(ref _isLowSpace, value);
    }

    public bool IsCriticalSpace
    {
        get => _isCriticalSpace;
        private set => SetProperty(ref _isCriticalSpace, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool HasIsoImages => IsoImages.Count > 0;
    public string IsoSummary => HasIsoImages
        ? $"Обнаружено ISO-образов: {IsoImages.Count}"
        : "ISO-образы в корне накопителя не обнаружены (Windows10.iso, Windows11.iso)";

    public int MissingFoldersCount
    {
        get => _missingFoldersCount;
        private set
        {
            if (SetProperty(ref _missingFoldersCount, value))
            {
                OnPropertyChanged(nameof(HasMissingFolders));
                OnPropertyChanged(nameof(FoldersSummary));
            }
        }
    }

    public bool HasMissingFolders => MissingFoldersCount > 0;
    public string FoldersSummary => HasMissingFolders
        ? $"Отсутствует папок: {MissingFoldersCount}"
        : "Структура каталогов Programs/, Runtimes/ и Scripts/ полностью готова";

    public string FeedbackText
    {
        get => _feedbackText;
        private set
        {
            if (SetProperty(ref _feedbackText, value))
            {
                OnPropertyChanged(nameof(HasFeedback));
            }
        }
    }

    public bool HasFeedback => !string.IsNullOrWhiteSpace(FeedbackText);

    public ICommand RefreshCommand { get; }
    public ICommand CreateMissingFoldersCommand { get; }
    public ICommand OpenUsbRootCommand { get; }
    public ICommand OpenProgramsCommand { get; }
    public ICommand CloseCommand { get; }

    private bool _creating;
    internal bool Busy => _isLoading || _creating;
    internal Task LibraryChangedAsync()
    {
        FeedbackText = "";
        OnPropertyChanged(nameof(ProgramsPath));
        return LoadStatusAsync();
    }

    private async Task LoadStatusAsync()
    {
        if (_isLoading) return;
        _isLoading = true;
        RelayCommand.RaiseCanExecuteChanged();
        try
        {
            IsAvailable = false;
            _rufusPath = null;
            _ventoyPath = null;
            OnPropertyChanged(nameof(HasRufus));
            OnPropertyChanged(nameof(HasVentoy));
            var result = await Task.Run(() =>
            {
                DriveStatusInfo status = _driveMonitor.GetStatus(includeDetails: true);
                var tools = status.IsAvailable
                    ? UsbToolPathResolver.Find([_paths.ProgramsDirectory], _paths.ActiveStorageRoot)
                    : (RufusPath: (string?)null, VentoyPath: (string?)null);
                return (Status: status, Tools: tools);
            });
            ApplyStatus(result.Status);
            DetectUsbTools(result.Tools.RufusPath, result.Tools.VentoyPath);
        }
        catch (Exception ex)
        {
            FeedbackText = $"Не удалось проверить накопитель: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
            RelayCommand.RaiseCanExecuteChanged();
        }
    }

    private static string MediaStamp(DriveStatusInfo info) =>
        $"{info.IsAvailable}|{info.DriveRoot}|{info.VolumeLabel}|{info.FileSystem}|{info.TotalBytes}|{info.MediaIdentity}";

    private void ApplyStatus(DriveStatusInfo info)
    {
        _mediaStamp = MediaStamp(info);
        IsAvailable = info.IsAvailable;
        DriveRoot = info.DriveRoot;
        VolumeLabel = info.VolumeLabel;
        FileSystem = info.FileSystem;
        DriveTypeLabel = info.DriveTypeLabel;
        IsLowSpace = info.IsLowSpace;
        IsCriticalSpace = info.IsCriticalSpace;
        ErrorMessage = info.ErrorMessage ?? string.Empty;

        if (info.IsAvailable)
        {
            TotalSpaceText = LocalizationService.FormatBytes(info.TotalBytes);
            UsedSpaceText = LocalizationService.FormatBytes(info.UsedBytes);
            FreeSpaceText = LocalizationService.FormatBytes(info.FreeBytes);
            UsedPercent = info.UsedPercent;
            PercentSummary = string.Format(
                CultureInfo.GetCultureInfo("ru-RU"),
                "Занято {0:0.#}% • Свободно {1:0.#}%",
                info.UsedPercent,
                info.FreePercent);
        }
        else
        {
            TotalSpaceText = "—";
            UsedSpaceText = "—";
            FreeSpaceText = "—";
            UsedPercent = 0;
            PercentSummary = "Нет данных";
        }

        IsoImages.Clear();
        foreach (var iso in info.IsoImages)
        {
            IsoImages.Add(iso);
        }
        OnPropertyChanged(nameof(HasIsoImages));
        OnPropertyChanged(nameof(IsoSummary));

        ExpectedFolders.Clear();
        int missing = 0;
        foreach (var folder in info.ExpectedFolders)
        {
            ExpectedFolders.Add(folder);
            if (!folder.Exists)
            {
                missing++;
            }
        }
        MissingFoldersCount = missing;

    }

    private void DetectUsbTools(string? rufusPath, string? ventoyPath)
    {
        _rufusPath = rufusPath;
        _ventoyPath = ventoyPath;
        RufusStatus = _rufusPath is not null ? $"Найден: {Path.GetFileName(_rufusPath)}" : "Не найден на USB";
        VentoyStatus = _ventoyPath is not null ? $"Найден: {Path.GetFileName(_ventoyPath)}" : "Не найден на USB";
        OnPropertyChanged(nameof(HasRufus));
        OnPropertyChanged(nameof(HasVentoy));
        RelayCommand.RaiseCanExecuteChanged();
    }


    private void LaunchTool(string? path, string name)
    {
        if (!RevalidateMedium()) return;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            FeedbackText = $"{name} не найден.";
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(path) ?? string.Empty
            });
            FeedbackText = $"{name} запущен.";
        }
        catch (Exception ex)
        {
            FeedbackText = $"Не удалось запустить {name}: {ex.Message}";
        }
    }

    private bool RevalidateMedium()
    {
        DriveStatusInfo current = _driveMonitor.GetStatus(includeDetails: false);
        if (!_isLoading && current.IsAvailable && _mediaStamp == MediaStamp(current)) return true;
        FeedbackText = "Накопитель изменился или недоступен. Обновите сведения.";
        _ = LoadStatusAsync();
        return false;
    }

    private async Task CreateMissingFoldersAsync()
    {
        _creating = true;
        try { await CreateFoldersCoreAsync(); }
        finally { _creating = false; }
    }

    private async Task CreateFoldersCoreAsync()
    {
        if (!RevalidateMedium()) return;
        var result = await Task.Run(() =>
        {
            int createdCount = _driveMonitor.EnsureUsbFolderStructure(out string? createError);
            return (Created: createdCount, Error: createError);
        });
        int created = result.Created;
        string? error = result.Error;
        if (error is not null)
        {
            FeedbackText = $"Ошибка создания папок: {error}";
            return;
        }

        _ = LoadStatusAsync();
        FeedbackText = created > 0
            ? $"Создано недостающих папок: {created}."
            : "Все папки уже присутствуют.";

        if (created > 0)
        {
            _onFoldersCreated?.Invoke();
        }
    }

    private void OpenFolder(string path)
    {
        if (!_launcher.OpenFolderInExplorer(path, null, out string? error))
        {
            FeedbackText = error ?? "Не удалось открыть папку.";
        }
    }
}
