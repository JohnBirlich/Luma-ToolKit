using System.Windows;
using System.Windows.Controls;
using LumaToolKit.Core.Services;
using LumaToolKit.Services;
using System.Windows.Input;
using LumaToolKit.Native;
using LumaToolKit.ViewModels;

namespace LumaToolKit.Views.Dialogs;

public partial class UsbInfoDialog : Window
{
    private readonly UsbInfoViewModel _viewModel;

    public UsbInfoDialog(UsbInfoViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        _viewModel.CloseRequested += Close;
    }

    private static string Local(string ru, string en) => LocalizationService.IsEnglish ? en : ru;

    private async void ChooseLibraryClick(object sender, RoutedEventArgs e)
    {
        if (LibraryOptions.IsVisible) { LibraryOptions.Visibility = Visibility.Collapsed; return; }
        if (Owner?.DataContext is not MainViewModel main) return;
        ChooseLibrary.IsEnabled = false;
        LibraryOptions.Children.Clear();
        LibraryOptions.Visibility = Visibility.Visible;
        ShowHint(Local("Поиск дисков…", "Finding drives…"));
        try
        {
            var drives = await main.FindLibrariesAsync();
            LibraryOptions.Children.Clear();
            foreach (var drive in drives)
            {
                var current = main.IsCurrentLibrary(drive);
                var title = drive.Home ? Local("Папка лаунчера", "Launcher folder") : drive.Label;
                var status = current ? Local("Выбран", "Selected") :
                    drive.Available ? "" : Local("Programs недоступна", "Programs unavailable");
                var button = new Button
                {
                    Content = string.Join("   ·   ", new[] { drive.Home ? System.IO.Path.GetPathRoot(drive.Volume.Root)
                        : drive.Volume.Root, title, status }.Where(s => !string.IsNullOrWhiteSpace(s))),
                    ToolTip = drive.Volume.Root, Tag = drive, IsEnabled = !current && drive.Available,
                    Style = (Style)FindResource("SecondaryButtonStyle"),
                    HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 0)
                };
                button.Click += SelectDriveClick;
                LibraryOptions.Children.Add(button);
            }
            if (drives.Count == 0) ShowHint(Local("Нет доступных дисков", "No drives available"));
        }
        catch (Exception ex) { ShowHint(ex.Message); }
        finally { ChooseLibrary.IsEnabled = true; }
    }

    private void ShowHint(string text)
    {
        LibraryOptions.Children.Clear();
        LibraryOptions.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap,
            Foreground = ChooseLibrary.Foreground });
    }

    private async void SelectDriveClick(object sender, RoutedEventArgs e)
    {
        if (Owner?.DataContext is not MainViewModel main || sender is not Button { Tag: LibraryDrive drive }) return;
        IsEnabled = false;
        try
        {
            if (_viewModel.Busy || !await main.SelectLibraryAsync(drive))
            {
                ShowHint(Local("Проверьте диск, доступ к настройкам и дождитесь завершения операций. Очередь должна быть пустой.",
                    "Check the drive and settings access. Finish active operations and clear the queue."));
                return;
            }
            LibraryOptions.Visibility = Visibility.Collapsed;
            await _viewModel.LibraryChangedAsync();
        }
        catch (Exception ex) { ShowHint(ex.Message); await _viewModel.LibraryChangedAsync(); }
        finally { IsEnabled = true; }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowDwmHelper.ApplyModernDarkFrame(this);
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.CloseRequested -= Close;
        base.OnClosed(e);
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
