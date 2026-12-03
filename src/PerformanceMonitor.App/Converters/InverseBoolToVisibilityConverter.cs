using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace PerformanceMonitor.App.Converters;

/// <summary>true 時收起、false 時顯示（例如「沒有資料」的提示文字）。</summary>
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        DependencyProperty.UnsetValue;
}
