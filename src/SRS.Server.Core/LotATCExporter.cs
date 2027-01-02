using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Server.Core;

/// <summary>Sends the transponders of all players to LotATC every 2 seconds, while the settings say so.</summary>
internal sealed class LotATCExporter(
    ConcurrentDictionary<string, ServerClient> clients,
    ISettingsStore<ServerSettings> settings)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public void Start(CancellationToken stopped)
    {
        Task.Run(() => RunAsync(stopped));
    }

    private async Task RunAsync(CancellationToken stopped)
    {
        using var socket = new UdpClient();
        while (!stopped.IsCancellationRequested)
        {
            try
            {
                if (settings.Current.LotATCExportEnabled) await SendAsync(socket);
            }
            catch (Exception e)
            {
                Logger.Error(e, "Exception Sending LotATC Client Info");
            }

            await Task.Delay(2000, stopped).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task SendAsync(UdpClient socket)
    {
        var host = new IPEndPoint(IPAddress.Parse(settings.Current.LotATCExportAddress), settings.Current.LotATCExportPort);
        var data = Encoding.UTF8.GetBytes(Describe().Encode());
        await socket.SendAsync(data, data.Length, host);
    }

    private ClientListExport Describe()
    {
        var export = new ClientListExport { ServerVersion = SRSVersion.Protocol, Clients = [] };
        var firstSeats = new Dictionary<uint, PlayerRadioData>();
        var otherSeats = new Dictionary<uint, PlayerRadioData>();

        foreach (var client in clients.Values)
        {
            if (client.RadioInfo?.iff == null) continue;

            var radios = new PlayerRadioData
            {
                radios = null!, // nobody needs them here
                unitId = client.RadioInfo.unitId,
                iff = client.RadioInfo.iff.Copy(),
                unit = client.RadioInfo.unit
            };

            //reset and hide anything if the IFF is off
            if (radios.iff.status == Transponder.IFFStatus.OFF) radios.iff = new Transponder();

            export.Clients.Add(new ClientData
            {
                ClientGuid = client.ClientGuid,
                RadioInfo = radios,
                Coalition = client.Coalition,
                Name = client.Name,
                LatLngPosition = client.LatLngPosition,
                Seat = client.Seat,
                AllowRecord = client.AllowRecord,
                Gateway = client.Gateway,
                DISEntityId = client.DISEntityId
            });

            //will need to be expanded as more aircraft have more seats and transponder controls
            (client.Seat == 0 ? firstSeats : otherSeats)[radios.unitId] = radios;
        }

        ShareTransponders(firstSeats, otherSeats);
        return export;
    }

    /// <summary>Everybody in an aircraft has the transponder of the seat that controls it.</summary>
    private static void ShareTransponders(Dictionary<uint, PlayerRadioData> firstSeats, Dictionary<uint, PlayerRadioData> otherSeats)
    {
        foreach (var (unitId, other) in otherSeats)
        {
            if (!firstSeats.TryGetValue(unitId, out var first)) continue;

            // in the F-14 that is the RIO
            if (first.unit?.StartsWith("F-14") == true) first.iff = other.iff;
            else other.iff = first.iff;
        }
    }
}
