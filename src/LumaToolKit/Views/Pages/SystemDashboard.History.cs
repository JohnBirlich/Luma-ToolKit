using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;

namespace LumaToolKit.Views.Pages;

public partial class SystemDashboard
{
    private static string T(string ru,string en) => LocalizationService.IsEnglish ? en : ru;
    private sealed record Adapter(string? Id,string Name)
    {
        public override string ToString() => Name;
    }

    private bool _intervalsEnglish;
    private void LocalizeIntervals()
    {
        _intervalsEnglish = LocalizationService.IsEnglish;
        int selected = Math.Max(0,Duration.SelectedIndex);
        Duration.ItemsSource = new[] { T("1 мин","1 min"), T("5 мин","5 min"), T("15 мин","15 min") };
        Duration.SelectedIndex = selected;
    }

    private async Task LoadSelectors()
    {
        GpuChoice.ItemsSource = await Task.Run(DashboardAdapter.Enumerate);
        GpuChoice.SelectedIndex = 0;
        var list = new List<Adapter>{new(null,T("Все сети","All networks"))};
        try
        {
            list.AddRange(await Task.Run(()=>NetworkInterface.GetAllNetworkInterfaces()
                .Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType is not
                    (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Select(n=>new Adapter(n.Id,n.Name)).ToArray()));
        }
        catch (NetworkInformationException) { }
        NetworkChoice.ItemsSource = list;
        NetworkChoice.SelectedIndex = 0;
    }

    private void ChangeInterval(object sender,SelectionChangedEventArgs e)
    {
        _seconds = Duration.SelectedIndex switch { 1=>300,2=>900,_=>60 };
        DrawHistory(DateTimeOffset.UtcNow);
    }

    private void ChangeGpu(object sender,SelectionChangedEventArgs e)
    {
        Volatile.Write(ref _selectedGpu,GpuChoice.SelectedItem as DashboardAdapter.Gpu);
        _nextDetails = DateTimeOffset.MinValue;
        GpuArc.Data = Geometry.Empty;
        _history.Clear();
        SetHardwareReadings(null);
    }

    private void ChangeNetwork(object sender,SelectionChangedEventArgs e)
    {
        _adapterId = (NetworkChoice.SelectedItem as Adapter)?.Id;
        _previousNetwork = null;
        _pendingNetwork = null;
        _down = _up = null;
        _history.Clear();
    }

    private void UpdateDiskHealth(DateTimeOffset now)
    {
        if (_intervalsEnglish != LocalizationService.IsEnglish)
        {
            LocalizeIntervals();
            if (NetworkChoice.ItemsSource is List<Adapter> adapters && adapters.Count > 0)
            {
                adapters[0] = new(null,T("Все сети","All networks"));
                NetworkChoice.Items.Refresh();
            }
        }
        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        Uptime.Text = T("В работе ","Uptime ")+(int)up.TotalDays+T(" дн. ","d ")+$"{up:hh\\:mm}";
        if (_diskProbe is {IsCompleted:true} result)
        {
            _diskProbe = null;
            var rows = result.IsCompletedSuccessfully ? result.Result : [];
            if (result.IsFaulted) _ = result.Exception;
            DiskHealth.Text = T("Физические диски  •  ","Physical disks  •  ") + (rows.Length == 0 ? "—" :
                string.Join("    /    ",rows.Select(d => d.Model+"   "+(d.Health switch
                    {0=>T("Исправен","Healthy"),1=>T("Внимание","Warning"),2=>T("Ошибка","Unhealthy"),_=>"—"})+
                    "   "+(d.Celsius is int t ? $"{t} °C" : "— °C"))));
            DiskHealth.ToolTip = T("Состояние по Windows Storage. Прочерк означает, что драйвер или права доступа не позволяют прочитать значение.",
                "Windows Storage health. A dash indicates missing driver data or insufficient access.");
        }
        if (_diskProbe == null && now >= _nextDisk)
        {
            _nextDisk = now.AddMinutes(2);
            _diskProbe = Task.Run(DashboardDisks.Read);
        }
    }

    private void DrawHistory(DateTimeOffset now)
    {
        var points = _history.Since(now,_seconds);
        var cpu = points.Where(p=>p.Cpu.HasValue).Select(p=>p.Cpu!.Value).ToArray();
        Statistics.Text = cpu.Length == 0 ? T("История нагрузки","Usage history") :
            T("ЦП  •  мин / сред / макс   ","CPU  •  min / avg / max   ")+$"{cpu.Min():0.0} / {cpu.Average():0.0} / {cpu.Max():0.0}%";
        double peak = Math.Max(1024,points.Select(p=>Math.Max(p.Received??0,p.Sent??0)).DefaultIfEmpty().Max());
        CpuHistory.Data = Chart(p=>p.Cpu,100);
        if (CpuWide.Visibility==Visibility.Visible)
        {
            string key=(string)GetValue(LayoutKeyProperty);
            bool columns=key is "Forest" or "Cherry";
            PlotLine.Visibility=columns?Visibility.Collapsed:Visibility.Visible;
            HistoryShade.Data=Chart(p=>p.Cpu,100,true,columns);
        }
        NetworkDownHistory.Data = Chart(p=>p.Received,peak);
        NetworkUpHistory.Data = Chart(p=>p.Sent,peak);

        Geometry Chart(Func<MetricPoint,double?> select,double max,bool shade=false,bool columns=false)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                DateTimeOffset? previous = null;
                double lastX=0;
                foreach (var point in points)
                {
                    if (select(point) is not double value)
                    {
                        if (shade && previous!=null) ctx.LineTo(new Point(lastX,40),false,false);
                        previous=null;
                        continue;
                    }
                    var p = new Point(99 - 98 * (now-point.Utc).TotalSeconds/_seconds,39 - 38*Math.Clamp(value/max,0,1));
                    if (columns)
                    {
                        double half=36d/_seconds;
                        ctx.BeginFigure(new Point(p.X-half,39),true,true);
                        ctx.LineTo(new Point(p.X-half,p.Y),false,false);
                        ctx.LineTo(new Point(p.X+half,p.Y),false,false);
                        ctx.LineTo(new Point(p.X+half,39),false,false);
                        continue;
                    }
                    if (previous == null || (point.Utc-previous.Value).TotalSeconds>2.5)
                    {
                        if (shade && previous!=null) ctx.LineTo(new Point(lastX,40),false,false);
                        ctx.BeginFigure(shade?new Point(p.X,40):p,shade,shade);
                        if (shade) ctx.LineTo(p,false,false);
                    }
                    else ctx.LineTo(p,true,false);
                    previous = point.Utc;
                    lastX=p.X;
                }
                if (shade && previous!=null) ctx.LineTo(new Point(lastX,40),false,false);
            }
            g.Freeze();
            return g;
        }
    }

    private async void ExportHistory(object sender,RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.SaveFileDialog { Filter="CSV|*.csv|JSON|*.json",FileName="LTK-metrics" };
        if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
        var data = _history.Since(DateTimeOffset.UtcNow,_seconds);
        string file = picker.FileName;
        bool csv = picker.FilterIndex == 1;
        try { await Task.Run(()=>AtomicFileWriter.WriteAllText(file,MetricWindow.Export(data,csv))); }
        catch { MessageBox.Show(T("Не удалось записать файл","Could not write file")); }
    }
}
