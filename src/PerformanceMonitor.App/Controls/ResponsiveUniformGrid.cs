using System.Windows;
using System.Windows.Controls.Primitives;

namespace PerformanceMonitor.App.Controls;

/// <summary>
/// 依可用寬度自動決定欄數的等寬網格：每欄至少 <see cref="MinItemWidth"/>，最多為項目數。
/// 視窗放大時一列放更多面板，縮小時自動換行，面板寬度一致（不像 WrapPanel 右側留下參差空白）。
/// </summary>
public sealed class ResponsiveUniformGrid : UniformGrid
{
    /// <summary>每欄最小寬度。</summary>
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
        nameof(MinItemWidth), typeof(double), typeof(ResponsiveUniformGrid), new FrameworkPropertyMetadata(200d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>每欄最小寬度。</summary>
    public double MinItemWidth
    {
        get => (double)GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        int count = InternalChildren.Cast<UIElement>().Count(c => c.Visibility != Visibility.Collapsed);
        if (count > 0 && !double.IsInfinity(constraint.Width) && MinItemWidth > 0)
        {
            int columns = Math.Clamp((int)(constraint.Width / MinItemWidth), 1, count);
            if (Columns != columns)
            {
                Columns = columns;
            }
        }

        return base.MeasureOverride(constraint);
    }
}
