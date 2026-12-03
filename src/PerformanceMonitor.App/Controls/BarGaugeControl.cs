using System.Windows;
using System.Windows.Media;

namespace PerformanceMonitor.App.Controls;

/// <summary>
/// 橫條圖：底色軌道加上依比例填色的長條，可選一條門檻刻線。顏色取自主題資源，達告警條件時改用錯誤色。
/// 只負責繪製；數值與是否告警由 Presentation 計算。
/// </summary>
public sealed class BarGaugeControl : FrameworkElement
{
    /// <summary>長條比例（0～1）；null 時不畫（無法取得數值）。</summary>
    public static readonly DependencyProperty RatioProperty = DependencyProperty.Register(
        nameof(Ratio), typeof(double?), typeof(BarGaugeControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>門檻刻線位置（0～1）；null 時不畫。</summary>
    public static readonly DependencyProperty MarkerRatioProperty = DependencyProperty.Register(
        nameof(MarkerRatio), typeof(double?), typeof(BarGaugeControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>第二條門檻刻線位置（0～1，虛線，例如磁碟 GB 門檻）；null 時不畫。</summary>
    public static readonly DependencyProperty SecondMarkerRatioProperty = DependencyProperty.Register(
        nameof(SecondMarkerRatio), typeof(double?), typeof(BarGaugeControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>是否已達告警條件（長條改為錯誤色）。</summary>
    public static readonly DependencyProperty IsAlertProperty = DependencyProperty.Register(
        nameof(IsAlert), typeof(bool), typeof(BarGaugeControl), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Radius = 3;

    /// <summary>長條比例。</summary>
    public double? Ratio
    {
        get => (double?)GetValue(RatioProperty);
        set => SetValue(RatioProperty, value);
    }

    /// <summary>門檻刻線位置。</summary>
    public double? MarkerRatio
    {
        get => (double?)GetValue(MarkerRatioProperty);
        set => SetValue(MarkerRatioProperty, value);
    }

    /// <summary>第二條門檻刻線位置。</summary>
    public double? SecondMarkerRatio
    {
        get => (double?)GetValue(SecondMarkerRatioProperty);
        set => SetValue(SecondMarkerRatioProperty, value);
    }

    /// <summary>是否已達告警條件。</summary>
    public bool IsAlert
    {
        get => (bool)GetValue(IsAlertProperty);
        set => SetValue(IsAlertProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (Ratio is not double ratio || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        double height = Math.Min(ActualHeight, 10);
        double top = (ActualHeight - height) / 2;
        var track = new Rect(0, top, ActualWidth, height);
        drawingContext.DrawRoundedRectangle((Brush)FindResource("BorderBrush"), null, track, Radius, Radius);

        // 長條寬度照實際比例，不設最小寬度（避免極小比例被放大）；太窄時縮小圓角，至少畫 1 px 讓非 0 值看得到。
        double width = Math.Clamp(ratio, 0, 1) * ActualWidth;
        if (width > 0)
        {
            Brush fill = IsAlert ? (Brush)FindResource("ErrorBrush") : SeriesBrush.For(0);
            double drawn = Math.Max(width, 1);
            double radius = Math.Min(Radius, drawn / 2);
            drawingContext.DrawRoundedRectangle(fill, null, new Rect(0, top, drawn, height), radius, radius);
        }

        Brush markerBrush = (Brush)FindResource("TextBrush");
        if (MarkerRatio is double marker)
        {
            DrawMarker(drawingContext, new Pen(markerBrush, 1.5), marker, top, height);
        }

        if (SecondMarkerRatio is double second)
        {
            DrawMarker(drawingContext, new Pen(markerBrush, 1.5) { DashStyle = new DashStyle([1.5, 1.5], 0) }, second, top, height);
        }
    }

    private void DrawMarker(DrawingContext drawingContext, Pen pen, double ratio, double top, double height)
    {
        pen.Freeze();
        double x = Math.Clamp(ratio, 0, 1) * ActualWidth;
        drawingContext.DrawLine(pen, new Point(x, top - 2), new Point(x, top + height + 2));
    }
}
