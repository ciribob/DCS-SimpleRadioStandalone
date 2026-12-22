using System;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using System.Windows.Media;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Utils.ValueConverters;

/// <summary>The colours of the overlays. A yes or no takes its two from the parameter: "Red,White" is red for yes.</summary>
public sealed class OverlayBrushConverter : IValueConverter
{
    public static readonly OverlayBrushConverter Instance = new();
    private static readonly BrushConverter Brushes = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var name = value switch
        {
            RadioLight.Idle => "Orange",
            RadioLight.Selected => "Green",
            RadioLight.Simultaneous => "DarkBlue",
            RadioLight.Active => "#96FF6D",
            RadioLight.ActiveSimultaneous => "#4F86FF",
            Reception.None => "#00FF00",
            Reception.Main => "White",
            bool yes when parameter is string colours => yes ? colours.Split(',').First() : colours.Split(',').Last(),
            _ => "Red" // no radio, or guard
        };
        return Brushes.ConvertFromInvariantString(name);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}