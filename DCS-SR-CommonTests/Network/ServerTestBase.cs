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

/// <summary>
///     The real ServerSync driven without sockets: a session stands in for a client and says which address it comes
///     from. Passwords are made up.
/// </summary>
public abstract class ServerTestBase
{
    protected const string BluePassword = "made-up-blue";
    protected const string RedPassword = "made-up-red";

    protected const string Here = "127.0.0.1";
    protected const string Elsewhere = "203.0.113.9";

    private string _dir;
    private string _previousCfg;

    internal ConcurrentDictionary<string, SRClientBase> Clients;
    internal RecordingServer Server;

    protected static ServerSettingsStore Settings => ServerSettingsStore.Instance;

    [TestInitialize]
    public void SetupServer()
    {
        _previousCfg = ServerSettingsStore.CFG_FILE_NAME;
        _dir = Path.Combine(Path.GetTempPath(), "srs-server-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        ServerSettingsStore.CFG_FILE_NAME = Path.Combine(_dir, "server.cfg");

        Settings.SetServerSetting(ServerSettingsKeys.UPNP_ENABLED, false);
        Settings.SetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_BLUE_PASSWORD, BluePassword);
        Settings.SetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_RED_PASSWORD, RedPassword);
        ResetOptions();

        Clients = new ConcurrentDictionary<string, SRClientBase>();
        Server = new RecordingServer(Clients);
    }

    [TestCleanup]
    public void CleanupServer()
    {
        ResetOptions();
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

    /// <summary>The store is shared by all the tests: every setting they touch goes back to its default.</summary>
    private static void ResetOptions()
    {
        Settings.SetGeneralSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE, false);
        Settings.SetGeneralSetting(ServerSettingsKeys.GATEWAY_LOCAL_ONLY, false);
        Settings.SetGeneralSetting(ServerSettingsKeys.EAM_COALITION_FROM_PASSWORD_ONLY, false);
        Settings.SetGeneralSetting(ServerSettingsKeys.CHECK_CLIENT_ADDRESS, false);
    }

    internal static string GuidOf(string name) => name.PadRight(22, '_').Substring(0, 22);

    internal static SRClientBase Describe(string name, int coalition = 0, bool gateway = false)
    {
        return new SRClientBase
        {
            ClientGuid = GuidOf(name),
            Name = name,
            Coalition = coalition,
            Gateway = gateway,
            RadioInfo = new PlayerRadioInfoBase(),
            LatLngPosition = new LatLngPosition()
        };
    }

    internal static void Send(FakeSession session, NetworkMessage.MessageType type, SRClientBase client,
        string password = null)
    {
        session.Receive(new NetworkMessage
        {
            MsgType = type,
            Version = UpdaterChecker.MINIMUM_PROTOCOL_VERSION,
            Client = client,
            ExternalAWACSModePassword = password
        });
    }

    /// <summary>A client as the server first sees it: connected from an address and asking for the others.</summary>
    internal FakeSession Connect(string address, string name, int coalition = 0, bool gateway = false)
    {
        var session = new FakeSession(Server, address);
        Server.Attach(session);
        Send(session, NetworkMessage.MessageType.SYNC, Describe(name, coalition, gateway));
        return session;
    }

    internal sealed class RecordingServer : ServerSync
    {
        public RecordingServer(ConcurrentDictionary<string, SRClientBase> clients)
            : base(clients, new HashSet<IPAddress>(), new EventAggregator())
        {
        }

        public void Attach(FakeSession session)
        {
            Sessions[session.Id] = session;
        }

        // the real one does nothing while the server is not listening
        public override bool Multicast(byte[] buffer, long offset, long size)
        {
            foreach (var session in Sessions.Values) session.SendAsync(buffer, offset, size);
            return true;
        }
    }

    internal sealed class FakeSession : SRSClientSession
    {
        private readonly IPEndPoint _remote;

        public FakeSession(ServerSync server, string address) : base(server, new HashSet<IPAddress>())
        {
            _remote = new IPEndPoint(IPAddress.Parse(address), 50123);
        }

        public List<NetworkMessage> Received { get; } = new();

        public bool Dropped { get; private set; }

        public override IPEndPoint RemoteEndPoint => _remote;

        public override bool Disconnect()
        {
            Dropped = true;
            return true;
        }

        protected override bool Enqueue(byte[] buffer, long offset, long size)
        {
            Received.Add(NetworkMessage.Decode(Encoding.UTF8.GetString(buffer, (int)offset, (int)size).Trim()));
            return true;
        }

        /// <summary>The message arrives the way it does from a socket: encoded and handed to the session.</summary>
        public void Receive(NetworkMessage message)
        {
            var bytes = Encoding.UTF8.GetBytes(message.Encode());
            OnReceived(bytes, 0, bytes.Length);
        }

        /// <summary>A line as it is, readable or not.</summary>
        public void ReceiveLine(string line)
        {
            var bytes = Encoding.UTF8.GetBytes(line + "\n");
            OnReceived(bytes, 0, bytes.Length);
        }

        public NetworkMessage Last(NetworkMessage.MessageType type)
        {
            return Received.LastOrDefault(m => m.MsgType == type);
        }
    }
}
