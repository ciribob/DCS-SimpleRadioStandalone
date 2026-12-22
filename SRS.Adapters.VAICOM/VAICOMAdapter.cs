using System.Text.Json;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.VAICOM.Models;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.VAICOM;

/// <summary>Keeps SRS from transmitting while the player talks to VAICOM.</summary>
public sealed class VAICOMAdapter : IGameAdapter
{
    private const int InhibitMessage = 1;

    private static readonly JsonSerializerOptions Json = new()
        { IncludeFields = true, PropertyNameCaseInsensitive = true };

    private readonly UDPListener _listener;
    private readonly ClientSession _session;

    public VAICOMAdapter(ClientSession session)
    {
        _session = session;
        _listener = new UDPListener("VAICOM", () => session.Settings.Current.VaicomIncomingPort, ReceiveAsync);
    }

    public void Start()
    {
        _listener.Start();
    }

    public void Dispose()
    {
        _listener.Dispose();
    }

    private Task ReceiveAsync(string json)
    {
        var message = JsonSerializer.Deserialize<VAICOMMessageWrapper>(json, Json);
        if (message?.MessageType == InhibitMessage && _session.Settings.Current.VaicomTxInhibit)
            _session.InhibitTransmit(message.InhibitTX);
        return Task.CompletedTask;
    }
}