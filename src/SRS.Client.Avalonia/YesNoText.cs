using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace SRS.Client.Avalonia;

/// <summary>A button that says what it will do next.</summary>
public sealed class YesNoText : IValueConverter
{
    public string? Yes { get; set; }
    public string? No { get; set; }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is true ? Yes : No;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
