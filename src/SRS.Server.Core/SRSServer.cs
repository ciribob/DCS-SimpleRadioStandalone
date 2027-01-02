using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using NLog;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Server.Core;

/// <summary>An SRS server. Several can run in one program, each on its own port with its own settings.</summary>
public sealed class SRSServer : IDisposable
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly BanList _bans;
    private readonly ConcurrentDictionary<string, ServerClient> _clients = new();
    private readonly string _directory;
    private readonly ServerEvents _events = new();
    private readonly object _lock = new();
    private readonly ServerPresets _presets;
    private readonly ServerSettingsStore _settings;
    private HttpServer? _httpServer;
    private CancellationTokenSource? _running;
    private volatile ServerSync? _serverSync;
    private UDPVoiceRouter? _voiceRouter;

    /// <param name="settings">Read while running; a new port or address counts from the next start.</param>
    /// <param name="directory">Where banned.txt is and relative paths start. The program's own if not given.</param>
    public SRSServer(ServerSettingsStore settings, string? directory = null)
    {
        _settings = settings;
        _directory = directory ?? AppContext.BaseDirectory;
        _presets = new ServerPresets(Path.Combine(settings.Folder ?? _directory, "Presets"));
        _bans = new BanList(Path.Combine(_directory, "banned.txt"));
    }

    public bool IsRunning => _serverSync != null;

    public ICollection<ServerClient> Clients => _clients.Values;

    public void Dispose()
    {
        Stop();
    }

    /// <summary>The server started or stopped, or something about its clients changed. Raised on any thread.</summary>
    public event Action Changed
    {
        add => _events.Changed += value;
        remove => _events.Changed -= value;
    }

    /// <summary>Raised on any thread, also for connections that never join.</summary>
    public event Action<ConnectionEvent> ConnectionChanged
    {
        add => _events.ConnectionChanged += value;
        remove => _events.ConnectionChanged -= value;
    }

    /// <summary>
    ///     Clients can connect once this returns. Throws, and leaves the server stopped, if the port can't be used.
    /// </summary>
    public void Start()
    {
        lock (_lock)
        {
            if (IsRunning) return;

            _bans.Load();
            var voiceRouter = new UDPVoiceRouter(_clients, _settings);
            var serverSync = new ServerSync(_clients, _bans, _events, _settings, _presets);
            try
            {
                voiceRouter.Listen();
                serverSync.Listen();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Unable to start the SRS Server");
                serverSync.RequestStop();
                voiceRouter.RequestStop();
                throw;
            }

            _voiceRouter = voiceRouter;
            _serverSync = serverSync;
            _running = new CancellationTokenSource();
            new ClientListExporter(_clients, _settings, _directory).Start(_running.Token);
            new LotATCExporter(_clients, _settings).Start(_running.Token);
            _httpServer = new HttpServer(_clients, this, _settings.Current);
            _httpServer.Start();
        }

        _events.RaiseChanged();
    }

    /// <summary>Disconnects everyone.</summary>
    public void Stop()
    {
        lock (_lock)
        {
            if (!IsRunning) return;

            _running?.Cancel();
            _httpServer?.Stop();
            _voiceRouter?.RequestStop();
            _serverSync?.RequestStop();
            _serverSync = null;
        }

        _events.RaiseChanged();
    }

    public void Kick(ServerClient client)
    {
        try
        {
            _serverSync?.FindSession(client.Session)?.Disconnect();
        }
        catch (Exception e)
        {
            Logger.Error(e, "Error kicking client");
        }
    }

    /// <summary>Kicks the client and refuses its address from now on.</summary>
    public void Ban(ServerClient client)
    {
        try
        {
            if (_serverSync?.FindSession(client.Session)?.Socket.RemoteEndPoint is not IPEndPoint address) return;

            _bans.Add(address.Address);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error saving banned client");
        }

        Kick(client);
    }
}
