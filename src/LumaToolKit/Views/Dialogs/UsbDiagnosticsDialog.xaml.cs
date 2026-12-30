using System.Text;
using System.Windows;
using System.Windows.Controls;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Native;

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
        ScanButton.IsEnabled = HashButton.IsEnabled = BindButton.IsEnabled = false;
        StopButton.IsEnabled = true;
        _rows = [];
        ApplyFilter();
        Candidates.ItemsSource = null;
        SelectedDetails.Text = string.Empty;
        Report.Text = string.Empty;
        Status.Text = deep ? "Сравнение одинаковых размеров по SHA-256. Это может занять несколько минут." : "Чтение структуры и путей программ…";
        try
        {
            var result = await Task.Run(() => _diagnostics.Scan(_entries, deep, cts.Token), cts.Token);
            if (_closed) return;
            cts.Token.ThrowIfCancellationRequested();
            _ready = true;
            _rows = result.Matches;
            ApplyFilter();
            Status.Text = $"{result.ProgramsRoot} | {result.FileCount} файлов, {result.DirectoryCount} папок, {ByteSizeFormatter.Format(result.Bytes)} | " +
                $"Точные: {result.Matches.Count(m => m.State == UsbMatchState.Exact)}, найдены другим путём: {result.Matches.Count(m => m.State == UsbMatchState.Resolved)}, требуют проверки: {result.Matches.Count(m => m.State is UsbMatchState.NeedsSelection or UsbMatchState.Missing)}";
            var sb = new StringBuilder();
            void Section(string title, IEnumerable<string> lines)
            {
                string[] list = lines.ToArray();
                sb.AppendLine($"{title} ({list.Length}):");
                foreach (string line in list) sb.AppendLine("  " + line);
                sb.AppendLine();
            }
            Section("Пустые папки программ (не внутренние ресурсы)", result.EmptyAppFolders);
            Section("Пустые Installer / Portable / Package", result.EmptyVariantFolders);
            Section("Отсутствующие ожидаемые папки", result.MissingFolders);
            Section("Одноимённые папки в разных категориях (не доказательство дубля)", result.DuplicateAppFolders.Select(g => string.Join(" | ", g)));
            if (result.ComparedContent)
            {
                sb.AppendLine($"Групп одинаковых непустых файлов: {result.DuplicateFiles.Count}. Совпадение SHA-256 не означает, что программы взаимозаменяемы.");
                foreach (var group in result.DuplicateFiles)
                    sb.AppendLine($"{ByteSizeFormatter.Format(group.Bytes)} • {group.Sha256}\n  {string.Join("\n  ", group.Paths)}\n");
            }
            else sb.AppendLine("Побайтовые дубли не проверялись. Для этого нажмите «Сравнить содержимое (SHA-256)».");
            Section("Пропуски и ошибки чтения", result.Warnings);
            if (result.Warnings.Count > 0) Status.Text += " | Проверка частичная: имеются пропуски.";
            Report.Text = sb.ToString();
        }
        catch (OperationCanceledException) { if (!_closed) Status.Text = "Проверка остановлена. Повторите при необходимости."; }
        catch (Exception ex) { if (!_closed) Status.Text = "Ошибка диагностики: " + ex.Message; }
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
        MatchCount.Text = $"Показано: {filtered.Count} из {_rows.Count}";
        UpdateBind();
    }
    private void Match_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Candidates is null || SelectedDetails is null) return;
        var row = Matches.SelectedItem as UsbMatchRow;
        SelectedDetails.Text = row is null ? string.Empty : $"Путь в каталоге: {row.Configured}\nФактический путь: {row.Resolved ?? "не найден"}\nКандидатов: {row.Candidates.Count}. " + (row.CanChooseVersion ? "Выберите другую версию или файл в этой же папке." : row.CanBind ? "Выберите файл вручную." : "Изменение не требуется или недоступно в этом режиме.");
        if (!string.IsNullOrWhiteSpace(row?.Notice)) SelectedDetails.Text += "\n" + row.Notice;
        Candidates.ItemsSource = row?.Candidates;
        Candidates.SelectedIndex = -1;
        UpdateBind();
    }
    private void Candidate_Changed(object sender, SelectionChangedEventArgs e) => UpdateBind();
    private void UpdateBind()
    {
        if (BindButton is null) return;
        var row = Matches.SelectedItem as UsbMatchRow;
        BindButton.Content = row?.CanChooseVersion == true ? "Выбрать версию / файл" : "Привязать выбранный файл";
        BindButton.IsEnabled = _ready && row is not null && Candidates.SelectedItem is UsbFileCandidate file && row.CanSelect(file);
    }
    private void Bind_Click(object sender, RoutedEventArgs e)
    {
        if (!_ready || Matches.SelectedItem is not UsbMatchRow row || Candidates.SelectedItem is not UsbFileCandidate file || !row.CanSelect(file)) return;
        Selection = (row.Id, file, row.CanChooseVersion ? row.Resolved : null);
        DialogResult = true;
    }
}
