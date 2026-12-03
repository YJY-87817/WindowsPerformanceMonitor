using System.Globalization;
using PerformanceMonitor.Core.Enums;
using PerformanceMonitor.Core.Models;
using PerformanceMonitor.Core.Models.Alerts;
using PerformanceMonitor.Core.Models.Results;
using PerformanceMonitor.Core.Settings;
using PerformanceMonitor.Presentation.Text;
using PerformanceMonitor.Presentation.Trends;
using static PerformanceMonitor.Presentation.Text.ModuleSummary;

namespace PerformanceMonitor.Presentation.ViewModels;

/// <summary>儀表板的弧形量表。</summary>
/// <param name="Name">名稱，例如「CPU」「磁碟 C:」。</param>
/// <param name="Meta">右上角補充，例如「忙碌率」。</param>
/// <param name="Ratio">弧長比例（0～1）；無法取得時為 null（只畫底軌）。</param>
/// <param name="ValueText">中央數值；無法取得時為「—」。</param>
/// <param name="Line1">細節第一行。</param>
/// <param name="Line2">細節第二行。</param>
/// <param name="StateText">狀態文字，例如「正常 · 門檻 90%」「告警中」。</param>
/// <param name="Kind">狀態分類（弧與狀態文字的顏色）。</param>
public sealed record Gauge(string Name, string Meta, double? Ratio, string ValueText, string Line1, string Line2, string StateText, StatusKind Kind)
{
    /// <summary>停留提示：模組的完整摘要（多顆磁碟、多張 GPU 時列出全部）。</summary>
    public string? Detail { get; init; }
}

/// <summary>儀表板磁碟表的一列：容量橫條（同效能明細）加上目前讀寫與忙碌率。</summary>
/// <param name="Capacity">容量列。</param>
/// <param name="ReadWrite">讀 / 寫 MB/s。</param>
/// <param name="Busy">忙碌率。</param>
public sealed record DashboardDiskRow(DiskCapacityRow Capacity, string ReadWrite, string Busy);

/// <summary>儀表板的程序列。</summary>
/// <param name="Name">程序名稱。</param>
/// <param name="WorkingSet">Working Set 文字。</param>
/// <param name="BarRatio">相對本次最大值的比例。</param>
public sealed record DashboardProcessRow(string Name, string WorkingSet, double BarRatio);

/// <summary>告警事件一列。</summary>
/// <param name="Time">時間（本機，HH:mm:ss）。</param>
/// <param name="Text">內容。</param>
/// <param name="Kind">分類（告警為 Error、恢復為 Ok）。</param>
public sealed record AlertEventRow(string Time, string Text, StatusKind Kind);

/// <summary>
/// 儀表板（Phase 7，專業版設計）：6 個弧形量表、CPU／記憶體與網路趨勢圖（依選擇的時間範圍）、
/// 磁碟表、記憶體用量前幾名的程序、最近告警事件與進行中的告警。
/// </summary>
public sealed class DashboardViewModel(TrendHistory history, AppSettings settings) : PageViewModel(UiText.DashboardPage)
{
    /// <summary>程序表列出幾個。</summary>
    public const int ProcessCount = 6;

    private IReadOnlyList<Gauge> _gauges = [];
    private TrendChart? _usageChart;
    private TrendChart? _networkChart;
    private IReadOnlyList<DashboardDiskRow> _disks = [];
    private string _diskSummary = string.Empty;
    private IReadOnlyList<DashboardProcessRow> _processes = [];
    private string _processSummary = string.Empty;
    private IReadOnlyList<AlertEventRow> _events = [];
    private string _eventsEmptyText = "沒有告警事件";
    private IReadOnlyList<string> _activeAlerts = [];
    private string _sampleText = "尚未取樣";

    /// <summary>量表：CPU、記憶體、磁碟容量（使用率最高的一顆）、磁碟 I/O、GPU、溫度。尚未取樣時為空。</summary>
    public IReadOnlyList<Gauge> Gauges
    {
        get => _gauges;
        private set => SetProperty(ref _gauges, value);
    }

    /// <summary>CPU 與記憶體使用率圖（含告警門檻線）。</summary>
    public TrendChart? UsageChart
    {
        get => _usageChart;
        private set => SetProperty(ref _usageChart, value);
    }

    /// <summary>網路下載／上傳合計圖。</summary>
    public TrendChart? NetworkChart
    {
        get => _networkChart;
        private set => SetProperty(ref _networkChart, value);
    }

    /// <summary>各固定磁碟。</summary>
    public IReadOnlyList<DashboardDiskRow> Disks
    {
        get => _disks;
        private set => SetProperty(ref _disks, value);
    }

    /// <summary>磁碟表標題右側，例如「2 顆固定磁碟」。</summary>
    public string DiskSummary
    {
        get => _diskSummary;
        private set => SetProperty(ref _diskSummary, value);
    }

    /// <summary>記憶體用量前 <see cref="ProcessCount"/> 名的程序。</summary>
    public IReadOnlyList<DashboardProcessRow> Processes
    {
        get => _processes;
        private set => SetProperty(ref _processes, value);
    }

    /// <summary>程序表標題右側，例如「合計 4.1 GB」。</summary>
    public string ProcessSummary
    {
        get => _processSummary;
        private set => SetProperty(ref _processSummary, value);
    }

    /// <summary>最近告警事件（新到舊）。</summary>
    public IReadOnlyList<AlertEventRow> Events
    {
        get => _events;
        private set
        {
            if (SetProperty(ref _events, value))
            {
                OnPropertyChanged(nameof(HasEvents));
            }
        }
    }

    /// <summary>是否有告警事件。</summary>
    public bool HasEvents => Events.Count > 0;

    /// <summary>沒有事件時顯示的文字（沒有事件或告警已停用）。</summary>
    public string EventsEmptyText
    {
        get => _eventsEmptyText;
        private set => SetProperty(ref _eventsEmptyText, value);
    }

    /// <summary>進行中的告警（每筆一行）。</summary>
    public IReadOnlyList<string> ActiveAlerts
    {
        get => _activeAlerts;
        private set
        {
            if (SetProperty(ref _activeAlerts, value))
            {
                OnPropertyChanged(nameof(HasActiveAlerts));
            }
        }
    }

    /// <summary>是否有進行中的告警。</summary>
    public bool HasActiveAlerts => ActiveAlerts.Count > 0;

    /// <summary>最後取樣時間與耗時。</summary>
    public string SampleText
    {
        get => _sampleText;
        private set => SetProperty(ref _sampleText, value);
    }

    /// <summary>CPU／記憶體圖的告警門檻線；告警停用時沒有。兩者門檻相同時合併為一條。</summary>
    public static IReadOnlyList<(double Value, string Label)> ThresholdLines(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.Alert.Enabled)
        {
            return [];
        }

        double cpu = settings.Thresholds.CpuPercent;
        double ram = settings.Thresholds.RamPercent;
        return cpu == ram
            ? [(cpu, $"CPU／記憶體告警 {PercentLabel(cpu)}")]
            : [(cpu, $"CPU 告警 {PercentLabel(cpu)}"), (ram, $"記憶體告警 {PercentLabel(ram)}")];
    }

    /// <inheritdoc />
    public override void Refresh(RefreshData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        IReadOnlyList<TrendSample> samples = history.Samples;
        TimeSpan interval = TimeSpan.FromSeconds(settings.Monitor.SampleSeconds);
        UsageChart = TrendChartBuilder.Build(
            "CPU / 記憶體使用率", "%", samples, TrendGroup.CpuMemory, interval, 100, 100, "尚無資料", ThresholdLines(settings), window: data.TrendWindow);
        NetworkChart = TrendChartBuilder.Build(
            "網路下載 / 上傳", "Mbps", samples, TrendGroup.Network, interval, null, 1, "尚無資料（沒有納入統計的介面卡時無法使用）", window: data.TrendWindow);

        if (data.Snapshot is MonitorSnapshot snapshot)
        {
            Gauges = BuildGauges(snapshot, data.Alerts, UsageChart);
            BuildDisks(snapshot, data.Alerts);
            BuildProcesses(snapshot);
            SampleText = string.Create(
                CultureInfo.InvariantCulture,
                $"最後取樣：{snapshot.TimestampLocal:yyyy-MM-dd HH:mm:ss}，耗時 {snapshot.SampleDuration.TotalMilliseconds:0} ms{(snapshot.LoopOverrun ? "（超過取樣週期）" : string.Empty)}");
        }

        AlertView alerts = data.Alerts;
        ActiveAlerts = !alerts.Enabled
            ? []
            : [.. alerts.Active.Select(a => string.Create(
                CultureInfo.InvariantCulture,
                $"{a.Target}：{UiText.AlertState(a.State)}，目前 {a.ValueText}（{a.Threshold}），自 {a.Since:HH:mm:ss} 起"))];
        EventsEmptyText = alerts.Enabled ? "沒有告警事件" : "告警已停用";
        Events = !alerts.Enabled
            ? []
            : [.. alerts.Recent.Select(e => new AlertEventRow(
                e.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                $"{e.Target} {UiText.AlertEvent(e.Type)}：{e.ValueText}（{e.Threshold}）",
                e.Type == AlertEventType.Recovered ? StatusKind.Ok : StatusKind.Error))];
    }

    private List<Gauge> BuildGauges(MonitorSnapshot snapshot, AlertView alerts, TrendChart usage)
    {
        HashSet<string> active = alerts.Enabled ? [.. alerts.Active.Select(a => a.Target)] : [];
        SeriesStats? Stats(string name) => usage.Series.FirstOrDefault(s => s.Name == name)?.Stats;

        // 模組停用或無法使用時，快照中是一般的 ModuleResult（不是各模組的型別），量表顯示原因。
        var gauges = new List<Gauge>();
        switch (snapshot.Find(ModuleNames.Cpu))
        {
            case CpuResult cpu:
                SeriesStats? stats = Stats("CPU");
                gauges.Add(UsageGauge(cpu, "CPU", Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture) + " 執行緒", cpu.UsagePercent,
                    $"平均 {Percent(stats?.Average)}", $"最高 {Percent(stats?.Maximum)}", active.Contains("CPU"), alerts.Enabled, settings.Thresholds.CpuPercent));
                break;
            case ModuleResult other:
                gauges.Add(Unavailable("CPU", string.Empty, other));
                break;
        }

        switch (snapshot.Find(ModuleNames.Memory))
        {
            case MemoryResult memory:
                gauges.Add(UsageGauge(memory, "記憶體", $"{Number(memory.TotalGB, "0.0")} GB", memory.UsagePercent,
                    $"{Number(memory.UsedGB, "0.0")} / {Number(memory.TotalGB, "0.0")} GB", $"可用 {Number(memory.FreeGB, "0.0")} GB",
                    active.Contains("RAM"), alerts.Enabled, settings.Thresholds.RamPercent));
                break;
            case ModuleResult other:
                gauges.Add(Unavailable("記憶體", string.Empty, other));
                break;
        }

        switch (snapshot.Find(ModuleNames.Disk))
        {
            case DiskResult disk:
                gauges.Add(DiskGauge(disk, alerts));
                break;
            case ModuleResult other:
                gauges.Add(Unavailable("磁碟容量", "使用率", other));
                break;
        }

        switch (snapshot.Find(ModuleNames.DiskIo))
        {
            case DiskIoResult io:
                DiskIoItem[] ok = [.. io.Disks.Where(d => d.Scope == DiskIoScope.Logical && d.Status == MonitorStatus.OK)];
                double? busy = ok.Length == 0 ? null : ok.Max(d => d.BusyPercent ?? 0);
                gauges.Add(ok.Length > 0
                    ? new Gauge("磁碟 I/O", "忙碌率（最高）", Ratio(busy), Percent(busy),
                        $"讀 {Number(ok.Sum(d => d.ReadMBps ?? 0), "0.0")} MB/s", $"寫 {Number(ok.Sum(d => d.WriteMBps ?? 0), "0.0")} MB/s",
                        "正常", StatusKind.Ok)
                    { Detail = For(io) }
                    : Unavailable("磁碟 I/O", "忙碌率", io));
                break;
            case ModuleResult other:
                gauges.Add(Unavailable("磁碟 I/O", "忙碌率", other));
                break;
        }

        switch (snapshot.Find(ModuleNames.Gpu))
        {
            case GpuResult gpu when gpu.Gpus.FirstOrDefault(g => g.Status == MonitorStatus.OK) is GpuItem first:
                gauges.Add(new Gauge("GPU", first.DeviceId, Ratio(first.UsagePercent), Percent(first.UsagePercent),
                    $"{Number(first.TemperatureC, "0")} °C", $"顯存 {Number(first.MemoryUsedMB, "0")} / {Number(first.MemoryTotalMB, "0")} MB",
                    gpu.Gpus.Count > 1 ? $"正常 · 共 {gpu.Gpus.Count} 張" : "正常", StatusKind.Ok)
                { Detail = For(gpu) });
                break;
            case ModuleResult other:
                gauges.Add(Unavailable("GPU", "NVIDIA", other));
                break;
        }

        gauges.Add(TemperatureGauge(snapshot));
        return gauges;
    }

    private static Gauge UsageGauge(
        ModuleResult result, string name, string meta, double? percent, string line1, string line2, bool alerting, bool alertsEnabled, double threshold)
    {
        if (result.Status != MonitorStatus.OK)
        {
            return Unavailable(name, meta, result);
        }

        string limit = alertsEnabled ? $" · 門檻 {PercentLabel(threshold)}" : string.Empty;
        return alerting
            ? new Gauge(name, meta, Ratio(percent), Percent(percent), line1, line2, $"告警中{limit}", StatusKind.Error)
            : new Gauge(name, meta, Ratio(percent), Percent(percent), line1, line2, $"正常{limit}", StatusKind.Ok);
    }

    private Gauge DiskGauge(DiskResult disk, AlertView alerts)
    {
        IReadOnlyList<DiskCapacityRow> rows = DiskViewModel.CapacityRows(disk, settings.Thresholds, alerts);
        DiskItem? fullest = disk.Disks.Where(d => d.Status == MonitorStatus.OK && d.UsedPercent is not null).MaxBy(d => d.UsedPercent);
        if (fullest is null)
        {
            return Unavailable("磁碟容量", "使用率", disk);
        }

        bool alerting = rows.Any(r => r.Drive == fullest.Drive && r.OverThreshold);
        return new Gauge(
            $"磁碟 {fullest.Drive}", disk.Disks.Count > 1 ? "使用率最高" : "使用率", Ratio(fullest.UsedPercent), Percent(fullest.UsedPercent),
            $"可用 {Number(fullest.FreeGB, "0.0")} GB", $"可用 {Percent(fullest.FreePercent)}",
            alerting ? "告警中" : $"正常 · 門檻 可用 {PercentLabel(settings.Thresholds.DiskFreePercent)}",
            alerting ? StatusKind.Error : StatusKind.Ok)
        {
            Detail = For(disk),
        };
    }

    private static Gauge TemperatureGauge(MonitorSnapshot snapshot)
    {
        var zones = snapshot.Find<TemperatureResult>();
        var gpu = snapshot.Find<GpuResult>();
        (string Name, double Value, bool IsZone)[] readings =
        [
            .. (zones?.Sensors ?? []).Where(z => z.Status == MonitorStatus.OK && z.TemperatureC is not null).Select(z => (z.SensorName, z.TemperatureC!.Value, true)),
            .. (gpu?.Gpus ?? []).Where(g => g.Status == MonitorStatus.OK && g.TemperatureC is not null).Select(g => (g.DeviceId, g.TemperatureC!.Value, false)),
        ];
        if (readings.Length == 0)
        {
            return zones is null
                ? new Gauge("溫度", "最高", null, UiText.NoValue, "沒有溫度資料", string.Empty, "無法使用", StatusKind.Inactive)
                : Unavailable("溫度", "最高", zones);
        }

        (string name, double value, bool isZone) = readings.MaxBy(r => r.Value);
        return new Gauge(
            "溫度", "最高", Ratio(value), $"{Number(value, "0")} °C", name, isZone ? "ACPI 熱區，非 CPU 溫度" : "GPU 溫度",
            readings.Length > 1 ? $"共 {readings.Length} 個感測器" : "正常", StatusKind.Ok)
        {
            Detail = string.Join("；", readings.Select(r => $"{r.Name} {Number(r.Value, "0.0")} °C")),
        };
    }

    private static Gauge Unavailable(string name, string meta, ModuleResult result) =>
        new(name, meta, null, UiText.NoValue, result.ErrorMessage ?? string.Empty, string.Empty, UiText.Status(result.Status), UiText.Kind(result.Status))
        {
            Detail = For(result),
        };

    private void BuildDisks(MonitorSnapshot snapshot, AlertView alerts)
    {
        var disk = snapshot.Find<DiskResult>();
        Dictionary<string, DiskIoItem> io = (snapshot.Find<DiskIoResult>()?.Disks ?? [])
            .Where(d => d.Scope == DiskIoScope.Logical)
            .GroupBy(d => d.Disk, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        Disks =
        [
            .. DiskViewModel.CapacityRows(disk, settings.Thresholds, alerts).Select(row =>
            {
                DiskIoItem? item = io.GetValueOrDefault(row.Drive);
                bool ok = item?.Status == MonitorStatus.OK;
                return new DashboardDiskRow(
                    row,
                    ok ? $"{Number(item!.ReadMBps, "0.0")} / {Number(item.WriteMBps, "0.0")}" : UiText.NoValue,
                    ok ? Percent(item!.BusyPercent) : UiText.NoValue);
            }),
        ];
        DiskSummary = disk is null ? string.Empty : $"{disk.Disks.Count} 顆固定磁碟";
    }

    private void BuildProcesses(MonitorSnapshot snapshot)
    {
        var process = snapshot.Find<ProcessResult>();
        IReadOnlyList<ProcessItem> items = process?.Processes ?? [];
        double max = items.Count == 0 ? 0 : items.Max(p => p.WorkingSetMB);
        Processes = [.. items.Take(ProcessCount).Select(p => new DashboardProcessRow(
            p.ProcessName, $"{Number(p.WorkingSetMB, "#,0")} MB", max > 0 ? Math.Clamp(p.WorkingSetMB / max, 0, 1) : 0))];
        ProcessSummary = items.Count == 0 ? string.Empty : $"前 {items.Count} 名合計 {Number(items.Sum(p => p.WorkingSetMB) / 1024, "0.0")} GB";
    }

    private static double? Ratio(double? percent) => percent is double p ? Math.Clamp(p / 100, 0, 1) : null;

    private static string PercentLabel(double value) => string.Create(CultureInfo.InvariantCulture, $"{value:0.##}%");
}
