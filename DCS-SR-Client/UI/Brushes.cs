using System.Windows.Media;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI
{
    internal static class Brushes
    {
        // Color palette.
        internal static SolidColorBrush Red = new(Colors.Red);
        internal static SolidColorBrush Green = new(Colors.Green);
        internal static SolidColorBrush ElectricGreen = new SolidColorBrush((Color) ColorConverter.ConvertFromString("#00FF00"));
        internal static SolidColorBrush LightGreen = new((Color)ColorConverter.ConvertFromString("#96FF6D"));
        internal static SolidColorBrush White = new(Colors.White);
        internal static SolidColorBrush Blue = new(Colors.Blue);
        internal static SolidColorBrush DarkBlue = new(Colors.DarkBlue);
        internal static SolidColorBrush LightBlue = new((Color)ColorConverter.ConvertFromString("#4F86FF"));
        internal static SolidColorBrush Orange = new(Colors.Orange);
        internal static SolidColorBrush Black = new(Colors.Black);


        // Semantic.
        internal static SolidColorBrush Transmitting = LightGreen;
        internal static SolidColorBrush Receiving = Transmitting;
        internal static SolidColorBrush AlsoTransmitting = LightBlue;
        internal static SolidColorBrush Retransmitting = Red;

        internal static SolidColorBrush Selected = Green;
        internal static SolidColorBrush SelectedSimultaneous = DarkBlue;
        internal static SolidColorBrush Idle = Orange;
        internal static SolidColorBrush Disabled = Red;
        internal static SolidColorBrush SecondaryReceiver = Red;
        internal static SolidColorBrush PrimaryReceiver = White;
        

    }
}
