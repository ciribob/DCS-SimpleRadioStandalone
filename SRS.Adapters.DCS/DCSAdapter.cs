using System.Collections.Generic;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;

/// <summary>Everything SRS exchanges with DCS while it is on a server.</summary>
public sealed class DCSAdapter : IGameAdapter
{
    private readonly IReadOnlyList<IGameAdapter> _parts;

    public DCSAdapter(ClientSession session)
    {
        _parts = [new DCSExport(session), new DCSGameGui(session), new DCSLineOfSight(session)];
    }

    public void Start()
    {
        foreach (var part in _parts) part.Start();
    }

    public void Dispose()
    {
        foreach (var part in _parts) part.Dispose();
    }
}