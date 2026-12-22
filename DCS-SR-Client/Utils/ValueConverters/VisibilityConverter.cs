using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Utils.ValueConverters;

/// <summary>Shows something for true, a number above 0 or a text. The parameter "Not" turns that around.</summary>
public sealed class VisibilityConverter : IValueConverter
{
    /// <summary>What is not shown takes no space.</summary>
    public static readonly VisibilityConverter Collapse = new(Visibility.Collapsed);

    /// <summary>What is not shown leaves a gap, so nothing moves.</summary>
    public static readonly VisibilityConverter Hide = new(Visibility.Hidden);

    private readonly Visibility _otherwise;

    private VisibilityConverter(Visibility otherwise)
    {
        _otherwise = otherwise;
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var isShown = value switch { bool yes => yes, int number => number > 0, string text => text != "", _ => false };
        return isShown != parameter is "Not" ? Visibility.Visible : _otherwise;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}