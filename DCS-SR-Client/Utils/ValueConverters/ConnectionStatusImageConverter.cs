using System;
using System.Globalization;
using System.Windows.Data;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Utils.ValueConverters;

/// <summary>The icon for whether something is connected, and whether the connection to the server failed.</summary>
internal class ConnectionStatusImageConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values[0] is true) return Images.IconConnected;

        return values[1] is true ? Images.IconDisconnectedError : Images.IconDisconnected;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}