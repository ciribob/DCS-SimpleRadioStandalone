using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NLog;
using SRS.Client.Core;
using SRS.Settings;

namespace SRS.Client.ViewModels;

/// <summary>Connects to the server the user or the game wants, and to the audio devices with it.</summary>
public sealed partial class ConnectionViewModel : ObservableObject
{
    private const int DefaultPort = 5002;
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan SwitchDelay = TimeSpan.FromSeconds(2);
    private readonly AudioViewModel _audio;
    private readonly ISRSClient _client;
    private readonly IClientDialogs _dialogs;
    private readonly ISettingsStore<ClientSettings> _settings;
    private readonly UIThread _ui = new();

    /// <summary>False while a connection is being prepared.</summary>
    [ObservableProperty] private bool _canConnect = true;

    /// <summary>The last connection failed or was lost, rather than ended by the user.</summary>
    [ObservableProperty] private bool _hasFailed;

    /// <summary>Also while connecting: the user can stop it.</summary>
    [ObservableProperty] private bool _isConnected;

    [ObservableProperty] private bool _isVoiceConnected;
    private int _attempt;
    private Task _leaving = Task.CompletedTask;
    private bool _handlingOffer;
    private string? _nextOffer;

    /// <summary>What the connection was made with. <see cref="ServerAddress" /> can change meanwhile, for the next one.</summary>
    private string _connectedTo = "";
    private int _preparing;

    /// <summary>Finds the addresses of a server name.</summary>
    internal Func<string, Task<IPAddress[]>> Lookup { get; set; } = Dns.GetHostAddressesAsync;

    /// <summary>Make it on the thread of the user interface.</summary>
    public ConnectionViewModel(ISRSClient client, AudioViewModel audio, IClientDialogs dialogs)
    {
        _client = client;
        _audio = audio;
        _dialogs = dialogs;
        _settings = client.Session.Settings;
        client.Connected += _ => _ui.RunAsync(OnConnectedAsync);
        client.Disconnected += why => _ui.RunAsync(() => OnDisconnectedAsync(why));
    }

    public string ServerAddress
    {
        get => _settings.Current.LastServer;
        set
        {
            if (value == null) return;

            _settings.Update(s => s with { LastServer = value });
            OnPropertyChanged();
        }
    }

    /// <summary>Connects to <see cref="ServerAddress" />, unless there already is a connection.</summary>
    public async Task ConnectAsync()
    {
        if (IsConnected || !CanConnect) return;

        _preparing++;
        CanConnect = false;
        try
        {
            await PrepareAsync();
        }
        finally
        {
            CanConnect = --_preparing == 0;
        }
    }

    /// <summary>
    ///     The game is on this server. Can be called on any thread. The game says it again and again, also while the user
    ///     is asked: one question is enough, and only the last server counts.
    /// </summary>
    public Task OfferAsync(string address)
    {
        return _ui.RunAsync(async () =>
        {
            _nextOffer = address;
            if (_handlingOffer) return;

            _handlingOffer = true;
            try
            {
                string? handled = null;
                while (_nextOffer is { } next)
                {
                    _nextOffer = null;
                    if (next != handled) await HandleOfferAsync(next);
                    handled = next;
                }
            }
            finally
            {
                _handlingOffer = false;
            }
        });
    }

    private async Task HandleOfferAsync(string address)
    {
        if (!_settings.Current.AutoConnect)
        {
            Logger.Info($"Ignoring auto connect message for {address} - auto connect is off");
            return;
        }

        if (!IsConnected)
        {
            if (_settings.Current.AutoConnectPrompt && !await _dialogs.AskToConnectAsync(address)) return;
            if (IsConnected) return; // by the user, meanwhile

            Logger.Info($"Received auto connect message for {address} - Connecting");
            ServerAddress = address;
            await ConnectAsync();
            return;
        }

        if (IsSameServer(_connectedTo, address))
        {
            Logger.Info($"Ignoring auto connect message as we are already connected to the server {address}");
            return;
        }

        if (_settings.Current.AutoConnectMismatchPrompt &&
            !await _dialogs.AskToSwitchServerAsync(address, _connectedTo)) return;

        Logger.Info($"Switching from {_connectedTo} to {address}");
        ServerAddress = address;
        _preparing++;
        CanConnect = false;
        try
        {
            Leave();
            await Task.Delay(SwitchDelay);
            await PrepareAsync();
        }
        finally
        {
            CanConnect = --_preparing == 0;
        }
    }

    /// <summary>Doesn't wait until the server is told.</summary>
    public void Leave()
    {
        End();
        _leaving = _client.DisconnectAsync();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleAsync()
    {
        if (IsConnected) Leave();
        else await ConnectAsync();
    }

    private async Task PrepareAsync()
    {
        _audio.StopPreview();

        // or the end of the last connection would end this one too
        await _leaving;
        _audio.StopPreview(); // the user may have started one meanwhile
        _connectedTo = ServerAddress;
        IsConnected = _audio.IsConnected = true;
        await _audio.WarnAboutSameDeviceAsync();

        var attempt = ++_attempt;
        IPEndPoint? server = null;
        try
        {
            server = await ResolveAsync(_connectedTo);
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            Logger.Info($"Not a server address: {ex.Message}");
        }

        // in the meantime the user left, or the game wants another server
        if (attempt != _attempt || !IsConnected) return;

        if (server != null)
        {
            // how it goes comes as an event
            _ = JoinAsync(server);
            return;
        }

        IsConnected = _audio.IsConnected = false;
        // not awaited: while it is open the game may choose a server
        _ = _dialogs.ShowInvalidAddressAsync();
    }

    private async Task JoinAsync(IPEndPoint server)
    {
        try
        {
            await _client.ConnectAsync(server);
        }
        catch (SRSConnectionException ex) when (ex.Disconnect.Reason == SRSDisconnectReason.IncompatibleServer)
        {
            Logger.Warn(ex.Message);
            await _dialogs.ShowIncompatibleServerAsync(ex.Disconnect.ServerVersion);
        }
        catch (Exception ex)
        {
            Logger.Info($"Could not connect to {server}: {ex.Message}");
        }
    }

    private Task OnConnectedAsync()
    {
        // the user changed their mind in the meantime
        if (!_leaving.IsCompleted) return Task.CompletedTask;

        HasFailed = false;
        IsConnected = _audio.IsConnected = true;
        _audio.PlayConnectionSound(true);

        if (_client.Voice is not { } voice) return Task.CompletedTask;

        voice.ReadyChanged += ready => _ = _ui.RunAsync(() =>
        {
            IsVoiceConnected = ready && IsConnected;
            return Task.CompletedTask;
        });
        try
        {
            _audio.Start(voice);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Unable to get audio device - Disconnecting");
            Leave();

            // not awaited: the connection ends after this handler
            _ = _dialogs.ShowAudioProblemAsync(SoundProblem.From(ex, true));
        }

        return Task.CompletedTask;
    }

    private Task OnDisconnectedAsync(SRSDisconnect why)
    {
        HasFailed = why.Reason != SRSDisconnectReason.Requested;
        End();
        return Task.CompletedTask;
    }

    private void End()
    {
        if (IsConnected) _audio.PlayConnectionSound(false);

        IsConnected = _audio.IsConnected = false;
        try
        {
            _audio.Stop();
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Failed to stop the audio devices");
        }

        IsVoiceConnected = false;
    }

    private static bool IsSameServer(string one, string other)
    {
        return WithPort(one).Equals(WithPort(other), StringComparison.OrdinalIgnoreCase);

        static string WithPort(string address)
        {
            address = address.Trim();
            return address.Contains(':') ? address : $"{address}:{DefaultPort}";
        }
    }

    /// <summary>Null when there is no IPv4 address.</summary>
    private async Task<IPEndPoint?> ResolveAsync(string address)
    {
        var parts = address.Trim().Split(':');
        var port = DefaultPort;
        if (parts.Length > 1 && !int.TryParse(parts[1], out port))
            throw new ArgumentException("The port is not a number");

        var ip = (await Lookup(parts[0]))
            .FirstOrDefault(ip => ip.AddressFamily == AddressFamily.InterNetwork);
        return ip == null ? null : new IPEndPoint(ip, port);
    }
}