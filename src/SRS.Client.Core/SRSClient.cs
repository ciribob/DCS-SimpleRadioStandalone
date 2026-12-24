using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using SRS.Client.Core.Voice;
using SRS.Client.Net;
using SRS.Protocol.Player;

namespace SRS.Client.Core;

/// <summary>Puts a <see cref="ClientSession" />, its connection, its voice and its games together.</summary>
public sealed class SRSClient : ISRSClient
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan AWACSTimeout = TimeSpan.FromSeconds(10);
    private readonly IReadOnlyList<Func<ClientSession, IGameAdapter>> _games;
    private readonly object _lock = new();

    private Connection? _connection;
    private bool _disposed;

    /// <param name="games">What supplies the radios. Each is made for every connection, and ends with it.</param>
    public SRSClient(ClientSession session, params IReadOnlyList<Func<ClientSession, IGameAdapter>> games)
    {
        Session = session;
        _games = games;
    }

    /// <summary>For voice activation (VOX). Made for every connection. Without it, every sound counts as speech.</summary>
    public Func<IVoiceDetector>? VoiceDetector { get; init; }

    public ClientSession Session { get; }
    public bool IsConnected => Session.Player.IsConnected;
    public VoiceClient? Voice { get; private set; }

    public event Func<IPEndPoint, Task>? Connected;
    public event Func<SRSDisconnect, Task>? Disconnected;
    public event Func<ClientData, bool, Task>? ClientChanged;
    public event Func<int, Task>? ExternalAWACSGranted;
    public event Func<Task>? ExternalAWACSEnded;

    public async Task ConnectAsync(IPEndPoint server, CancellationToken cancellationToken = default)
    {
        Connection connection;
        while (true)
        {
            Task previous;
            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                cancellationToken.ThrowIfCancellationRequested();
                if (_connection == null)
                {
                    connection = _connection = new Connection(this, server);
                    connection.Start(); // still locked, or a disconnect could come first and find nothing to end
                    break;
                }

                if (!_connection.Leaving) throw new InvalidOperationException("Already connected to a server");
                previous = _connection.Over;
            }

            await previous.WaitAsync(cancellationToken);
        }

        await using var cancel = cancellationToken.Register(() => _ = connection.LeaveAsync());
        var failure = await connection.Joined;
        cancellationToken.ThrowIfCancellationRequested();
        if (failure != null) throw new SRSConnectionException(failure);
    }

    public Task DisconnectAsync()
    {
        Connection? connection;
        lock (_lock)
        {
            connection = _connection;
        }

        return connection == null ? Task.CompletedTask : connection.LeaveAsync();
    }

    public async Task<bool> StartExternalAWACSAsync(string? password, string? name = null)
    {
        Connection? connection;
        lock (_lock)
        {
            connection = _connection;
        }

        return connection != null && await connection.StartExternalAWACSAsync(name ?? Session.Name, password);
    }

    /// <summary>Leaves the server without waiting for it.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
        }

        _ = DisconnectAsync();
    }

    public ValueTask DisposeAsync()
    {
        lock (_lock)
        {
            _disposed = true;
        }

        return new ValueTask(DisconnectAsync());
    }

    private static async Task RaiseAsync<T>(T? handlers, Func<T, Task> call) where T : Delegate
    {
        foreach (var handler in Delegate.EnumerateInvocationList(handlers))
            try
            {
                await call(handler);
            }
            catch (Exception ex)
            {
                // one handler must not stop the others, or the connection
                Logger.Error(ex, "Error in a handler of an SRS client");
            }
    }

    /// <summary>One connection, from the attempt until everything that belongs to it is gone.</summary>
    private sealed class Connection
    {
        private readonly SRSClient _client;
        private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly TaskCompletionSource<SRSDisconnect?> _joined =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly TaskCompletionSource _over = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly IPEndPoint _server;
        private readonly ClientSession _session;
        private readonly ServerConnection _tcp;

        private TaskCompletionSource<bool>? _awacs;
        private IVoiceDetector? _detector;
        private int _ended;
        private GameLinks? _games;
        private SRSDisconnect? _incompatible;
        private volatile bool _leaving;
        private VoiceClient? _voice;
        private volatile bool _wasConnected;

        public Connection(SRSClient client, IPEndPoint server)
        {
            _client = client;
            _server = server;
            _session = client.Session;
            _tcp = new ServerConnection(new ClientData
            {
                ClientGuid = _session.Guid,
                Name = _session.Name,
                AllowRecord = _session.Settings.Current.AllowRecording,
                LatLngPosition = new LatLngPosition(),
                RadioInfo = _session.Player.Radios.ToData()
            }, _session.Clients, _session.Server)
            {
                IdleTimeoutSeconds = () => _session.Settings.Current.IdleTimeoutSeconds
            };
            _tcp.StatusChanged += status => status.Connected ? OnConnectedAsync() : OnDisconnectedAsync();
            _tcp.Synchronised += () =>
            {
                StartGames();
                _joined.TrySetResult(null);
                return Task.CompletedTask;
            };
            _tcp.ClientChanged += OnClientChangedAsync;
            _tcp.IncompatibleServer += version =>
            {
                _incompatible = new SRSDisconnect(SRSDisconnectReason.IncompatibleServer, version);
                return Task.CompletedTask;
            };
            _tcp.ExternalAWACSGranted += OnExternalAWACSGrantedAsync;
            _tcp.ExternalAWACSEnded += OnExternalAWACSEndedAsync;
        }

        public bool Leaving => _leaving;

        /// <summary>Null, or why it didn't work.</summary>
        public Task<SRSDisconnect?> Joined => _joined.Task;

        /// <summary>Another connection can be made.</summary>
        public Task Over => _over.Task;

        public void Start()
        {
            _tcp.TryConnect(_server);
        }

        public async Task LeaveAsync()
        {
            _leaving = true;
            _voice?.Stop();
            await _tcp.RequestDisconnectAsync();
            await _finished.Task;
        }

        public async Task<bool> StartExternalAWACSAsync(string name, string? password)
        {
            if (!_wasConnected) return false;

            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref _awacs, answer)?.TrySetResult(false);
            if (_over.Task.IsCompleted) return false;

            await _tcp.RequestExternalAWACSAsync(name, password);
            try
            {
                return await answer.Task.WaitAsync(AWACSTimeout);
            }
            catch (TimeoutException)
            {
                return false;
            }
        }

        private async Task OnConnectedAsync()
        {
            _wasConnected = true;
            _session.PlayerChanged += _tcp.UpdateAsync;
            _session.ExternalAWACS.Ending += _tcp.EndExternalAWACSAsync;
            _session.Player.IsConnected = true;

            _detector = _client.VoiceDetector?.Invoke();
            _client.Voice = _voice = new VoiceClient(_session, _server, _detector);
            await RaiseAsync(_client.Connected, handler => handler(_server));
            if (_leaving) return;

            // after the handlers: they connect microphone and speakers
            _voice.Start();
        }

        /// <summary>When the rules of the server are known: they decide which radios there are.</summary>
        private void StartGames()
        {
            if (_leaving || _games != null) return;
            _games = new GameLinks(_session, _client._games.Select(make => make(_session)).ToList());
            _games.Start();
        }

        private async Task OnDisconnectedAsync()
        {
            if (Interlocked.Exchange(ref _ended, 1) != 0) return;

            var why = _leaving
                ? new SRSDisconnect(SRSDisconnectReason.Requested)
                : _incompatible ?? new SRSDisconnect(_wasConnected
                    ? SRSDisconnectReason.Lost
                    : SRSDisconnectReason.NoConnection);
            _leaving = true;

            _session.PlayerChanged -= _tcp.UpdateAsync;
            _session.ExternalAWACS.Ending -= _tcp.EndExternalAWACSAsync;
            _session.Player.IsConnected = false;
            _voice?.Stop();
            if (_games != null) _games.Dispose();
            else _session.ExternalAWACS.Stop();
            _session.Player.Radios.Reset();
            _session.Player.Side.Reset();

            lock (_client._lock)
            {
                _client._connection = null;
                _client.Voice = null;
            }

            _joined.TrySetResult(why);
            _over.TrySetResult();
            Interlocked.Exchange(ref _awacs, null)?.TrySetResult(false);
            try
            {
                await RaiseAsync(_client.Disconnected, handler => handler(why));

                // after the handlers: they may still be using it
                _voice?.Dispose();
                (_detector as IDisposable)?.Dispose();
            }
            finally
            {
                _finished.TrySetResult();
            }
        }

        private Task OnClientChangedAsync(ClientData client, bool there)
        {
            if (!there) _voice?.Mixer.RemoveSender(client.ClientGuid);
            return RaiseAsync(_client.ClientChanged, handler => handler(client, there));
        }

        private async Task OnExternalAWACSGrantedAsync(int side)
        {
            // first: a handler may change the name the radios are sent with
            await RaiseAsync(_client.ExternalAWACSGranted, handler => handler(side));
            _session.ExternalAWACS.Start(side);
            Interlocked.Exchange(ref _awacs, null)?.TrySetResult(true);
        }

        private async Task OnExternalAWACSEndedAsync()
        {
            _session.ExternalAWACS.Stop();
            Interlocked.Exchange(ref _awacs, null)?.TrySetResult(false);
            await RaiseAsync(_client.ExternalAWACSEnded, handler => handler());
        }
    }
}