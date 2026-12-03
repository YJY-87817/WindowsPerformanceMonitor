using PerformanceMonitor.Application.Monitoring;
using PerformanceMonitor.Core.Enums;
using PerformanceMonitor.Core.Models;
using PerformanceMonitor.Core.Models.Alerts;
using PerformanceMonitor.Core.Models.Results;
using PerformanceMonitor.Core.Settings;
using PerformanceMonitor.Presentation.Text;
using PerformanceMonitor.Presentation.Trends;
using PerformanceMonitor.Presentation.ViewModels;

namespace PerformanceMonitor.Presentation.Tests;

public class ViewModelTests
{
    private readonly FakeSnapshots _snapshots = new();
    private readonly FakeAlerts _alerts = new();
    private readonly FakeStorage _storage = new();
    private readonly FakeSession _session = new();
    private readonly MonitoringController _controller;

    public ViewModelTests() => _controller = new MonitoringController(_session);

    private MainViewModel Create(StartupStatus? startup = null) =>
        new(_controller, _snapshots, _alerts, _storage, startup ?? new StartupStatus([], []), new AppSettings(), new TrendHistory(), new FakeSettingsService(), new FakeRestart(),
            new ReportViewModel(new FakeReportRunner(), new FakeLauncher(), () => new DateOnly(2026, 11, 16)));

    [Fact]
    public void BeforeFirstSampleShowsNoCardsAndCanStart()
    {
        MainViewModel vm = Create();

        Assert.Equal("Windows 效能監控", vm.Title);
        Assert.Empty(vm.Dashboard.Gauges);
        Assert.Equal("尚未取樣", vm.Dashboard.SampleText);
        Assert.Equal("已停止", vm.LiveText);
        Assert.Equal("已停止", vm.StateText);
        Assert.True(vm.CanStart);
        Assert.False(vm.CanStop);
        Assert.Equal(["儀表板", "效能明細", "程序", "告警與記錄", "報告", "設定"], vm.Pages.Select(p => p.Title));
        Assert.Same(vm.Dashboard, vm.SelectedPage);
        Assert.Equal("5 分", vm.SelectedRange.Label);
        Assert.False(vm.HasBanner);
    }

    [Fact]
    public void RefreshBuildsGaugesIncludingProblems()
    {
        _snapshots.Latest = Samples.Snapshot(
            new CpuResult(MonitorStatus.OK, 25.55),
            new MemoryResult(MonitorStatus.OK, 16, 9.9, 6.1, 62),
            ModuleResult.Unavailable(ModuleNames.Gpu, "找不到 nvidia-smi"));
        MainViewModel vm = Create();

        vm.Refresh();

        Gauge cpu = vm.Dashboard.Gauges[0];
        Assert.Equal(("CPU", 0.2555, "25.6%", "正常 · 門檻 90%", StatusKind.Ok), (cpu.Name, cpu.Ratio!.Value, cpu.ValueText, cpu.StateText, cpu.Kind));
        Assert.Equal(
            new Gauge("記憶體", "16.0 GB", 0.62, "62.0%", "9.9 / 16.0 GB", "可用 6.1 GB", "正常 · 門檻 90%", StatusKind.Ok),
            vm.Dashboard.Gauges[1] with { Detail = null });
        Gauge gpu = vm.Dashboard.Gauges[2];
        Assert.Equal(("GPU", null, "—", "找不到 nvidia-smi", "無法使用（Unavailable）", StatusKind.Inactive), (gpu.Name, gpu.Ratio, gpu.ValueText, gpu.Line1, gpu.StateText, gpu.Kind));
        Assert.Equal("溫度", vm.Dashboard.Gauges[3].Name); // 沒有溫度模組也保留位置
        Assert.Equal("無法使用", vm.Dashboard.Gauges[3].StateText);
        Assert.Equal("最後取樣：2026-11-13 14:00:00，耗時 46 ms", vm.Dashboard.SampleText);
        Assert.Equal("已停止 · 14:00:00", vm.LiveText);
    }

    [Fact]
    public void GaugesShowActiveAlerts()
    {
        _snapshots.Latest = Samples.Snapshot(
            new CpuResult(MonitorStatus.OK, 87),
            new DiskResult(MonitorStatus.OK, [
                new DiskItem(MonitorStatus.OK, "C:", null, 100, 89, 11, 89, 11),
                new DiskItem(MonitorStatus.OK, "D:", null, 100, 10, 90, 10, 90),
            ]));
        _alerts.Current = new AlertView(true, [
            new ActiveAlert("CPU", AlertState.Recovering, "87.0%", "≥ 90%", Samples.Time),
            new ActiveAlert("Disk C:", AlertState.Cooldown, "11%", "free <= 10%", Samples.Time),
        ], []);
        MainViewModel vm = Create();

        Gauge cpu = vm.Dashboard.Gauges[0];
        Gauge disk = vm.Dashboard.Gauges[1];
        Assert.Equal(("告警中 · 門檻 90%", StatusKind.Error), (cpu.StateText, cpu.Kind));
        Assert.Equal(("磁碟 C:", "使用率最高", "89.0%", "告警中", StatusKind.Error), (disk.Name, disk.Meta, disk.ValueText, disk.StateText, disk.Kind));
        Assert.Equal("C: 89.0%（可用 11.00 GB）；D: 10.0%（可用 90.00 GB）", disk.Detail);
        Assert.Equal(["C:", "D:"], vm.Dashboard.Disks.Select(d => d.Capacity.Drive));
        Assert.True(vm.Dashboard.Disks[0].Capacity.OverThreshold);
        Assert.Equal("—", vm.Dashboard.Disks[0].ReadWrite); // 沒有 I/O 模組
        Assert.Equal("2 顆固定磁碟", vm.Dashboard.DiskSummary);
    }

    [Fact]
    public void DashboardListsProcessesAndEvents()
    {
        _snapshots.Latest = Samples.Snapshot(
            new DiskIoResult(MonitorStatus.OK, [new DiskIoItem(MonitorStatus.OK, DiskIoScope.Logical, "C:", 3.21, 0.84, 1, 1, 1, 1, 12)]),
            new ProcessResult(MonitorStatus.OK, [.. Enumerable.Range(1, 8).Select(i => new ProcessItem(i, $"p{i}", i, 1024.0 / i, null))], 0, 0));
        _alerts.Current = new AlertView(true, [], [
            new AlertEvent(Samples.Time.ToOffset(TimeSpan.FromHours(8)), "Disk C:", AlertEventType.Warning, "8.2%", "free <= 10%"),
            new AlertEvent(Samples.Time.ToOffset(TimeSpan.FromHours(8)).AddMinutes(-5), "CPU", AlertEventType.Recovered, "84.0%", "<= 85%"),
        ]);
        MainViewModel vm = Create();

        DashboardViewModel d = vm.Dashboard;
        Assert.Equal(DashboardViewModel.ProcessCount, d.Processes.Count);
        Assert.Equal(new DashboardProcessRow("p1", "1,024 MB", 1), d.Processes[0]);
        Assert.Equal(0.5, d.Processes[1].BarRatio, 9);
        Assert.StartsWith("前 8 名合計 2.7 GB", d.ProcessSummary, StringComparison.Ordinal);
        Assert.Equal(
            [
                new AlertEventRow("14:00:00", "Disk C: 告警：8.2%（free <= 10%）", StatusKind.Error),
                new AlertEventRow("13:55:00", "CPU 已恢復：84.0%（<= 85%）", StatusKind.Ok),
            ],
            d.Events);
        Assert.True(d.HasEvents);
        Gauge io = d.Gauges.Single(g => g.Name == "磁碟 I/O");
        Assert.Equal(("12.0%", "讀 3.2 MB/s", "寫 0.8 MB/s"), (io.ValueText, io.Line1, io.Line2));
    }

    [Theory]
    [InlineData(false, "告警已停用")]
    [InlineData(true, "沒有告警事件")]
    public void DashboardEventsPlaceholder(bool enabled, string expected)
    {
        _alerts.Current = new AlertView(enabled, [], []);
        MainViewModel vm = Create();

        Assert.False(vm.Dashboard.HasEvents);
        Assert.Equal(expected, vm.Dashboard.EventsEmptyText);
    }

    [Fact]
    public void TemperatureGaugeShowsHottestSensor()
    {
        _snapshots.Latest = Samples.Snapshot(
            new GpuResult(MonitorStatus.OK, [new GpuItem(MonitorStatus.OK, 0, "RTX", 18, 2100, 8192, 52)]),
            new TemperatureResult(MonitorStatus.OK, [new ThermalZoneItem(MonitorStatus.OK, "TZ00", 48), new ThermalZoneItem(MonitorStatus.Error, "TZ01", null)]));
        MainViewModel vm = Create();

        Gauge gpu = vm.Dashboard.Gauges.Single(g => g.Name == "GPU");
        Gauge temp = vm.Dashboard.Gauges.Single(g => g.Name == "溫度");
        Assert.Equal(("18.0%", "52 °C", "顯存 2100 / 8192 MB"), (gpu.ValueText, gpu.Line1, gpu.Line2));
        Assert.Equal(("52 °C", "GPU 0", "GPU 溫度", "共 2 個感測器"), (temp.ValueText, temp.Line1, temp.Line2, temp.StateText));
        Assert.Equal("TZ00 48.0 °C；GPU 0 52.0 °C", temp.Detail);
    }

    [Fact]
    public void ChangingRangeRefreshesCharts()
    {
        MainViewModel vm = Create();

        vm.SelectedRange = vm.RangeOptions[2];

        Assert.Equal(TimeSpan.FromHours(1), vm.Dashboard.UsageChart!.Window);
        Assert.All(vm.Performance.Charts, c => Assert.Equal(TimeSpan.FromHours(1), c.Window));
        vm.SelectedRange = null!;
        Assert.Same(TrendRange.Options[0], vm.SelectedRange);
    }

    [Fact]
    public void OverrunIsShown()
    {
        _snapshots.Latest = Samples.Snapshot(new CpuResult(MonitorStatus.OK, 1)) with { LoopOverrun = true };
        MainViewModel vm = Create();

        Assert.EndsWith("（超過取樣週期）", vm.Dashboard.SampleText, StringComparison.Ordinal);
    }

    [Fact]
    public void ActiveAlertsAreListed()
    {
        _alerts.Current = new AlertView(true, [new ActiveAlert("CPU", AlertState.Cooldown, "95.0%", "≥ 90%", Samples.Time.ToOffset(TimeSpan.FromHours(8)))], []);
        MainViewModel vm = Create();

        Assert.True(vm.Dashboard.HasActiveAlerts);
        Assert.Equal(["CPU：告警中，目前 95.0%（≥ 90%），自 14:00:00 起"], vm.Dashboard.ActiveAlerts);
    }

    [Fact]
    public void StatusPageListsModulesDeviceIssuesAlertsAndStorage()
    {
        _snapshots.Latest = Samples.Snapshot(
            new CpuResult(MonitorStatus.OK, 1),
            new DiskResult(MonitorStatus.Error, [
                new DiskItem(MonitorStatus.OK, "C:", null, 100, 1, 99, 1, 99),
                new DiskItem(MonitorStatus.Error, "D:", null, null, null, null, null, null) { ErrorCode = ErrorCode.DataError, ErrorMessage = "容量為 0" },
            ]));
        _alerts.Current = new AlertView(true, [], [new AlertEvent(Samples.Time.ToOffset(TimeSpan.FromHours(8)), "RAM", AlertEventType.Recovered, "70.0%", "< 85%")]);
        _storage.WrittenRows = 12;
        MainViewModel vm = Create();

        StatusViewModel status = vm.Status;
        Assert.Equal(["CPU", "磁碟容量"], status.Modules.Select(m => m.Module));
        StatusRow d = Assert.Single(status.DeviceIssues);
        Assert.Equal(new StatusRow("磁碟容量", "D:", "錯誤（Error）", StatusKind.Error, "DataError", "容量為 0"), d);
        Assert.Equal(["11-13 14:00:00  RAM 已恢復：70.0%（< 85%）"], status.RecentAlerts);
        Assert.Equal("CSV 已寫入 12 列，遺失 0 列", status.StorageText);
        Assert.Equal(StatusKind.Ok, status.StorageKind);
        Assert.False(vm.HasBanner);
    }

    [Theory]
    [InlineData(false, "告警已停用")]
    [InlineData(true, "沒有告警事件")]
    public void RecentAlertsPlaceholder(bool enabled, string expected)
    {
        _alerts.Current = new AlertView(enabled, [], []);

        Assert.Equal([expected], Create().Status.RecentAlerts);
    }

    [Fact]
    public void LostCsvRowsAreHighlighted()
    {
        _storage.WrittenRows = 5;
        _storage.LostRows = 2;
        _storage.LastError = "檔案被鎖定";
        MainViewModel vm = Create();

        Assert.Equal(StatusKind.Error, vm.Status.StorageKind);
        Assert.Equal("CSV 寫入有問題：CSV 已寫入 5 列，遺失 2 列；最近錯誤：檔案被鎖定", vm.Banner);
    }

    [Fact]
    public void StartupErrorsBlockStartAndShowBanner()
    {
        MainViewModel vm = Create(new StartupStatus(["設定檔（settings.json）：monitor.sampleSeconds 必須介於 1～60"], ["找不到設定檔"]));

        Assert.False(vm.CanStart);
        Assert.False(vm.StartCommand.CanExecute(null));
        Assert.StartsWith("設定或資料目錄有錯誤，未開始監控：設定檔（settings.json）", vm.Banner, StringComparison.Ordinal);
        Assert.Equal(["錯誤：設定檔（settings.json）：monitor.sampleSeconds 必須介於 1～60", "警告：找不到設定檔"], vm.Status.StartupLines);
    }

    [Fact]
    public async Task StartAndStopCommandsControlMonitoring()
    {
        MainViewModel vm = Create();

        vm.StartCommand.Execute(null);
        Assert.Equal("監控中", vm.StateText);
        Assert.Equal(StatusKind.Ok, vm.StateKind);
        Assert.False(vm.CanStart);
        Assert.True(vm.StopCommand.CanExecute(null));
        await Samples.WaitUntilAsync(() => _session.Runs == 1);

        await vm.StopCommand.ExecuteAsync(null);

        Assert.Equal(MonitoringState.Stopped, _controller.State);
        Assert.Equal("已停止", vm.StateText);
        Assert.True(vm.CanStart);
        Assert.False(vm.CanStop);
    }

    [Fact]
    public async Task FaultIsShownAndCanRestart()
    {
        _session.Throws = new InvalidOperationException("壞掉了");
        MainViewModel vm = Create();
        vm.StartCommand.Execute(null);
        await Samples.WaitUntilAsync(() => _controller.State == MonitoringState.Faulted);

        vm.Refresh();

        Assert.Equal("監控異常結束", vm.StateText);
        Assert.Equal(StatusKind.Error, vm.StateKind);
        Assert.Equal("監控異常結束：InvalidOperationException: 壞掉了（可按「開始」重新監控）", vm.Banner);
        Assert.True(vm.CanStart);
    }

    [Fact]
    public void SelectingNullFallsBackToDashboard()
    {
        MainViewModel vm = Create();
        vm.SelectedPage = vm.Status;
        Assert.Same(vm.Status, vm.SelectedPage);

        vm.SelectedPage = null!;

        Assert.Same(vm.Dashboard, vm.SelectedPage);
    }

    [Fact]
    public void RefreshRaisesPropertyChanged()
    {
        MainViewModel vm = Create();
        var changed = new List<string?>();
        vm.Dashboard.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _snapshots.Latest = Samples.Snapshot(new CpuResult(MonitorStatus.OK, 1));

        vm.Refresh();

        Assert.Contains(nameof(DashboardViewModel.Gauges), changed);
        Assert.Contains(nameof(DashboardViewModel.SampleText), changed);
    }
}
