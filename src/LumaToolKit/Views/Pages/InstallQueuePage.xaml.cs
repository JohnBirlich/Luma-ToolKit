using System.IO;
using System.Windows;
using System.Windows.Controls;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;
using LumaToolKit.ViewModels;

namespace LumaToolKit.Views.Pages;

public partial class InstallQueuePage : UserControl
{
    private MainViewModel Vm => (MainViewModel)DataContext;
    private static string T(string ru,string en) => LocalizationService.IsEnglish ? en : ru;
    private string Flag => new VolumeGuard(Vm.WorkspacePaths.BaseDirectory).Child("Data/resume.flag");
    public InstallQueuePage()
    {
        InitializeComponent();
        IsVisibleChanged += (_,_) =>
        {
            if (!IsVisible || DataContext is not MainViewModel) return;
            try { Resume.IsChecked = File.Exists(Flag); }
            catch { Resume.IsEnabled = false; }
        };
    }

    private void ToggleResume(object sender,RoutedEventArgs e)
    {
        try
        {
            if (Resume.IsChecked == true) AtomicFileWriter.WriteAllText(Flag,"1");
            else File.Delete(Flag);
        }
        catch { Resume.IsChecked = Resume.IsChecked != true; }
    }

    private void Recover(object sender,RoutedEventArgs e) => Confirm(false);
    private void Discard(object sender,RoutedEventArgs e) => Confirm(true);
    private void Confirm(bool discard)
    {
        try
        {
            var doc = new QueueCheckpoint(Vm.WorkspacePaths).Load();
            string text = doc == null || doc.Steps.Length == 0 ? T("Нет сохранённого сеанса","No saved session") :
                Vm.QueueItems.Count > 0 ? T("Сначала очистите текущую очередь.","Clear the current queue first.") : "";
            if (text.Length != 0) { MessageBox.Show(Window.GetWindow(this),text); return; }
            var steps = doc!.Steps;
            string prompt = discard ? T("Забыть сохранённый сеанс?","Forget saved session?") :
                T("Вернуть только ожидающие элементы без запуска? Проверьте результат незавершённых операций.",
                "Restore pending items without starting them? Check unfinished operations.");
            prompt += $"\n{T("Ожидают","Pending")}: {steps.Count(s=>s.CanRestore)} • {T("Проверить","Review")}: {steps.Count(s=>s.Review)}\n"+
                string.Join("\n",steps.Where(s=>s.Review || s.CanRestore).OrderByDescending(s=>s.Review).Take(12).Select(s=>s.Id + (s.Review ? " • ?" : "")));
            if (MessageBox.Show(Window.GetWindow(this),prompt,"LTK",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                Vm.RecoverQueue(discard);
        }
        catch { MessageBox.Show(Window.GetWindow(this),T("Проверьте журнал и носитель","Check journal and drive")); }
    }
}
