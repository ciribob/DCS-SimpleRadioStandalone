using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Client;

/// <summary>Whole clients without any window, which is what other programs build on.</summary>
[TestClass]
[DoNotParallelize]
public class ClientSessionTests
{
    private readonly string _folder =
        Path.Combine(Path.GetTempPath(), "srs-session-tests-" + Guid.NewGuid().ToString("N"));

    private readonly List<ClientSettingsStore> _stores = [];

    [TestCleanup]
    public void Cleanup()
    {
        _stores.ForEach(store => store.Dispose());
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    [TestMethod]
    public async Task OneProgramCanHaveSeveralClientsOnAServer()
    {
        TestServer.EnsureStarted();
        var (anna, annasConnection) = Connect("Anna");
        var (ben, bensConnection) = Connect("Ben");
        try
        {
            await anna.UpdateRadiosAsync(Aircraft("Anna", 251000000));
            await ben.UpdateRadiosAsync(Aircraft("Ben", 251000000));

            TestServer.WaitFor(() => RadioOf(ben, anna)?.freq == 251000000 && RadioOf(anna, ben)?.freq == 251000000,
                "each other's radios");
            Assert.AreEqual(1, anna.CountListeners(251000000, Modulation.AM));
            Assert.AreEqual(0, anna.CountListeners(252000000, Modulation.AM));

            // one client's controls and settings don't touch the other
            anna.Controls.UpdateRadioFrequency(252, 1, false);
            anna.Name = "Anna 2";
            await anna.UpdateRadiosAsync(Aircraft("Anna 2", 251000000));
            TestServer.WaitFor(() => ben.Clients[anna.Guid].Name == "Anna 2" && RadioOf(ben, anna).freq == 252000000,
                "Anna's change");
            Assert.AreEqual("Ben", ben.Name);
            Assert.AreEqual(251000000, ben.Player.Radios.radios[1].freq);
        }
        finally
        {
            await annasConnection.RequestDisconnectAsync();
            await bensConnection.RequestDisconnectAsync();
        }
    }

    [TestMethod]
    public async Task ClientsWithoutAWindowTalkToEachOther()
    {
        TestServer.EnsureStarted();
        var (anna, annasConnection) = Connect("Anna");
        var (ben, bensConnection) = Connect("Ben");
        using var annasVoice = new VoiceClient(anna, TestServer.Endpoint);
        using var bensVoice = new VoiceClient(ben, TestServer.Endpoint);
        try
        {
            await anna.UpdateRadiosAsync(Aircraft("Anna", 251000000));
            await ben.UpdateRadiosAsync(Aircraft("Ben", 251000000));
            TestServer.WaitFor(() => RadioOf(ben, anna)?.freq == 251000000 && RadioOf(anna, ben)?.freq == 251000000,
                "each other's radios");
            annasVoice.Start();
            bensVoice.Start();
            TestServer.WaitFor(() => annasVoice.Ready && bensVoice.Ready, "voice");

            var ownVoice = 0;
            annasVoice.Microphone.Sent += samples => ownVoice += samples.Length;
            annasVoice.Microphone.Add(Tone(500));
            Assert.AreEqual(0, ownVoice, "she isn't talking yet");
            Assert.IsGreaterThan(-70f, annasVoice.Microphone.Level, "but the level shows");

            annasVoice.PushToTalk.Update([InputBinding.Ptt]);
            annasVoice.Microphone.Add(Tone(1000));
            annasVoice.PushToTalk.Update([]);
            Assert.IsTrue(anna.Player.Sending.IsSending);
            Assert.IsGreaterThan(24000, ownVoice);

            var samples = new float[4800];
            var loudest = 0f;
            TestServer.WaitFor(() =>
            {
                bensVoice.Mixer.Output.Read(samples, 0, samples.Length);
                loudest = Math.Max(loudest, samples.Max(Math.Abs));
                return loudest > 0.05f && ben.Player.Receiving[1] != null;
            }, "Ben to hear Anna");
            Assert.IsNull(anna.Player.Receiving[1], "she doesn't hear herself");
        }
        finally
        {
            await annasConnection.RequestDisconnectAsync();
            await bensConnection.RequestDisconnectAsync();
        }
    }

    [TestMethod]
    public void ExternalAwacsModeNeedsNoGame()
    {
        var session = Session("Overlord");
        var radios = string.Join(",", Enumerable.Repeat("""{"name":"UHF","freq":251000000,"modulation":0}""", 11));
        File.WriteAllText(Path.Combine(_folder, "awacs-radios.json"), $"[{radios}]");
        session.Settings.Update(s => s with { LastPresetsFolder = _folder });
        session.Player.IsConnected = true;
        var sent = new List<SRClientBase>();
        session.PlayerChanged += (client, _) =>
        {
            lock (sent) sent.Add(client);
            return Task.CompletedTask;
        };

        session.ExternalAwacs.Start(2);
        TestServer.WaitFor(
            () => session.Player.Radios.radios.Skip(1).Any(radio => radio.modulation != Modulation.DISABLED),
            "the radios");
        Assert.IsTrue(session.Player.ExternalAwacsSelected);
        Assert.AreEqual("EAM", session.Player.Radios.unit);

        session.ExternalAwacs.Stop();
        TestServer.WaitFor(() => session.Player.Radios.radios.All(radio => radio.modulation == Modulation.DISABLED),
            "the radios to be cleared");
        lock (sent)
        {
            Assert.AreEqual(2, sent[0].Coalition);
            Assert.IsTrue(sent.All(client => client.Name == "Overlord" && client.ClientGuid == session.Guid));
        }
    }

    [TestMethod]
    public void RadiosAreClearedWhenTheGameStops()
    {
        var session = Session("Anna");
        Assert.IsFalse(session.ResetIfStale(), "nothing to clear");

        session.UpdateRadiosAsync(Aircraft("Anna", 251000000)).GetAwaiter().GetResult();
        Assert.IsFalse(session.ResetIfStale(), "still current");

        session.Player.Radios.LastUpdate -= TimeSpan.FromMinutes(1).Ticks;
        Assert.IsTrue(session.ResetIfStale());
        Assert.AreEqual(Modulation.DISABLED, session.Player.Radios.radios[1].modulation);
        Assert.AreEqual(0, session.Player.LastSent, "the server must know");
    }

    [TestMethod]
    public async Task TheSameAircraftGetsItsFrequenciesBack() // was bug #71
    {
        var session = Session("Anna");
        await session.UpdateRadiosAsync(Aircraft("Anna", 251000000));
        session.Player.Radios.Reset();

        await session.UpdateRadiosAsync(Aircraft("Anna", 251000000));
        Assert.AreEqual(251000000, session.Player.Radios.radios[1].freq);
        Assert.AreEqual(1, session.Player.Radios.selected);
    }

    [TestMethod]
    [DataRow("10.0.0.1", "10.0.0.1:5002")]
    [DataRow(" srs.example.com : 5010 ", "srs.example.com:5010")]
    public void DCSSaysWhichServerToJoin(string message, string expected)
    {
        Assert.AreEqual(expected, DCSAutoConnect.Address(message));
    }

    [TestMethod]
    public void AListenerWaitsForItsPort()
    {
        var port = TestServer.FreePort();
        var received = 0;
        using var other = new System.Net.Sockets.UdpClient(port);
        using var listener = new UDPListener("a test", () => port, _ =>
        {
            Interlocked.Increment(ref received);
            return Task.CompletedTask;
        });
        listener.Start();
        Thread.Sleep(200);
        other.Dispose();

        using var sender = new System.Net.Sockets.UdpClient();
        TestServer.WaitFor(() =>
        {
            sender.Send([1], 1, "127.0.0.1", port);
            return Volatile.Read(ref received) > 0;
        }, "a message once the port is free");
    }

    /// <summary>16 kHz, changing all the time so the noise suppression leaves it alone.</summary>
    private static short[] Tone(int milliseconds)
    {
        return Enumerable.Range(0, milliseconds * 16)
            .Select(i => (short)(8000 * Math.Sin(i * 0.17 + 3 * Math.Sin(i * 0.002)) * (1 + Math.Sin(i * 0.0016)) / 2))
            .ToArray();
    }

    private ClientSession Session(string name)
    {
        var folder = Path.Combine(_folder, name) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(folder);
        var store = new ClientSettingsStore(folder);
        _stores.Add(store);
        return new ClientSession(store) { Name = name };
    }

    private (ClientSession, TCPClientHandler) Connect(string name)
    {
        var session = Session(name);
        var tcp = new TCPClientHandler(new SRClientBase
        {
            ClientGuid = session.Guid, Name = name, Coalition = 2,
            RadioInfo = session.Player.Radios.ConvertToRadioBase(),
            LatLngPosition = new LatLngPosition()
        }, session.Clients, session.Server);
        tcp.StatusChanged += status =>
        {
            session.Player.IsConnected = status.Connected;
            return Task.CompletedTask;
        };
        session.PlayerChanged += tcp.UpdateAsync;
        tcp.TryConnect(TestServer.Endpoint);
        TestServer.WaitFor(() => session.Player.IsConnected && TestServer.Clients.ContainsKey(session.Guid), name);
        return (session, tcp);
    }

    private static RadioBase RadioOf(ClientSession at, ClientSession of)
    {
        return at.Clients.TryGetValue(of.Guid, out var client) ? client.RadioInfo?.radios[1] : null;
    }

    private static PlayerRadioInfo Aircraft(string name, double frequency)
    {
        var message = new PlayerRadioInfo
            { name = name, unit = "A-10C", unitId = 1, inAircraft = true, selected = 1 };
        for (var i = 0; i < message.radios.Length; i++) message.radios[i] = new Radio();
        message.radios[1] = new Radio
        {
            name = "Radio", freq = frequency, freqMin = 200000000, freqMax = 400000000, modulation = Modulation.AM,
            freqMode = Radio.FreqMode.OVERLAY
        };
        return message;
    }
}
