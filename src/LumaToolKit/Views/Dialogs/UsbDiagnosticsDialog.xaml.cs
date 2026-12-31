using System.Text;
using System.Windows;
using System.Windows.Controls;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Native;
using LumaToolKit.Services;

namespace LumaToolKit.Views.Dialogs;

public partial class UsbDiagnosticsDialog : Window
{
    private readonly UsbCatalogDiagnostics _diagnostics;
    private readonly IReadOnlyList<AppEntry> _entries;
    private CancellationTokenSource? _scan;
    private bool _closed;
    private bool _ready;
    private IReadOnlyList<UsbMatchRow> _rows = [];
    public (string Id, UsbFileCandidate File, string? CurrentVersionPath)? Selection { get; private set; }

    public UsbDiagnosticsDialog(UsbCatalogDiagnostics diagnostics, IReadOnlyList<AppEntry> entries)
    {
        _diagnostics = diagnostics;
        _entries = entries;
        InitializeComponent();
        Loaded += async (_, _) => await ScanAsync(false);
    }
    protected override void OnSourceInitialized(EventArgs e)
    { base.OnSourceInitialized(e); WindowDwmHelper.ApplyModernDarkFrame(this); }
    protected override void OnClosed(EventArgs e)
    { _closed = true; _scan?.Cancel(); base.OnClosed(e); }
    private async void Scan_Click(object sender, RoutedEventArgs e) => await ScanAsync(false);
    private async void Hash_Click(object sender, RoutedEventArgs e) => await ScanAsync(true);
    private void Stop_Click(object sender, RoutedEventArgs e) => _scan?.Cancel();
    private async Task ScanAsync(bool deep)
    {
        if (_scan is not null || _closed) return;
        using var cts = new CancellationTokenSource();
        _scan = cts;
        _ready = false;
        UsageRows.Children.Clear();
        ExportButton.IsEnabled = false;
        SpaceSummary.Text = "";
        ScanButton.IsEnabled = HashButton.IsEnabled = BindButton.IsEnabled = false;
        StopButton.IsEnabled = true;
        _rows = [];
        ApplyFilter();
        Candidates.ItemsSource = null;
        SelectedDetails.Text = string.Empty;
        Report.Text = string.Empty;
        Status.Text = LocalizationService.Translate(deep ? "Сравнение одинаковых размеров по SHA-256. Это может занять несколько минут." : "Чтение структуры и путей программ…");
        try
        {
            var progress = new Progress<int>(n=> { if (_scan == cts && !_closed) Status.Text = $"SHA-256 • {n}"; });
            var result = await Task.Run(() => _diagnostics.Scan(_entries, deep, cts.Token,progress), cts.Token);
            if (_closed) return;
            cts.Token.ThrowIfCancellationRequested();
            _ready = true;
            ShowUsage(result);
            _rows = result.Matches;
            ApplyFilter();
            Status.Text = LocalizationService.Format("{0} | {1} файлов, {2} папок, {3} | Точные: {4}, найдены другим путём: {5}, требуют проверки: {6}",
                result.ProgramsRoot, result.FileCount, result.DirectoryCount, LocalizationService.FormatBytes(result.Bytes),
                result.Matches.Count(m => m.State == UsbMatchState.Exact),
                result.Matches.Count(m => m.State == UsbMatchState.Resolved),
                result.Matches.Count(m => m.State is UsbMatchState.NeedsSelection or UsbMatchState.Missing));
            var sb = new StringBuilder();
            void Section(string title, IEnumerable<string> lines)
            {
                string[] list = lines.ToArray();
                sb.AppendLine($"{LocalizationService.Translate(title)} ({list.Length}):");
                foreach (string line in list) sb.AppendLine("  " + LocalizationService.Translate(line));
                sb.AppendLine();
            }
            Section("Пустые папки программ (не внутренние ресурсы)", result.EmptyAppFolders);
            Section("Пустые Installer / Portable / Package", result.EmptyVariantFolders);
            Section("Отсутствующие ожидаемые папки", result.MissingFolders);
            Section("Одноимённые папки в разных категориях (не доказательство дубля)", result.DuplicateAppFolders.Select(g => string.Join(" | ", g)));
            if (result.ComparedContent)
            {
                sb.AppendLine(LocalizationService.Format("Групп одинаковых непустых файлов: {0}. Совпадение SHA-256 не означает, что программы взаимозаменяемы.", result.DuplicateFiles.Count));
                foreach (var group in result.DuplicateFiles)
                    sb.AppendLine($"{LocalizationService.FormatBytes(group.Bytes)} • {group.Sha256}\n  {string.Join("\n  ", group.Paths)}\n");
            }
            else sb.AppendLine(LocalizationService.Translate("Побайтовые дубли не проверялись. Для этого нажмите «Сравнить содержимое (SHA-256)»."));
            Section("Пропуски и ошибки чтения", result.Warnings);
            if (result.Warnings.Count > 0) Status.Text += LocalizationService.Translate(" | Проверка частичная: имеются пропуски.");
            Report.Text = sb.ToString();
        }
        catch (OperationCanceledException) { if (!_closed) Status.Text = LocalizationService.Translate("Проверка остановлена. Повторите при необходимости."); }
        catch (Exception ex) { if (!_closed) Status.Text = LocalizationService.Translate("Ошибка диагностики: ") + ex.Message; }
        finally
        {
            _scan = null;
            if (!_closed) { ScanButton.IsEnabled = HashButton.IsEnabled = true; StopButton.IsEnabled = false; }
        }
    }
    private void Filter_Changed(object sender, RoutedEventArgs e) => ApplyFilter();
    private void ApplyFilter()
    {
        if (Matches is null || MatchSearch is null || IssuesOnly is null || MatchCount is null) return;
        var selectedId = (Matches.SelectedItem as UsbMatchRow)?.Id;
        var filtered = UsbMatchFilter.Apply(_rows, MatchSearch.Text, IssuesOnly.IsChecked == true);
        Matches.ItemsSource = filtered;
        Matches.SelectedItem = filtered.FirstOrDefault(row => row.Id == selectedId);
        MatchCount.Text = LocalizationService.Format("Показано: {0} из {1}", filtered.Count, _rows.Count);
        UpdateBind();
    }
    private void Match_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Candidates is null || SelectedDetails is null) return;
        var row = Matches.SelectedItem as UsbMatchRow;
        SelectedDetails.Text = row is null ? string.Empty :
            LocalizationService.Format("Путь в каталоге: {0}", row.Configured) + "\n" +
            LocalizationService.Format("Фактический путь: {0}", row.Resolved ?? LocalizationService.Translate("не найден")) + "\n" +
            LocalizationService.Format("Кандидатов: {0}. ", row.DisplayedCandidates.Count) +
            LocalizationService.Translate(row.CanChooseVersion ? "Выберите другую версию или файл в этой же папке." : row.CanBind ? "Выберите файл вручную." : "Изменение не требуется или недоступно в этом режиме.");
        if (!string.IsNullOrWhiteSpace(row?.Notice)) SelectedDetails.Text += "\n" + LocalizationService.Translate(row.Notice);
        Candidates.ItemsSource = row?.DisplayedCandidates;
        Candidates.SelectedIndex = -1;
        UpdateBind();
    }
    private void Candidate_Changed(object sender, SelectionChangedEventArgs e) => UpdateBind();
    private void UpdateBind()
    {
        if (BindButton is null) return;
        var row = Matches.SelectedItem as UsbMatchRow;
        BindButton.Content = LocalizationService.Translate(row?.CanChooseVersion == true ? "Выбрать версию / файл" : "Привязать выбранный файл");
        BindButton.IsEnabled = _ready && row is not null && Candidates.SelectedItem is UsbFileCandidate file && row.CanSelect(file);
    }
    private void Bind_Click(object sender, RoutedEventArgs e)
    {
        if (!_ready || Matches.SelectedItem is not UsbMatchRow row || Candidates.SelectedItem is not UsbFileCandidate file || !row.CanSelect(file)) return;
        Selection = (row.Id, file, row.CanChooseVersion ? row.Resolved : null);
        DialogResult = true;
    }

    private UsbDiagnosticReport? _report;
    private static string T(string ru,string en) => LocalizationService.IsEnglish ? en : ru;
    private void ShowUsage(UsbDiagnosticReport result)
    {
        _report = result;
        ExportButton.IsEnabled = true;
        string Size(long? n) => n is long bytes ? LocalizationService.FormatBytes(bytes) : "—";
        SpaceSummary.Text = T("Свободно ","Free ")+Size(result.Free)+" / "+Size(result.Capacity)+
            $"   •   {result.Milliseconds} ms   •   "+T("Только обновление: ","Update only: ")+result.UpdatesOnly.Count;
        void Note(string text)
        {
            var label = new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new(0,5,0,6)};
            label.SetResourceReference(ForegroundProperty,"BrushTextPrimary");
            UsageRows.Children.Add(label);
        }
        Note(T("Предпросмотр очистки • файлы и папки не удаляются","Cleanup preview • files and folders are never deleted"));
        Note(T("Пустые папки, 0 байт • ","Empty folders, 0 bytes • ")+
            (result.EmptyAppFolders.Count+result.EmptyVariantFolders.Count)+T("   /   Группы совпадений SHA-256 • ","   /   SHA-256 groups • ")+
            (result.ComparedContent ? result.DuplicateFiles.Count.ToString() : "—")+
            T("   /   Подробности на вкладке структуры.","   /   See the structure tab for details."));
        foreach (var g in result.Usage.GroupBy(x=>x.Category).OrderByDescending(g=>g.Sum(x=>x.Bytes)))
        {
            long bytes = g.Sum(x=>x.Bytes);
            var expand = new Expander{ Header=$"{g.Key}   •   {Size(bytes)}   /   {g.Count()}",Margin=new(0,8,12,4)};
            expand.SetResourceReference(ForegroundProperty,"BrushTextPrimary");
            var list = new StackPanel();
            foreach (var item in g)
            {
                string versions = "";
                var match = result.Matches.FirstOrDefault(m=>m.CanChooseVersion && m.Candidates.Any(c=>
                    c.RelativePath.StartsWith(item.Folder+System.IO.Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)));
                if (match != null) versions = T("  •  Версий: ","  •  Versions: ")+match.DisplayedCandidates.Count;
                list.Children.Add(new TextBlock{Text=$"{item.Folder}   •   {Size(item.Bytes)}   /   {item.Files}"+versions,Margin=new(18,3,0,3),TextWrapping=TextWrapping.Wrap});
            }
            expand.Content = list;
            UsageRows.Children.Add(expand);
            UsageRows.Children.Add(new ProgressBar{Maximum=Math.Max(1,result.Bytes),Value=bytes,Height=6,
                Style=(Style)FindResource("ModernProgressBarStyle"),Margin=new(0,0,12,3)});
        }
    }

    private async void Export(object sender,RoutedEventArgs e)
    {
        if (!_ready || _report is not { } report) return;
        var picker = new Microsoft.Win32.SaveFileDialog{FileName="LTK-USB",Filter="HTML|*.html|CSV|*.csv|JSON|*.json"};
        if (picker.ShowDialog(this)!=true) return;
        string format = new[]{"html","csv","json"}[picker.FilterIndex-1];
        string file = picker.FileName;
        bool english = LocalizationService.IsEnglish;
        try { await Task.Run(()=>AtomicFileWriter.WriteAllText(file,UsbReportExport.Render(report,format,english))); }
        catch { Status.Text = T("Ошибка записи","Write failed"); }
    }
}
