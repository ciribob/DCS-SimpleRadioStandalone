using System.Text.Json;
using System.Threading.Tasks;
using SRS.Client.Core;
using SRS.Protocol;
using SRS.Radios.State;

namespace SRS.Adapters.DCS;

/// <summary>Takes the player's name, side and seat from the multiplayer script, also when they have no aircraft.</summary>
internal sealed class DCSGameGui : IGameAdapter
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private readonly UDPListener _listener;
    private readonly ClientSession _session;

    public DCSGameGui(ClientSession session)
    {
        _session = session;
        _listener = new UDPListener("the DCS multiplayer script", () => DCSSettings.In(session.Settings).Current.DCSIncomingGameGuiPort,
            ReceiveAsync);
    }

    public void Start()
    {
        _session.Player.IdentitySource.IsExpected = true;
        _listener.Start();
    }

    public void Dispose()
    {
        _listener.Dispose();
        _session.Player.IdentitySource.Lost();
    }

    private async Task ReceiveAsync(string json)
    {
        var message = JsonSerializer.Deserialize<PlayerSideInfo>(json, Json);
        if (message == null) return;

        // not the position: this script doesn't know it
        var player = _session.Player;
        if (!player.ExternalAWACSSelected) // that has a side and name of its own
        {
            player.Side.name = message.name;
            player.Side.side = message.side;
            player.Side.seat = message.seat;
            _session.Name = message.name;
        }

        player.ClearPositionIfExpired();

        await _session.SendPlayerAsync(); // only goes out if it changed
        player.IdentitySource.Seen();
    }
}
