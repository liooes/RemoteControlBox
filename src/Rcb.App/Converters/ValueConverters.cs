using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Rcb.App.Services;

namespace Rcb.App.Converters;

/// <summary>通讯状态 → 状态标签背景色。</summary>
public sealed class ConnectionStatusToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush Online = Create(0x16, 0xA3, 0x4A);
    private static readonly SolidColorBrush Connecting = Create(0xD9, 0x77, 0x06);
    private static readonly SolidColorBrush Fault = Create(0xDC, 0x26, 0x26);
    private static readonly SolidColorBrush Disconnected = Create(0x9C, 0xA3, 0xAF);

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        ConnectionStatus.Online => Online,
        ConnectionStatus.Connecting => Connecting,
        ConnectionStatus.Fault => Fault,
        _ => Disconnected,
    };

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush Create(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>字符串为空时折叠元素（用于错误提示行）。</summary>
public sealed class StringToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>true/false → 危险色/普通色（用于设置窗口的状态行）。</summary>
public sealed class BoolToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush Error = Create(0xDC, 0x26, 0x26);
    private static readonly SolidColorBrush Normal = Create(0x16, 0xA3, 0x4A);

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Error : Normal;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush Create(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}