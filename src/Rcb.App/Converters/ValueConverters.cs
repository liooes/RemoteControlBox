using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Rcb.App.Services;

namespace Rcb.App.Converters;

/// <summary>通讯状态 → 圆点 / 强调色。</summary>
public sealed class ConnectionStatusToBrushConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        ConnectionStatus.Online => PaletteBrush.Online,
        ConnectionStatus.Connecting => PaletteBrush.Connecting,
        ConnectionStatus.Fault => PaletteBrush.Fault,
        _ => PaletteBrush.Disconnected,
    };

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>通讯状态 → 状态胶囊的浅色底。</summary>
public sealed class ConnectionStatusToTintBrushConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        ConnectionStatus.Online => PaletteBrush.OnlineTint,
        ConnectionStatus.Connecting => PaletteBrush.ConnectingTint,
        ConnectionStatus.Fault => PaletteBrush.FaultTint,
        _ => PaletteBrush.DisconnectedTint,
    };

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>通讯状态 → 状态胶囊上的文字色（与浅色底配套的深色）。</summary>
public sealed class ConnectionStatusToTextBrushConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        ConnectionStatus.Online => PaletteBrush.OnlineText,
        ConnectionStatus.Connecting => PaletteBrush.ConnectingText,
        ConnectionStatus.Fault => PaletteBrush.FaultText,
        _ => PaletteBrush.DisconnectedText,
    };

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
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
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? PaletteBrush.Fault : PaletteBrush.Online;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>转换器共用的画笔集合，全部冻结以便多线程安全复用。</summary>
internal static class PaletteBrush
{
    /// <summary>通讯正常。</summary>
    internal static readonly SolidColorBrush Online = Create(0x34, 0xC7, 0x59);

    /// <summary>连接中。</summary>
    internal static readonly SolidColorBrush Connecting = Create(0xFF, 0x9F, 0x0A);

    /// <summary>通讯异常。</summary>
    internal static readonly SolidColorBrush Fault = Create(0xFF, 0x3B, 0x30);

    /// <summary>未连接。</summary>
    internal static readonly SolidColorBrush Disconnected = Create(0x9A, 0x9A, 0xA0);

    /// <summary>通讯正常的胶囊底色。</summary>
    internal static readonly SolidColorBrush OnlineTint = Create(0xE8, 0xF9, 0xEE);

    /// <summary>连接中的胶囊底色。</summary>
    internal static readonly SolidColorBrush ConnectingTint = Create(0xFF, 0xF4, 0xE3);

    /// <summary>通讯异常的胶囊底色。</summary>
    internal static readonly SolidColorBrush FaultTint = Create(0xFF, 0xEC, 0xEB);

    /// <summary>未连接的胶囊底色。</summary>
    internal static readonly SolidColorBrush DisconnectedTint = Create(0xEF, 0xEF, 0xF2);

    /// <summary>通讯正常的文字色。</summary>
    internal static readonly SolidColorBrush OnlineText = Create(0x1B, 0x7F, 0x3B);

    /// <summary>连接中的文字色。</summary>
    internal static readonly SolidColorBrush ConnectingText = Create(0xA8, 0x5B, 0x00);

    /// <summary>通讯异常的文字色。</summary>
    internal static readonly SolidColorBrush FaultText = Create(0xC7, 0x25, 0x1C);

    /// <summary>未连接的文字色。</summary>
    internal static readonly SolidColorBrush DisconnectedText = Create(0x6E, 0x6E, 0x73);

    private static SolidColorBrush Create(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}