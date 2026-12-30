using System.IO;
using System.Windows;
using LumaToolKit.Core.Utilities;
using System.Windows.Controls;
using LumaToolKit.Core.Services;
using LumaToolKit.Native;
using LumaToolKit.Services;

namespace LumaToolKit.Views.Dialogs;

public partial class InstallerVersionDialog : Window
{
    public InstallerVersionDialog(string appName, IReadOnlyList<UsbFileCandidate> candidates, bool queue)
    {
        InitializeComponent();
        AppTitle.Text = appName;
        InstallButton.Content = queue
            ? (LocalizationService.IsEnglish ? "Add to queue" : "В очередь")
            : (LocalizationService.IsEnglish ? "Install" : "Установить");
        Title = LocalizationService.IsEnglish ? "Choose version" : "Выбор версии";
        var parsed = candidates.Select(file => (File: file, Version: InstallerVersionLabels.FromFileName(file.FullPath))).ToArray();
        Versions.ItemsSource = parsed
            .OrderBy(item => InstallerVersionLabels.SortKey(item.Version) is null)
            .ThenBy(item => InstallerVersionLabels.SortKey(item.Version))
            .ThenBy(item => item.File.RelativePath, StringComparer.CurrentCultureIgnoreCase)
            .Select(item =>
            {
                string name = Path.GetFileName(item.File.FullPath);
                string label = item.Version is null ? name :
                    (LocalizationService.IsEnglish ? "Version " : "Версия ") + item.Version;
                // Two files with the same version hint must remain distinguishable.
                if (item.Version is not null && parsed.Count(other => other.Version == item.Version) > 1)
                    label += " · " + name;
                return new VersionOption(item.File, label);
            }).ToArray();
    }

    private sealed record VersionOption(UsbFileCandidate File, string Label);

    public UsbFileCandidate? Selection { get; private set; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowDwmHelper.ApplyModernDarkFrame(this);
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (InstallButton is not null) InstallButton.IsEnabled = Versions.SelectedItem is VersionOption;
    }

    private void ConfirmClick(object sender, RoutedEventArgs e)
    {
        if (Versions.SelectedItem is not VersionOption option) return;
        Selection = option.File;
        DialogResult = true;
    }
}
