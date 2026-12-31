using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;
using LumaToolKit.ViewModels;

namespace LumaToolKit.Views.Pages;

public partial class InventoryPage : UserControl
{
    private sealed record Row(InventoryMatch Match,string Label);
    private MainViewModel Vm => (MainViewModel)DataContext;
    private static string T(string ru,string en) => LocalizationService.IsEnglish ? en : ru;
    private string[] Labels => [T("Не сопоставлено","Unmatched"),T("Нет установщика","Missing installer"),
        T("Версия неизвестна","Unknown version"),T("Актуально","Up to date"),T("Доступно обновление","Update available")];
    private Dictionary<string,string> _links = [];
    private InstalledProduct[] _products = [];
    private InstallerInfo[] _cards = [];
    private DateTime _until;
    private CancellationTokenSource? _pending;
    private VolumeGuard? _guard;
    private string LinkFile => _guard!.Child("installed-links.json");
    public InventoryPage()
    {
        InitializeComponent();
        IsVisibleChanged += async (_,_) =>
        {
            if (!IsVisible) { _pending?.Cancel(); return; }
            await Load(false);
        };
    }

    private async void Refresh(object sender,RoutedEventArgs e) => await Load(true);
    private async Task Load(bool force)
    {
        if (DataContext is not MainViewModel) return;
        _pending?.Cancel();
        using var cts = new CancellationTokenSource();
        _pending = cts;
        try
        {
            Count.Text = T("Чтение…","Reading…");
            _guard ??= new(Vm.WorkspacePaths.DataDirectory);
            _links = File.Exists(LinkFile) ? JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(LinkFile)) ?? [] : [];
            _cards = Vm.Installers;
            Card.ItemsSource = _cards.OrderBy(c=>c.Name);
            if (force || DateTime.UtcNow >= _until)
            {
                var cards = _cards;
                var products = await Task.Run(()=>InstalledInventory.Read(cards,cts.Token),cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                _products = products;
                _until = DateTime.UtcNow.AddMinutes(2);
            }
            int filter = Math.Max(0,Mode.SelectedIndex);
            Mode.ItemsSource = new[]{T("Все","All")}.Concat(Labels).Append(T("Связаны вручную","Manually linked"));
            Mode.SelectedIndex = filter;
            Results.Columns.Clear();
            void Column(string name,string path,int width) => Results.Columns.Add(new DataGridTextColumn
                { Header=name, Binding=new Binding(path), Width=width, SortMemberPath=path });
            Column(T("Название","Name"),"Match.Product.Name",230);
            Column(T("Версия","Version"),"Match.Product.Version",115);
            Column("USB","Match.Installer.Version",100);
            Column(T("Статус","Status"),"Label",165);
            Column(T("Издатель","Publisher"),"Match.Product.Publisher",165);
            Column(T("Источник","Source"),"Match.Product.Source",170);
            Column(T("Дата","Date"),"Match.Product.Date",100);
            ApplyFilter();
        }
        catch (OperationCanceledException) { }
        catch { Count.Text = T("Ошибка чтения","Read failed"); }
        finally { if (_pending == cts) _pending = null; }
    }

    private void Filter(object sender,RoutedEventArgs e) { if (IsLoaded) ApplyFilter(); }
    private void ApplyFilter()
    {
        var labels = Labels;
        var rows = _products.Where(p=>(p.Name+" "+p.Publisher).Contains(Query.Text.Trim(),StringComparison.CurrentCultureIgnoreCase))
            .Select(p=>InstalledInventory.Match(p,_cards,_links.GetValueOrDefault(p.Key)))
            .Where(m=>Mode.SelectedIndex <= 0 || (Mode.SelectedIndex == 6 ? m.Manual : (int)m.State == Mode.SelectedIndex-1))
            .Select(m=>new Row(m,labels[(int)m.State])).ToArray();
        Results.ItemsSource = rows;
        Count.Text = $"{rows.Length} / {_products.Length}";
        if (rows.Length > 0) Results.SelectedIndex = 0;
    }

    private void SelectProduct(object sender,SelectionChangedEventArgs e)
    {
        var m = (Results.SelectedItem as Row)?.Match;
        Card.SelectedItem = m?.Installer;
        QueueButton.IsEnabled = m?.Installer?.Available == true;
        Detail.Text = m == null ? "" : $"{m.Product.Name} • {m.Product.Kind} • {m.Product.Architecture} • {m.Product.Source} • "+
            (m.Manual ? T("Вручную","Manual") : m.Installer == null ? "—" : T("Автоматически","Automatic"));
    }

    private void Link(object sender,RoutedEventArgs e) { if (Card.SelectedItem is InstallerInfo c) Save(c); }
    private void Unlink(object sender,RoutedEventArgs e) => Save(null);
    private void Save(InstallerInfo? card)
    {
        if (Results.SelectedItem is not Row row || MessageBox.Show(Window.GetWindow(this),
            row.Match.Product.Name+" → "+(card?.Name ?? "—"),T("Проверить соответствие","Review match"),
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        try
        {
            var next = new Dictionary<string,string>(_links);
            if (card == null) next.Remove(row.Match.Product.Key); else next[row.Match.Product.Key] = card.Id;
            AtomicFileWriter.WriteAllText(LinkFile,JsonSerializer.Serialize(next));
            _links = next;
            ApplyFilter();
        }
        catch { Detail.Text = T("Не удалось сохранить связь","Could not save link"); }
    }

    private void Enqueue(object sender,RoutedEventArgs e) => Use(true);
    private void Show(object sender,RoutedEventArgs e) => Use(false);
    private void Use(bool enqueue)
    {
        if (Results.SelectedItem is Row row && row.Match.Installer is { } card && (!enqueue || card.Available))
            Vm.UseInstaller(card.Id,enqueue);
        else Detail.Text = T("Сначала свяжите программу с карточкой.","Link an app first.");
    }
}
