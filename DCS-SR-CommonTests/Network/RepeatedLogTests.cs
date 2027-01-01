using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>What a client can repeat at will does not fill the log.</summary>
[TestClass]
public class RepeatedLogTests
{
    private string _dir;
    private string _previousCfg;
    private ConcurrentDictionary<string, SRClientBase> _clients;
    private ServerSync _server;

    [TestInitialize]
    public void Setup()
    {
        _previousCfg = ServerSettingsStore.CFG_FILE_NAME;
        _dir = Path.Combine(Path.GetTempPath(), "srs-repeated-log-" + Guid.NewGuid().ToString("N"));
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

    [TestMethod]
    public void EachKindHasItsOwnLimit()
    {
        var lines = new List<string>();
        for (var i = 0; i < 1000; i++)
        {
            _server.LogRepeated(LogKind.UnknownType, lines.Add, "unknown");
            _server.LogRepeated(LogKind.Unversioned, lines.Add, "unversioned");
        }

        CollectionAssert.AreEqual(new[] { "unknown", "unversioned" }, lines);
    }

    private sealed class FakeSession : SRSClientSession
    {
        public int Disconnections;

        public FakeSession(ServerSync server) : base(server, new HashSet<IPAddress>())
        {
        }

        public override IPEndPoint RemoteEndPoint => new(IPAddress.Loopback, 50123);

        public override bool Disconnect()
        {
            Disconnections++;
            return true;
        }

        public void Receive(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            OnReceived(bytes, 0, bytes.Length);
        }
    }

    [TestMethod]
    [DataRow("\"1.not-a-number\"")]
    [DataRow("\"\"")]
    [DataRow("null")]
    public void AClientWhoseVersionIsNotAVersionIsDisconnected(string version)
    {
        var session = new FakeSession(_server);
        session.Receive("{\"MsgType\":2,\"Version\":" + version +
                        ",\"Client\":{\"ClientGuid\":\"aaaaaaaaaaaaaaaaaaaaaa\"}}\n");

        Assert.AreEqual(1, session.Disconnections);
        Assert.AreEqual(0, _clients.Count);
    }
}
