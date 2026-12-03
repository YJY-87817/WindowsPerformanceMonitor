using System.Globalization;
using System.Windows;
using System.Windows.Data;
using PerformanceMonitor.Presentation.ViewModels;

namespace PerformanceMonitor.App.Converters;

/// <summary>
/// 頁面 → 導覽列圖示字碼（Segoe Fluent Icons／Segoe MDL2 Assets，兩者字碼相同）。
/// 圖示屬於畫面呈現，所以放在 App 而不是 ViewModel。
/// </summary>
public sealed class PageIconConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        DashboardViewModel => "", // Tiles
        PerformanceViewModel => "", // Diagnostic（折線）
        ProcessViewModel => "", // BulletedList
        StatusViewModel => "", // Ringer（鈴鐺）
        ReportViewModel => "", // ReportDocument
        SettingsViewModel => "", // Settings
        _ => "", // Document
    };

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        DependencyProperty.UnsetValue;
}
