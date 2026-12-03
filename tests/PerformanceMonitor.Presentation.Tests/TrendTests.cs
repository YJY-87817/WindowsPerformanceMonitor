using PerformanceMonitor.Core.Enums;
using PerformanceMonitor.Core.Models;
using PerformanceMonitor.Core.Models.Results;
using PerformanceMonitor.Core.Settings;
using PerformanceMonitor.Presentation.Text;
using PerformanceMonitor.Presentation.Trends;
using PerformanceMonitor.Presentation.ViewModels;

namespace PerformanceMonitor.Presentation.Tests;

public class TrendTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private static MonitorSnapshot At(double seconds, params ModuleResult[] results) =>
        Samples.Snapshot(results) with { TimestampUtc = Samples.Time.AddSeconds(seconds) };

    private static TrendSample Cpu(double seconds, double? value) =>
        new(Samples.Time.AddSeconds(seconds), new Dictionary<TrendGroup, IReadOnlyDictionary<string, double?>>
        {
            [TrendGroup.CpuMemory] = new Dictionary<string, double?> { ["CPU"] = value },
        });

    private static TrendChart CpuChart(params TrendSample[] samples) =>
        TrendChartBuilder.Build("CPU", "%", samples, TrendGroup.CpuMemory, Interval, 100, 100, "尚無資料");

    [Fact]
    public void ExtractsValuesAndNullsForProblems()
    {
        TrendSample s = TrendHistory.Extract(At(
            0,
            new CpuResult(MonitorStatus.OK, 25),
            new MemoryResult(MonitorStatus.Error, null, null, null, null),
            new NetworkResult(MonitorStatus.OK, [new NetworkAdapterItem(MonitorStatus.OK, "E", null, null, true, 1, 1, 10, 2)], 10, 2),
            new DiskIoResult(MonitorStatus.OK, [
                new DiskIoItem(MonitorStatus.OK, DiskIoScope.Logical, "C:", 0, 0, 0, 0, 0, 0, 12.5),
                new DiskIoItem(MonitorStatus.WarmingUp, DiskIoScope.Logical, "D:", null, null, null, null, null, null, null),
                new DiskIoItem(MonitorStatus.OK, DiskIoScope.Physical, "0 C:", 0, 0, 0, 0, 0, 0, 12.5),
            ]),
            new GpuResult(MonitorStatus.Error, [
                new GpuItem(MonitorStatus.OK, 0, "RTX", 35, 1, 2, 61),
                new GpuItem(MonitorStatus.Error, -1, "", null, null, null, null),
                new GpuItem(MonitorStatus.Error, -1, "", null, null, null, null),
            ])));

        Assert.Equal(25, s.Values[TrendGroup.CpuMemory]["CPU"]);
        Assert.Null(s.Values[TrendGroup.CpuMemory]["記憶體"]);
        Assert.Equal(10, s.Values[TrendGroup.Network]["下載"]);
        Assert.Equal(["C:", "D:"], s.Values[TrendGroup.DiskBusy].Keys);
        Assert.Null(s.Values[TrendGroup.DiskBusy]["D:"]);
        Assert.Equal(35, s.Values[TrendGroup.GpuUsage]["GPU 0"]);
        Assert.Equal(61, s.Values[TrendGroup.GpuTemperature]["GPU 0"]);
        Assert.Equal(2, s.Values[TrendGroup.GpuUsage].Count); // 重複名稱只取第一個
    }

    [Fact]
    public void ExtractsDiskSpeedsForLogicalDisksOnly()
    {
        TrendSample s = TrendHistory.Extract(At(
            0,
            new DiskIoResult(MonitorStatus.OK, [
                new DiskIoItem(MonitorStatus.OK, DiskIoScope.Logical, "C:", 1.5, 0.5, 0, 0, 0, 0, 10),
                new DiskIoItem(MonitorStatus.WarmingUp, DiskIoScope.Logical, "D:", null, null, null, null, null, null, null),
                new DiskIoItem(MonitorStatus.Error, DiskIoScope.Logical, "E:", 9, 9, 0, 0, 0, 0, 9),
                new DiskIoItem(MonitorStatus.OK, DiskIoScope.Physical, "0 C:", 7, 7, 0, 0, 0, 0, 7),
            ])));

        Assert.Equal(["C:", "D:", "E:"], s.Values[TrendGroup.DiskRead].Keys);
        Assert.Equal(1.5, s.Values[TrendGroup.DiskRead]["C:"]);
        Assert.Equal(0.5, s.Values[TrendGroup.DiskWrite]["C:"]);
        Assert.Null(s.Values[TrendGroup.DiskRead]["D:"]); // 暖機中沒有數值
        Assert.Null(s.Values[TrendGroup.DiskWrite]["E:"]); // 非 OK 即使有數值也不畫
    }

    [Fact]
    public void ExtractsPerAdapterSpeeds()
    {
        TrendSample s = TrendHistory.Extract(At(
            0,
            new NetworkResult(MonitorStatus.OK, [
                new NetworkAdapterItem(MonitorStatus.OK, "Ethernet", null, null, true, 1, 1, 10, 2),
                new NetworkAdapterItem(MonitorStatus.Error, "Wi-Fi", null, null, true, 1, 1, 99, 99),
            ], 10, 2)));

        Assert.Equal(10, s.Values[TrendGroup.AdapterDownload]["Ethernet"]);
        Assert.Equal(2, s.Values[TrendGroup.AdapterUpload]["Ethernet"]);
        Assert.Null(s.Values[TrendGroup.AdapterDownload]["Wi-Fi"]);
        Assert.Null(s.Values[TrendGroup.AdapterUpload]["Wi-Fi"]);
    }

    [Fact]
    public void ExtractsGpuAndThermalZoneTemperatures()
    {
        TrendSample s = TrendHistory.Extract(At(
            0,
            new GpuResult(MonitorStatus.OK, [
                new GpuItem(MonitorStatus.OK, 0, "RTX", 35, 1, 2, 61),
                new GpuItem(MonitorStatus.Error, 1, "GTX", null, null, null, 70),
            ]),
            new TemperatureResult(MonitorStatus.OK, [
                new ThermalZoneItem(MonitorStatus.OK, "TZ00", 48.5),
                new ThermalZoneItem(MonitorStatus.Error, "TZ01", 99),
            ])));

        IReadOnlyDictionary<string, double?> temps = s.Values[TrendGroup.Temperature];
        Assert.Equal(["GPU 0", "GPU 1", "TZ00", "TZ01"], temps.Keys);
        Assert.Equal(61, temps["GPU 0"]);
        Assert.Null(temps["GPU 1"]);
        Assert.Equal(48.5, temps["TZ00"]);
        Assert.Null(temps["TZ01"]);
    }

    [Fact]
    public void MissingModulesGiveEmptyDeviceGroups()
    {
        TrendSample s = TrendHistory.Extract(At(0));

        foreach (TrendGroup group in new[] { TrendGroup.DiskRead, TrendGroup.DiskWrite, TrendGroup.AdapterDownload, TrendGroup.AdapterUpload, TrendGroup.Temperature })
        {
            Assert.Empty(s.Values[group]);
        }
    }

    [Fact]
    public void MissingModulesGiveNullOrEmpty()
    {
        TrendSample s = TrendHistory.Extract(At(0));

        Assert.Null(s.Values[TrendGroup.CpuMemory]["CPU"]);
        Assert.Null(s.Values[TrendGroup.Network]["下載"]);
        Assert.Empty(s.Values[TrendGroup.DiskBusy]);
        Assert.Empty(s.Values[TrendGroup.GpuUsage]);
    }

    [Fact]
    public void HistoryKeepsOnlyOneHour()
    {
        var history = new TrendHistory();
        for (int i = 0; i <= 2000; i++)
        {
            history.Add(At(i * 2, new CpuResult(MonitorStatus.OK, i)));
        }

        IReadOnlyList<TrendSample> samples = history.Samples;
        Assert.Equal(1801, samples.Count); // 3600 秒 ÷ 2 秒 + 1
        Assert.Equal(TrendHistory.Retention, samples[^1].Time - samples[0].Time);
    }

    [Fact]
    public void HistorySubscribesToSnapshots()
    {
        var store = new Application.Monitoring.SnapshotStore();
        using var history = new TrendHistory(store);

        store.Publish(At(0, new CpuResult(MonitorStatus.OK, 5)));

        Assert.Equal(5, Assert.Single(history.Samples).Values[TrendGroup.CpuMemory]["CPU"]);
    }

    [Fact]
    public void NormalizesTimeAndValue()
    {
        // 取樣週期 150 秒，三點連成一條線
        TrendChart chart = TrendChartBuilder.Build(
            "CPU", "%", [Cpu(0, 0), Cpu(150, 50), Cpu(300, 100)], TrendGroup.CpuMemory, TimeSpan.FromSeconds(150), 100, 100, "尚無資料");

        ChartSeries series = Assert.Single(chart.Series);
        Assert.Equal([new ChartPoint(0, 0), new ChartPoint(0.5, 0.5), new ChartPoint(1, 1)], Assert.Single(series.Segments));
        Assert.Equal("100%", series.CurrentText);
        Assert.Equal("100%", chart.YMaxText);
        Assert.True(chart.HasData);
    }

    [Fact]
    public void LatestSampleIsAtRightEdge()
    {
        TrendChart chart = CpuChart(Cpu(0, 10), Cpu(2, 20));

        IReadOnlyList<ChartPoint> points = Assert.Single(Assert.Single(chart.Series).Segments);
        Assert.Equal(1, points[^1].X);
        Assert.Equal(1 - (2.0 / 300), points[0].X, 9);
    }

    [Fact]
    public void BreaksLineAtNullValues()
    {
        TrendChart chart = CpuChart(Cpu(0, 10), Cpu(2, 20), Cpu(4, null), Cpu(6, 30));

        ChartSeries series = Assert.Single(chart.Series);
        Assert.Equal([2, 1], series.Segments.Select(s => s.Count));
    }

    [Fact]
    public void BreaksLineAcrossStoppedPeriod()
    {
        // 間隔 2 秒；停止 60 秒後再開始 → 前後不連線
        TrendChart chart = CpuChart(Cpu(0, 10), Cpu(2, 20), Cpu(62, 30), Cpu(64, 40));

        Assert.Equal([2, 2], Assert.Single(chart.Series).Segments.Select(s => s.Count));
    }

    [Fact]
    public void SmallJitterDoesNotBreakLine()
    {
        TrendChart chart = CpuChart(Cpu(0, 10), Cpu(4.9, 20));

        Assert.Single(Assert.Single(chart.Series).Segments);
    }

    [Fact]
    public void LatestUnavailableShowsDash()
    {
        Assert.Equal("—", Assert.Single(CpuChart(Cpu(0, 10), Cpu(2, null)).Series).CurrentText);
    }

    [Fact]
    public void NoDataShowsEmptyText()
    {
        TrendChart none = CpuChart();
        TrendChart allNull = CpuChart(Cpu(0, null));

        Assert.False(none.HasData);
        Assert.Equal("尚無資料", none.EmptyText);
        Assert.False(allNull.HasData);
        Assert.Empty(allNull.Series);
    }

    [Fact]
    public void AutoScaleUsesNiceCeiling()
    {
        var samples = new[]
        {
            new TrendSample(Samples.Time, new Dictionary<TrendGroup, IReadOnlyDictionary<string, double?>>
            {
                [TrendGroup.Network] = new Dictionary<string, double?> { ["下載"] = 37.2, ["上傳"] = 1.234 },
            }),
        };

        TrendChart chart = TrendChartBuilder.Build("網路", "Mbps", samples, TrendGroup.Network, Interval, null, 1, "無");

        Assert.Equal(50, chart.YMax); // 37.2 × 1.1 = 40.9 → 50
        Assert.Equal("50 Mbps", chart.YMaxText);
        Assert.Equal(["上傳", "下載"], chart.Series.Select(s => s.Name));
        Assert.Equal([0, 1], chart.Series.Select(s => s.ColorIndex));
        Assert.Equal("1.23 Mbps", chart.Series[0].CurrentText);
        Assert.Equal("37.2 Mbps", chart.Series[1].CurrentText);
    }

    [Theory]
    [InlineData(0.3, 0.5)]
    [InlineData(1, 1)]
    [InlineData(1.01, 2)]
    [InlineData(3, 5)]
    [InlineData(7, 10)]
    [InlineData(120, 200)]
    [InlineData(0, 1)]
    public void NiceCeiling(double value, double expected) =>
        Assert.Equal(expected, TrendChartBuilder.NiceCeiling(value), 9);

    [Fact]
    public void ValuesAboveFixedMaxAreClamped()
    {
        ChartPoint p = Assert.Single(Assert.Single(Assert.Single(CpuChart(Cpu(0, 130)).Series).Segments));

        Assert.Equal(1, p.Y);
    }

    [Fact]
    public void ReferenceLinesAreNormalizedAndOutOfRangeDropped()
    {
        TrendChart chart = TrendChartBuilder.Build(
            "網路", "Mbps", [Cpu(0, 10)], TrendGroup.CpuMemory, Interval, null, 1, "無", [(15, "門檻"), (500, "太高")]);

        ChartReferenceLine line = Assert.Single(chart.ReferenceLines);
        Assert.Equal("門檻", line.Label);
        Assert.Equal(15 / chart.YMax, line.Y, 9);
    }

    [Fact]
    public void ThresholdLinesFollowAlertSettings()
    {
        var thresholds = new ThresholdSettings { CpuPercent = 90, RamPercent = 80 };

        Assert.Equal(
            [(90d, "CPU 告警 90%"), (80d, "記憶體告警 80%")],
            DashboardViewModel.ThresholdLines(new AppSettings { Thresholds = thresholds }));
        Assert.Equal(
            [(90d, "CPU／記憶體告警 90%")],
            DashboardViewModel.ThresholdLines(new AppSettings { Thresholds = thresholds with { RamPercent = 90 } }));
        Assert.Empty(DashboardViewModel.ThresholdLines(new AppSettings { Alert = new AlertSettings { Enabled = false } }));
    }

    [Fact]
    public void DashboardUsageChartHasThresholdLines()
    {
        var history = new TrendHistory();
        history.Add(At(0, new CpuResult(MonitorStatus.OK, 10)));
        var page = new DashboardViewModel(history, new AppSettings());

        page.Refresh(new RefreshData(null, new Core.Models.Alerts.AlertView(true, [], [])));

        Assert.Single(page.UsageChart!.ReferenceLines); // CPU 與記憶體預設門檻同為 90
        Assert.Empty(page.NetworkChart!.ReferenceLines);
    }

    [Fact]
    public void HoverFindsNearestPointPerSeries()
    {
        TrendChart chart = CpuChart(Cpu(0, 10), Cpu(2, 20), Cpu(4, 30));
        double x = chart.Series[0].Points[1].X;

        IReadOnlyList<HoverHit> hits = chart.HoverHits(x + 0.001);

        HoverHit hit = Assert.Single(hits);
        Assert.Equal(20, hit.Point.Value);
        string? text = chart.HoverText(x);
        Assert.NotNull(text);
        string[] lines = text.Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.Matches(@"^\d\d:\d\d:\d\d$", lines[0]);
        Assert.Equal("CPU　20.0%", lines[1]);
    }

    [Fact]
    public void HoverOutsideTolerancePointsReturnsNull()
    {
        // 間隔 2 秒；停止 60 秒：空檔中間沒有資料
        TrendChart chart = CpuChart(Cpu(0, 10), Cpu(2, 20), Cpu(62, 30), Cpu(64, 40));
        double gapX = (chart.Series[0].Points[1].X + chart.Series[0].Points[2].X) / 2;

        Assert.Empty(chart.HoverHits(gapX));
        Assert.Null(chart.HoverText(gapX));
    }

    [Fact]
    public void HoverTextSkipsSeriesWithoutNearbyPoint()
    {
        var samples = new[]
        {
            new TrendSample(Samples.Time, new Dictionary<TrendGroup, IReadOnlyDictionary<string, double?>>
            {
                [TrendGroup.CpuMemory] = new Dictionary<string, double?> { ["CPU"] = 10, ["記憶體"] = null },
            }),
        };
        TrendChart chart = TrendChartBuilder.Build("x", "%", samples, TrendGroup.CpuMemory, Interval, 100, 100, "無");

        string? text = chart.HoverText(1);

        Assert.NotNull(text);
        Assert.DoesNotContain("記憶體", text, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyChartHasNoHover()
    {
        Assert.Null(CpuChart().HoverText(0.5));
    }

    [Fact]
    public void SeriesFilterKeepsOnlyMatchingLines()
    {
        var sample = new TrendSample(Samples.Time, new Dictionary<TrendGroup, IReadOnlyDictionary<string, double?>>
        {
            [TrendGroup.CpuMemory] = new Dictionary<string, double?> { ["CPU"] = 10, ["記憶體"] = 60 },
        });

        TrendChart chart = TrendChartBuilder.Build(
            "x", "Mbps", [sample], TrendGroup.CpuMemory, Interval, null, 1, "無", null, name => name == "CPU");

        ChartSeries series = Assert.Single(chart.Series);
        Assert.Equal("CPU", series.Name);
        Assert.Equal(20, chart.YMax); // 只看 CPU：10 × 1.1 → 20，不受記憶體 60 影響
    }

    [Fact]
    public void WindowLimitsSamplesAndAxis()
    {
        // 15 分鐘的資料；選 5 分鐘只畫最後 5 分鐘，選 15 分鐘全部畫
        TrendSample[] samples = [.. Enumerable.Range(0, 451).Select(i => Cpu(i * 2, i < 300 ? 90 : 10))];

        TrendChart five = TrendChartBuilder.Build("CPU", "%", samples, TrendGroup.CpuMemory, Interval, null, 1, "無");
        TrendChart fifteen = TrendChartBuilder.Build("CPU", "%", samples, TrendGroup.CpuMemory, Interval, null, 1, "無", window: TimeSpan.FromMinutes(15));

        Assert.Equal(TimeSpan.FromMinutes(5), five.Window);
        Assert.Equal(151, five.Series[0].Points.Count);
        Assert.Equal(20, five.YMax); // 只看最後 5 分鐘的 10%
        Assert.Equal(10, five.Series[0].Stats!.Maximum);
        Assert.Equal(TimeSpan.FromMinutes(15), fifteen.Window);
        Assert.Equal(451, fifteen.Series[0].Points.Count);
        Assert.Equal(0, fifteen.Series[0].Points[0].X, 9);
        Assert.Equal(100, fifteen.YMax);
    }

    [Fact]
    public void SeriesStatsUseNearestRankP95()
    {
        SeriesStats stats = SeriesStats.From([.. Enumerable.Range(1, 20).Select(i => (double)i)], 25)!;

        Assert.Equal(1, stats.Minimum);
        Assert.Equal(10.5, stats.Average);
        Assert.Equal(19, stats.P95); // ⌈0.95 × 20⌉ = 第 19 個
        Assert.Equal(20, stats.Maximum);
        Assert.Equal(0.8, stats.Coverage, 9);
        Assert.Null(SeriesStats.From([], 3));
        Assert.Equal(7, SeriesStats.From([7], 1)!.P95);
    }

    [Fact]
    public void SeriesSummaryShowsCurrentAverageAndPeak()
    {
        TrendChart chart = CpuChart(Cpu(0, 10), Cpu(2, 30), Cpu(4, 20));

        Assert.Equal("目前 20.0% · 平均 20.0% · 最高 30.0%", chart.Series[0].SummaryText);
    }

    [Fact]
    public void HoverToleranceScalesWithWindow()
    {
        TrendSample[] samples = [Cpu(0, 10), Cpu(2, 20)];

        TrendChart five = TrendChartBuilder.Build("CPU", "%", samples, TrendGroup.CpuMemory, Interval, 100, 100, "無");
        TrendChart hour = TrendChartBuilder.Build("CPU", "%", samples, TrendGroup.CpuMemory, Interval, 100, 100, "無", window: TimeSpan.FromHours(1));

        Assert.Equal(3.0 / 300, five.HoverTolerance, 9); // 至少 3 秒
        Assert.Equal(3.0 / 3600, hour.HoverTolerance, 9);
    }

    [Fact]
    public void RangeOptionsFitRetention()
    {
        Assert.Equal(["5 分", "15 分", "1 小時"], TrendRange.Options.Select(r => r.Label));
        Assert.All(TrendRange.Options, r => Assert.True(r.Window <= TrendHistory.Retention));
        Assert.Equal(TrendHistory.DefaultWindow, TrendRange.Options[0].Window);
    }
}
