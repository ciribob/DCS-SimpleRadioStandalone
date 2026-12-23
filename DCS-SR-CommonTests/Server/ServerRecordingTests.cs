using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Protocol;
using SRS.Protocol.Player;
using MessageType = SRS.Protocol.NetworkMessage.MessageType;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Server;

/// <summary>
///     Everything the server sends to two players, a gateway and a spectator during a fixed random conversation, as the
///     exact JSON. It must stay the same whatever the server looks like inside.
/// </summary>
[TestClass]
public class ServerRecordingTests
{
    private static readonly string EmptyRadio = JsonSerializer.Serialize(new RadioBase(), Fields);
    private static JsonSerializerOptions Fields => new() { IncludeFields = true };

    private readonly Dictionary<string, RawSrsConnection> _connections = new();
    private readonly Dictionary<string, int> _read = new();
    private readonly StringBuilder _log = new();
    private readonly Random _random = new(2410);

    [TestMethod]
    [DataRow("ServerConversation.txt")]
    public void TheServerSendsTheSameMessages(string golden)
    {
        using var server = new OwnServer(s => s with
        {
            ExternalAwacsMode = true, ExternalAwacsBluePassword = "blue", ExternalAwacsRedPassword = "red"
        });
        var clients = new Dictionary<string, SRClientBase>();
        try
        {
            foreach (var name in new[] { "Watcher", "Anna", "Ben", "Gate" })
            {
                _connections[name] = server.Connect();
                clients[name] = Client(name, 1 + clients.Count % 2);
                clients[name].Gateway = name == "Gate";
                Send(name, MessageType.SYNC, clients[name]);
            }

            for (var step = 0; step < 90; step++)
            {
                var who = new[] { "Anna", "Ben", "Gate" }[_random.Next(3)];
                if (who == "Gate" && _random.Next(4) > 0)
                {
                    var dummy = "Dummy" + _random.Next(3);
                    if (!clients.TryGetValue(dummy, out var client))
                        clients[dummy] = client = Client(dummy, 2);
                    client.GatewayClient = true;
                    Change(client);
                    Send(who, _random.Next(6) switch
                    {
                        0 => MessageType.GATEWAY_CLIENT_DISCONNECT,
                        1 or 2 => MessageType.GATEWAY_CLIENT_METADATA_UPDATE,
                        _ => MessageType.GATEWAY_CLIENT_FULL_UPDATE
                    }, client);
                    continue;
                }

                Change(clients[who]);
                Send(who, _random.Next(8) switch
                {
                    0 => MessageType.EXTERNAL_AWACS_MODE_PASSWORD,
                    1 => MessageType.EXTERNAL_AWACS_MODE_DISCONNECT,
                    2 => MessageType.SYNC,
                    < 5 => MessageType.UPDATE,
                    _ => MessageType.RADIO_UPDATE
                }, clients[who], new[] { "blue", "red", "wrong" }[_random.Next(3)]);
            }

            foreach (var name in new[] { "Gate", "Ben" })
            {
                _log.Append($"> {name} leaves\n");
                _connections[name].Dispose();
                _connections.Remove(name);
                _connections["Watcher"].WaitFor(m => m.MsgType == MessageType.CLIENT_DISCONNECT
                                                     && m.Client.ClientGuid == clients[name].ClientGuid, "leaving");
                Settle("Watcher", clients["Watcher"]);
            }
        }
        finally
        {
            foreach (var connection in _connections.Values) connection.Dispose();
        }

        Golden.AssertText(golden, _log.ToString());
    }

    private static SRClientBase Client(string name, int coalition)
    {
        var client = RawSrsConnection.NewClient(name, coalition);
        client.ClientGuid = name.PadRight(22, '0');
        return client;
    }

    private void Change(SRClientBase client)
    {
        for (var changes = _random.Next(4); changes > 0; changes--)
            switch (_random.Next(9))
            {
                case 0: client.Name = "Name " + _random.Next(9); break;
                case 1: client.Coalition = _random.Next(3); break;
                case 2: client.Seat = _random.Next(3); break;
                case 3: client.AllowRecord = !client.AllowRecord; break;
                case 4: client.DISEntityId = _random.Next(-1, 5); break;
                case 5: client.LatLngPosition = new LatLngPosition { lat = _random.Next(90), lng = 1.5, alt = 100 }; break;
                case 6:
                    client.RadioInfo.radios[_random.Next(1, 4)] = new RadioBase
                    {
                        freq = 250e6 + _random.Next(9) * 1e6, secFreq = 243e6, modulation = Modulation.AM,
                        enc = _random.Next(2) == 0, encKey = 3, retransmit = _random.Next(2) == 0, Model = "arc210"
                    };
                    break;
                case 7: client.RadioInfo.unit = "UH-1H"; client.RadioInfo.unitId = (uint)_random.Next(3); break;
                case 8: client.RadioInfo.iff = new Transponder { mode3 = _random.Next(7777), status = Transponder.IFFStatus.NORMAL }; break;
            }
    }

    private void Send(string from, MessageType type, SRClientBase client, string password = null)
    {
        _log.Append($"> {from} {type} {client.ClientGuid.TrimEnd('0')}\n");
        _connections[from].Send(new NetworkMessage
        {
            MsgType = type, Client = client, Version = "2.4.1.0",
            ExternalAWACSModePassword = type == MessageType.EXTERNAL_AWACS_MODE_PASSWORD ? password : null
        });
        Settle(from, from == client.ClientGuid.TrimEnd('0') ? client : Client(from, 1));
    }

    /// <summary>A settings message goes to everyone, so once it is there so is everything sent before it.</summary>
    private void Settle(string from, SRClientBase client)
    {
        _connections[from].Send(new NetworkMessage { MsgType = MessageType.SERVER_SETTINGS, Client = client, Version = "2.4.1.0" });

        var received = new Dictionary<string, string>();
        foreach (var (name, connection) in _connections)
        {
            var start = _read.GetValueOrDefault(name);
            var end = -1;
            TestServer.WaitFor(() => (end = Array.FindIndex(connection.Lines(), start,
                line => line.Contains("\"MsgType\":4,"))) >= 0, $"settings for {name}");
            _read[name] = end + 1;
            received[name] = string.Concat(connection.Lines()[start..end].Select(line => "    " + Readable(line) + "\n"));
        }

        foreach (var same in received.GroupBy(r => r.Value, r => r.Key).Where(g => g.Key != ""))
            _log.Append($"  to {string.Join(", ", same.Order())}\n{same.Key}");
    }

    private static string Readable(string line)
    {
        var message = JsonNode.Parse(line)!.AsObject();
        if (message.ContainsKey("Version")) message["Version"] = "*";
        message.Remove("ServerSettings");
        if (message["Clients"] is JsonArray clients)
        {
            var sorted = clients.OrderBy(c => (string)c["ClientGuid"], StringComparer.Ordinal).ToArray();
            clients.Clear();
            foreach (var client in sorted) clients.Add(client);
        }

        return Regex.Replace(message.ToJsonString().Replace(EmptyRadio, "-"), "(-,)+-", "...");
    }
}
