using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Media = System.Windows.Media;
using MacLike.Core.Domain.Common;

namespace MacLike.Core.App.Converters;

public sealed class SeverityToBrushConverter : IValueConverter
{
    private static readonly Media.SolidColorBrush ErrorBrush = Freeze(Media.Color.FromRgb(0xFF, 0x3B, 0x30));
    private static readonly Media.SolidColorBrush WarningBrush = Freeze(Media.Color.FromRgb(0xFF, 0x9F, 0x0A));
    private static readonly Media.SolidColorBrush InfoBrush = Freeze(Media.Color.FromRgb(0x8E, 0x8E, 0x93));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is Severity severity
            ? severity switch
            {
                Severity.Error => ErrorBrush,
                Severity.Warning => WarningBrush,
                _ => InfoBrush,
            }
            : InfoBrush;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();

    private static Media.SolidColorBrush Freeze(Media.Color color)
    {
        var brush = new Media.SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

public sealed class SeverityToTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is Severity severity
            ? severity switch
            {
                Severity.Error => "错误",
                Severity.Warning => "警告",
                _ => "提示",
            }
            : "提示";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class ScoreToBrushConverter : IValueConverter
{
    private static readonly Media.SolidColorBrush Good = Freeze(Media.Color.FromRgb(0x34, 0xC7, 0x59));
    private static readonly Media.SolidColorBrush Ok = Freeze(Media.Color.FromRgb(0x0A, 0x84, 0xFF));
    private static readonly Media.SolidColorBrush Warn = Freeze(Media.Color.FromRgb(0xFF, 0x9F, 0x0A));
    private static readonly Media.SolidColorBrush Bad = Freeze(Media.Color.FromRgb(0xFF, 0x3B, 0x30));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var score = value is int i ? i : 0;
        return score switch
        {
            >= 90 => Good,
            >= 75 => Ok,
            >= 60 => Warn,
            _ => Bad,
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();

    private static Media.SolidColorBrush Freeze(Media.Color color)
    {
        var brush = new Media.SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}


