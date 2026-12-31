using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;

namespace LumaToolKit.ViewModels;

public partial class MainViewModel
{
    internal Task<List<LibraryDrive>> FindLibrariesAsync()
    {
        var home = _paths.UsbContainerDirectory;
        var programs = _settings.FolderPaths.Programs;
        return Task.Run(() => LibraryDrive.Find(home, programs));
    }

    internal bool IsCurrentLibrary(LibraryDrive drive) => string.Equals(
        System.IO.Path.TrimEndingDirectorySeparator(_paths.ActiveStorageRoot),
        System.IO.Path.TrimEndingDirectorySeparator(drive.Volume.Root), StringComparison.OrdinalIgnoreCase);

    internal async Task<bool> SelectLibraryAsync(LibraryDrive drive)
    {
        if (!CanReloadOrSwitchStorage() || QueueItems.Count > 0 ||
            !drive.CanSelect(_settings.FolderPaths.Programs)) return false;

        SaveCurrentProfileStateToSettings();
        var previous = _paths.ActiveStorageRoot;
        var saved = _settings.SelectedStorageRoot;
        _paths.SetExternalStorageRoot(drive.Home ? null : drive.Volume.Root);
        _settings.SelectedStorageRoot = _paths.ActiveStorageRoot;
        if (!IsCurrentLibrary(drive) || !PersistSettingsSafely())
        {
            _paths.SetExternalStorageRoot(previous);
            _settings.SelectedStorageRoot = saved;
            return false;
        }

        OnPropertyChanged(nameof(CurrentSettings));
        OnPropertyChanged(nameof(ProgramsDirectory));
        OnPropertyChanged(nameof(ScriptsDirectory));
        UpdateActiveStorageIndicators();
        await RefreshStorageContextAsync(reloadIcons: true);
        return true;
    }

    internal void RecoverQueue(bool discard)
    {
        if (!CanStartStorageOperation() || !MediaStillMatches() || QueueItems.Count > 0) return;
        try
        {
            var journal = new QueueCheckpoint(_paths);
            var prior = journal.Load();
            if (prior == null) return;
            if (discard) { journal.Save([]); return; }
            int review = prior.Steps.Count(s=>s.Review);
            foreach (var step in prior.Steps.Where(s=>s.CanRestore))
            {
                var card = _allCards.FirstOrDefault(c=>c.Id == step.Id);
                if (card == null || step.Profile != ActiveProfileKey || card.Entry.ProgramType != step.Variant ||
                    card.NeedsFileSelection || card.State == ProgramState.UpdateOnly || !journal.StillMatches(step,card.ResolvedPath))
                { review++; continue; }
                EnqueueCardIfNotQueued(card);
            }
            NotifyQueueChanged();
            QueueCurrentOperation = (Services.LocalizationService.IsEnglish ? "Restored / review separately: " :
                "Возвращено / проверьте отдельно: ") + $"{QueueItems.Count} / {review}";
        }
        catch { QueueCurrentOperation = Services.LocalizationService.IsEnglish ? "Drive or journal mismatch" : "Носитель или журнал не совпадает"; }
    }

    internal Services.Tweaker.TweakerService ProfileService => _tweakerService;
    internal void RecordGoal(string id,TweakerApplyResultStatus status) => _logger.Info("TweakProfile", $"{id} • {status}");
    internal void SetProfileBusy(bool value) => IsTweakerBusy = value;
    internal IPathService WorkspacePaths => _paths;
    internal AppCardViewModel[] WorkspaceCards => _allCards.ToArray();
    internal InstallerInfo[] Installers => _allCards.Where(c => !c.IsSystemApp && c.ProgramType == ProgramType.Installer)
        .Select(c=>new InstallerInfo(c.Id,c.Name,_sourcesService.FindById(_sourcesConfig,c.Entry.EffectiveSourceId)?.Publisher ?? "",
            c.PrimaryFileVersion,c.IsAvailable && !c.NeedsFileSelection && c.State != ProgramState.UpdateOnly,
            c.Entry.InstalledDetectPaths?.ToArray() ?? [])).ToArray();
    internal void UseInstaller(string id, bool enqueue)
    {
        var card = _allCards.FirstOrDefault(c=>c.Id == id);
        if (card == null || !CanStartStorageOperation()) return;
        if (enqueue) AddSingleCardToQueue(card);
        else OpenUsbDiagnostics(card);
    }
}
