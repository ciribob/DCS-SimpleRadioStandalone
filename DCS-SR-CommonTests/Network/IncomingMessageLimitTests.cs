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
///     The server only keeps a line a client sends up to a fixed size; a longer one closes the connection. No sockets:
///     the bytes are handed to the session the way the socket does it.
/// </summary>
[TestClass]
public class IncomingMessageLimitTests
{
    private const int Max = IncomingLineBuffer.MaxLineBytes;

    private string _dir;
    private string _previousCfg;
    private ConcurrentDictionary<string, SRClientBase> _clients;
    private ServerSync _server;

    [TestInitialize]
    public void Setup()
    {
        _previousCfg = ServerSettingsStore.CFG_FILE_NAME;
        _dir = Path.Combine(Path.GetTempPath(), "srs-limit-test-" + Guid.NewGuid().ToString("N"));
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

        public new void Receive(byte[] bytes)
        {
            OnReceived(bytes, 0, bytes.Length);
        }

        public void Receive(string text)
        {
            Receive(Encoding.UTF8.GetBytes(text));
        }

        /// <summary>The same bytes in pieces of <paramref name="size" />, from the middle of a larger buffer.</summary>
        public void ReceiveInPieces(byte[] bytes, int size)
        {
            var buffer = new byte[size + 16];
            for (var start = 0; start < bytes.Length; start += size)
            {
                var count = Math.Min(size, bytes.Length - start);
                Array.Copy(bytes, start, buffer, 8, count);
                OnReceived(buffer, 8, count);
            }
        }

        public bool CutOff => Disconnections > 0;
    }

    private static string Guid22(string name) => name.PadRight(22, '_').Substring(0, 22);

    private static NetworkMessage Sync(string name)
    {
        return new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.SYNC,
            Client = new SRClientBase
            {
                ClientGuid = Guid22(name), Name = name, RadioInfo = new PlayerRadioInfoBase(),
                LatLngPosition = new LatLngPosition()
            }
        };
    }

    /// <summary>A valid SYNC line of exactly <paramref name="bytes" /> bytes before its '\n' (padded with JSON white space).</summary>
    private static string SyncLineOfSize(string name, int bytes)
    {
        var json = Sync(name).Encode().TrimEnd('\n');
        var line = json[..^1] + new string(' ', bytes - Encoding.UTF8.GetByteCount(json)) + "}";
        Assert.AreEqual(bytes, Encoding.UTF8.GetByteCount(line));
        return line + "\n";
    }

    private bool Registered(string name) => _clients.ContainsKey(Guid22(name));

    private static void AssertCutOff(FakeSession session)
    {
        Assert.AreEqual(1, session.Disconnections);
    }

    [TestMethod]
    public void ALineOfExactlyTheLimitIsRead()
    {
        var session = new FakeSession(_server);
        session.Receive(SyncLineOfSize("Exact", Max));

        Assert.IsTrue(Registered("Exact"));
        Assert.IsFalse(session.CutOff);
    }

    [TestMethod]
    public void ALineOneByteOverTheLimitClosesTheConnection()
    {
        var session = new FakeSession(_server);
        session.Receive(SyncLineOfSize("Over", Max + 1));

        Assert.IsFalse(Registered("Over"));
        AssertCutOff(session);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(8192)]
    public void TheLimitIsTheSameWhenTheLineArrivesInPieces(int piece)
    {
        var exact = new FakeSession(_server);
        exact.ReceiveInPieces(Encoding.UTF8.GetBytes(SyncLineOfSize("Exact", Max)), piece);
        Assert.IsTrue(Registered("Exact"));
        Assert.IsFalse(exact.CutOff);

        var over = new FakeSession(_server);
        over.ReceiveInPieces(Encoding.UTF8.GetBytes(SyncLineOfSize("Over", Max + 1)), piece);
        Assert.IsFalse(Registered("Over"));
        AssertCutOff(over);
    }

    [TestMethod]
    public void DataWithoutAnEndOfLineIsCutOffAsSoonAsItPassesTheLimit()
    {
        var session = new FakeSession(_server);
        session.Receive(new string('A', Max));
        Assert.IsFalse(session.CutOff);

        session.Receive("A");
        AssertCutOff(session);
    }

    [TestMethod]
    public void NothingIsReadAfterTheConnectionIsCutOff()
    {
        var session = new FakeSession(_server);
        session.Receive(new string('A', Max + 1));
        session.Receive("\n" + Sync("After").Encode());

        Assert.IsFalse(Registered("After"));
        AssertCutOff(session);
    }

    [TestMethod]
    public void OtherSessionsCarryOn()
    {
        var other = new FakeSession(_server);
        var half = Encoding.UTF8.GetBytes(Sync("Other").Encode());
        other.Receive(half[..20]);

        new FakeSession(_server).Receive(new string('A', Max + 1));

        other.Receive(half[20..]);
        Assert.IsTrue(Registered("Other"));
        Assert.IsFalse(other.CutOff);
    }

    [TestMethod]
    public void SeveralMessagesInOnePacketAreAllReadEvenIfTogetherTheyPassTheLimit()
    {
        var session = new FakeSession(_server);
        var update = Sync("Many");
        update.MsgType = NetworkMessage.MessageType.RADIO_UPDATE;

        var packet = new StringBuilder(Sync("Many").Encode());
        while (packet.Length < 3 * Max)
        {
            update.Client.RadioInfo.radios[1].freq += 1000;
            packet.Append(update.Encode());
        }

        // and the start of the next one, finished in the next packet
        update.Client.RadioInfo.radios[1].freq = 251.0e6;
        var last = update.Encode();
        session.Receive(packet + last[..30]);
        session.Receive(last[30..]);

        Assert.IsFalse(session.CutOff);
        Assert.AreEqual(251.0e6, _clients[Guid22("Many")].RadioInfo.radios[1].freq);
    }

    [TestMethod]
    public void ACharacterSplitBetweenTwoPacketsStaysWhole()
    {
        const string name = "Ñandú 漢字 🚀";
        // written as raw UTF-8, not as \uXXXX escapes, as another program could send it
        var bytes = Encoding.UTF8.GetBytes(
            "{\"MsgType\":2,\"Version\":\"" + UpdaterChecker.VERSION + "\",\"Client\":{\"ClientGuid\":\"" +
            Guid22("Split") + "\",\"Name\":\"" + name + "\",\"LatLngPosition\":{}}}\n");

        var session = new FakeSession(_server);
        session.ReceiveInPieces(bytes, 1);

        Assert.AreEqual(name, _clients[Guid22("Split")].Name);
    }

    [TestMethod]
    public void EmptyAndUnreadableLinesAreSkipped()
    {
        var session = new FakeSession(_server);
        session.Receive("\n\n \nnot json\n" + Sync("Skip").Encode());

        Assert.IsTrue(Registered("Skip"));
        Assert.IsFalse(session.CutOff);
    }

    [TestMethod]
    public void TheLargestMessageAClientSendsIsFarBelowTheLimit()
    {
        // everything a client can fill in, well past what its windows allow: 11 radios with the longest names, a long
        // player name and unit name that JSON writes as \uXXXX (6 bytes per character)
        var wide = new string('漢', 128);
        var radioInfo = new PlayerRadioInfoBase { unit = wide, unitId = uint.MaxValue };
        for (var i = 0; i < radioInfo.radios.Length; i++)
            radioInfo.radios[i] = new RadioBase
            {
                Name = new string('a', 32), Model = new string('a', 32), freq = 399.975e6 + 1.0 / 3,
                secFreq = 243.000e6 + 1.0 / 3, modulation = Modulation.HAVEQUICK, enc = true, encKey = 255,
                retransmit = true, IntercomUnitId = uint.MaxValue
            };
        radioInfo.ambient.abType = wide;

        var longest = new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.RADIO_UPDATE,
            ExternalAWACSModePassword = wide,
            Client = new SRClientBase
            {
                ClientGuid = Guid22("Largest"), Name = wide, Coalition = 2, Seat = int.MaxValue,
                AllowRecord = true, RadioInfo = radioInfo,
                LatLngPosition = new LatLngPosition { lat = -89.123456789, lng = -179.123456789, alt = 99999.123456 }
            }
        }.Encode();

        var size = Encoding.UTF8.GetByteCount(longest);
        Console.WriteLine($"largest message: {size} bytes");
        Assert.IsTrue(size < Max / 8, $"{size} bytes");
    }

    [TestMethod]
    public void LinesAreHandedOutOneByOneUntilTheReaderSaysStop()
    {
        var buffer = new IncomingLineBuffer();
        var read = new System.Collections.Generic.List<string>();

        Assert.IsTrue(buffer.TryRead(Encoding.UTF8.GetBytes("one\ntwo\nthree\n"), line =>
        {
            read.Add(line);
            return line != "two";
        }));

        CollectionAssert.AreEqual(new[] { "one", "two" }, read);
    }

    [TestMethod]
    public void RepeatedWarningsAreHeldBackAndCounted()
    {
        var throttle = new LogThrottle(60_000);

        Assert.IsTrue(throttle.TryTake(1_000, out var heldBack));
        Assert.AreEqual(0, heldBack);
        Assert.IsFalse(throttle.TryTake(1_001, out _));
        Assert.IsFalse(throttle.TryTake(60_999, out _));
        Assert.IsTrue(throttle.TryTake(61_000, out heldBack));
        Assert.AreEqual(2, heldBack);
        Assert.IsTrue(throttle.TryTake(200_000, out heldBack));
        Assert.AreEqual(0, heldBack);
    }
}
