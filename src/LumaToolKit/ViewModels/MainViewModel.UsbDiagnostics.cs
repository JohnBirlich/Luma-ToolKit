using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Services;

namespace LumaToolKit.ViewModels;

public sealed partial class MainViewModel
{
    private bool ChooseInstallerVersionForCard(AppCardViewModel card, bool queue, out AppEntry entry, out UsbFileCandidate? selected)
    {
        entry = card.Entry;
        selected = null;
        if (card.Entry.ParsedProgramType != ProgramType.Installer) return true;
        long generation = _catalogGeneration;
        var frozenPaths = new PortablePathService(_paths.BaseDirectory, _paths.CurrentFolderOverrides);
        frozenPaths.SetExternalStorageRoot(_paths.ActiveStorageRoot);
        var diagnostics = new UsbCatalogDiagnostics(frozenPaths);
        var choices = diagnostics.GetInstallerVersionChoices(card.Entry);
        if (choices.Count < 2) return true;
        var choice = _dialogs.ChooseInstallerVersion(card.Name, choices, queue);
        if (choice is null || generation != _catalogGeneration || !CanUseCard(card) || !MediaStillMatches()) return false;
        if (!diagnostics.TryPrepareVersionInstall(card.Entry, choice, out AppEntry? prepared) || prepared is null)
        {
            ShowToast(LocalizationService.IsEnglish ? "The selected installer changed. Choose it again." : "Выбранный установщик изменился. Выберите его заново.", "#F59E0B");
            return false;
        }
        entry = prepared;
        selected = choice;
        return true;
    }

    private void OpenUsbDiagnostics() => OpenUsbDiagnostics(null);

    private void OpenUsbDiagnostics(AppCardViewModel? requestedCard)
    {
        if (!CanStartStorageOperation() || !MediaStillMatches()) return;
        long generation = _catalogGeneration;
        var frozenPaths = new PortablePathService(_paths.BaseDirectory, _paths.CurrentFolderOverrides);
        frozenPaths.SetExternalStorageRoot(_paths.ActiveStorageRoot);
        var diagnostics = new UsbCatalogDiagnostics(frozenPaths);
        var entries = _allCards.Where(c => requestedCard is null || c == requestedCard).Select(c => c.Entry.Clone()).ToArray();
        var selected = _dialogs.ShowUsbDiagnostics(diagnostics, entries);
        if (selected is not { } choice || generation != _catalogGeneration || !CanStartStorageOperation() || !MediaStillMatches()) return;
        var card = _allCards.FirstOrDefault(c => c.Id == choice.Id);
        if (card is null) return;
        string? recordedPath = entries.FirstOrDefault(e => e.Id == choice.Id)?.EffectiveExecutablePath;
        if (recordedPath != card.Entry.EffectiveExecutablePath) return;
        bool promoteDiscovered = card.IsFolderDerived;
        if (!_dialogs.ShowConfirm("Изменить привязку файла?", promoteDiscovered
            ? $"Для «{card.Name}» будет создана постоянная карточка в apps.json."
            : $"Для «{card.Name}» будет записан новый путь в apps.json.",
            $"Было: {card.Entry.EffectiveExecutablePath}\nСтанет: {choice.File.FullPath}\n\nУбедитесь, что это правильный файл и версия. BAT/CMD могут выполнять команды Windows: выбирайте только доверенные скрипты. Аргументы запуска, рабочая папка и тихая установка будут сброшены. Файл не будет запущен или переименован.",
            "Сохранить привязку", "Отмена", isDanger: true)) return;
        if (generation != _catalogGeneration || !CanStartStorageOperation() || !MediaStillMatches()) return;
        AppEntry? updated;
        bool success = choice.CurrentVersionPath is not null
            ? diagnostics.TryCreateVersionBinding(card.Entry, choice.File, choice.CurrentVersionPath, out updated)
            : diagnostics.TryCreateBinding(card.Entry, choice.File, out updated);
        if (!success || updated is null)
        {
            _dialogs.ShowMessage("Привязка не сохранена", "Файл, путь или доступность программы изменились. Повторите диагностику.", null, DialogTone.Warning);
            return;
        }
        if (generation != _catalogGeneration || !CanStartStorageOperation() || !MediaStillMatches()) return;
        if (promoteDiscovered)
        {
            var usedIds = _allCards.Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            updated.Id = LumaToolKit.Core.Utilities.IdGenerator.EnsureUnique("custom-" + LumaToolKit.Core.Utilities.IdGenerator.Slugify(updated.Name), updated.Name, usedIds);
            updated.SourceId = updated.Id;
        }
        AppEntry snapshot = card.Entry.Clone();
        card.ApplyUpdatedEntry(updated, _paths, _availability);
        if (!SaveAppsConfig(out string? error))
        {
            card.ApplyUpdatedEntry(snapshot, _paths, _availability);
            _dialogs.ShowMessage("Ошибка сохранения", "Прежняя привязка сохранена.", error, DialogTone.Error);
            return;
        }
        _logger.Info("Catalog", $"Ручное сопоставление USB: {card.Id} → {updated.MainExecutable}");
        RebuildProfileViews();
        ApplyManageFilter();
        SyncSourcesLinkedCards();
        StartAsyncIconLoading();
        ShowToast($"Привязка сохранена: {card.Name}", "#10B981");
    }
}
