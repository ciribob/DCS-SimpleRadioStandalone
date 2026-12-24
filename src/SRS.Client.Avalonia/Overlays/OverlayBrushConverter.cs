using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using SRS.Client.ViewModels.Overlays;

namespace SRS.Client.Avalonia.Overlays;

/// <summary>The colours of the overlays. A yes or no takes its two from the parameter: "Red,White" is red for yes.</summary>
public sealed class OverlayBrushConverter : IValueConverter
{
    public static readonly OverlayBrushConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return Brush.Parse(value switch
        {
            RadioLight.Idle => "Orange",
            RadioLight.Selected => "Green",
            RadioLight.Simultaneous => "DarkBlue",
            RadioLight.Active => "#96FF6D",
            RadioLight.ActiveSimultaneous => "#4F86FF",
            ReceiveLight.None => "#00FF00",
            ReceiveLight.Main => "White",
            bool yes when parameter is string colours => colours.Split(',')[yes ? 0 : 1],
            _ => "Red" // no radio, or guard
        });
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
