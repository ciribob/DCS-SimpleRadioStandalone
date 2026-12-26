using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio.ThirdParty.Opus.Core;
using SRS.Audio.ThirdParty.Opus;
using SRS.Audio.Receiving;
using SRS.Client.Core;
using SRS.Client.Core.Voice;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;
using SRS.Settings.Input;
using SRS.Tests.Support;

namespace SRS.Client.Tests.Session;

/// <summary>What other programs build on, against a real server.</summary>
[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
public class SRSClientTests
{
    private readonly List<IDisposable> _cleanup = [];
    private readonly ConcurrentQueue<string> _events = new();

    private readonly string _folder =
        Path.Combine(Path.GetTempPath(), "srs-client-tests-" + Guid.NewGuid().ToString("N"));

    [TestInitialize]
    public void Start()
    {
        TestServer.EnsureStarted();
    }

    [TestCleanup]
    public void Cleanup()
    {
        TestServer.Settings.Update(s => s with { ExternalAWACSMode = false, ExternalAWACSBluePassword = "" });
        _cleanup.ForEach(item => item.Dispose());
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task TwoProgramsTalkWithAFewLines()
    {
        await using var anna = Client("Anna", 251e6);
        await using var ben = Client("Ben", 251e6);
        await anna.ConnectAsync(TestServer.Endpoint);
        await ben.ConnectAsync(TestServer.Endpoint);
        Assert.IsTrue(anna.IsConnected);
        TestServer.WaitFor(() => anna.Session.CountListeners(251e6, Modulation.AM) == 1 &&
                                 ben.Session.CountListeners(251e6, Modulation.AM) == 1, "each other's radios");
        TestServer.WaitFor(() => anna.Voice.Ready && ben.Voice.Ready, "voice");

        Talk(anna);
        TestServer.WaitFor(() => Hears(ben), "Ben to hear Anna");

        // tuned away, she isn't heard any more
        anna.Session.Controls.UpdateRadioFrequency(300, 1, false);
        TestServer.WaitFor(() => ben.Session.CountListeners(300e6, Modulation.AM) == 1, "her new frequency");
        ben.Session.Player.Receiving[1] = null;
        Talk(anna);
        Thread.Sleep(300);
        Assert.IsNull(ben.Session.Player.Receiving[1]);
    }

    [TestMethod]
    [Timeout(30000)]
    [DataRow("mp3")]
    [DataRow("opus")]
    public async Task ARecordingIsCompleteWhenTheProgramEnds(string format) // was known bug #155
    {
        await using var anna = Client("Anna", 251e6);
        anna.Session.Settings.Update(s => s with { RecordAudio = true, RecordingFormat = format });
        var before = Recordings(format);
        await anna.ConnectAsync(TestServer.Endpoint);
        TestServer.WaitFor(() => anna.Voice.Ready, "voice");
        Talk(anna);
        Thread.Sleep(700);
        Talk(anna);

        // a window that closes can't wait until the connection has ended
        anna.Voice.StopRecording();
        var recorded = Recordings(format).Except(before).ToList();
        Assert.IsNotEmpty(recorded);
        foreach (var file in recorded)
        {
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.IsGreaterThan(200, stream.Length, "Nothing in it, or still being written");
            }

            File.Delete(file);
        }
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task GamesStartWhenTheRulesOfTheServerAreKnown() // was known bug #166
    {
        TestServer.Settings.Update(s => s with { RadioExpansion = true });
        try
        {
            var known = new List<bool>();
            await using var anna = new SRSClient(new ClientSession(Settings("Anna")),
                session => new Game(() => known.Add(session.Server.Current.RadioExpansion)));
            await anna.ConnectAsync(TestServer.Endpoint);
            await anna.DisconnectAsync();
            await anna.ConnectAsync(TestServer.Endpoint);
            CollectionAssert.AreEqual(new[] { true, true }, known);
        }
        finally
        {
            TestServer.Settings.Update(s => s with { RadioExpansion = false });
        }
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ItCanLeaveAndComeBack()
    {
        await using var anna = Client("Anna", 251e6);
        await using var ben = Client("Ben", 251e6);
        await ben.ConnectAsync(TestServer.Endpoint);
        VoiceClient before = null;
        for (var round = 0; round < 3; round++)
        {
            await anna.ConnectAsync(TestServer.Endpoint);
            Assert.AreNotSame(before, anna.Voice);
            before = anna.Voice;
            TestServer.WaitFor(() => ben.Session.CountListeners(251e6, Modulation.AM) == 1, "Anna");
            await Assert.ThrowsAsync<InvalidOperationException>(() => anna.ConnectAsync(TestServer.Endpoint));

            await anna.DisconnectAsync();
            Assert.IsFalse(anna.IsConnected);
            Assert.IsNull(anna.Voice);
            Assert.AreEqual(Modulation.DISABLED, anna.Session.Player.Radios.radios[1].modulation);
            TestServer.WaitFor(() => ben.Session.CountListeners(251e6, Modulation.AM) == 0, "Anna to be gone");
        }

        CollectionAssert.AreEqual(
            Enumerable.Repeat(new[] { "Anna connected", "Anna disconnected Requested" }, 3).SelectMany(e => e).ToList(),
            _events.Where(e => e.StartsWith("Anna")).ToList());
        await anna.DisconnectAsync(); // does nothing
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task WithoutAServerItSaysSo()
    {
        await using var anna = Client("Anna");
        var nobody = new IPEndPoint(IPAddress.Loopback, TestServer.FreePort());
        var error = await Assert.ThrowsAsync<SRSConnectionException>(() => anna.ConnectAsync(nobody));
        Assert.AreEqual(SRSDisconnectReason.NoConnection, error.Disconnect.Reason);
        CollectionAssert.AreEqual(new[] { "Anna disconnected NoConnection" }, _events.ToList());

        await anna.ConnectAsync(TestServer.Endpoint);
        Assert.IsTrue(anna.IsConnected, "it can try again");
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task AnIncompatibleServerSaysItsVersion()
    {
        await using var anna = Client("Anna");
        using var server = new FakeServer(new NetworkMessage
            { MsgType = NetworkMessage.MessageType.SYNC, Version = "1.0.0.0", ServerSettings = [] });
        var error = await Assert.ThrowsAsync<SRSConnectionException>(() => anna.ConnectAsync(server.Endpoint));
        Assert.AreEqual(new SRSDisconnect(SRSDisconnectReason.IncompatibleServer, "1.0.0.0"), error.Disconnect);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ALostServerIsNoticedAndAHandlerCanReconnect()
    {
        await using var anna = Client("Anna");
        anna.Disconnected += why => why.Reason == SRSDisconnectReason.Lost
            ? anna.ConnectAsync(TestServer.Endpoint)
            : Task.CompletedTask;
        using (var server = new FakeServer(new NetworkMessage
                   { MsgType = NetworkMessage.MessageType.SYNC, Version = "2.4.1.0", ServerSettings = [] }))
        {
            await anna.ConnectAsync(server.Endpoint);
        }

        TestServer.WaitFor(() => TestServer.Clients.ContainsKey(anna.Session.Guid) && anna.IsConnected,
            "Anna on the other server");
        CollectionAssert.Contains(_events.ToList(), "Anna disconnected Lost");
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ConnectingCanBeCancelled()
    {
        await using var anna = Client("Anna");
        using var silent = new FakeServer(null);
        using var cancel = new CancellationTokenSource(300);
        await Assert.ThrowsAsync<OperationCanceledException>(() => anna.ConnectAsync(silent.Endpoint, cancel.Token));
        Assert.IsFalse(anna.IsConnected);

        // and right away, before the attempt has really begun
        for (var i = 0; i < 20; i++)
        {
            var attempt = anna.ConnectAsync(silent.Endpoint);
            await anna.DisconnectAsync();
            var error = await Assert.ThrowsAsync<SRSConnectionException>(() => attempt);
            Assert.AreEqual(SRSDisconnectReason.Requested, error.Disconnect.Reason);
        }
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ExternalAWACSNeedsTheRightPassword()
    {
        TestServer.Settings.Update(s => s with { ExternalAWACSMode = true, ExternalAWACSBluePassword = "secret" });
        await using var anna = Client("Anna", 251e6);
        Assert.IsFalse(await anna.StartExternalAWACSAsync("secret"), "not connected");
        await anna.ConnectAsync(TestServer.Endpoint);
        TestServer.WaitFor(() => anna.Session.Player.Radios.unit == "SRS", "her own radios");

        Assert.IsFalse(await anna.StartExternalAWACSAsync("wrong"));
        Assert.IsTrue(await anna.StartExternalAWACSAsync("secret"));
        TestServer.WaitFor(() => anna.Session.Player.Radios.unit == "EAM", "the radios");
        Assert.AreEqual(2, anna.Session.Player.Side.side);
        Thread.Sleep(1200);
        Assert.AreEqual("EAM", anna.Session.Player.Radios.unit, "her own radios stay out of the way");

        anna.Session.ExternalAWACS.Stop();
        TestServer.WaitFor(() => anna.Session.Player.Radios.unit == "SRS", "her own radios again");
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task TheServerIsToldThatExternalAWACSModeEnds() // was known bug #65
    {
        TestServer.Settings.Update(s => s with { ExternalAWACSMode = true, ExternalAWACSBluePassword = "secret" });
        await using var anna = Client("Anna", 251e6);
        await using var ben = Client("Ben", 251e6);
        await ben.ConnectAsync(TestServer.Endpoint);
        await anna.ConnectAsync(TestServer.Endpoint);

        for (var i = 0; i < 2; i++)
        {
            Assert.IsTrue(await anna.StartExternalAWACSAsync("secret"));
            TestServer.WaitFor(() => SeenByBen() is { Coalition: 2, Name: "Anna" }, "her side");
            anna.Session.ExternalAWACS.Stop();
            TestServer.WaitFor(() => SeenByBen() is { Coalition: 0, Name: "Anna" }, "no side any more");
            Assert.AreEqual(0, anna.Session.Player.Side.side);
        }

        // asking again without stopping first must not end it
        Assert.IsTrue(await anna.StartExternalAWACSAsync("secret"));
        Assert.IsTrue(await anna.StartExternalAWACSAsync("secret"));
        Thread.Sleep(600);
        Assert.IsTrue(SeenByBen() is { Coalition: 2, Name: "Anna" });

        ClientData SeenByBen()
        {
            return ben.Session.Clients.Clients.GetValueOrDefault(anna.Session.Guid);
        }
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task AHandlerThatFailsDoesNoHarm()
    {
        await using var anna = Client("Anna", 251e6);
        anna.Connected += _ => throw new InvalidOperationException("on purpose");
        anna.ClientChanged += (_, _) => throw new InvalidOperationException("on purpose");
        await anna.ConnectAsync(TestServer.Endpoint);
        TestServer.WaitFor(() => anna.Voice.Ready, "voice");
        Assert.IsTrue(anna.IsConnected);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ItLeavesWhenItIsDisposed()
    {
        var made = 0;
        var session = new ClientSession(Settings("Anna"));
        var client = new SRSClient(session, [s => new OwnRadios(s, OwnRadios.Tunable(251e6))])
        {
            VoiceDetector = () =>
            {
                made++;
                return null;
            }
        };

        await client.ConnectAsync(TestServer.Endpoint);
        Assert.AreEqual(1, made);
        await client.DisposeAsync();
        Assert.IsFalse(client.IsConnected, "it left");
        await Assert.ThrowsAsync<ObjectDisposedException>(() => client.ConnectAsync(TestServer.Endpoint));
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task OldSoundIsNotPlayedAfterATimeWithoutSpeakers() // was known bug #196
    {
        await using var anna = Client("Anna", 251e6);
        await using var ben = Client("Ben", 251e6);
        await anna.ConnectAsync(TestServer.Endpoint);
        await ben.ConnectAsync(TestServer.Endpoint);
        TestServer.WaitFor(() => anna.Voice.Ready && ben.Voice.Ready &&
                                 ben.Session.CountListeners(251e6, Modulation.AM) == 1, "both");
        Hears(ben); // his speakers work, and are pulled out
        Talk(anna);
        TestServer.WaitFor(() => ben.Session.Player.Receiving[1] != null, "her voice");
        await Task.Delay(1200);

        Assert.IsFalse(Hears(ben));
        Talk(anna);
        TestServer.WaitFor(() => Hears(ben), "what she says now");
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task SomebodyWhoReconnectsWhileTalkingIsHeard() // was known bug #253
    {
        await using var anna = Client("Anna", 251e6);
        await using var ben = Client("Ben", 251e6);
        await ben.ConnectAsync(TestServer.Endpoint);
        await anna.ConnectAsync(TestServer.Endpoint);
        TestServer.WaitFor(() => anna.Voice.Ready && ben.Voice.Ready &&
                                 ben.Session.CountListeners(251e6, Modulation.AM) == 1, "both");
        for (var i = 0; i < 4; i++) Talk(anna);
        TestServer.WaitFor(() => Hears(ben), "her voice");
        var voice = Voice();
        var next = anna.Session.Voice.NextNumber;
        Assert.IsTrue(next > 50, $"{next}");

        await anna.DisconnectAsync();
        TestServer.WaitFor(() => ben.Session.CountListeners(251e6, Modulation.AM) == 0, "her to be gone");
        // her last packet comes after the news that she left
        ((IVoiceOutput)ben.Voice.Mixer).Play(new ClientAudio
        {
            OriginalClientGuid = anna.Session.Guid, EncodedAudio = voice, PacketNumber = next, Ambient = new Ambient(),
            ReceivedRadio = 1, Frequency = 251e6, Volume = 1, Decryptable = true
        });
        for (var i = 0; i < 20; i++) Hears(ben);

        await anna.ConnectAsync(TestServer.Endpoint);
        TestServer.WaitFor(() => anna.Voice.Ready && ben.Session.CountListeners(251e6, Modulation.AM) == 1, "her again");
        ben.Session.Player.Receiving[1] = null;
        Talk(anna);
        TestServer.WaitFor(() => Hears(ben), "her voice again");
        Assert.IsTrue(anna.Session.Voice.NextNumber > next);
    }

    /// <summary>40 ms, encoded.</summary>
    private static byte[] Voice()
    {
        using var encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);
        var sound = Enumerable.Range(0, Constants.MIC_SAMPLE_RATE / 25).Select(i => (short)(8000 * Math.Sin(i * 0.17))).ToArray();
        var bytes = new byte[sound.Length * 2];
        Buffer.BlockCopy(sound, 0, bytes, 0, bytes.Length);
        var opus = encoder.Encode(bytes, bytes.Length, out var length);
        return opus[..length];
    }

    private static void Talk(ISRSClient client)
    {
        var sound = Enumerable.Range(0, 16000)
            .Select(i => (short)(8000 * Math.Sin(i * 0.17 + 3 * Math.Sin(i * 0.002)) * (1 + Math.Sin(i * 0.0016)) / 2))
            .ToArray();
        client.Voice.PushToTalk.Update([InputBinding.Ptt]);
        client.Voice.Microphone.Add(sound);
        client.Voice.PushToTalk.Update([]);
    }

    private static bool Hears(ISRSClient client)
    {
        var samples = new float[4800];
        client.Voice.Mixer.Output.Read(samples, 0, samples.Length);
        return samples.Max(Math.Abs) > 0.05f && client.Session.Player.Receiving[1] != null;
    }

    private ClientSettingsStore Settings(string name)
    {
        var folder = Path.Combine(_folder, name) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(folder);
        var store = new ClientSettingsStore(folder);
        store.Update(s => s with { LastSeenName = name });
        _cleanup.Add(store);
        return store;
    }

    private static string[] Recordings(string format)
    {
        return Directory.Exists("Recordings") ? Directory.GetFiles("Recordings", "*." + format) : [];
    }

    private sealed class Game(Action started) : IGameAdapter
    {
        public void Start()
        {
            started();
        }

        public void Dispose()
        {
        }
    }

    private SRSClient Client(string name, params double[] frequencies)
    {
        var client = new SRSClient(new ClientSession(Settings(name)),
            session => new OwnRadios(session, frequencies.Select(f => OwnRadios.Tunable(f)).ToList())
                { Coalition = 2, UnitId = (uint)name.GetHashCode() | 1 });
        client.Connected += _ => Add("connected");
        client.Disconnected += why => Add($"disconnected {why.Reason}");
        return client;

        Task Add(string what)
        {
            _events.Enqueue($"{name} {what}");
            return Task.CompletedTask;
        }
    }

    /// <summary>Answers the first message, or never.</summary>
    private sealed class FakeServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly ConcurrentBag<TcpClient> _clients = [];

        public FakeServer(NetworkMessage answer)
        {
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync();
                    _clients.Add(client);
                    if (answer == null) continue;
                    await new StreamReader(client.GetStream()).ReadLineAsync();
                    await client.GetStream().WriteAsync(Encoding.UTF8.GetBytes(
                        System.Text.Json.JsonSerializer.Serialize(answer,
                            new System.Text.Json.JsonSerializerOptions { IncludeFields = true }) + "\n"));
                }
            });
        }

        public IPEndPoint Endpoint => (IPEndPoint)_listener.LocalEndpoint;

        public void Dispose()
        {
            _listener.Stop();
            foreach (var client in _clients) client.Dispose();
        }
    }
}