using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace AffiliateFactory.Desktop.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var flag = value is bool b && b;
        if (Invert) flag = !flag;
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class IconKeyToGeometryConverter : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string key && System.Windows.Application.Current?.TryFindResource(key) is Geometry geometry)
            return geometry;
        return null;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class StatusSeverityBrushConverter : IValueConverter
{
    public bool IsBackground { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var raw = (value?.ToString() ?? "").ToUpperInvariant();
        string key;
        if (raw.Contains("VERIFIED") || raw.Contains("ĐÃ LƯU") || raw.Contains("SUCCESS") || raw.Contains("CONNECTED") || raw.Contains("INFORMATION"))
            key = IsBackground ? "SuccessSubtleBrush" : "SuccessBrush";
        else if (raw.Contains("ERROR") || raw.Contains("BLOCKED") || raw.Contains("REQUIRES") || raw.Contains("FAILED"))
            key = IsBackground ? "ErrorSubtleBrush" : "ErrorBrush";
        else if (raw.Contains("WARN") || raw.Contains("MANUAL") || raw.Contains("CHƯA"))
            key = IsBackground ? "WarningSubtleBrush" : "WarningBrush";
        else
            key = IsBackground ? "InfoSubtleBrush" : "InfoBrush";

        return System.Windows.Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
