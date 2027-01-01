using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;
using LumaToolKit.ViewModels;

namespace LumaToolKit.Views.Pages;

public partial class SystemDashboard : UserControl
{
    // Static hardware probes are shared for the app lifetime. No WMI/shell work runs per tick.
    private static readonly Lazy<Task<DashboardInventory>> InventoryProbe = new(() => Task.Run(SystemDashboardSampler.ReadInventory));
    private readonly DispatcherTimer _timer;
    private Window? _owner;
    private sealed record LiveEnvelope(long Generation, DashboardLive Sample, int Count, double SampleMeanMs, DashboardAdapter.Gpu? Adapter, DateTimeOffset Utc);
    private long _generation;
    private CancellationTokenSource? _samplingStop;
    private Task? _samplingWorker;
    private LiveEnvelope? _latestLive;
    private Task<IReadOnlyList<DashboardStorage>>? _pendingStorage;
    private DashboardLive? _live;

    private int _columns;
    private readonly MetricWindow _history = new();
    private double? _down, _up;
    private DashboardAdapter.Gpu? _selectedGpu;
    private int _seconds = 60;
    private Task<DashboardDisks.Disk[]>? _diskProbe;
    private DateTimeOffset _nextDisk;
    private string? _adapterId;
    private Task<DashboardNetwork?>? _pendingNetwork;
    private DashboardNetwork? _previousNetwork;
    private DateTimeOffset _nextNetwork;
    private DateTimeOffset _nextStorage;
    private DateTimeOffset _nextTweaks;
    private long _firstDisplayTick;
    private int _displayCount;
    private int _lastDisplayedSample;
    private long _lastPerfSequence;
    private bool _pulseReported;
    private bool _hardwareAutoStartAttempted;
    private CancellationTokenSource? _hardwareStop;
    private Task? _hardwareWorker;
    private long _hardwareGeneration;
    private sealed record HardwareEnvelope(long Generation, DashboardHardwareReadings? Data, string? Error, long Timestamp);
    private HardwareEnvelope? _hardwareLatest;

    public SystemDashboard()
    {
        InitializeComponent();
        _timer = new DispatcherTimer(DispatcherPriority.DataBind) { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += Tick;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += OnVisibilityChanged;
        SizeChanged += (_, e) => ReflowCards(e.NewSize.Width < 540 ? 1 : e.NewSize.Width < 810 ? 2 : 12);
        for(int i=0;i<30;i++)
        {
            var tick=new Border { BorderThickness=new Thickness(0,0,2,0) };
            tick.SetResourceReference(Border.BorderBrushProperty,"BrushSurface");
            MemoryTicks.Children.Add(tick);
        }
        SetResourceReference(LayoutKeyProperty,"DashboardLayout");
        ReflowCards(12);
        LocalizeIntervals();
        Duration.SelectedIndex = 0;
    }

    private static readonly DependencyProperty LayoutKeyProperty = DependencyProperty.Register(
        "LayoutKey",typeof(string),typeof(SystemDashboard),new PropertyMetadata("",(d,_) =>
        {
            var dashboard=(SystemDashboard)d;
            int width=dashboard._columns;
            dashboard._columns=0;
            if(width>0) dashboard.ReflowCards(width);
        }));

    private void ReflowCards(int columns)
    {
        if (_columns == columns) return;
        _columns = columns;
        var id=(string)GetValue(LayoutKeyProperty);
        bool full=columns==12;
        bool studio=columns>=2 && id!="MacOS";
        bool widgets=full && id=="MacOS";
        bool tall=full && id is "Ocean" or "Forest" or "MacOSDark" or "Cherry";
        bool memoryPanel=full && id is "LumaDark" or "Midnight" or "Rose" or "MacOSAuto";
        bool lens=id.StartsWith("MacOS",StringComparison.Ordinal);
        static Visibility Show(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
        CpuNormal.Visibility=Show(!studio);
        RamNormal.Visibility=Show(!memoryPanel);
        CpuWide.Visibility=Show(studio);
        RamWide.Visibility=Show(memoryPanel);
        Instrument.Visibility=Show(id!="LumaDark");
        Readout.Visibility=Show(id=="LumaDark");
        Plot.Height=id=="LumaDark"?98:128;
        MemoryTicks.Visibility=Show(id!="Rose");
        RamWide.VerticalAlignment=VerticalAlignment.Center;
        GpuNormal.Visibility=Show(columns==1);
        GpuStrip.Visibility=Show(columns>=2);
        GpuCard.MinHeight=columns>=2 ? 136 : 220;
        CpuChartBox.Height=widgets?89:33;
        ChipBadge.Visibility=Show(full && lens);
        CpuBrand.FontSize=lens?14:22;
        CpuFamily.FontSize=lens?23:28;
        Grid.SetRowSpan(CpuCard,widgets || tall?2:1);
        Dial.Show(_live?.Cpu);
        if (IsLoaded) DrawHistory(DateTimeOffset.UtcNow);
        Cards.ColumnDefinitions.Clear();
        Cards.RowDefinitions.Clear();
        for (int c = 0; c < columns; c++)
            Cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        (int Row, int Col, int Span)[] layout = columns switch
        {
            // Brand, RAM, board, CPU, GPU, disks, power, network.
            12 when id=="Midnight" => [(1,0,3),(0,8,4),(1,3,5),(0,0,8),(1,8,4),(2,3,5),(2,0,3),(2,8,4)],
            12 when id=="Ocean" => [(0,0,4),(1,0,4),(3,0,5),(0,4,8),(2,0,6),(3,5,7),(2,6,2),(2,8,4)],
            12 when id=="Forest" => [(2,0,3),(0,8,4),(1,8,4),(0,0,8),(2,3,6),(3,4,8),(2,9,3),(3,0,4)],
            12 when id=="Rose" => [(1,9,3),(0,0,4),(1,4,5),(0,4,8),(1,0,4),(2,0,5),(2,9,3),(2,5,4)],
            12 when id=="Cherry" => [(2,9,3),(1,0,4),(3,7,5),(0,4,8),(2,4,5),(3,0,7),(0,0,4),(2,0,4)],
            12 when id=="MacOSDark" => [(0,8,4),(2,0,3),(2,3,6),(0,0,8),(1,8,4),(3,0,7),(2,9,3),(3,7,5)],
            12 when id=="MacOSAuto" => [(0,0,3),(1,0,4),(0,3,6),(1,4,8),(2,0,5),(2,5,4),(0,9,3),(2,9,3)],
            12 when widgets => [(0,6,3),(0,9,3),(2,0,5),(0,0,6),(1,6,6),(3,0,12),(2,5,3),(2,8,4)],
            12 => [(1,0,2),(0,8,4),(1,2,5),(0,0,8),(1,7,5),(2,0,5),(2,5,3),(2,8,4)],
            2 when id is "Ocean" or "Cherry" or "Rose" => [(0,0,1),(0,1,1),(2,0,1),(1,0,2),(2,1,1),(4,0,2),(3,0,1),(3,1,1)],
            2 => [(1,0,1),(1,1,1),(2,1,1),(0,0,2),(2,0,1),(3,0,2),(4,0,1),(4,1,1)],
            _ => Enumerable.Range(0, Cards.Children.Count).Select(i => (i, 0, 1)).ToArray()
        };
        for (int r = 0; r <= layout.Max(p => p.Row); r++)
            Cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < Cards.Children.Count; i++)
        {
            var position = layout[i];
            Grid.SetRow(Cards.Children[i], position.Row);
            Grid.SetColumn(Cards.Children[i], position.Col);
            Grid.SetColumnSpan(Cards.Children[i], position.Span);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _owner = Window.GetWindow(this);
        if (_owner is not null)
        {
            _owner.Closed += OnOwnerClosed;
            _owner.StateChanged += OnOwnerStateChanged;
            _owner.IsVisibleChanged += OnVisibilityChanged;
        }
        UpdateRunning();
    }

    private void OnOwnerClosed(object? sender, EventArgs e)
    {
        StopHardware();
        // Let the background pipe close and remove its temporary image before WPF exits.
        _hardwareWorker?.Wait(TimeSpan.FromSeconds(2));
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Stop();
        StopHardware();
        if (_owner is not null)
        {
            _owner.Closed -= OnOwnerClosed;
            _owner.StateChanged -= OnOwnerStateChanged;
            _owner.IsVisibleChanged -= OnVisibilityChanged;
        }
        _owner = null;
    }

    private void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateRunning();
    private void OnOwnerStateChanged(object? sender, EventArgs e) => UpdateRunning();

    private void UpdateRunning()
    {
        if (!IsLoaded || !IsVisible || _owner is not { IsVisible: true } || _owner.WindowState == WindowState.Minimized || Dispatcher.HasShutdownStarted)
        { Stop(); return; }
        if (_timer.IsEnabled) return;
        _live = null;
        Volatile.Write(ref _latestLive, null);
        _firstDisplayTick = 0;
        _displayCount = 0;
        _lastDisplayedSample = 0;
        _lastPerfSequence = 0;
        _nextDetails = DateTimeOffset.MinValue;
        _nextStorage = DateTimeOffset.MinValue;
        _nextNetwork = DateTimeOffset.MinValue;
        _previousNetwork = null;
        _down = _up = null;
        CpuHistory.Data = NetworkDownHistory.Data = NetworkUpHistory.Data = Geometry.Empty;
        Set(NetworkDown, null); Set(NetworkUp, null);
        _nextTweaks = DateTimeOffset.MinValue;
        // The dashboard stays loaded across navigation. Never re-prompt after a denial or manual stop.
        if (!_hardwareAutoStartAttempted)
        {
            _hardwareAutoStartAttempted = true;
            StartHardware(automatic: true);
        }
        _timer.Start();
        if (GpuChoice.ItemsSource == null) _ = LoadSelectors();
        Tick(this, EventArgs.Empty);
    }

    private void Stop()
    {
        if (!_timer.IsEnabled) return;
        _timer.Stop();
        _generation++;
        _samplingStop?.Cancel();
        _live = null;
        Volatile.Write(ref _latestLive, null);
        // An in-flight short read may finish. Wait for it before starting a new generation.
    }

    private void EnsureSamplingWorker()
    {
        if (_samplingWorker is { IsCompleted: false }) return;
        if (_samplingWorker is { IsFaulted: true }) _ = _samplingWorker.Exception;
        _samplingStop?.Dispose();
        var cts = new CancellationTokenSource();
        _samplingStop = cts;
        long generation = _generation;
        _samplingWorker = Task.Run(() => SampleContinuouslyAsync(generation, cts.Token));
    }

    private async Task SampleContinuouslyAsync(long generation, CancellationToken token)
    {
        var sampler = new SystemDashboardSampler();
        using var performanceCounters = new DashboardPerformanceCounters();
        DashboardPerformance performance = new(null, null, null, null);
        using var performanceTimer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        Task<bool>? nextPerformance = null;
        using var sampleTimer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        int count = 0;
        long first = 0;
        DashboardAdapter.Gpu? adapter = null;
        DateTimeOffset utc = default;
        try
        {
            do
            {
                token.ThrowIfCancellationRequested();
                // Keep the one-second cadence independent of PDH collection time.
                if (nextPerformance is null || nextPerformance.IsCompletedSuccessfully)
                {
                    DashboardInventory? inventory = InventoryProbe.Value.IsCompletedSuccessfully ? InventoryProbe.Value.Result : null;
                    adapter = Volatile.Read(ref _selectedGpu);
                    performance = performanceCounters.Sample(adapter?.High ?? inventory?.GpuLuidHigh, adapter?.Low ?? inventory?.GpuLuidLow);
                    utc = DateTimeOffset.UtcNow;
                    nextPerformance = performanceTimer.WaitForNextTickAsync().AsTask();
                }
                DashboardLive sample = sampler.ReadLive(performance);
                long timestamp = Stopwatch.GetTimestamp();
                if (++count == 1) first = timestamp;
                double mean = count > 1 ? Stopwatch.GetElapsedTime(first, timestamp).TotalMilliseconds / (count - 1) : 0;
                if (token.IsCancellationRequested) return;
                // Latest-value publication, never an ever-growing queue of UI updates.
                Volatile.Write(ref _latestLive, new LiveEnvelope(generation, sample, count, mean, adapter, utc));
            }
            while (await sampleTimer.WaitForNextTickAsync(token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private (ulong? Free, ulong? Total, string Culture)? _memoryKey;

    private void Tick(object? sender, EventArgs e)
    {
        if (!_timer.IsEnabled) return;
        EnsureSamplingWorker();
        var now = DateTimeOffset.UtcNow;
        Task<DashboardInventory> inventoryTask = InventoryProbe.Value;
        DashboardInventory? inventory = inventoryTask.IsCompletedSuccessfully ? inventoryTask.Result : null;
        if (inventoryTask.IsFaulted) _ = inventoryTask.Exception;
        var chosen = _selectedGpu;
        bool refresh = now >= _nextDetails;
        LiveEnvelope? envelope = Volatile.Read(ref _latestLive);
        if (envelope is { } current && current.Generation == _generation)
        {
            _live = current.Adapter == chosen ? current.Sample : current.Sample with
                { Performance = current.Sample.Performance with { Gpu = null, GpuMemoryUsed = null } };
            if (current.Count != _lastDisplayedSample)
            {
                _lastDisplayedSample = current.Count;
                if (current.Sample.Performance.Sequence != _lastPerfSequence)
                {
                    refresh = true;
                    _lastPerfSequence = current.Sample.Performance.Sequence;
                    double? ram = _live.TotalRam is ulong t && _live.AvailableRam is ulong a ? DashboardMetrics.UsedPercent(t,a) : null;
                    _history.Add(new(current.Utc,_live.Cpu,_live.Performance.Gpu,ram,_down,_up));
                    Dial.Show(_live.Cpu);
                    CpuArc.Data = Gauge(_live.Cpu);
                    GpuArc.Data = Gauge(_live.Performance.Gpu);
                    DrawHistory(now);
                    UpdateDiskHealth(now);
                }
                if (++_displayCount == 1) _firstDisplayTick = Stopwatch.GetTimestamp();
                if (!_pulseReported && current.Sample.Performance.Sequence >= 2 && current.Count >= 10 && _displayCount >= 2 &&
                    inventoryTask.IsCompleted && DataContext is MainViewModel pulseVm)
                {
                    _pulseReported = true;
                    double displayMean = Stopwatch.GetElapsedTime(_firstDisplayTick).TotalMilliseconds / (_displayCount - 1);
                    pulseVm.ReportDashboardPulse(current.Count, current.SampleMeanMs, _displayCount, displayMean,
                        _live.Cpu.HasValue, _live.TotalRam.HasValue, inventory is not null);
                }
            }
        }
        if (refresh)
        {
            _nextDetails = now.AddSeconds(1.25);
            RenderDetails(inventory,chosen);
            UpdateHardware();
        }
        var memoryKey = (_live?.AvailableRam, _live?.TotalRam, System.Globalization.CultureInfo.CurrentCulture.Name);
        if (_memoryKey != memoryKey)
        {
            _memoryKey = memoryKey;
            Set(MemoryFree, Bytes(_live?.AvailableRam));
            Set(MemoryUsed, _live is { TotalRam: ulong ramTotal, AvailableRam: ulong ramAvailable } && ramAvailable <= ramTotal
                ? Bytes(ramTotal - ramAvailable) : null);
            double? memoryUsed = _live is { TotalRam: ulong total, AvailableRam: ulong available }
                ? DashboardMetrics.UsedPercent(total, available) : null;
            Set(MemoryLoad, Percent(memoryUsed));
            MemoryBar.Visibility = memoryUsed.HasValue ? Visibility.Visible : Visibility.Hidden;
            // Avoid invalidating the visual for differences below the displayed precision.
            double scale = Math.Round(memoryUsed ?? 0,1) / 100;
            if (MemoryFill.ScaleX != scale) MemoryFill.ScaleX = scale;
        }

        if (_pendingStorage is { IsCompleted: true } completedStorage)
        {
            if (completedStorage.IsCompletedSuccessfully) UpdateStorageRows(completedStorage.Result);
            else { _ = completedStorage.Exception; UpdateStorageRows([]); }
            _pendingStorage = null;
        }
        if (_pendingStorage is null && now >= _nextStorage)
        {
            _nextStorage = now.AddSeconds(5);
            _pendingStorage = Task.Run(SystemDashboardSampler.ReadStorage);
        }
        UpdateNetwork(now);

        if (now >= _nextTweaks)
        {
            _nextTweaks = now.AddSeconds(1);
            if (DataContext is MainViewModel vm)
            {
                int totalTweaks = 0, checkedCount = 0, applied = 0;
                foreach (var group in new[] { vm.TweakerPrivacyItems, vm.TweakerSystemItems, vm.TweakerContextItems,
                    vm.TweakerAppearanceItems, vm.TweakerDangerousItems })
                {
                    totalTweaks += group.Count;
                    foreach (var item in group)
                    {
                        if (item.IsApplied.HasValue) checkedCount++;
                        if (item.IsApplied == true) applied++;
                    }
                }
                Set(TweaksTotal, totalTweaks.ToString());
                Set(TweaksActive, checkedCount == 0 ? "— / 0" : $"{applied} / {checkedCount}");
            }
            else { Set(TweaksTotal, null); Set(TweaksActive, null); }
        }
    }

    private DateTimeOffset _nextDetails;
    private void RenderDetails(DashboardInventory? inventory, DashboardAdapter.Gpu? chosen)
    {
        Set(CpuModel, inventory?.Cpu);
        string? cpu = inventory?.Cpu;
        Set(CpuBrand, cpu?.Contains("AMD", StringComparison.OrdinalIgnoreCase) == true ? "AMD" :
            cpu?.Contains("Intel", StringComparison.OrdinalIgnoreCase) == true ? "INTEL" : "CPU");
        Set(CpuFamily, cpu?.Contains("Ryzen", StringComparison.OrdinalIgnoreCase) == true ? "RYZEN" :
            cpu?.Contains("Core", StringComparison.OrdinalIgnoreCase) == true ? "CORE" :
            cpu?.Contains("Xeon", StringComparison.OrdinalIgnoreCase) == true ? "XEON" : null);
        Set(CpuCores, inventory is null ? null : $"{Count(inventory.Cores)} / {Count(inventory.Threads)}");
        ulong? capacity = chosen?.Memory ?? inventory?.DedicatedVram;
        Set(GpuModel, chosen?.Name ?? inventory?.Gpu);

        Set(MemoryType, inventory?.MemoryType);
        Set(WindowsName, inventory?.Windows);
        Set(WindowsVersion, inventory?.Version);
        Set(BoardModel, inventory?.Board);
        Set(BiosVersion, inventory?.Bios);
        Set(Chipset, inventory?.Chipset);
        Chipset.ToolTip = LocalizationService.Translate(inventory?.Chipset is null
            ? "Чипсет не распознан по PCI ID." : "Чипсет определён по PCI ID контроллера LPC.");
        FrameRate.ToolTip = LocalizationService.Translate("LTK не отслеживает кадры отдельных приложений.");

        Set(CpuLoad, Percent(_live?.Cpu));
        Set(CpuClock, _live?.Performance.CpuClockMhz is double mhz ? $"{mhz:0} MHz" : null);
        Set(GpuLoad, Percent(_live?.Performance.Gpu));
        bool warming = _lastPerfSequence < 2;
        CpuLoad.ToolTip = LocalizationService.Translate(_live?.Cpu.HasValue == true
            ? "Processor Utility за секунду, до 100%. Интервалы замера могут отличаться от Диспетчера задач."
            : warming ? "Ожидание второй пробы" : "Windows не вернула Processor Utility.");
        CpuClock.ToolTip = LocalizationService.Translate(_live?.Performance.CpuClockMhz.HasValue == true
            ? "Частота по счётчику Windows Processor Frequency" : "Windows не вернула частоту процессора.");
        GpuLoad.ToolTip = LocalizationService.Translate(_live?.Performance.Gpu.HasValue == true
            ? "Самый загруженный движок выбранного GPU"
            : warming ? "Ожидание второй пробы" : "Windows не вернула загрузку для этого GPU. Другие адаптеры исключены.");

        if (_live?.Performance.GpuMemoryUsed is double usedBytes && usedBytes < ulong.MaxValue)
            Set(GpuMemory, $"{Bytes((ulong)usedBytes)} / {Bytes(capacity)}");
        else Set(GpuMemory, capacity is > 0 ? $"— / {Bytes(capacity)}" : null);
        GpuMemory.ToolTip = LocalizationService.Translate(_live?.Performance.GpuMemoryUsed.HasValue == true
            ? "Выделенная видеопамять" : "Занятый объём недоступен. После дроби указан объём выделенной памяти по DXGI.");
        MemoryLoad.ToolTip = MemoryUsed.ToolTip = MemoryFree.ToolTip = LocalizationService.Translate(_live?.TotalRam is > 0 && _live.AvailableRam.HasValue
            ? "Физическая память Windows. Занято = всего − доступно." : "Windows не вернула данные физической памяти.");
    }

    private void UpdateStorageRows(IReadOnlyList<DashboardStorage> volumes)
    {
        StorageRows.Children.Clear();
        foreach (var volume in volumes)
        {
            var row = new Grid { Margin = new Thickness(0, 1, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(65) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new TextBlock { Text = volume.Volume, Style = (Style)FindResource("Value"), ToolTip = volume.Volume };
            var size = new TextBlock { Text = Bytes(volume.Total), Style = (Style)FindResource("Label"), Margin = new Thickness(7, 0, 0, 0) };
            var track = new Border { Height = 8, ClipToBounds = true, CornerRadius = new CornerRadius(4),
                VerticalAlignment = VerticalAlignment.Center };
            track.SetResourceReference(Border.BackgroundProperty, "BrushSurfacePressed");
            double? used = volume is { Total: ulong total, Available: ulong free } ? DashboardMetrics.UsedPercent(total, free) : null;
            if (used is double percent)
            {
                var fill = new Border { RenderTransform = new ScaleTransform(percent / 100, 1), RenderTransformOrigin = new Point(0, 0) };
                fill.SetResourceReference(Border.BackgroundProperty, "BrushAccentGradient");
                track.Child = fill;
                track.ToolTip = $"{percent:0.0}%";
            }
            else track.Visibility = Visibility.Hidden;
            Grid.SetColumn(track, 1); Grid.SetColumn(size, 2);
            row.Children.Add(label); row.Children.Add(track); row.Children.Add(size);
            StorageRows.Children.Add(row);
        }
        if (volumes.Count == 0)
            StorageRows.Children.Add(new TextBlock { Text = "—", ToolTip = LocalizationService.Translate("Нет доступных томов с известным размером."), Style = (Style)FindResource("Value") });
    }

    private bool _installerBusy;

    private async void ToggleHardwareSensors(object sender, RoutedEventArgs e)
    {
        if (_installerBusy) return;
        if (_hardwareStop is { IsCancellationRequested: false } && _hardwareWorker is { IsCompleted: false })
        {
            StopHardware();
            return;
        }
        if (!DashboardHardwareSensors.DriverInstalled)
        {
            await OfferPawnIoInstallAsync();
            return;
        }
        StartHardware(automatic: false);
    }

    private async Task OfferPawnIoInstallAsync()
    {
        if (_installerBusy || _owner is null) return;
        var choice = MessageBox.Show(_owner, LocalizationService.Translate("PawnIO 2.2.0 нужен для температур, напряжений и других аппаратных датчиков. Установка меняет Windows на этом ПК и требует прав администратора. Да — использовать официальный установщик рядом с LTK, если он имеется, иначе скачать. Нет — выбрать установщик с флешки или диска. Отмена — не устанавливать. В установщике оставьте официальную подписанную версию."),
            LocalizationService.Translate("Аппаратные датчики"), MessageBoxButton.YesNoCancel,
            MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (choice is not (MessageBoxResult.Yes or MessageBoxResult.No)) return;
        string? path = null;
        if (choice == MessageBoxResult.Yes)
        {
            string local = System.IO.Path.Combine(AppContext.BaseDirectory, "PawnIO_setup.exe");
            if (System.IO.File.Exists(local)) path = local;
        }
        if (choice == MessageBoxResult.No)
        {
            var picker = new Microsoft.Win32.OpenFileDialog
            {
                Title = LocalizationService.Translate("Установщик PawnIO (PawnIO_setup.exe)"),
                Filter = "PawnIO setup (*.exe)|*.exe", CheckFileExists = true,
                InitialDirectory = AppContext.BaseDirectory
            };
            if (picker.ShowDialog(_owner) != true) return;
            path = picker.FileName;
        }
        _installerBusy = true;
        SensorToggle.IsEnabled = false;
        string status = LocalizationService.Translate("Не удалось установить PawnIO. Проверьте цифровую подпись, доступ и результат установки.");
        try
        {
            HardwareStatus.Text = LocalizationService.Translate("Подготовка PawnIO...");
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var bytes = await PawnIoInstaller.ReadAsync(path, timeout.Token);
            if (!IsLoaded || _owner is null || Dispatcher.HasShutdownStarted) return;
            if (DashboardHardwareSensors.DriverInstalled) { StartHardware(automatic: false); return; }
            HardwareStatus.Text = LocalizationService.Translate("Подтвердите UAC и завершите установку PawnIO");
            int result = await PawnIoInstaller.InstallAsync(bytes);
            if (result == 3010) status = LocalizationService.Translate("PawnIO требует перезагрузки Windows");
            else if (result == 0 && DashboardHardwareSensors.DriverInstalled)
            {
                if (IsLoaded && _owner is not null && !Dispatcher.HasShutdownStarted) StartHardware(automatic: false);
                return;
            }
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { status = LocalizationService.Translate("Установка PawnIO отменена"); }
        catch (Exception ex) when (ex is System.IO.InvalidDataException or System.IO.EndOfStreamException) { status = LocalizationService.Translate("Установщик не совпадает с официальным PawnIO 2.2.0. Файл не запущен."); }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or OperationCanceledException) { status = LocalizationService.Translate("Не удалось получить установщик. Выберите официальный файл с диска."); }
        catch (Exception) { }
        finally
        {
            _installerBusy = false;
            SensorToggle.IsEnabled = true;
        }
        HardwareStatus.Text = status;
        SensorToggle.Content = DashboardHardwareSensors.DriverInstalled
            ? LocalizationService.Translate("Аппаратные датчики") : LocalizationService.Translate("Установить PawnIO");
        SetHardwareReadings(null);
        if (IsLoaded && _owner is not null && !Dispatcher.HasShutdownStarted)
            MessageBox.Show(_owner, status, LocalizationService.Translate("Аппаратные датчики"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void StartHardware(bool automatic)
    {
        if (_hardwareWorker is { IsCompleted: false }) return;
        if (!DashboardHardwareSensors.DriverInstalled)
        {
            SensorToggle.Content = LocalizationService.Translate("Установить PawnIO");
            HardwareStatus.Text = LocalizationService.Translate("PawnIO не установлен");
            SetHardwareReadings(null);
            return;
        }
        _hardwareStop?.Dispose();
        var cts = new CancellationTokenSource();
        _hardwareStop = cts;
        long generation = ++_hardwareGeneration;
        Volatile.Write(ref _hardwareLatest, null);
        SensorToggle.Content = LocalizationService.Translate("Остановить датчики");
        HardwareStatus.Text = LocalizationService.Translate("Чтение датчиков...");
        SetHardwareReadings(null);
        _hardwareWorker = Task.Run(() => SampleHardwareAsync(generation, cts.Token));
    }

    private void StopHardware()
    {
        if (_hardwareStop is null || _hardwareStop.IsCancellationRequested) return;
        _hardwareGeneration++;
        _hardwareStop.Cancel();
        Volatile.Write(ref _hardwareLatest, null);
        SensorToggle.Content = LocalizationService.Translate("Аппаратные датчики");
        HardwareStatus.Text = LocalizationService.Translate("Датчики выключены");
        SetHardwareReadings(null);
    }

    private async Task SampleHardwareAsync(long generation, CancellationToken token)
    {
        try
        {
            using var provider = new DashboardHardwareSensors();
            token.ThrowIfCancellationRequested();
            try { provider.Open(); }
            catch (DashboardHardwareSensors.PawnAccessDeniedException)
            {
                await DashboardSensorSession.RunAsync(data =>
                    Volatile.Write(ref _hardwareLatest, new HardwareEnvelope(generation, data, null, Stopwatch.GetTimestamp())),
                    token).ConfigureAwait(false);
                return;
            }
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            do
            {
                token.ThrowIfCancellationRequested();
                DashboardInventory? inventory = InventoryProbe.Value.IsCompletedSuccessfully ? InventoryProbe.Value.Result : null;
                var readings = provider.Read(inventory?.Gpu);
                if (token.IsCancellationRequested) return;
                Volatile.Write(ref _hardwareLatest, new HardwareEnvelope(generation, readings, null, Stopwatch.GetTimestamp()));
            }
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
                Volatile.Write(ref _hardwareLatest, new HardwareEnvelope(generation, null,
                    ex switch
                    {
                        System.ComponentModel.Win32Exception { NativeErrorCode: 1223 } => "Запуск LTK.Sensors отменён",
                        UnauthorizedAccessException => "Нет доступа к PawnIO",
                        _ => "Датчики недоступны"
                    },
                    Stopwatch.GetTimestamp()));
        }
    }

    private void UpdateHardware()
    {
        var latest = Volatile.Read(ref _hardwareLatest);
        if (latest?.Generation != _hardwareGeneration) return;
        if (latest.Error is string error)
        {
            SensorToggle.Content = LocalizationService.Translate("Аппаратные датчики");
            HardwareStatus.Text = LocalizationService.Translate(error);
            SetHardwareReadings(null);
            return;
        }
        var values = Stopwatch.GetElapsedTime(latest.Timestamp).TotalSeconds <= 5 ? latest.Data : null;
        HardwareStatus.Text = LocalizationService.Translate(values?.HasReadings == true ? "Датчики активны" : "Датчики недоступны");
        SetHardwareReadings(values);
    }

    private void SetHardwareReadings(DashboardHardwareReadings? values)
    {
        string missing = values is null ? HardwareStatus.Text
            : LocalizationService.Translate("Нет однозначного показания этого датчика.");
        void Sensor(TextBlock field, string? value)
        {
            Set(field, value);
            field.ToolTip = value is null ? (values is null ? missing :
                field == CpuFan || field == GpuFan
                    ? (LocalizationService.IsEnglish ? "No identified fan RPM sensor." : "Не найден однозначный датчик оборотов вентилятора.")
                    : field == BoardTemperature
                    ? (LocalizationService.IsEnglish ? "No motherboard temperature sensor reported." : "Плата не сообщила температуру.")
                    : missing)
                : field == CpuVoltage ? LocalizationService.Translate("Напряжение ядра по данным LibreHardwareMonitor. На Intel это оценка по регистру процессора.")
                : field == CpuFan || field == BoardTemperature ? "LibreHardwareMonitor / HP BIOS"
                : "LibreHardwareMonitor";
        }

        Sensor(CpuTemperature, SensorText(values?.CpuTemperature, "°C"));
        Sensor(CpuFan, SensorText(values?.CpuFan, "RPM"));
        Sensor(CpuVoltage, SensorText(values?.CpuVoltage, "V", "0.000"));
        Sensor(CpuPower, SensorText(values?.CpuPower, "W", "0.0"));
        Sensor(BoardTemperature, SensorText(values?.BoardTemperature, "°C"));
        if (GpuChoice.SelectedIndex > 0)
        {
            missing = T("Аппаратные датчики привязаны к первому GPU.","Hardware readings belong to the first GPU.");
            values = values is null ? null : values with
                { GpuTemperature = null, GpuClock = null, GpuFan = null, GpuVoltage = null, GpuPower = null };
        }
        Sensor(GpuTemperature, SensorText(values?.GpuTemperature, "°C"));
        Sensor(GpuClock, SensorText(values?.GpuClock, "MHz"));
        Sensor(GpuFan, SensorText(values?.GpuFan, "RPM"));
        Sensor(GpuVoltage, SensorText(values?.GpuVoltage, "V", "0.000"));
        Sensor(GpuPower, SensorText(values?.GpuPower, "W", "0.0"));

    }

    private static string? SensorText(double? value, string unit, string format = "0")
        => value.HasValue ? $"{value.Value.ToString(format)} {unit}" : null;

    private void UpdateNetwork(DateTimeOffset now)
    {
        if (_pendingNetwork is { IsCompleted: true } pending)
        {
            DashboardNetwork? sample = pending.IsCompletedSuccessfully ? pending.Result : null;
            if (pending.IsFaulted) _ = pending.Exception;
            _pendingNetwork = null;
            double? down = null, up = null;
            if (sample is { Interfaces.Length: > 0 } current && _previousNetwork is { } previous &&
                current.Interfaces == previous.Interfaces && current.Timestamp > previous.Timestamp)
            {
                double elapsed = Stopwatch.GetElapsedTime(previous.Timestamp, current.Timestamp).TotalSeconds;
                if (elapsed <= 5)
                {
                    down = DashboardMetrics.Rate(previous.Receive, current.Receive, elapsed);
                    up = DashboardMetrics.Rate(previous.Send, current.Send, elapsed);
                }
            }
            _previousNetwork = sample;
            Set(NetworkDown, RateText(down)); Set(NetworkUp, RateText(up));
            string rateHint = LocalizationService.Translate("Нужны два замера на тех же активных сетевых интерфейсах.");
            NetworkDown.ToolTip = down.HasValue ? null : rateHint;
            NetworkUp.ToolTip = up.HasValue ? null : rateHint;
            Set(ProcessCount, Count(sample?.Processes));
            _down = down;
            _up = up;
        }
        if (_pendingNetwork is null && now >= _nextNetwork)
        {
            _nextNetwork = now.AddSeconds(1);
            string? adapter = _adapterId;
            _pendingNetwork = Task.Run(() => SystemDashboardSampler.ReadNetwork(adapter));
        }
    }

    private static string? RateText(double? bytes)
        => bytes is double value ? value >= 1_048_576 ? $"{value / 1_048_576:0.0} MiB/s" : $"{value / 1024:0.0} KiB/s" : null;

    private static Geometry Gauge(double? value)
    {
        if (value is not double p || p <= 0) return Geometry.Empty;
        double sweep = Math.Clamp(p, 0, 100) * 2.6;
        static Point Position(double angle)
        {
            double r = angle * Math.PI / 180;
            return new Point(55 + 47 * Math.Cos(r), 59 + 47 * Math.Sin(r));
        }
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(Position(140), false, false);
            ctx.ArcTo(Position(140 + sweep), new Size(47, 47), 0, sweep > 180, SweepDirection.Clockwise, true, false);
        }
        g.Freeze(); return g;
    }

    private static string Count(int? value) => value?.ToString() ?? "—";
    private static string Bytes(ulong? value) => value is { } bytes ? $"{bytes / (1024d * 1024 * 1024):0.00} GiB" : "—";
    private static string Percent(double? value) => value is { } p ? $"{p:0.0}%" : "—";
    private static void Set(TextBlock target, string? value)
    {
        string next = string.IsNullOrWhiteSpace(value) ? "—" : value;
        if (target.Text != next) target.Text = next;
    }
}
