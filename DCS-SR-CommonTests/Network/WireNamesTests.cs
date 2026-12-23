using System;
using System.Linq;
using System.Net;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Adapters.DCS;
using SRS.Adapters.DCS.LotATC;
using SRS.Adapters.DCS.VAICOM;
using SRS.Client.Core;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;
using SRS.Server.Core;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>
///     Every JSON name that SRS exchanges with servers, games and other programs. The recording was made by running
///     <see cref="WireNames" /> on the compiled classes of 2.4.1.0. A difference is a change of protocol: other versions
///     and programs would no longer understand it.
/// </summary>
[TestClass]
public class WireNamesTests
{
    /// <summary>And none of them follows from what the code calls it, so that renaming is safe.</summary>
    [TestMethod]
    public void EveryNameIsThatOf2410()
    {
        (string, Type)[] messages =
        [
            ("server and clients", typeof(NetworkMessage)),
            ("client list for programs", typeof(ClientListExport)),
            ("AWACS radios file", typeof(AWACSRadioPreset)),
            ("server presets", typeof(ServerPresetChannel)),
            ("radios from DCS", typeof(PlayerRadios)),
            ("player from DCS", typeof(PlayerSideInfo)),
            ("state for programs", typeof(CombinedRadioState)),
            ("line of sight to DCS", typeof(DCSLOSCheckRequest)),
            ("line of sight from DCS", typeof(DCSLOSCheckResult)),
            ("line of sight to LotATC", typeof(LotATCLineOfSightRequest)),
            ("from LotATC", typeof(LotATCMessageWrapper)),
            ("from VAICOM", typeof(VAICOMMessageWrapper)),
            ("command", typeof(UDPInterfaceCommand))
        ];

        Golden.AssertText("wire_names.txt", string.Join("\n", messages.Select(x => WireNames.Of(x.Item1, x.Item2, true))));
    }
    /// <summary>
    ///     2.4.1.0 hides these with [JsonIgnore]. Here they are in the server's and the client's own classes.
    /// </summary>
    [TestMethod]
    public void WhatOnlyTheServerOrThisClientKnowsIsNeverSent()
    {
        var known = new ServerClient(new ClientData { ClientGuid = "guid", Name = "Viper" }, Guid.NewGuid(), IPAddress.Loopback)
        {
            Muted = true, VoipPort = new IPEndPoint(IPAddress.Loopback, 5002), TransmittingFrequency = "251.000",
            LastTransmissionReceived = DateTime.UnixEpoch
        };
        var remote = new RemoteClient(known) { Muted = true, LineOfSightLoss = 0.5f };
        var plain = new ClientData { ClientGuid = "guid", Name = "Viper" };

        foreach (var client in new ClientData[] { known, remote })
        {
            Assert.AreEqual(Sent(plain), Sent(client));
            Assert.AreEqual(new ClientListExport { Clients = [plain] }.Encode(),
                new ClientListExport { Clients = [client] }.Encode());
        }

        static string Sent(ClientData client) => new NetworkMessage { Client = client, Clients = [client] }.Encode();
    }
}
