using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

/// <summary>Writes the client list to a file and sends it to LotATC, while the server runs and the settings say so.</summary>
internal sealed class ClientListExporter
{
    private const string DefaultFile = "clients-list.json";
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ConcurrentDictionary<string, SRClientBase> _clients;
    private readonly string _directory;
    private readonly ISettingsStore<ServerSettings> _settings;

    /// <param name="directory">Where relative paths start.</param>
    public ClientListExporter(ConcurrentDictionary<string, SRClientBase> clients,
        ISettingsStore<ServerSettings> settings, string directory)
    {
        _clients = clients;
        _settings = settings;
        _directory = directory;
    }

    public void Start(CancellationToken stopped)
    {
        var path = FilePath();
        Task.Run(() => WriteFileAsync(path, stopped));
        Task.Run(() => SendToLotATCAsync(stopped));
    }

    private string FilePath()
    {
        var path = _settings.Current.ClientExportFilePath;
        var fallback = Path.Combine(_directory, DefaultFile);
        if (string.IsNullOrWhiteSpace(path)) return fallback;

        // the setting may be a file:// address
        path = Uri.TryCreate(path, UriKind.Absolute, out var uri) && uri.IsFile
            ? uri.LocalPath
            : Path.Combine(_directory, path);
        path = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        var directory = Path.GetDirectoryName(path);
        if (Directory.Exists(directory)) return path;

        Logger.Warn($"Client export directory \"{directory}\" does not exist, trying to create it");
        try
        {
            Directory.CreateDirectory(directory);
            return path;
        }
        catch (Exception ex)
        {
            Logger.Error(ex,
                $"Failed to create client export directory \"{directory}\", falling back to default path");
            return fallback;
        }
    }

    private async Task WriteFileAsync(string path, CancellationToken stopped)
    {
        while (!stopped.IsCancellationRequested)
        {
            if (_settings.Current.ClientExportEnabled)
                try
                {
                    var data = new ClientListExport { Clients = _clients.Values, ServerVersion = SRSVersion.Current };
                    await File.WriteAllTextAsync(path, data.Encode(), new UTF8Encoding(false, true));
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"Unable to write the client list to {path}");
                }

            await Pause(5000, stopped);
        }
    }

    private async Task SendToLotATCAsync(CancellationToken stopped)
    {
        using var udpSocket = new UdpClient();
        while (!stopped.IsCancellationRequested)
        {
            try
            {
                if (_settings.Current.LotATCExportEnabled) await SendToLotATCAsync(udpSocket);
            }
            catch (Exception e)
            {
                Logger.Error(e, "Exception Sending LotATC Client Info");
            }

            await Pause(2000, stopped);
        }
    }

    private async Task SendToLotATCAsync(UdpClient udpSocket)
    {
        var host = new IPEndPoint(
            IPAddress.Parse(_settings.Current.LotATCExportAddress),
            _settings.Current.LotATCExportPort);

        var data = new ClientListExport
            { ServerVersion = SRSVersion.Current, Clients = new List<SRClientBase>() };

        var firstSeatDict = new Dictionary<uint, SRClientBase>();
        var secondSeatDict = new Dictionary<uint, SRClientBase>();

        foreach (var srClient in _clients.Values)
            if (srClient.RadioInfo?.iff != null)
            {
                var newClient = new SRClientBase
                {
                    ClientGuid = srClient.ClientGuid,
                    RadioInfo = new PlayerRadioInfoBase
                    {
                        radios = null,
                        unitId = srClient.RadioInfo.unitId,
                        iff = srClient.RadioInfo.iff.Copy(),
                        unit = srClient.RadioInfo.unit
                    },
                    Coalition = srClient.Coalition,
                    Name = srClient.Name,
                    LatLngPosition = srClient?.LatLngPosition,
                    Seat = srClient.Seat,
                    AllowRecord = srClient.AllowRecord,
                    Gateway = srClient.Gateway,
                    DISEntityId = srClient.DISEntityId
                };

                //reset and hide anything if the IFF is off
                if (newClient.RadioInfo.iff.status == Transponder.IFFStatus.OFF)
                    newClient.RadioInfo.iff = new Transponder();

                data.Clients.Add(newClient);

                //will need to be expanded as more aircraft have more seats and transponder controls
                if (newClient.Seat == 0)
                    firstSeatDict[newClient.RadioInfo.unitId] = newClient;
                else
                    secondSeatDict[newClient.RadioInfo.unitId] = newClient;
            }

        //now look for other seats and handle the logic
        foreach (var secondSeatPair in secondSeatDict)
        {
            SRClientBase firstSeat = null;

            firstSeatDict.TryGetValue(secondSeatPair.Key, out firstSeat);
            //copy second seat 
            if (firstSeat != null)
            {
                //F-14 has RIO IFF Control so use the second seat IFF
                if (firstSeat.RadioInfo.unit.StartsWith("F-14"))
                    //copy second to first
                    firstSeat.RadioInfo.iff = secondSeatPair.Value.RadioInfo.iff;
                else
                    //copy first to second
                    secondSeatPair.Value.RadioInfo.iff = firstSeat.RadioInfo.iff;
            }
        }

        var byteData =
            Encoding.UTF8.GetBytes(data.Encode());

        await udpSocket.SendAsync(byteData, byteData.Length, host);
    }

    private static async Task Pause(int milliseconds, CancellationToken stopped)
    {
        try
        {
            await Task.Delay(milliseconds, stopped);
        }
        catch (OperationCanceledException)
        {
            // stopped
        }
    }
}
