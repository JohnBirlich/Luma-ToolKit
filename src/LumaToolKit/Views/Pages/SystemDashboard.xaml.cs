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
    private SystemDashboardSampler? _sampler;
    private long _generation;
    private Task<(long Generation, DashboardLive Sample)>? _pendingLive;
    private Task<DashboardStorage>? _pendingStorage;
    private DashboardLive? _live;
    private DashboardStorage? _storage;
    private DateTimeOffset _nextStorage;
    private DateTimeOffset _nextTweaks;
    private long _firstSampleTick;
    private int _completedSamples;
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
        _sampler = new SystemDashboardSampler();
        _live = null;
        _firstSampleTick = 0;
        _completedSamples = 0;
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
        _sampler = null;
        _live = null;
        // An in-flight short read may finish; no new read starts while hidden.
        // Its old generation cannot publish or reuse its CPU delta after resume.
    }

    private void Tick(object? sender, EventArgs e)
    {
        if (!_timer.IsEnabled || _sampler is null) return;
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

        if (_pendingLive is { IsCompleted: true } completedLive)
        {
            if (completedLive.IsCompletedSuccessfully)
            {
                var result = completedLive.Result;
                if (result.Generation == _generation)
                {
                    _live = result.Sample;
                    if (++_completedSamples == 1) _firstSampleTick = Stopwatch.GetTimestamp();
                    if (!_pulseReported && _completedSamples >= 10 && inventoryTask.IsCompleted && DataContext is MainViewModel pulseVm)
                    {
                        _pulseReported = true;
                        double interval = Stopwatch.GetElapsedTime(_firstSampleTick).TotalMilliseconds / (_completedSamples - 1);
                        pulseVm.ReportDashboardPulse(_completedSamples, interval, _live.Cpu.HasValue,
                            _live.TotalRam.HasValue, inventory is not null);
                    }
                }
            }
            else { _ = completedLive.Exception; _live = null; }
            _pendingLive = null;
        }
        if (_pendingLive is null)
        {
            var sampler = _sampler;
            long generation = _generation;
            _pendingLive = Task.Run(() => (generation, sampler.ReadLive()));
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
