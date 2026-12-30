using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;

namespace LumaToolKit.Services;

/// <summary>
/// Severity icon style for custom dark message dialogs.
/// </summary>
public enum PortableLaunchChoice { Cancel, Usb, NewDesktopCopy, PreviousDesktopCopy }

public enum DialogTone
{
    Info,
    Warning,
    Error,
    Success
}

/// <summary>
/// Abstraction for displaying custom dark-themed modal dialogs and the Windows file picker.
/// </summary>
public interface IDialogService
{
    string? BrowseExecutableFile(string? initialDirectory);
    AppEntry? ShowAppEditor(AppEntry? existingEntry, string? defaultCategoryKey = null, string? defaultProfileKey = null);
    SourceEntry? ShowSourceEditor(SourceEntry? existingEntry = null);
    bool ShowConfirm(string title, string message, string? detail = null, string confirmText = "Подтвердить", string cancelText = "Отмена", bool isDanger = false);
    PortableLaunchChoice ChoosePortableLaunch(string appName, string sourcePath, string? previousCopy);
    void ShowMessage(string title, string message, string? detail = null, DialogTone tone = DialogTone.Info);
    LauncherSettings? ShowSettings(LauncherSettings currentSettings);
    void ShowLogs();
    void ShowUsbInfo(Action? onFoldersCreated = null);
    (string Id, UsbFileCandidate File, string? CurrentVersionPath)? ShowUsbDiagnostics(UsbCatalogDiagnostics diagnostics, IReadOnlyList<AppEntry> entries);
    UsbFileCandidate? ChooseInstallerVersion(string appName, IReadOnlyList<UsbFileCandidate> candidates, bool queue);
    void ShowAddAppsGuide();
    IReadOnlyList<AppEntry>? ShowScanPrograms(IReadOnlyList<AppEntry> existingEntries);
    ProfilesConfig? ShowProfileManager(ProfilesConfig currentConfig);
}
