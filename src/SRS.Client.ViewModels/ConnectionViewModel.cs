using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NLog;
using SRS.Client.Core;
using SRS.Client.Net;
using SRS.Settings;

namespace SRS.Client.ViewModels;

/// <summary>Connects to the server the user or the game wants, and to the audio devices with it.</summary>
public sealed partial class ConnectionViewModel : ObservableObject
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan SwitchDelay = TimeSpan.FromSeconds(2);
    private readonly AudioViewModel _audio;
    private readonly ISRSClient _client;
    private readonly IClientDialogs _dialogs;
    private readonly ISettingsStore<ClientSettings> _settings;
    private readonly UIThread _ui = new();

    /// <summary>The last connection failed or was lost, rather than ended by the user.</summary>
    [ObservableProperty] private bool _hasFailed;

    [ObservableProperty] private bool _isVoiceConnected;
    private readonly GameServerOffers _offers;
    private int _attempt;
    private Task _leaving = Task.CompletedTask;
    private State _state = State.Idle;

    private enum State
    {
        Idle,

        /// <summary>The last connection has to end first.</summary>
        Waiting,

        /// <summary>The address is looked up.</summary>
        Preparing,

        /// <summary>Or trying to.</summary>
        Connected
    }

    /// <summary>False while a connection is being prepared.</summary>
    public bool CanConnect => _state is State.Idle or State.Connected;

    /// <summary>Also while connecting: the user can stop it.</summary>
    public bool IsConnected => _state is State.Preparing or State.Connected;

    /// <summary>What the connection was made with. <see cref="ServerAddress" /> can change meanwhile, for the next one.</summary>
    internal string ConnectedTo { get; private set; } = "";

    /// <summary>Finds the addresses of a server name.</summary>
    internal Func<string, Task<IPAddress[]>> Lookup { get; set; } = Dns.GetHostAddressesAsync;

    /// <summary>Make it on the thread of the user interface.</summary>
    public ConnectionViewModel(ISRSClient client, AudioViewModel audio, IClientDialogs dialogs)
    {
        _client = client;
        _audio = audio;
        _dialogs = dialogs;
        _settings = client.Session.Settings;
        _offers = new GameServerOffers(this, _settings, dialogs);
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
        if (_state == State.Idle) await PrepareAsync(TimeSpan.Zero);
    }

    /// <summary>The game is on this server. Can be called on any thread, and as often as the game says it.</summary>
    public Task OfferAsync(string address)
    {
        return _ui.RunAsync(() => _offers.OfferAsync(address));
    }

    internal async Task SwitchToAsync(string address)
    {
        Logger.Info($"Switching from {ConnectedTo} to {address}");
        ServerAddress = address;
        Leave();
        await PrepareAsync(SwitchDelay);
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

    private async Task PrepareAsync(TimeSpan delay)
    {
        var attempt = ++_attempt;
        Become(State.Waiting);
        try
        {
            await Task.Delay(delay);
            _audio.StopPreview();

            // or the end of the last connection would end this one too
            await _leaving;
            _audio.StopPreview(); // the user may have started one meanwhile
            ConnectedTo = ServerAddress;
            Become(State.Preparing);
            await _audio.WarnAboutSameDeviceAsync();

            IPEndPoint? server = null;
            try
            {
                server = await ServerEndpoint.ResolveAsync(ConnectedTo, Lookup);
            }
            catch (Exception ex) when (ex is SocketException or ArgumentException)
            {
                Logger.Info($"Not a server address: {ex.Message}");
            }

            // in the meantime the user left, or the game wants another server
            if (attempt != _attempt || _state != State.Preparing) return;

            if (server != null)
            {
                Become(State.Connected);
                // how it goes comes as an event
                _ = JoinAsync(server);
                return;
            }

            Become(State.Idle);
            // not awaited: while it is open the game may choose a server
            _ = _dialogs.ShowInvalidAddressAsync();
        }
        finally
        {
            // not when a later attempt goes on
            if (attempt == _attempt && !CanConnect) Become(State.Idle);
        }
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
        Become(State.Connected);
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
            _ = _dialogs.ShowAudioProblemAsync(SoundProblem.From(ex, true, _audio.Words));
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

        Become(State.Idle);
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

    private void Become(State state)
    {
        _state = state;
        _audio.IsConnected = IsConnected;
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(CanConnect));
    }
}
