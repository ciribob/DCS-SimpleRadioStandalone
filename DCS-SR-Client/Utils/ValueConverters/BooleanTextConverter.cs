using System;
using System.Globalization;
using System.Windows.Data;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Utils.ValueConverters;

/// <summary>Shows one of two texts.</summary>
public sealed class BooleanTextConverter : IValueConverter
{
    public string True { get; set; }
    public string False { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? True : False;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}