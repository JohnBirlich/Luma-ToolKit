using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using LumaToolKit.Core.Services;
using LumaToolKit.Services;
using Microsoft.Win32;

namespace LumaToolKit.Views.Pages;

public partial class ConverterPage : UserControl
{
    static string T(string ru, string en) => LocalizationService.IsEnglish ? en : ru;
    readonly ObservableCollection<Job> _jobs = new();
    CancellationTokenSource? _work;
    string? _folder, _last;
    bool _paused, _closing;
    int? _completed;
    ConversionEngine? _session;

    public sealed class Job(string path) : INotifyPropertyChanged
    {
        public string Path => path;
        public string Name => System.IO.Path.GetFileName(path);
        public string Extension { get; } = ConversionEngine.Extension(path).ToUpperInvariant();
        public string SizeLabel { get; } = ReadSize(path);
        static string ReadSize(string file)
        {
            try
            {
                double size = new FileInfo(file).Length;
                string[] units = ["B", "KiB", "MiB", "GiB", "TiB"];
                int i = 0;
                while (size >= 1024 && i < units.Length - 1) { size /= 1024; i++; }
                return $"{size:0.#} {units[i]}";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
        }
        (string Color, string Icon) Badge => Extension switch
        {
            "PNG" or "JPG" or "JPEG" or "WEBP" or "HEIC" or "HEIF" or "GIF" or "BMP" or "TIF" or "TIFF" or "AVIF" or "PSD" or "ICO" or "TGA" or "DDS" => ("#087F83", ""),
            "MP4" or "MOV" or "MKV" or "AVI" or "WEBM" or "FLV" or "WMV" or "MPEG" or "TS" or "M4V" => ("#7050BF", ""),
            "MP3" or "WAV" or "AAC" or "OGG" or "OPUS" or "FLAC" or "M4A" or "WMA" => ("#AF387C", ""),
            "CSV" or "TSV" or "XLSX" or "XLS" or "JSON" => ("#17784D", ""),
            "ZIP" or "7Z" or "RAR" or "TAR" or "GZ" => ("#A65B09", ""),
            "STL" or "FBX" or "OBJ" or "GLB" or "PLY" or "OFF" => ("#4654AE", ""),
            "PDF" => ("#BE4153", ""),
            _ => ("#2563AB", "")
        };
        public string Tile => Badge.Color;
        public string Glyph => Badge.Icon;
        public string RemoveLabel => T("Убрать из очереди", "Remove from queue");
        public string BatchTarget { get; private set; } = "";
        public Visibility Picker => BatchTarget.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        public void SetMode(string operation)
        {
            BatchTarget = operation switch { "standard" => "", "merge" => "PDF", _ => "ZIP" };
            foreach (var name in new[] { nameof(BatchTarget), nameof(Picker), nameof(RemoveLabel), nameof(Caption) })
                PropertyChanged?.Invoke(this, new(name));
        }
        public string Caption => Status == "—" ? T("В очереди", "Queued") : Status;
        public string State { get; set; } = "Idle";
        public string[] Targets { get; } = ConversionEngine.Targets(path);
        public string Target { get; set; } = ConversionEngine.Targets(path).First(x => x != ConversionEngine.Extension(path));
        public event PropertyChangedEventHandler? PropertyChanged;
        string _status = "—";
        public string Status
        {
            get => _status;
            set { _status = value; PropertyChanged?.Invoke(this,new(nameof(Status))); PropertyChanged?.Invoke(this,new(nameof(State))); PropertyChanged?.Invoke(this,new(nameof(Caption))); }
        }
        public string? Result { get; set; }
    }
    public ConverterPage()
    {
        InitializeComponent();
        Queue.ItemsSource = _jobs;
        _jobs.CollectionChanged += (_,_) =>
        {
            _completed = null;
            Progress.Value = 0;
            Status.Text = "";
            SyncTargets();
        };
        Speech.ItemsSource = new[] {"auto","ru","en"};
        Speech.SelectedIndex=0;
        Pixels.ItemsSource = new[] {0,320,640,1024,1280,1920,2560,3840};
        Rate.ItemsSource = new[] {0,12,24,25,30,50,60};
        Threads.ItemsSource = Enumerable.Range(1,Math.Clamp(Environment.ProcessorCount,1,16));
        Pixels.SelectedIndex = Rate.SelectedIndex = 0;
        Threads.SelectedIndex = Environment.ProcessorCount > 1 ? 1 : 0;
        IsVisibleChanged += (_,_) => { if (IsVisible) TranslatePage(); };
        Loaded += (_,_) =>
        {
            if (Window.GetWindow(this) is not { } window) return;
            window.Closing += (_,e) =>
            {
                if (_work==null || e.Cancel) return;
                e.Cancel=true;
                _work.Cancel();
                Status.Text=T("Остановка конвертера. После отмены закройте окно ещё раз.",
                    "Stopping conversion. Close the window again when stopped.");
            };
            window.Closed += (_,_) =>
            {
                _closing=true;
                _work?.Cancel();
                _session?.Dispose();
            };
        };
    }
    void TranslatePage()
    {
        if (_completed is int count) ShowSummary(count);
        Hint.Text = T("Перетащите файлы сюда. Оригиналы сохранятся.", "Drop files here. Originals are preserved.");
        QueueTitle.Text = T("Очередь", "Queue");
        SettingsTitle.Text = T("Параметры результата", "Output settings");
        DropTitle.Text = T("Перетащите файлы или нажмите «Добавить файлы»", "Drop files here or choose Add files");
        Advanced.Header = T("Качество, размер и ускорение", "Quality, size and acceleration");
        ZeroHint.Text = T("Ноль сохраняет исходную ширину или FPS.", "Zero keeps the original width or FPS.");
        int previous = Math.Max(0,Mode.SelectedIndex);
        Mode.ItemsSource = new[] {T("Формат для каждого файла","Per-file conversion"),
            T("Объединить PDF или изображения","Merge PDFs or images"),
            T("Разделить PDF на страницы → ZIP","Split PDF pages → ZIP"),
            T("Кадры видео → ZIP","Video frames → ZIP"),
            T("Собрать файлы в ZIP","Pack files to ZIP")};
        Mode.SelectedIndex=previous;
        if (_jobs.Count==0) CommonPanel.Visibility=Visibility.Collapsed;
        Prefix.Tag=T("Префикс результата","Output prefix");
        UseCommon.Content=T("Для всех","Apply to all");
        Add.Content=T("＋ Добавить файлы","＋ Add files");
        Clear.Content=T("Очистить","Clear");
        Folder.Content=T("Папка результата","Output folder");
        Destination.Text=_folder ?? T("Рядом с оригиналом","Beside each original");
        Run.Content=T("Конвертировать","Convert");
        Cancel.Content=T("Отменить","Cancel");
        Pause.Content=_paused ? T("Продолжить","Resume") : T("Пауза после файла","Pause after file");
        Open.Content=T("Открыть папку","Open folder");
        QualityText.Text=T("Качество","Quality");
        WidthText.Text=T("Ширина","Width");
        Hardware.Content=T("Ускорение H.264 с возвратом к CPU","H.264 acceleration with CPU fallback");
        Strip.Content=T("Убирать метаданные медиа","Strip media metadata");
        Modules.Content=T("Проверить модули","Check modules");
        InstallAll.Content=T("Загрузить все модули","Download all modules");
        bool offline=File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory,"Modules","Offline.flag"));
        ModuleHint.Text = offline
            ? T("Движки из папки Modules работают без интернета.", "Engines in the Modules folder work offline.")
            : T("Нужные модули загружаются с вашего разрешения.", "Modules download with your permission.");
        Edition.Text=offline ? "LTK Offline" : "LTK Full";
        InstallAll.Visibility=offline ? Visibility.Collapsed : Visibility.Visible;
    }
    void ShowSummary(int done)
    {
        _completed = done;
        Status.Text=T($"Готово {done} из {_jobs.Count}",$"Completed {done} of {_jobs.Count}");
    }
    string Operation => Mode.SelectedIndex switch {1=>"merge",2=>"split",3=>"frames",4=>"pack",_=>"standard"};
    void SyncTargets()
    {
        var common = _jobs.Count==0 ? Array.Empty<string>() :
            _jobs.Skip(1).Aggregate(_jobs[0].Targets,(acc,x)=>acc.Intersect(x.Targets).ToArray());
        Common.ItemsSource=common;
        Common.SelectedIndex=common.Length>0 ? 0 : -1;
        CommonPanel.Visibility=common.Length>0 && Operation=="standard"?Visibility.Visible:Visibility.Collapsed;
    }
    void UseCommonClick(object sender,RoutedEventArgs e)
    {
        if(Common.SelectedItem is not string format) return;
        foreach(var item in _jobs) item.Target=format;
        Queue.Items.Refresh();
    }
    void ModeChanged(object sender,SelectionChangedEventArgs e)
    {
        if(UseCommon==null)return;
        UseCommon.IsEnabled=Common.IsEnabled=Operation=="standard";
        foreach (var job in _jobs) job.SetMode(Operation);
        SyncTargets();
        ModeHelp.Text=Operation switch
        {
            "merge"=>T("Добавьте либо PDF, либо изображения в нужном порядке.","Queue PDFs or images in the desired order. Use one type per batch."),
            "split"=>T("Один ZIP на документ, до 2000 страниц.","One ZIP per PDF, up to 2000 pages."),
            "frames"=>T("JPEG · до 500 кадров. При FPS 0 сохраняется один кадр в секунду.","JPEG · up to 500 frames. FPS 0 captures one frame per second."),
            "pack"=>T("Один архив без вложенных путей. Имена должны различаться.","One flat archive. Filenames must be unique."),
            _=>T("Документы и книги — текст без исходной вёрстки. PDF → изображение — первая страница. Таблицы — активный лист. Изображения — первый кадр.",
                 "Documents and books use text extraction. PDF images use page one. Tables use the active sheet. Images use the first frame.")
        };
    }

    void AddPaths(IEnumerable<string> paths)
    {
        if (_work != null) return;
        int skipped = 0;
        foreach (var path in paths)
        {
            if (!File.Exists(path) || !ConversionEngine.Targets(path).Any(x=>x!=ConversionEngine.Extension(path)) ||
                _jobs.Any(j=>string.Equals(path,j.Path,StringComparison.OrdinalIgnoreCase))) { skipped++;continue; }
            var job = new Job(path);
            job.SetMode(Operation);
            _jobs.Add(job);
        }
        _completed = null;
        Status.Text=T($"В очереди {_jobs.Count} · Пропущено {skipped}",$"Queued {_jobs.Count} · Skipped {skipped}");
    }
    void AddClick(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog{Multiselect=true};
        if(dialog.ShowDialog()==true) AddPaths(dialog.FileNames);
    }
    void DragFiles(object sender, DragEventArgs e)
    {
        e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop) && _work==null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled=true;
    }
    void DropFiles(object sender,DragEventArgs e)
    {
        if(e.Data.GetData(DataFormats.FileDrop) is string[] files) AddPaths(files);
        e.Handled=true;
    }
    void RemoveClick(object sender,RoutedEventArgs e) { if (_work == null && sender is Button { DataContext: Job j }) _jobs.Remove(j); }
    void ClearClick(object sender,RoutedEventArgs e) { _jobs.Clear();Status.Text="";Progress.Value=0; }
    void FolderClick(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFolderDialog();
        if(dialog.ShowDialog()==true) { _folder=dialog.FolderName; Destination.Text=_folder; }
    }
    void OpenClick(object sender,RoutedEventArgs e)
    {
        try
        {
            var path=_folder ?? _last ?? System.IO.Path.GetDirectoryName(_jobs.FirstOrDefault()?.Path);
            if(Directory.Exists(path))Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
            else Status.Text=T("Сначала выберите файлы","Select files first");
        }
        catch(Exception ex){Status.Text=ex.Message;}
    }
    void ModulesClick(object sender,RoutedEventArgs e)
    {
        try
        {
            using var engine=new ConversionEngine(AppContext.BaseDirectory);
            Details.Text=engine.Folder + "\n" + string.Join("   ·   ",ConversionEngine.Files.SelectMany(x=>x.Groups).Distinct().Select(g=>{
                var files=ConversionEngine.Required([g]);
                return $"{g} {(files.All(engine.Present) ? "✓" : "○")} {files.Sum(x=>x.Size)/1048576d:0.0} MiB";
            })) + T("\nПеред использованием проверяется SHA-256. Общие файлы хранятся один раз.",
                "\nSHA-256 checked before use. Shared files stored once.");
        }
        catch(Exception ex){Details.Text=ex.Message;}
    }
    void CancelClick(object sender,RoutedEventArgs e) => _work?.Cancel();
    void PauseClick(object sender,RoutedEventArgs e) { _paused=!_paused;TranslatePage(); }
    async void InstallClick(object sender,RoutedEventArgs e) => await Execute(true);
    async void RunClick(object sender,RoutedEventArgs e) => await Execute(false);
    async Task Execute(bool all)
    {
        if (_work!=null) return;
        if(!all && _jobs.Count==0) { AddClick(this,new());return; }
        using var cts=new CancellationTokenSource();
        _work=cts;
        var token=cts.Token;
        _completed = null;
        Controls.IsEnabled=Run.IsEnabled=InstallAll.IsEnabled=false;
        Cancel.IsEnabled=true;Pause.IsEnabled=!all;
        Progress.IsIndeterminate=true;
        try
        {
            var engine=_session ??= new ConversionEngine(AppContext.BaseDirectory);
            string mode=all ? "standard" : Operation;
            string Output(Job j) => mode switch {"standard"=>j.Target,"merge"=>"pdf",_=>"zip"};
            bool combine=mode is "merge" or "pack";
            if(mode=="merge" && _jobs.Any(j=>ConversionEngine.Extension(j.Path)=="pdf") &&
                _jobs.Any(j=>ConversionEngine.Extension(j.Path)!="pdf"))
                throw new InvalidDataException(T("Не смешивайте PDF и изображения","Use PDFs or images separately"));
            string[] groups=(all ? ConversionEngine.Files.SelectMany(x=>x.Groups) :
                _jobs.SelectMany(j=>ConversionEngine.Plan(j.Path,Output(j),mode))).Distinct().ToArray();
            var prefix=Prefix.Text.Trim();
            if(prefix.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0)
                throw new InvalidDataException(T("Недопустимый префикс","Invalid filename prefix"));
            var missing=ConversionEngine.Required(groups).Where(f=>!engine.Present(f)).ToArray();
            if(missing.Length>0)
            {
                if(engine.Offline) throw new IOException(T("Восстановите модуль из архива Offline","Restore module from Offline ZIP")+" · "+missing[0].File);
                var mb=missing.Sum(x=>x.Size)/1048576d;
                if(MessageBox.Show(Window.GetWindow(this),T($"Загрузить модули ({mb:0.0} МиБ)? Файлы пользователя останутся на компьютере.",
                    $"Download modules ({mb:0.0} MiB)? Your files remain on this computer.")+"\n"+string.Join(", ",groups)
                    +"\n"+T("Условия поставщиков и исходные тексты — Modules/manifest.json. Включая GPL и AGPL, если применяются.",
                    "Provider terms and source links are in Modules/manifest.json, including GPL and AGPL where applicable."),
                    "Luma Converter",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            }
            var report=new Progress<string>(s=>{if (_work==cts) Status.Text=s;});
            await Task.Run(()=>engine.PrepareAsync(groups,missing.Length>0,report,token),token);
            if(all){ModulesClick(this,new());Status.Text=T("Модули проверены","Modules verified");return;}
            var settings=new ConversionOptions((int)Quality.Value,(int)Pixels.SelectedItem,(int)Rate.SelectedItem,
                (int)Threads.SelectedItem,Hardware.IsChecked==true,Strip.IsChecked==true,(string)Speech.SelectedItem,mode,prefix);
            Progress.IsIndeterminate=false;Progress.Maximum=_jobs.Count;Progress.Value=0;
            int done=0;
            foreach(var item in _jobs) { item.Result=null;item.State="Idle";item.Status="—"; }
            foreach(var job in _jobs)
            {
                while(_paused)await Task.Delay(150,token);
                token.ThrowIfCancellationRequested();
                Status.Text=job.Name;
                job.Status=T("Обработка…","Working…");
                try
                {
                    var dest=_folder ?? System.IO.Path.GetDirectoryName(job.Path)!;
                    string[] paths=combine ? _jobs.Select(j=>j.Path).ToArray() : [job.Path];
                    var output=await Task.Run(()=>engine.RunAsync(paths,dest,Output(job),settings,token),token);
                    if(combine)
                    {
                        _last=dest;
                        foreach(var item in _jobs){item.Result=output;item.State="Done";item.Status="✓ "+System.IO.Path.GetFileName(output);}
                        Progress.Value=done=_jobs.Count;
                        break;
                    }
                    _last=dest;job.Result=output;job.State="Done";job.Status="✓ "+System.IO.Path.GetFileName(output);done++;
                }
                catch(OperationCanceledException){job.Status=T("Отменено","Cancelled");throw;}
                catch(Exception ex){job.State="Error";job.Status=ex.Message;if(combine)break;}
                Progress.Value++;
            }
            ShowSummary(done);
        }
        catch(OperationCanceledException){Status.Text=T("Отменено","Cancelled");}
        catch(Exception ex){Status.Text=ex.Message;}
        finally
        {
            _work=null;_paused=false;Progress.IsIndeterminate=false;
            Cancel.IsEnabled=Pause.IsEnabled=false;
            Controls.IsEnabled=Run.IsEnabled=InstallAll.IsEnabled=true;
            if (!_closing) TranslatePage();
        }
    }
}
