using System.Globalization;
using PerformanceMonitor.Core.Models;
using PerformanceMonitor.Core.Settings;
using PerformanceMonitor.Presentation.Text;
using PerformanceMonitor.Presentation.Trends;

namespace PerformanceMonitor.Presentation.ViewModels;

/// <summary>統計摘要表的一列（一條線在目前時間範圍內的統計）。</summary>
/// <param name="Metric">指標，例如「CPU 使用率」「磁碟讀取 · C:」。</param>
/// <param name="Unit">單位。</param>
/// <param name="Minimum">最低。</param>
/// <param name="Average">平均。</param>
/// <param name="P95">P95。</param>
/// <param name="Maximum">最高。</param>
/// <param name="OverThreshold">超過告警門檻的取樣數（CPU、記憶體；其他為「—」）。</param>
/// <param name="Coverage">資料完整度（有數值的取樣占比）。</param>
/// <param name="CoverageKind">完整度顏色：100% 為 Ok，否則 Pending。</param>
public sealed record StatsRow(
    string Metric, string Unit, string Minimum, string Average, string P95, string Maximum, string OverThreshold, string Coverage, StatusKind CoverageKind);

/// <summary>
/// 效能明細（Phase 7，合併原「即時趨勢」「磁碟」「網路」「溫度」頁）：依時間範圍的小圖並排、統計摘要表，
/// 以及磁碟容量／I/O、網路介面卡、溫度感測器的目前狀態表。
/// </summary>
public sealed class PerformanceViewModel : PageViewModel
{
    private readonly TrendHistory _history;
    private readonly AppSettings _settings;
    private IReadOnlyList<TrendChart> _charts = [];
    private IReadOnlyList<StatsRow> _stats = [];
    private string _statsRangeText = "尚無資料";

    /// <summary>建立。</summary>
    public PerformanceViewModel(TrendHistory history, AppSettings settings)
        : base(UiText.PerformancePage)
    {
        _history = history;
        _settings = settings;
        Disk = new DiskViewModel(settings);
        Network = new NetworkViewModel();
        Temperature = new TemperatureViewModel();
    }

    /// <summary>磁碟容量與 I/O 表。</summary>
    public DiskViewModel Disk { get; }

    /// <summary>網路介面卡表。</summary>
    public NetworkViewModel Network { get; }

    /// <summary>溫度感測器表。</summary>
    public TemperatureViewModel Temperature { get; }

    /// <summary>小圖：CPU、記憶體、磁碟讀取、磁碟寫入、磁碟忙碌率、網路、GPU、溫度。</summary>
    public IReadOnlyList<TrendChart> Charts
    {
        get => _charts;
        private set => SetProperty(ref _charts, value);
    }

    /// <summary>統計摘要（每條線一列）。</summary>
    public IReadOnlyList<StatsRow> Stats
    {
        get => _stats;
        private set => SetProperty(ref _stats, value);
    }

    /// <summary>統計的期間與取樣數，例如「14:17:05 – 14:32:05 · 450 筆取樣」。</summary>
    public string StatsRangeText
    {
        get => _statsRangeText;
        private set => SetProperty(ref _statsRangeText, value);
    }

    /// <summary>ACPI 熱區說明。</summary>
    public string ThermalNote { get; } = UiText.ThermalZoneNote;

    /// <inheritdoc />
    public override void Refresh(RefreshData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Disk.Refresh(data);
        Network.Refresh(data);
        Temperature.Refresh(data);

        IReadOnlyList<TrendSample> samples = _history.Samples;
        TimeSpan interval = TimeSpan.FromSeconds(_settings.Monitor.SampleSeconds);
        TimeSpan window = data.TrendWindow;
        bool alerts = _settings.Alert.Enabled;
        double cpuLimit = _settings.Thresholds.CpuPercent;
        double ramLimit = _settings.Thresholds.RamPercent;
        IReadOnlyList<(double, string)> CpuLine() => alerts ? [(cpuLimit, $"告警 {Label(cpuLimit)}")] : [];
        IReadOnlyList<(double, string)> RamLine() => alerts ? [(ramLimit, $"告警 {Label(ramLimit)}")] : [];
        TrendChart Chart(string title, string unit, TrendGroup group, double? fixedMax, double minimumMax, string empty, IReadOnlyList<(double, string)>? lines = null, Func<string, bool>? filter = null) =>
            TrendChartBuilder.Build(title, unit, samples, group, interval, fixedMax, minimumMax, empty, lines, filter, window);

        const string NoDisk = "尚無資料（沒有邏輯磁碟 I/O 資料）";
        Charts =
        [
            Chart("CPU 使用率", "%", TrendGroup.CpuMemory, 100, 100, "尚無資料", CpuLine(), n => n == "CPU"),
            Chart("記憶體使用率", "%", TrendGroup.CpuMemory, 100, 100, "尚無資料", RamLine(), n => n == "記憶體"),
            Chart("磁碟讀取", "MB/s", TrendGroup.DiskRead, null, 1, NoDisk),
            Chart("磁碟寫入", "MB/s", TrendGroup.DiskWrite, null, 1, NoDisk),
            Chart("磁碟忙碌率", "%", TrendGroup.DiskBusy, 100, 100, NoDisk),
            Chart("網路下載 / 上傳", "Mbps", TrendGroup.Network, null, 1, "尚無資料（沒有納入統計的介面卡時無法使用）"),
            Chart("GPU 使用率", "%", TrendGroup.GpuUsage, 100, 100, "無法使用（沒有 NVIDIA GPU 資料）"),
            Chart("溫度", "°C", TrendGroup.Temperature, null, 100, "無法使用（沒有溫度資料）"),
        ];

        Stats =
        [
            .. Charts.SelectMany(chart => chart.Series.Where(s => s.Stats is not null).Select(series =>
            {
                double? limit = !alerts ? null : chart.Title == "CPU 使用率" ? cpuLimit : chart.Title == "記憶體使用率" ? ramLimit : null;
                return Row(chart, series, limit);
            })),
        ];

        // 時間以最新快照的本機時差顯示（與 CSV 的本機時間一致）；尚未取樣時用本機時區。
        TimeSpan offset = data.Snapshot?.LocalOffset ?? TimeZoneInfo.Local.GetUtcOffset(DateTimeOffset.UtcNow);
        DateTimeOffset[] times = [.. samples.Where(s => s.Time >= samples[^1].Time - window).Select(s => s.Time.ToOffset(offset))];
        StatsRangeText = times.Length == 0
            ? "尚無資料"
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{times[0]:HH:mm:ss} – {times[^1]:HH:mm:ss} · {times.Length} 筆取樣（只計入有數值的取樣；更長期間請用「{UiText.ReportPage}」）");
    }

    private static StatsRow Row(TrendChart chart, ChartSeries series, double? limit)
    {
        SeriesStats stats = series.Stats!;
        string metric = chart.Series.Count > 1 || series.Name is not ("CPU" or "記憶體") ? $"{chart.Title} · {series.Name}" : chart.Title;
        string Value(double v) => TrendChartBuilder.ValueText(v, chart.Unit);
        string over = limit is double l ? string.Create(CultureInfo.InvariantCulture, $"{series.Points.Count(p => p.Value >= l)} 筆") : UiText.NoValue;
        return new StatsRow(
            metric, chart.Unit, Value(stats.Minimum), Value(stats.Average), Value(stats.P95), Value(stats.Maximum), over,
            string.Create(CultureInfo.InvariantCulture, $"{stats.Coverage * 100:0.#}%"),
            stats.ValueCount == stats.SampleCount ? StatusKind.Ok : StatusKind.Pending);
    }

    private static string Label(double value) => string.Create(CultureInfo.InvariantCulture, $"{value:0.##}%");
}
