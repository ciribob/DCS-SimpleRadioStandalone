using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>What a client sends must not leave the server unable to write it again, nor half registered.</summary>
[TestClass]
public class BadClientDataTests
{
    private const string Guid1 = "aaaaaaaaaaaaaaaaaaaaaa";

    private string _dir;
    private string _previousCfg;
    private ConcurrentDictionary<string, SRClientBase> _clients;
    private ServerSync _server;

    [TestInitialize]
    public void Setup()
    {
        _previousCfg = ServerSettingsStore.CFG_FILE_NAME;
        _dir = Path.Combine(Path.GetTempPath(), "srs-bad-client-data-" + Guid.NewGuid().ToString("N"));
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
        public readonly List<NetworkMessage> Sent = new();

        public FakeSession(ServerSync server) : base(server, new HashSet<IPAddress>())
        {
        }

        public override IPEndPoint RemoteEndPoint => new(IPAddress.Loopback, 50123);

        protected override bool Enqueue(byte[] buffer, long offset, long size)
        {
            Sent.Add(NetworkMessage.Decode(Encoding.UTF8.GetString(buffer, (int)offset, (int)size).Trim()));
            return true;
        }

        public void Receive(string line)
        {
            var bytes = Encoding.UTF8.GetBytes(line + "\n");
            OnReceived(bytes, 0, bytes.Length);
        }
    }

    // written by hand: the program's own serialiser cannot write a number that is not finite
    private static string Message(NetworkMessage.MessageType type, string number, string version = "2.5.0.0")
    {
        return $"{{\"MsgType\":{(int)type},\"Version\":\"{version}\",\"Client\":{{\"ClientGuid\":\"{Guid1}\"," +
               $"\"Name\":\"Pilot\",\"LatLngPosition\":{{\"lat\":{number},\"lng\":{number},\"alt\":{number}}}," +
               $"\"RadioInfo\":{{\"ambient\":{{\"vol\":{number},\"abType\":\"\"}},\"radios\":" +
               $"[{{\"freq\":{number},\"secFreq\":{number},\"modulation\":0}},null]}}}}}}";
    }

    private void AssertCanBeWritten()
    {
        var stored = _clients[Guid1];

        Assert.AreEqual(0, stored.LatLngPosition.lat);
        Assert.AreEqual(0, stored.LatLngPosition.lng);
        Assert.AreEqual(0, stored.LatLngPosition.alt);
        Assert.AreEqual(0f, stored.RadioInfo.ambient.vol);
        Assert.AreEqual(0, stored.RadioInfo.radios[0].freq);
        Assert.AreEqual(0, stored.RadioInfo.radios[0].secFreq);
        new NetworkMessage { Client = stored }.Encode();
    }

    [TestMethod]
    public void ANumberThatIsNotFiniteIsStoredAsZero()
    {
        foreach (var number in new[] { "1e999", "-1e999" })
        {
            _clients.Clear();
            var session = new FakeSession(_server);

            session.Receive(Message(NetworkMessage.MessageType.SYNC, number));

            AssertCanBeWritten();
            Assert.IsTrue(session.Sent.Any(m => m.MsgType == NetworkMessage.MessageType.SYNC), "no reply to the SYNC");
        }
    }

    [TestMethod]
    public void NorDoLaterUpdatesBringOne()
    {
        var session = new FakeSession(_server);
        session.Receive(Message(NetworkMessage.MessageType.SYNC, "1"));

        session.Receive(Message(NetworkMessage.MessageType.UPDATE, "1e999"));
        session.Receive(Message(NetworkMessage.MessageType.RADIO_UPDATE, "1e999"));

        AssertCanBeWritten();
    }

    /// <summary>A number added to what a client describes has to be checked too (ClientLimits).</summary>
    [TestMethod]
    public void TheNumbersAClientCanSendAreTheOnesThatAreChecked()
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<Type>();

        void Walk(Type type)
        {
            if (type.IsArray) type = type.GetElementType();
            if (type == null || type.Namespace != typeof(SRClientBase).Namespace || type.IsEnum || !seen.Add(type))
                return;

            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            var members = type.GetFields(flags).Select(f => ((MemberInfo)f, f.FieldType))
                .Concat(type.GetProperties(flags).Where(p => p.CanWrite).Select(p => ((MemberInfo)p, p.PropertyType)));

            foreach (var (member, memberType) in members)
            {
                if (member.GetCustomAttribute<JsonIgnoreAttribute>() != null) continue;

                if (memberType == typeof(double) || memberType == typeof(float))
                    found.Add($"{type.Name}.{member.Name}");
                else
                    Walk(memberType);
            }
        }

        Walk(typeof(SRClientBase));

        CollectionAssert.AreEqual(
            new[]
            {
                "Ambient.vol", "LatLngPosition.alt", "LatLngPosition.lat", "LatLngPosition.lng", "RadioBase.freq",
                "RadioBase.secFreq"
            }, found.ToArray());
    }

    [TestMethod]
    public void AClientThatCannotBeWrittenCanStillLeave()
    {
        var session = new FakeSession(_server) { SRSGuid = Guid1 };
        _clients[Guid1] = new SRClientBase
        {
            ClientGuid = Guid1, LatLngPosition = new LatLngPosition { lat = double.PositiveInfinity }
        };

        _server.HandleDisconnect(session);

        Assert.AreEqual(0, _clients.Count);
    }

    // every radio of every client is looked at for each voice packet, by the server and by whoever receives it
    [TestMethod]
    [DataRow("null", 11)]
    [DataRow("[]", 0)]
    [DataRow("[null]", 1)]
    [DataRow("[null,{\"freq\":251000000,\"modulation\":0},null]", 3)]
    public void ARadioListIsNeverStoredWithHoles(string radios, int expected)
    {
        var session = new FakeSession(_server);

        foreach (var type in new[] { NetworkMessage.MessageType.SYNC, NetworkMessage.MessageType.RADIO_UPDATE })
        {
            session.Receive($"{{\"MsgType\":{(int)type},\"Version\":\"2.5.0.0\",\"Client\":{{\"ClientGuid\":\"{Guid1}\"," +
                            $"\"Name\":\"Pilot\",\"RadioInfo\":{{\"radios\":{radios}}}}}}}");

            var info = _clients[Guid1].RadioInfo;

            Assert.IsNotNull(info.radios, $"no list after {type}");
            Assert.AreEqual(expected, info.radios.Length);
            Assert.IsTrue(info.radios.All(radio => radio != null), $"a hole after {type}");
            Assert.IsNull(info.CanHearTransmission(305000000, Modulation.AM, 0, false, 0, new List<int>(), out _,
                out _));
            if (expected == 3) Assert.AreEqual(251000000, info.radios[1].freq, "the radios moved");
        }
    }

    [TestMethod]
    [DataRow("1.0.0.0")]
    [DataRow("not a version")]
    public void AClientThatIsRefusedGoesNoFurther(string version)
    {
        var session = new FakeSession(_server);

        session.Receive(Message(NetworkMessage.MessageType.SYNC, "1", version));

        Assert.AreEqual(0, _clients.Count);
        Assert.IsFalse(session.Sent.Any(m => m.MsgType == NetworkMessage.MessageType.SYNC), "its SYNC was answered");
    }
}
