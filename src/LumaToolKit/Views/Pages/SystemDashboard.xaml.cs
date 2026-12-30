using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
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
    private sealed record LiveEnvelope(long Generation, DashboardLive Sample, int Count, double SampleMeanMs);
    private long _generation;
    private CancellationTokenSource? _samplingStop;
    private Task? _samplingWorker;
    private LiveEnvelope? _latestLive;
    private Task<DashboardStorage>? _pendingStorage;
    private DashboardLive? _live;
    private DashboardStorage? _storage;
    private DateTimeOffset _nextStorage;
    private DateTimeOffset _nextTweaks;
    private long _firstDisplayTick;
    private int _displayCount;
    private int _lastDisplayedSample;
    private bool _pulseReported;

    public SystemDashboard()
    {
        InitializeComponent();
        _timer = new DispatcherTimer(DispatcherPriority.DataBind) { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += Tick;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += OnVisibilityChanged;
        SizeChanged += (_, e) => Cards.Columns = e.NewSize.Width < 550 ? 1 : e.NewSize.Width < 930 ? 2 : 3;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _owner = Window.GetWindow(this);
        if (_owner is not null)
        {
            _owner.StateChanged += OnOwnerStateChanged;
            _owner.IsVisibleChanged += OnVisibilityChanged;
        }
        UpdateRunning();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Stop();
        if (_owner is not null)
        {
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
        _nextStorage = DateTimeOffset.MinValue;
        _nextTweaks = DateTimeOffset.MinValue;
        _timer.Start();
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
        using var sampleTimer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        int count = 0;
        long first = 0;
        try
        {
            do
            {
                token.ThrowIfCancellationRequested();
                DashboardLive sample = sampler.ReadLive();
                long timestamp = Stopwatch.GetTimestamp();
                if (++count == 1) first = timestamp;
                double mean = count > 1 ? Stopwatch.GetElapsedTime(first, timestamp).TotalMilliseconds / (count - 1) : 0;
                if (token.IsCancellationRequested) return;
                // Latest-value publication, never an ever-growing queue of UI updates.
                Volatile.Write(ref _latestLive, new LiveEnvelope(generation, sample, count, mean));
            }
            while (await sampleTimer.WaitForNextTickAsync(token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void Tick(object? sender, EventArgs e)
    {
        if (!_timer.IsEnabled) return;
        EnsureSamplingWorker();
        var now = DateTimeOffset.UtcNow;
        Task<DashboardInventory> inventoryTask = InventoryProbe.Value;
        DashboardInventory? inventory = inventoryTask.IsCompletedSuccessfully ? inventoryTask.Result : null;
        if (inventoryTask.IsFaulted) _ = inventoryTask.Exception;
        Set(CpuModel, inventory?.Cpu);
        Set(CpuCores, inventory is null ? null : $"{Count(inventory.Cores)} / {Count(inventory.Threads)}");
        Set(GpuModel, inventory?.Gpu);
        Set(GpuMemory, Bytes(inventory?.DedicatedVram));
        Set(MemoryType, inventory?.MemoryType);
        Set(WindowsName, inventory?.Windows);
        Set(WindowsVersion, inventory?.Version);

        LiveEnvelope? envelope = Volatile.Read(ref _latestLive);
        if (envelope is { } current && current.Generation == _generation)
        {
            _live = current.Sample;
            if (current.Count != _lastDisplayedSample)
            {
                _lastDisplayedSample = current.Count;
                if (++_displayCount == 1) _firstDisplayTick = Stopwatch.GetTimestamp();
                if (!_pulseReported && current.Count >= 10 && _displayCount >= 2 &&
                    inventoryTask.IsCompleted && DataContext is MainViewModel pulseVm)
                {
                    _pulseReported = true;
                    double displayMean = Stopwatch.GetElapsedTime(_firstDisplayTick).TotalMilliseconds / (_displayCount - 1);
                    pulseVm.ReportDashboardPulse(current.Count, current.SampleMeanMs, _displayCount, displayMean,
                        _live.Cpu.HasValue, _live.TotalRam.HasValue, inventory is not null);
                }
            }
        }
        Set(CpuLoad, Percent(_live?.Cpu));
        Set(MemoryTotal, _live is null ? null : $"{Bytes(_live.TotalRam)} / {Bytes(_live.AvailableRam)}");
        double? memoryUsed = _live is { TotalRam: ulong total, AvailableRam: ulong available }
            ? DashboardMetrics.UsedPercent(total, available) : null;
        Set(MemoryLoad, Percent(memoryUsed));

        if (_pendingStorage is { IsCompleted: true } completedStorage)
        {
            if (completedStorage.IsCompletedSuccessfully) _storage = completedStorage.Result;
            else { _ = completedStorage.Exception; _storage = null; }
            _pendingStorage = null;
        }
        if (_pendingStorage is null && now >= _nextStorage)
        {
            _nextStorage = now.AddSeconds(3);
            _pendingStorage = Task.Run(SystemDashboardSampler.ReadStorage);
        }
        Set(SystemVolume, _storage?.Volume);
        Set(DiskSpace, _storage is null ? null : $"{Bytes(_storage.Available)} / {Bytes(_storage.Total)}");

        if (now >= _nextTweaks)
        {
            _nextTweaks = now.AddSeconds(1);
            if (DataContext is MainViewModel vm)
            {
                var tweaks = vm.TweakerPrivacyItems.Concat(vm.TweakerSystemItems).Concat(vm.TweakerContextItems)
                    .Concat(vm.TweakerAppearanceItems).Concat(vm.TweakerDangerousItems).ToArray();
                int checkedCount = tweaks.Count(t => t.IsApplied.HasValue);
                Set(TweaksTotal, tweaks.Length.ToString());
                Set(TweaksActive, checkedCount == 0 ? "— / 0" : $"{tweaks.Count(t => t.IsApplied == true)} / {checkedCount}");
            }
            else { Set(TweaksTotal, null); Set(TweaksActive, null); }
        }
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
