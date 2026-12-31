using System.IO;
using System.Windows;
using System.Windows.Controls;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;

namespace LumaToolKit.Views.Pages;

public partial class TweakProfilesPage : UserControl
{
    private sealed record Choice(CheckBox Include, ComboBox Goal,TextBlock State);
    private sealed record SavedProfile(string Name,string Path,TweakProfile Value);
    private readonly Dictionary<string,Choice> _choices = [];
    private ViewModels.MainViewModel Vm => (ViewModels.MainViewModel)DataContext;
    private static string T(string ru,string en) => LocalizationService.IsEnglish ? en : ru;
    private VolumeGuard? _drive;
    private string Folder => _drive!.Child("Data/TweakerProfiles");
    private static string Verb(bool enabled) => enabled ? T("Применить","Apply") : T("Из снимка","Restore");
    private bool _busy;
    private bool _english;

    public TweakProfilesPage()
    {
        InitializeComponent();
        IsVisibleChanged += (_,_) =>
        {
            if (!IsVisible || DataContext is not ViewModels.MainViewModel || _busy) return;
            try
            {
                _drive ??= new(Vm.WorkspacePaths.BaseDirectory);
                if (_choices.Count == 0 || _english != LocalizationService.IsEnglish)
                {
                    var existing = Goals();
                    Build();
                    if (existing.Length != 0) SelectGoals(existing);
                    Reload();
                }
                Status.Text = T("Отметьте настройки и выберите действие. Изменения потребуют подтверждения.",
                    "Select settings and actions. Changes require confirmation.");
            }
            catch { Error(); }
        };
    }

    private void Build()
    {
        _english = LocalizationService.IsEnglish;
        _choices.Clear();
        Rows.Children.Clear();
        foreach (var d in TweakProfiles.Allowed.Values)
        {
            var include = new CheckBox { Content=LocalizationService.Translate(d.Name),Style=(Style)FindResource("ModernCheckBoxStyle") };
            var goal = new ComboBox { Style=(Style)FindResource("ModernComboBoxStyle"),Width=130,ItemsSource=new[]{Verb(true),Verb(false)},SelectedIndex=0 };
            System.Windows.Automation.AutomationProperties.SetName(goal,LocalizationService.Translate(d.Name));
            var state = new TextBlock { FontSize=12, Margin=new(0,6,0,0) };
            state.SetResourceReference(TextBlock.ForegroundProperty,"BrushTextSecondary");
            var header = new DockPanel();
            DockPanel.SetDock(goal,Dock.Right);
            header.Children.Add(goal);
            header.Children.Add(include);
            var stack = new StackPanel();
            stack.Children.Add(header);
            stack.Children.Add(new TextBlock{Text=LocalizationService.Translate(d.Hint),TextWrapping=TextWrapping.Wrap,Margin=new(0,5,0,0)});
            stack.Children.Add(state);
            Rows.Children.Add(new Border { Style=(Style)FindResource("StatCardBorderStyle"),Child=stack,Padding=new(12),Margin=new(0,0,8,7) });
            _choices[d.Id] = new(include,goal,state);
        }
    }

    private void Reload(string? select=null)
    {
        var profiles = new List<SavedProfile>();
        if (Directory.Exists(Folder))
        foreach (var file in Directory.EnumerateFiles(Folder,"*.json").Take(100))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file),"N",out _)) continue;
            try
            {
                var value = Read(_drive!.Check(file));
                profiles.Add(new(value.Name,file,value));
            }
            catch { Error(); }
        }
        Saved.ItemsSource = profiles;
        Saved.SelectedItem = profiles.Find(p=>p.Path==select);
    }

    private void Error() => Status.Text = T("Проверьте доступ, имя и список целей. Неизвестные или конфликтующие изменения запрещены.",
        "Check access, name and goals. Unknown or conflicting changes are blocked.");
    private static TweakProfile Read(string file) => new FileInfo(file).Length <= 65536 ?
        TweakProfiles.Parse(File.ReadAllText(file)) : throw new InvalidDataException();
    private TweakGoal[] Goals() => _choices.Where(p=>p.Value.Include.IsChecked == true)
        .Select(p=>new TweakGoal(p.Key,p.Value.Goal.SelectedIndex==0)).ToArray();
    private void SelectGoals(TweakGoal[] goals)
    {
        foreach (var pair in _choices)
        {
            var g = goals.FirstOrDefault(x=>x.Id==pair.Key);
            pair.Value.Include.IsChecked = g!=null;
            pair.Value.Goal.SelectedIndex = g?.Enabled==false ? 1 : 0;
        }
    }
    private void Load(TweakProfile profile)
    {
        Title.Text = profile.Name;
        Description.Text = profile.Description;
        SelectGoals(profile.Goals);
        Status.Text = T("Цели загружены. Изменения не применены.","Goals loaded. No changes applied.");
    }
    private void New(object s,RoutedEventArgs e) { Saved.SelectedItem=null; Load(new(1,T("Мой профиль","My profile"),"",[])); }
    private void Preset(object s,RoutedEventArgs e) { Saved.SelectedItem=null; Load(new(1,T("Рекомендуемый","Recommended"),"",TweakProfiles.Recommended())); }
    private void Choose(object s,SelectionChangedEventArgs e) { if (Saved.SelectedItem is SavedProfile item) Load(item.Value); }
    private string Json() => TweakProfiles.Export(new(1,Title.Text.Trim(),Description.Text,Goals()));
    private void Save(object s,RoutedEventArgs e)
    {
        try
        {
            var file = (Saved.SelectedItem as SavedProfile)?.Path ?? Path.Combine(Folder,Guid.NewGuid().ToString("N")+".json");
            AtomicFileWriter.WriteAllText(_drive!.Check(file),Json());
            Reload(file);
        }
        catch { Error(); }
    }
    private bool Confirm(string text) => MessageBox.Show(Window.GetWindow(this),text,"LTK • Tweaker",MessageBoxButton.YesNo,
        MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    private void Delete(object s,RoutedEventArgs e)
    {
        if (Saved.SelectedItem is not SavedProfile item || !Confirm(T("Удалить профиль ","Delete profile ")+item.Name+"?")) return;
        try { File.Delete(_drive!.Check(item.Path)); Reload(); New(s,e); }
        catch { Error(); }
    }
    private void Import(object s,RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog{Filter="JSON|*.json"};
        if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
        try { var value = Read(picker.FileName); Saved.SelectedItem=null; Load(value); }
        catch { Error(); }
    }
    private void Export(object s,RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.SaveFileDialog{Filter="JSON|*.json",FileName="Tweaker-profile"};
        if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
        try { AtomicFileWriter.WriteAllText(picker.FileName,Json()); }
        catch { Error(); }
    }

    private async void Apply(object s,RoutedEventArgs e)
    {
        if (_busy || !Vm.MayUpdate) return;
        var goals = Goals();
        if (goals.Length == 0) { Status.Text = T("Выберите настройки.","Select settings."); return; }
        _busy = true;
        var vm = Vm;
        var service = vm.ProfileService;
        IsEnabled = false;
        vm.SetProfileBusy(true);
        try
        {
            var states = await Task.Run(() =>
            {
                service.LoadStore();
                return goals.ToDictionary(g=>g.Id,g=>service.GetState(TweakProfiles.Allowed[g.Id]));
            });
            var changes = new List<TweakGoal>();
            int blocked = 0;
            foreach (var (id,choice) in _choices)
            {
                if (!states.ContainsKey(id)) { choice.State.Text = ""; continue; }
                var d = TweakProfiles.Allowed[id];
                var state = states[id];
                var valid = state.IsAvailable && state.IsApplied.HasValue && TweakerCatalog.IsBuildSupported(d,Environment.OSVersion.Version.Build);
                var admin = d.RegistryEntries.Any(r=>!r.Path.StartsWith("HKCU:",StringComparison.OrdinalIgnoreCase));
                string current = !valid ? T("Недоступно","Unavailable") : state.IsApplied==true ? T("Применено","Applied") : T("Не применено","Not applied");
                choice.State.Text = $"{current} • {(admin ? T("Администратор","Admin") : T("Пользователь","User"))} • "+
                    (state.HasSnapshot ? T("Снимок есть","Snapshot available") : T("Нет снимка","No snapshot")) +
                    (d.RequiresRestart ? T(" • Перезапуск"," • Restart") : "") +
                    (d.MinimumBuild.HasValue ? $" • Windows ≥ {d.MinimumBuild}" : "");
                var g = goals.FirstOrDefault(x=>x.Id==id);
                if (g == null) continue;
                if (!valid || (!g.Enabled && !state.HasSnapshot)) blocked++;
                else if (!g.Enabled || state.IsApplied!=true) changes.Add(g);
            }
            Status.Text = T($"Изменений: {changes.Count} • Недоступно: {blocked}. Сверьте последствия. Возврат требует снимка этого пользователя.",
                $"Changes: {changes.Count} • Unavailable: {blocked}. Review effects. Restore requires a local user snapshot.");
            if (!IsVisible || changes.Count == 0 || blocked > 0) return;
            TweakProfiles.Export(new(1,"check","",goals));
            string prompt = string.Join("\n", changes.Select(g=>LocalizationService.Translate(TweakProfiles.Allowed[g.Id].Name)
                +" • "+(states[g.Id].IsApplied==true ? T("Применено","Applied") : T("Не применено","Not applied"))+" → "+Verb(g.Enabled)));
            if (!Confirm(prompt+"\n\n"+T("Изменить параметры Windows?","Change Windows settings?"))) return;
            int done = 0;
            foreach (var g in changes)
            {
                if (!IsVisible) break;
                var d = TweakProfiles.Allowed[g.Id];
                var result = await Task.Run(() =>
                {
                    var actual = service.GetState(d);
                    if (!actual.IsAvailable || actual.IsApplied != states[g.Id].IsApplied || actual.HasSnapshot != states[g.Id].HasSnapshot)
                        throw new InvalidOperationException();
                    return g.Enabled ? service.Apply(d) : service.Restore(d);
                });
                vm.RecordGoal(g.Id,result.Status);
                if (result.Status is not (TweakerApplyResultStatus.Applied or TweakerApplyResultStatus.Restored or TweakerApplyResultStatus.AlreadyApplied)) break;
                done++;
            }
            foreach (var choice in _choices.Values) choice.State.Text = "";
            Status.Text = T($"Выполнено {done} из {changes.Count}.",$"Completed {done} of {changes.Count}.");
        }
        catch { Error(); }
        finally { vm.SetProfileBusy(false); _busy=false; IsEnabled=true; }
    }
}
