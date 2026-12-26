using System.Threading.Tasks;
using NLog;
using SRS.Client.Net;
using SRS.Settings;

namespace SRS.Client.ViewModels;

/// <summary>
///     The game says which server it is on, and the settings and the user decide what comes of it. It says so again and
///     again, also while the user is asked: one question is enough, and only the last server counts.
/// </summary>
internal sealed class GameServerOffers(
    ConnectionViewModel connection,
    ISettingsStore<ClientSettings> settings,
    IClientDialogs dialogs)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private bool _isBusy;
    private string? _next;

    /// <summary>Only on the thread of the user interface.</summary>
    public async Task OfferAsync(string address)
    {
        _next = address;
        if (_isBusy) return;

        _isBusy = true;
        try
        {
            string? handled = null;
            while (_next is { } next)
            {
                _next = null;
                if (next != handled) await HandleAsync(next);
                handled = next;
            }
        }
        finally
        {
            _isBusy = false;
        }
    }

    private async Task HandleAsync(string address)
    {
        if (!settings.Current.AutoConnect)
        {
            Logger.Info($"Ignoring auto connect message for {address} - auto connect is off");
            return;
        }

        if (!connection.IsConnected)
        {
            if (settings.Current.AutoConnectPrompt && !await dialogs.AskToConnectAsync(address)) return;
            if (connection.IsConnected) return; // by the user, meanwhile

            Logger.Info($"Received auto connect message for {address} - Connecting");
            connection.ServerAddress = address;
            await connection.ConnectAsync();
            return;
        }

        if (ServerEndpoint.IsSame(connection.ConnectedTo, address))
        {
            Logger.Info($"Ignoring auto connect message as we are already connected to the server {address}");
            return;
        }

        if (settings.Current.AutoConnectMismatchPrompt &&
            !await dialogs.AskToSwitchServerAsync(address, connection.ConnectedTo)) return;

        await connection.SwitchToAsync(address);
    }
}
