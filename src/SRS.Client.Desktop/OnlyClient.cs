using System.Threading;

namespace SRS.Client.Desktop;

/// <summary>Two clients would listen to the same game. The WPF and the Avalonia client look for each other as well.</summary>
public static class OnlyClient
{
    private static Mutex? _held;

    /// <returns>False if there already is one.</returns>
    public static bool Claim()
    {
        // kept for as long as the program runs
        _held = new Mutex(true, "DCS-SimpleRadioStandalone", out var created);
        return created;
    }
}
