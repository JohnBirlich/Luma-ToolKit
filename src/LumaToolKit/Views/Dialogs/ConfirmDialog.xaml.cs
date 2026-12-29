using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using LumaToolKit.Native;
using LumaToolKit.Services;

namespace LumaToolKit.Views.Dialogs;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(
        string title,
        string message,
        string? detail,
        string confirmText,
        string cancelText,
        bool isDanger)
    {
        InitializeComponent();
        MaxHeight = Math.Max(300, SystemParameters.WorkArea.Height - 32);
        BodyScroll.MaxHeight = Math.Max(120, Math.Min(420, MaxHeight - 170));

        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmText;
        CancelButton.Content = cancelText;

        if (!string.IsNullOrWhiteSpace(detail))
        {
            DetailText.Text = detail;
            DetailBox.Visibility = Visibility.Visible;
        }

        if (isDanger)
        {
            TopAccentBar.Fill = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
            IconBadge.Background = new SolidColorBrush(Color.FromArgb(0x28, 0xEF, 0x44, 0x44));
            BadgeIconPath.Fill = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
            ConfirmButton.Style = (Style)FindResource("DangerButtonStyle");
            PreferCancel();
        }
    }

    public PortableLaunchChoice PortableChoice { get; private set; } = PortableLaunchChoice.Cancel;

    public void ConfigurePortableLaunchChoice(bool hasPreviousCopy)
    {
        Width = hasPreviousCopy ? 620 : 500;
        AlternateButton.Visibility = Visibility.Visible;
        ReuseButton.Visibility = hasPreviousCopy ? Visibility.Visible : Visibility.Collapsed;
        PreferCancel();
    }

    private void PreferCancel()
    {
        ConfirmButton.IsDefault = false;
        CancelButton.IsDefault = true;
        Loaded += (_, _) => CancelButton.Focus();
    }

    private void OnAlternateClick(object sender, RoutedEventArgs e)
    {
        PortableChoice = PortableLaunchChoice.Usb;
        DialogResult = true;
    }

    private void OnReuseClick(object sender, RoutedEventArgs e)
    {
        PortableChoice = PortableLaunchChoice.PreviousDesktopCopy;
        DialogResult = true;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowDwmHelper.ApplyModernDarkFrame(this);
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        PortableChoice = PortableLaunchChoice.NewDesktopCopy;
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            DialogResult = false;
        }
    }
}
