using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>A connection can be closed from another thread while one of its messages is being handled.</summary>
[TestClass]
public class GatewayUnitCloseTests
{
    private string _dir;
    private string _previousCfg;
    private ConcurrentDictionary<string, SRClientBase> _clients;
    private ServerSync _server;

    [TestInitialize]
    public void Setup()
    {
        _previousCfg = ServerSettingsStore.CFG_FILE_NAME;
        _dir = Path.Combine(Path.GetTempPath(), "srs-gateway-close-" + Guid.NewGuid().ToString("N"));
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

        public void Close()
        {
            OnDisconnected();
        }
    }

    [TestMethod]
    public void AUnitFromAClosedConnectionIsNotKept()
    {
        var session = new FakeSession(_server);
        session.Close();

        _server.HandleMessage(session, new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE,
            Client = new SRClientBase { ClientGuid = new string('u', 22), RadioInfo = new PlayerRadioInfoBase() }
        });

        Assert.AreEqual(0, _clients.Count);
    }
}
