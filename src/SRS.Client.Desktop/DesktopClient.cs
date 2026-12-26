using System;
using System.Threading.Tasks;
using NLog;
using SRS.Adapters.DCS;
using SRS.Audio.Devices;
using SRS.Client.Core;
using SRS.Client.ViewModels;
using SRS.Input;
using SRS.Updates;

namespace SRS.Client.Desktop;

/// <summary>
///     Everything a desktop client consists of besides its windows: sound, keys, view models, and connecting to the server
///     that DCS or the command line names. Make and use it on the thread of the windows.
/// </summary>
public sealed class DesktopClient : IDisposable
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly DCSAutoConnect _autoConnect;
    private readonly IDesktopWindows _windows;

    /// <param name="keys">Called when the devices are needed.</param>
    public DesktopClient(ISRSClient client, IAudioBackend sound, Func<IInputBackend> keys, IClientDialogs dialogs,
        IDesktopWindows windows, IUpdates? updates = null)
    {
        var settings = client.Session.Settings;
        _windows = windows;
        var desktopKeys = new DesktopKeys(keys, client.Session, dialogs);
        desktopKeys.Pressed += windows.Press;
        Main = new MainViewModel(client, new DesktopAudio(sound, desktopKeys, settings), dialogs, windows,
            new CsvFavouriteServerStore(Environment.CurrentDirectory), desktopKeys, updates ?? new GitHubUpdates(), TranslatedWords.Get());
        _autoConnect = new DCSAutoConnect(() => DCSSettings.In(settings).Current.DCSAutoConnectPort, Main.Connection.OfferAsync);
    }

    /// <summary>What the main window shows. Refresh it several times a second.</summary>
    public MainViewModel Main { get; }

    /// <summary>Listens to DCS and looks for a new release.</summary>
    /// <param name="host">A server to connect to, or null.</param>
    public void Start(string? host)
    {
        _autoConnect.Start();
        _ = Main.CheckForUpdateAsync();
        if (host != null) _ = ConnectLaterAsync(host);
    }

    /// <summary>The main window closes.</summary>
    public void Dispose()
    {
        _autoConnect.Dispose();
        Main.Close();
        _windows.CloseAll();
    }

    private async Task ConnectLaterAsync(string address)
    {
        await Task.Delay(2000);
        Logger.Info($"Received -host={address} argument, connecting to {address}");
        if (Main.Connection.IsConnected)
        {
            Logger.Info("Already connected, ignoring it");
            return;
        }

        Main.Connection.ServerAddress = address;
        await Main.Connection.ConnectAsync();
    }
}
