using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>What the server keeps of a client has a limited size, and it goes away with the connection.</summary>
[TestClass]
public class ClientLimitsTests
{
    private string _dir;
    private string _previousCfg;
    private ConcurrentDictionary<string, SRClientBase> _clients;
    private ServerSync _server;

    [TestInitialize]
    public void Setup()
    {
        _previousCfg = ServerSettingsStore.CFG_FILE_NAME;
        _dir = Path.Combine(Path.GetTempPath(), "srs-client-limits-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        ServerSettingsStore.CFG_FILE_NAME = Path.Combine(_dir, "server.cfg");
        ServerSettingsStore.Instance.SetServerSetting(ServerSettingsKeys.UPNP_ENABLED, false);

        _clients = new ConcurrentDictionary<string, SRClientBase>();
        _server = new ServerSync(_clients, new HashSet<IPAddress>(), new EventAggregator());
    }

    [TestCleanup]
    public void Cleanup()
    {
        ServerSettingsStore.CFG_FILE_NAME = _previousCfg;
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // temp folder, the OS cleans it
        }
    }

    private sealed class FakeSession : SRSClientSession
    {
        public FakeSession(ServerSync server) : base(server, new HashSet<IPAddress>())
        {
        }

        public override IPEndPoint RemoteEndPoint => new(IPAddress.Loopback, 50123);

        public void Receive(NetworkMessage message)
        {
            var bytes = Encoding.UTF8.GetBytes(message.Encode());
            OnReceived(bytes, 0, bytes.Length);
        }
    }

    private const string Guid1 = "aaaaaaaaaaaaaaaaaaaaaa";

    private static NetworkMessage Sync(string guid = Guid1, string name = "Pilot", PlayerRadioInfoBase info = null)
    {
        return new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.SYNC,
            Client = new SRClientBase
            {
                ClientGuid = guid, Name = name, RadioInfo = info ?? new PlayerRadioInfoBase(),
                LatLngPosition = new LatLngPosition()
            }
        };
    }

    [TestMethod]
    public void RadiosBeyondTheMaximumAreDropped()
    {
        var info = new PlayerRadioInfoBase
        {
            radios = Enumerable.Range(0, 500).Select(i => new RadioBase { freq = 100e6 + i }).ToArray()
        };
        new FakeSession(_server).Receive(Sync(info: info));

        var radios = _clients[Guid1].RadioInfo.radios;
        Assert.AreEqual(Constants.MAX_RADIOS, radios.Length);
        Assert.AreEqual(100e6 + 10, radios[10].freq);
    }

    [TestMethod]
    public void FewerRadiosStayAsTheyAre()
    {
        var info = new PlayerRadioInfoBase { radios = [new RadioBase { freq = 251e6 }, new RadioBase()] };
        new FakeSession(_server).Receive(Sync(info: info));

        Assert.AreEqual(2, _clients[Guid1].RadioInfo.radios.Length);
    }

    [TestMethod]
    public void LongTextsAreCut()
    {
        var long1 = new string('x', 5000);
        var info = new PlayerRadioInfoBase { unit = long1 };
        info.ambient.abType = long1;
        new FakeSession(_server).Receive(Sync(name: long1, info: info));

        var stored = _clients[Guid1];
        Assert.AreEqual(ClientLimits.MaxTextLength, stored.Name.Length);
        Assert.AreEqual(ClientLimits.MaxTextLength, stored.RadioInfo.unit.Length);
        Assert.AreEqual(ClientLimits.MaxTextLength, stored.RadioInfo.ambient.abType.Length);
    }

    [TestMethod]
    public void ACutNameKeepsWholeCharacters()
    {
        // the 128th position falls in the middle of an emoji
        var name = new string('x', ClientLimits.MaxTextLength - 1) + "\U0001F680\U0001F680";
        new FakeSession(_server).Receive(Sync(name: name));

        Assert.AreEqual(new string('x', ClientLimits.MaxTextLength - 1), _clients[Guid1].Name);
    }

    [TestMethod]
    public void AnOrdinaryNameIsNotTouched()
    {
        const string name = "Ñandú Álvarez 漢字 \U0001F680 [ESC-01]";
        new FakeSession(_server).Receive(Sync(name: name));

        Assert.AreEqual(name, _clients[Guid1].Name);
    }

    [TestMethod]
    public void AClientWithAnAbsurdGuidIsNotTakenIn()
    {
        var session = new FakeSession(_server);
        session.Receive(Sync(new string('g', ClientLimits.MaxGuidLength + 1)));
        Assert.AreEqual(0, _clients.Count);

        session.Receive(Sync(new string('g', ClientLimits.MaxGuidLength)));
        Assert.AreEqual(1, _clients.Count);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(null)]
    public void NothingStaysAfterAConnectionThatAlsoSentAMessageWithoutGuid(string noGuid)
    {
        var session = new FakeSession(_server);
        session.Receive(Sync());
        session.Receive(Sync(noGuid));
        session.Receive(Sync());

        Assert.AreEqual(1, _clients.Count);
        _server.HandleDisconnect(session);

        Assert.AreEqual(0, _clients.Count);
    }

    [TestMethod]
    public void MessagesWithoutAClientDoNothing()
    {
        var session = new FakeSession(_server);
        session.Receive(new NetworkMessage { MsgType = NetworkMessage.MessageType.PING });
        session.Receive(new NetworkMessage { MsgType = NetworkMessage.MessageType.SYNC });
        _server.HandleMessage(session, new NetworkMessage());

        Assert.AreEqual(0, _clients.Count);
    }
}
