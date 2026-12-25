using System;
using System.Linq;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace SRS.Client.Avalonia;

public static class MainWindowConverters
{
    private static readonly Bitmap Connected = Load("status-connected");
    private static readonly Bitmap Disconnected = Load("status-disconnected");
    private static readonly Bitmap Failed = Load("status-disconnected-error");

    /// <summary>The icon for whether something is connected, and whether the connection to the server failed.</summary>
    public static readonly IMultiValueConverter Status = new FuncMultiValueConverter<bool, Bitmap>(values =>
        values.ToList() is [var connected, var failed] && !connected && failed ? Failed :
        values.FirstOrDefault() ? Connected : Disconnected);

    /// <summary>The buttons are in capitals, as in the WPF client.</summary>
    public static readonly IValueConverter Capitals =
        new FuncValueConverter<object?, string?>(text => text?.ToString()?.ToUpperInvariant());

    /// <summary>The colour of a side: red, blue, or white for everyone else.</summary>
    public static readonly IValueConverter Side = new FuncValueConverter<int, IBrush>(coalition =>
        coalition switch { 1 => Brushes.Red, 2 => Brushes.Blue, _ => Brushes.White });

    private static Bitmap Load(string name)
    {
        return new Bitmap(AssetLoader.Open(new Uri($"avares://SR-ClientRadio-Avalonia/Assets/{name}.png")));
    }
}
