using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>Programs that send voice but play none, on a real server.</summary>
[TestClass]
public class SendOnlyClientTests
{
    private static readonly double[] Frequencies = [251e6, 30e6];
    private static readonly byte[] Modulations = [(byte)Modulation.AM, (byte)Modulation.FM];
    private static readonly byte[] Keys = [0, 3];

    [TestInitialize]
    public void Start()
    {
        TestServer.EnsureStarted();
    }

    [TestMethod]
    public async Task ItsVoiceReachesOthers()
    {
        var heard = new List<UDPVoicePacket>();
        var (listener, _) = await JoinAsync("Listener", bytes =>
        {
            lock (heard)
            {
                heard.Add(UDPVoicePacket.DecodeVoicePacket(bytes));
            }
        });
        var (speaker, self) = await JoinAsync("Speaker");
        var sender = new VoiceSender(self.ClientGuid);
        TestServer.WaitFor(() => speaker.VoiceReady && listener.VoiceReady, "voice");

        // the first may get lost while the server learns the address of the listener
        TestServer.WaitFor(() =>
        {
            speaker.Send(sender, [1, 2, 3], Frequencies, Modulations, Keys, 77);
            Thread.Sleep(20);
            lock (heard)
            {
                return heard.Count >= 3;
            }
        }, "the voice");

        lock (heard)
        {
            Assert.IsTrue(heard.All(packet => packet.Guid == self.ClientGuid &&
                                              packet.OriginalClientGuid == self.ClientGuid && packet.UnitId == 77));
            CollectionAssert.AreEqual(Frequencies, heard[0].Frequencies);
            CollectionAssert.AreEqual(Modulations, heard[0].Modulations);
            CollectionAssert.AreEqual(Keys, heard[0].Encryptions);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, heard[0].AudioPart1Bytes);
            for (var i = 1; i < heard.Count; i++)
                Assert.AreEqual(heard[i - 1].PacketNumber + 1, heard[i].PacketNumber);
        }

        speaker.Leave();
        listener.Leave();
        await Task.WhenAll(speaker.Ended, listener.Ended).WaitAsync(TimeSpan.FromSeconds(5));
        TestServer.WaitFor(() => !TestServer.Clients.ContainsKey(self.ClientGuid), "the speaker to leave");
        Assert.IsFalse(speaker.IsConnected);
        TestServer.WaitFor(() => !speaker.VoiceReady, "the end of the voice connection");
    }

    [TestMethod]
    public async Task WithoutAServerItEnds()
    {
        var client = new SendOnlyClient(RawSrsConnection.NewClient("Nobody"),
            new IPEndPoint(IPAddress.Loopback, TestServer.FreePort()));
        client.Connect();
        Assert.IsFalse(await client.Connected.WaitAsync(TimeSpan.FromSeconds(15)));
        await client.Ended.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public async Task LeavingAtOnceLeavesNothingBehind()
    {
        for (var i = 0; i < 20; i++)
        {
            var self = RawSrsConnection.NewClient("Hasty");
            var client = new SendOnlyClient(self, TestServer.Endpoint);
            client.Connect();
            if (i % 2 == 0) await client.Connected;
            client.Leave();
            await client.Ended.WaitAsync(TimeSpan.FromSeconds(5));
            TestServer.WaitFor(() => !TestServer.Clients.ContainsKey(self.ClientGuid), "it to leave");
        }
    }

    [TestMethod]
    public void AVoiceConnectionStoppedAtOnceStaysStopped()
    {
        var self = RawSrsConnection.NewClient("Hasty");
        for (var i = 0; i < 20; i++)
        {
            var voice = new UDPVoiceHandler(self.ClientGuid, TestServer.Endpoint);
            var ready = false;
            voice.Connect();
            voice.RequestStop();
            Thread.Sleep(20);
            voice.ReadyChanged += now => ready |= now;
            Thread.Sleep(30);
            Assert.IsFalse(ready || voice.Ready);
        }
    }

    [TestMethod]
    public void AGatewaySpeaksForOthers()
    {
        var gateway = new GatewayClient("Test gateway", () => TestServer.Endpoint);
        var first = Person("First", 251e6);
        gateway.Set(first);
        Assert.IsFalse(gateway.Contains(first.ClientGuid), "there is no connection yet");
        TestServer.WaitFor(() => gateway.Update() && gateway.IsConnected, "the connection");

        gateway.Set(first);
        TestServer.WaitFor(() => Frequency(first) == 251e6, "the first person");
        Assert.IsFalse(gateway.IsSettled(first.ClientGuid));

        var retuned = Person("First", 133e6, first.ClientGuid);
        gateway.Set(retuned);
        TestServer.WaitFor(() => Frequency(first) == 133e6, "the new frequency");
        TestServer.WaitFor(() => gateway.IsSettled(first.ClientGuid), "others to know the person", 2000);

        // the server also lists its own people, but they aren't real clients
        using var real = new RawSrsConnection();
        var pilot = real.Join("Pilot");
        TestServer.WaitFor(() => gateway.RealClients.Any(client => client.ClientGuid == pilot.ClientGuid), "a pilot");
        Assert.IsFalse(gateway.RealClients.Any(client => client.ClientGuid == first.ClientGuid));

        Assert.IsTrue(gateway.Send(new VoiceSender(first.ClientGuid), [1], [133e6], [0], [0], 1));
        Assert.IsFalse(gateway.Send(new VoiceSender(pilot.ClientGuid), [1], [133e6], [0], [0], 1), "not ours");

        Assert.IsTrue(gateway.Remove(first.ClientGuid));
        Assert.IsFalse(gateway.Remove(first.ClientGuid));
        TestServer.WaitFor(() => !TestServer.Clients.ContainsKey(first.ClientGuid), "the person to leave");

        gateway.Set(first);
        TestServer.WaitFor(() => TestServer.Clients.ContainsKey(first.ClientGuid), "the person again");
        Assert.IsTrue(gateway.StopAsync().Wait(5000));
        TestServer.WaitFor(() => !TestServer.Clients.ContainsKey(first.ClientGuid), "everyone to leave");
        Assert.IsFalse(gateway.Update());
        Assert.IsFalse(gateway.IsConnected, "it stays stopped");
    }

    [TestMethod]
    public void AGatewayKeepsTryingAndIsBackAfterTheServerWas()
    {
        var lookups = 0;
        RecordingServer server = null;
        var nowhere = new IPEndPoint(IPAddress.Loopback, TestServer.FreePort());
        var gateway = new GatewayClient("Test gateway", () =>
        {
            lookups++;
            return lookups switch
            {
                1 => throw new InvalidOperationException("no such host"),
                2 => nowhere,
                _ => server!.Endpoint
            };
        });
        using (server = new RecordingServer())
        {
            var person = Person("Someone", 251e6);
            TestServer.WaitFor(() =>
            {
                gateway.Update();
                return gateway.IsConnected;
            }, "the third attempt", 15000);
            Assert.AreEqual(3, lookups);
            gateway.Set(person);
            Assert.IsTrue(gateway.Contains(person.ClientGuid));

            server.DropEveryone();
            TestServer.WaitFor(() => gateway.Update() && !gateway.IsConnected, "the loss");
            Assert.IsFalse(gateway.Contains(person.ClientGuid), "the server has forgotten them");
            TestServer.WaitFor(() => gateway.Update() && gateway.IsConnected, "the connection");
            gateway.Set(person);
            gateway.Set(person);
            TestServer.WaitFor(() => Registrations() == 2, "the person again");
            Thread.Sleep(100);
            Assert.AreEqual(2, Registrations());
            gateway.StopAsync().Wait(5000);
        }

        int Registrations()
        {
            return server.Messages.Count(message =>
                message.MsgType == NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE);
        }
    }

    [TestMethod]
    public void SoundIsEncodedTheSameHoweverItComes()
    {
        var sound = Enumerable.Range(0, 640 * 5 + 100).Select(i => (short)(9000 * Math.Sin(i * 0.07))).ToArray();
        var whole = Encode(sound.Length);
        Assert.HasCount(6, whole);
        foreach (var size in new[] { 1, 160, 641 })
        {
            var parts = Encode(size);
            Assert.HasCount(6, parts);
            for (var i = 0; i < parts.Count; i++) CollectionAssert.AreEqual(whole[i], parts[i]);
        }

        List<byte[]> Encode(int size)
        {
            using var encoder = new VoiceEncoder();
            var frames = new List<byte[]>();
            encoder.Finish(frames); // nothing yet
            for (var i = 0; i < sound.Length; i += size)
                encoder.Add(sound.AsSpan(i, Math.Min(size, sound.Length - i)), frames);
            encoder.Finish(frames);
            return frames;
        }
    }

    private static async Task<(SendOnlyClient Client, SRClientBase Self)> JoinAsync(string name,
        Action<byte[]> received = null)
    {
        var self = RawSrsConnection.NewClient(name);
        var client = new SendOnlyClient(self, TestServer.Endpoint, received);
        client.Connect();
        Assert.IsTrue(await client.Connected.WaitAsync(TimeSpan.FromSeconds(5)));
        return (client, self);
    }

    private static SRClientBase Person(string name, double frequency, string guid = null)
    {
        var person = RawSrsConnection.NewClient(name);
        if (guid != null) person.ClientGuid = guid;
        person.RadioInfo.radios[1].freq = frequency;
        return person;
    }

    private static double Frequency(SRClientBase person)
    {
        return TestServer.Clients.TryGetValue(person.ClientGuid, out var client)
            ? client.RadioInfo?.radios[1].freq ?? 0
            : 0;
    }
}