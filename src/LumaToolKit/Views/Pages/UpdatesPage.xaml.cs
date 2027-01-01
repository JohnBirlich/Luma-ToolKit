using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;
using LumaToolKit.ViewModels;

namespace LumaToolKit.Views.Pages;

public partial class UpdatesPage : UserControl
{
    private readonly LauncherUpdates _service = new();
    private LauncherRelease? _release;
    private CancellationTokenSource? _work;
    private VolumeGuard? _volume;
    private string? _sha;
    private bool _initialized;
    private static string T(string ru,string en) => LocalizationService.IsEnglish ? en : ru;
    private string Preference => _volume!.Child("Data/check-updates.flag");

    public UpdatesPage()
    {
        InitializeComponent();
        Loaded += async (_,_) =>
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                _volume = new VolumeGuard(AppContext.BaseDirectory);
                Auto.IsChecked = File.Exists(Preference);
                ShowInfo();
                if (Auto.IsChecked == true) await CheckNow(true);
            }
            catch { Status.Text = T("Нет доступа к папке LTK","LTK folder unavailable"); }
        };
        IsVisibleChanged += (_,_) => { if (IsVisible && _volume != null) ShowInfo(); };
    }

    private void ShowInfo()
    {
        Current.Text = T("Установлено • ","Installed • ") + AppVersionInfo.DisplayVersion;
        Info.Text = T("SHA-256 проверяет целостность файла, но не подтверждает издателя. Приложение не перезапускается автоматически.",
            "SHA-256 checks file integrity only. It does not authenticate the publisher. There is no automatic restart.");
        Restore.IsEnabled = false;
        try
        {
            var state = new UpdateSwap(_volume!).Read();
            if (state == null) return;
            Restore.IsEnabled = state.Stage == "complete" && !state.Rollback && File.Exists(_volume!.Child(UpdateSwap.Backup));
            if (Restore.IsEnabled)
                Info.Text += T("\nSHA-256 прежней версии по журналу • ","\nPrevious SHA-256 from journal • ")+state.Old;
            if (state.Stage == "restored") Info.Text += T(" Сохранена прежняя версия."," Previous version retained.");
            else if (state.Stage != "complete") Info.Text += T(" Незавершённая замена. Проверьте версию и резервную копию."," Interrupted swap. Check version and backup.");
        }
        catch { Status.Text = T("Проверьте журнал обновления","Check the update journal"); }
    }

    private void Remember(object sender,RoutedEventArgs e)
    {
        try
        {
            if (Auto.IsChecked == true) AtomicFileWriter.WriteAllText(Preference,"1");
            else File.Delete(Preference);
        }
        catch { Auto.IsChecked = Auto.IsChecked != true; Status.Text = T("Запись недоступна","Cannot write preference"); }
    }

    private async Task Run(Func<CancellationToken,Task> work)
    {
        if (_work != null || _volume == null) return;
        using var cts = new CancellationTokenSource();
        _work = cts;
        Status.Text = T("Выполняется…","Working…");
        try { await work(cts.Token); }
        catch (OperationCanceledException) { Status.Text = T("Отменено или истекло время ожидания","Cancelled or timed out"); }
        catch (HttpRequestException ex) { Status.Text = (int?)ex.StatusCode is 403 or 429
            ? T("GitHub ограничил запросы. Повторите позже.","GitHub rate limit. Retry later.")
            : T("Нет соединения с GitHub","GitHub unavailable"); }
        catch (IOException) { Status.Text = T("Проверьте носитель, место и доступ к файлам","Check drive, space and file access"); }
        catch { Status.Text = T("Проверка не пройдена. Замена отменена.","Verification failed. Swap cancelled."); }
        finally { _work = null; }
    }

    private void Cancel(object sender,RoutedEventArgs e) => _work?.Cancel();
    private async void Check(object sender,RoutedEventArgs e) => await CheckNow(false);
    private Task CheckNow(bool notify) => Run(async token =>
    {
        _sha = null;
        DownloadButton.IsEnabled = ApplyButton.IsEnabled = false;
        Latest.Text = Notes.Text = "";
        _release = await _service.CheckAsync(token);
        bool newer = _release.Version > Version.Parse(AppVersionInfo.Version);
        Latest.Text = $"GitHub • v{_release.Version}   /   {_release.Published:d}   /   {_release.Bytes / 1048576d:0.0} MiB";
        Notes.Text = _release.Notes[..Math.Min(800,_release.Notes.Length)];
        Status.Text = newer ? T("Доступна новая версия","New version available") : T("Новых версий нет","No newer version");
        DownloadButton.IsEnabled = newer;
        if (notify && newer && DataContext is MainViewModel vm) vm.NotifyUpdate(Status.Text+" • "+_release.Version);
    });

    private async void Download(object sender,RoutedEventArgs e) => await Run(async token =>
    {
        ApplyButton.IsEnabled = false;
        var sha = await Task.Run(() => _service.StageAsync(_volume!,_release!,token),token);
        var result = await new FileVerificationService().VerifyFileAsync(_volume!.Child(UpdateSwap.Next),sha,cancellationToken:token);
        var decision = SecurityGatePolicy.Evaluate(result);
        if (result.HashMatches != true || decision.IsHardBlocked)
            throw new InvalidDataException(decision.UserReason);
        if (decision.RequiresExplicitConfirmation && MessageBox.Show(
            T("Обновление не подписано. Издатель не подтверждён. Продолжить подготовку?",
              "Unsigned update. Publisher identity is not verified. Continue staging?") + "\nSHA-256 " + sha,
            "LTK", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            throw new OperationCanceledException();
        Status.Text = $"SHA-256 ✓  {sha}\nAuthenticode • {result.SignatureStatus} {result.SignerSubject}";
        _sha = sha;
        ApplyButton.IsEnabled = true;
    });

    private void Apply(object sender,RoutedEventArgs e) => Replace(false);
    private void Rollback(object sender,RoutedEventArgs e) => Replace(true);
    private async void Replace(bool rollback)
    {
        if (_work != null || (!rollback && _sha == null) || DataContext is not MainViewModel vm) return;
        if (!vm.MayUpdate) { Status.Text = T("Дождитесь окончания операций","Wait for active operations"); return; }
        if (MessageBox.Show(Window.GetWindow(this),rollback ? T("Закрыть LTK и вернуть резервную копию?","Close LTK and restore the backup?")
            : T("Закрыть LTK и заменить EXE? Проверьте статус подписи.","Close LTK and replace the EXE? Review signature status.") + "\n" + Status.Text,
            "Luma-ToolKit",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await Run(async token =>
        {
            var swap = new UpdateSwap(_volume!);
            var state = await Task.Run(() => swap.Prepare(rollback ? null : _sha,_release?.Version),token);
            token.ThrowIfCancellationRequested();
            if (!vm.MayUpdate) throw new InvalidOperationException();
            var owner = Window.GetWindow(this);
            owner.IsEnabled = false;
            try { await Task.Run(() => swap.Launch(state)); }
            finally { owner.IsEnabled = true; }
            Application.Current.Shutdown();
        });
    }
}
