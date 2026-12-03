using System.Windows;
using System.Windows.Media;
using PerformanceMonitor.Presentation.Text;

namespace PerformanceMonitor.App.Controls;

/// <summary>
/// 弧形量表（儀表板）：270° 底軌加上依比例的弧，顏色依狀態分類（正常綠、暖機琥珀、錯誤紅、無法使用灰）。
/// 只負責繪製；中央數值由 XAML 疊在上方。比例為 null（無法取得）時只畫底軌。
/// </summary>
public sealed class GaugeControl : FrameworkElement
{
    /// <summary>弧長比例（0～1）。</summary>
    public static readonly DependencyProperty RatioProperty = DependencyProperty.Register(
        nameof(Ratio), typeof(double?), typeof(GaugeControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>狀態分類（決定弧的顏色）。</summary>
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(StatusKind), typeof(GaugeControl), new FrameworkPropertyMetadata(StatusKind.Inactive, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Sweep = 270;
    private const double StartAngle = 135; // 從左下方開始，順時針到右下方
    private const double Thickness = 8;

    /// <summary>弧長比例。</summary>
    public double? Ratio
    {
        get => (double?)GetValue(RatioProperty);
        set => SetValue(RatioProperty, value);
    }

    /// <summary>狀態分類。</summary>
    public StatusKind Kind
    {
        get => (StatusKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        double size = Math.Min(ActualWidth, ActualHeight * 1.15);
        if (size <= Thickness * 2)
        {
            return;
        }

        double radius = (size - Thickness) / 2;
        var center = new Point(ActualWidth / 2, (Thickness / 2) + radius);
        var track = new Pen((Brush)FindResource("GaugeTrackBrush"), Thickness);
        track.Freeze();
        drawingContext.DrawGeometry(null, track, Arc(center, radius, Sweep));

        if (Ratio is double ratio && ratio > 0)
        {
            string key = Kind switch
            {
                StatusKind.Ok => "OkBrush",
                StatusKind.Pending => "PendingBrush",
                StatusKind.Error => "ErrorBrush",
                _ => "InactiveBrush",
            };
            var value = new Pen((Brush)FindResource(key), Thickness);
            value.Freeze();
            drawingContext.DrawGeometry(null, value, Arc(center, radius, Math.Max(Math.Clamp(ratio, 0, 1) * Sweep, 1)));
        }
    }

    private static StreamGeometry Arc(Point center, double radius, double sweep)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(PointAt(center, radius, StartAngle), isFilled: false, isClosed: false);
            context.ArcTo(
                PointAt(center, radius, StartAngle + sweep), new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static Point PointAt(Point center, double radius, double degrees)
    {
        double radians = degrees * Math.PI / 180;
        return new Point(center.X + (radius * Math.Cos(radians)), center.Y + (radius * Math.Sin(radians)));
    }
}
