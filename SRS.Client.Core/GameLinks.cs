using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>Everything that supplies a client while it is on a server. Made for each connection.</summary>
public sealed class GameLinks : IDisposable
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IReadOnlyList<IGameAdapter> _adapters;
    private readonly ClientSession _session;
    private readonly PeriodicTimer _timer = new(TimeSpan.FromSeconds(1));

    public GameLinks(ClientSession session, params IReadOnlyList<IGameAdapter> adapters)
    {
        _session = session;
        _adapters = adapters;
    }

    public void Dispose()
    {
        _timer.Dispose();
        _session.ExternalAwacs.Stop();
        foreach (var adapter in _adapters) adapter.Dispose();
    }

    public void Start()
    {
        _session.Player.SendSoon();
        foreach (var adapter in _adapters) adapter.Start();
        Task.Run(ResetStaleRadiosAsync);
    }

    private async Task ResetStaleRadiosAsync()
    {
        while (await _timer.WaitForNextTickAsync())
            try
            {
                if (_session.ResetIfStale()) Logger.Info("Reset the radios: nothing updates them any more");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Could not reset the radios");
            }
    }
}