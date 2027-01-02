using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio.Receiving;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;
using SRS.Settings.Input;
using SRS.Tests.Support;

namespace SRS.Programs.Tests.Voice;

/// <summary>
///     Random but repeatable transmissions in both directions, compared with a recording. It shows that a refactoring
///     changed nothing, not that the recorded behaviour is right.
/// </summary>
[TestClass]
[DoNotParallelize]
public class VoiceRecordingTests
{
    private const int MarkerRadio = 10;
    private const double MarkerFrequency = 399e6;
    private static readonly double[] Frequencies = [251e6, 251.0004e6, 252e6, 124.8e6, 30e6, 5e6, 243e6, 100];
    private static readonly string[] Others = ["Anna", "Ben", "Carl", "Dora"];

    private VoiceDriver _voice;

    [TestInitialize]
    public void Init()
    {
        _voice = new VoiceDriver();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _voice.Dispose();
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void RandomTransmissionsGoAsRecorded(int seed)
    {
        var random = new Random(seed);
        var log = new StringBuilder();
        var packets = 0;
        for (var step = 0; step < 600; step++)
        {
            if (step % 8 == 0) RandomSetup(random);
            _voice.Change(r => r.LastUpdate = random.Next(30) == 0 ? 1 : MonotonicClock.Ticks);
            _voice.Change(r => r.ptt = random.Next(8) == 0);
            _voice.Inhibit(random.Next(25) == 0);

            InputBinding[] keys = random.Next(10) switch
            {
                < 4 => [InputBinding.Ptt],
                4 => [InputBinding.IntercomPTT],
                5 => [InputBinding.Intercom + random.Next(11)],
                6 => [InputBinding.Intercom + random.Next(11), InputBinding.Ptt],
                _ => []
            };
            _voice.Press(keys);

            var voice = random.Next(3) > 0;
            var opus = new[] { (byte)step, (byte)(step >> 8), (byte)7 };
            var own = _voice.Talk(opus, voice);
            if (own != null) packets++;

            log.Append(CultureInfo.InvariantCulture,
                $"{step} [{string.Join('+', keys)}] voice={voice} selected={_voice.Radios.selected}");
            log.Append(CultureInfo.InvariantCulture, $" sending={_voice.Sending.IsSending}/{_voice.Sending.SendingOn}");
            if (own != null) log.Append(" own: ").Append(Describe(own, own.Receivers.Single()));
            log.Append('\n');
        }

        Assert.IsTrue(SpinWait.SpinUntil(() => _voice.Sent.Count >= packets, 5000), $"{_voice.Sent.Count}/{packets}");
        foreach (var packet in _voice.Sent) log.Append("SENT ").Append(Describe(packet)).Append('\n');
        Golden.AssertText($"transmit-{seed}.txt", log.Replace(_voice.Guid, "ME").ToString());
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void RandomReceptionsGoAsRecorded(int seed)
    {
        var random = new Random(seed);
        var log = new StringBuilder();
        for (var step = 0; step < 600; step++)
        {
            if (step % 8 == 0) RandomSetup(random);
            _voice.Change(r => r.LastUpdate = MonotonicClock.Ticks);
            _voice.Press(random.Next(4) == 0 ? [InputBinding.Ptt] : []);

            var packet = RandomPacket(random, (ulong)step + 1);
            log.Append(step).Append(" GOT ").Append(Describe(packet)).Append('\n');
            _voice.Receive(packet);
            foreach (var audio in WaitUntilHandled())
            foreach (var receiver in audio.Receivers)
                log.Append("  PLAYED ").Append(Describe(audio, receiver)).Append('\n');
        }

        var before = -1;
        while (_voice.Sent.Count != before)
        {
            before = _voice.Sent.Count;
            Thread.Sleep(150);
        }

        Assert.IsGreaterThan(5, before, "retransmissions");
        foreach (var sent in _voice.Sent) log.Append("SENT ").Append(Describe(sent)).Append('\n');
        Golden.AssertText($"receive-{seed}.txt", log.Replace(_voice.Guid, "ME").ToString());
    }

    [TestMethod]
    public void SomebodyMutedIsNeitherHeardNorRetransmitted()
    {
        _voice.Server(new Dictionary<string, string>
            { ["LOS_ENABLED"] = "false", ["DISTANCE_ENABLED"] = "false", ["RETRANSMISSION_NODE_LIMIT"] = "1" });
        _voice.Change(radios =>
        {
            for (var i = 0; i < MarkerRadio; i++) radios.radios[i] = new Radio { modulation = Modulation.DISABLED };
            radios.radios[1] = new Radio { freq = 251e6, modulation = Modulation.AM, volume = 1, retransmit = true };
            radios.radios[2] = new Radio { freq = 124e6, modulation = Modulation.AM, volume = 1, retransmit = true };
            radios.radios[MarkerRadio] = new Radio { freq = MarkerFrequency, modulation = Modulation.AM };
            radios.LastUpdate = MonotonicClock.Ticks;
        });
        _voice.OtherClient(new RemoteClient { ClientGuid = Guid("Marker"), Name = "Marker", LatLngPosition = new LatLngPosition() });
        _voice.OtherClient(new RemoteClient { ClientGuid = Guid("Ann"), Name = "Ann", Muted = true });
        _voice.OtherClient(new RemoteClient { ClientGuid = Guid("Ben"), Name = "Ben" });

        _voice.Receive(Call("Ann", 1));
        Assert.IsEmpty(WaitUntilHandled());
        _voice.Receive(Call("Ben", 2));
        Assert.HasCount(1, WaitUntilHandled());

        Assert.IsTrue(SpinWait.SpinUntil(() => _voice.Sent.Count > 0, 5000));
        Assert.AreEqual(2ul, _voice.Sent.Single().PacketNumber);

        static UDPVoicePacket Call(string name, ulong number)
        {
            var guid = Encoding.ASCII.GetBytes(Guid(name));
            return new UDPVoicePacket
            {
                GuidBytes = guid, OriginalClientGuidBytes = guid, AudioPart1Bytes = [1, 2, 3], AudioPart1Length = 3,
                Frequencies = [251e6], Modulations = [(byte)Modulation.AM], Encryptions = [0], UnitId = 1,
                PacketNumber = number
            };
        }
    }

    [TestMethod]
    [DataRow("not a guid, but 22 lng", "Ben")]
    [DataRow("Ben", "not a guid, but 22 lng")]
    public void VoiceWithAnInvalidIdIsIgnored(string sender, string original)
    {
        _voice.Server(new Dictionary<string, string> { ["LOS_ENABLED"] = "false", ["DISTANCE_ENABLED"] = "false" });
        _voice.Change(radios =>
        {
            for (var i = 0; i < MarkerRadio; i++) radios.radios[i] = new Radio { modulation = Modulation.DISABLED };
            radios.radios[1] = new Radio { freq = 251e6, modulation = Modulation.AM, volume = 1 };
            radios.radios[MarkerRadio] = new Radio { freq = MarkerFrequency, modulation = Modulation.AM };
            radios.LastUpdate = MonotonicClock.Ticks;
        });

        _voice.Receive(Call(sender, original));
        Assert.IsEmpty(WaitUntilHandled());
        _voice.Receive(Call("Ben", "Ben"));
        Assert.HasCount(1, WaitUntilHandled());

        static UDPVoicePacket Call(string sender, string original)
        {
            return new UDPVoicePacket
            {
                GuidBytes = Encoding.ASCII.GetBytes(Guid(sender)),
                OriginalClientGuidBytes = Encoding.ASCII.GetBytes(Guid(original)),
                AudioPart1Bytes = [1, 2, 3], AudioPart1Length = 3, Frequencies = [251e6],
                Modulations = [(byte)Modulation.AM], Encryptions = [0], UnitId = 1, PacketNumber = 1
            };
        }
    }

    private void RandomSetup(Random random)
    {
        _voice.Change(radios => RandomRadios(radios, random));
        _voice.Profile(p => p with
        {
            RadioSwitchIsPTT = random.Next(3) == 0, RadioSwitchIsPTTOnlyWhenValid = random.Next(3) == 0,
            // either no time or more than the test takes
            PTTStartDelay = random.Next(12) == 0 ? 600000 : 0, PTTReleaseDelay = random.Next(6) == 0 ? 600000 : 0
        });
        _voice.Settings(s => s with
        {
            VOXMinimumTime = random.Next(2) == 0 ? 600000 : 0, ShowTransmitterName = random.Next(4) > 0
        });
        _voice.Server(new Dictionary<string, string>
        {
            ["IRL_RADIO_TX"] = On(), ["IRL_RADIO_RX_INTERFERENCE"] = On(), ["STRICT_RADIO_ENCRYPTION"] = On(),
            ["RADIO_EFFECT_OVERRIDE"] = On(), ["SHOW_TRANSMITTER_NAME"] = On(), ["LOS_ENABLED"] = On(),
            ["DISTANCE_ENABLED"] = On(), ["RETRANSMISSION_NODE_LIMIT"] = $"{random.Next(3)}",
            ["GLOBAL_LOBBY_FREQUENCIES"] = random.Next(3) == 0 ? "252" : ""
        });

        _voice.Position(RandomPosition(random));
        foreach (var name in Others)
            _voice.OtherClient(new RemoteClient
            {
                ClientGuid = Guid(name), Name = name, Muted = random.Next(8) == 0,
                LatLngPosition = RandomPosition(random),
                // a clear view, a ridge and a mountain
                Terrain = new TerrainLineOfSight(random.Next(5) switch
                {
                    4 => new GroundPath(30, 1000, 1000, 0), 3 => new GroundPath(0.2, 1000, 1000, 0), _ => null
                }, 0, null, null),
                RadioInfo = random.Next(5) == 0
                    ? null
                    : new PlayerRadioData { ambient = new Ambient { abType = name, GainOffsetDB = 10 } }
            });
        _voice.OtherClient(new RemoteClient
            { ClientGuid = Guid("Marker"), Name = "Marker", LatLngPosition = new LatLngPosition() });

        string On() => random.Next(2) == 0 ? "true" : "false";
    }

    private static void RandomRadios(PlayerRadios radios, Random random)
    {
        for (var i = 0; i < MarkerRadio; i++)
        {
            Modulation[] modulations = i == 0
                ? [Modulation.INTERCOM, Modulation.INTERCOM, Modulation.DISABLED]
                :
                [
                    Modulation.AM, Modulation.AM, Modulation.AM, Modulation.FM, Modulation.HAVEQUICK, Modulation.MIDS,
                    Modulation.DISABLED
                ];
            radios.radios[i] = new Radio
            {
                freq = i == 0 ? 100 : Frequencies[random.Next(Frequencies.Length)],
                secFreq = random.Next(4) == 0 ? 243e6 : 0,
                modulation = modulations[random.Next(modulations.Length)],
                enc = random.Next(4) == 0, encKey = (byte)random.Next(1, 3),
                volume = random.Next(5) / 4f, simul = random.Next(3) == 0, rxOnly = random.Next(8) == 0,
                retransmit = random.Next(3) == 0, IntercomUnitId = i == 0 && random.Next(4) == 0 ? 77u : 0
            };
        }

        radios.radios[MarkerRadio] = new Radio { freq = MarkerFrequency, modulation = Modulation.AM };
        radios.selected = (short)random.Next(-1, MarkerRadio);
        radios.simultaneousTransmission = random.Next(3) == 0;
        radios.intercomHotMic = random.Next(4) == 0;
        radios.inAircraft = random.Next(2) == 0;
        radios.unitId = (uint)random.Next(1, 4);
        radios.control = random.Next(3) == 0
            ? PlayerRadios.RadioSwitchControls.IN_COCKPIT
            : PlayerRadios.RadioSwitchControls.HOTAS;
    }

    private static LatLngPosition RandomPosition(Random random)
    {
        return random.Next(4) == 0
            ? new LatLngPosition()
            : new LatLngPosition { lat = 42 + random.Next(4), lng = 42 + random.Next(4), alt = random.Next(5) * 2000 };
    }

    private UDPVoicePacket RandomPacket(Random random, ulong number)
    {
        var sender = random.Next(12) switch
        {
            0 => _voice.Guid, 1 => Guid("Stranger"), var i => Guid(Others[i % Others.Length])
        };
        var count = random.Next(1, 4);
        Modulation[] modulations =
        [
            Modulation.AM, Modulation.AM, Modulation.AM, Modulation.FM, Modulation.HAVEQUICK, Modulation.MIDS,
            Modulation.INTERCOM
        ];
        var packet = new UDPVoicePacket
        {
            GuidBytes = Encoding.ASCII.GetBytes(sender), OriginalClientGuidBytes = Encoding.ASCII.GetBytes(sender),
            Guid = sender, OriginalClientGuid = sender,
            AudioPart1Bytes = [(byte)number, (byte)(number >> 8), 9], AudioPart1Length = 3,
            Frequencies = new double[count], Modulations = new byte[count], Encryptions = new byte[count],
            UnitId = (uint)random.Next(1, 4), PacketNumber = number, RetransmissionCount = (byte)random.Next(3)
        };
        for (var i = 0; i < count; i++)
        {
            packet.Modulations[i] = (byte)modulations[random.Next(modulations.Length)];
            packet.Frequencies[i] = packet.Modulations[i] == (byte)Modulation.INTERCOM
                ? 100
                : Frequencies[random.Next(Frequencies.Length - 1)];
            packet.Encryptions[i] = (byte)(random.Next(3) == 0 ? random.Next(1, 3) : 0);
        }

        return packet;
    }

    /// <summary>Packets are handled in order: once this one was received, the one before it is done.</summary>
    private List<ClientAudio> WaitUntilHandled()
    {
        var guid = Encoding.ASCII.GetBytes(Guid("Marker"));
        _voice.Receive(new UDPVoicePacket
        {
            GuidBytes = guid, OriginalClientGuidBytes = guid, AudioPart1Bytes = [1, 2, 3], AudioPart1Length = 3,
            Frequencies = [MarkerFrequency], Modulations = [(byte)Modulation.AM], Encryptions = [0], UnitId = 1,
            PacketNumber = 1
        });
        var played = new List<ClientAudio>();
        while (true)
        {
            ClientAudio next = null;
            Assert.IsTrue(SpinWait.SpinUntil(() => _voice.Played.TryDequeue(out next), 5000), "the packet was not handled");
            if (next.ClientGuid == ShortGuid.Decode(Guid("Marker"))) return played;
            played.Add(next);
        }
    }

    private static string Guid(string name) => name.PadRight(22, '-');

    private static string Text(Guid id)
    {
        return Others.Append("Stranger").Select(Guid).FirstOrDefault(known => ShortGuid.Decode(known) == id, "ME");
    }

    private static string Describe(UDPVoicePacket packet)
    {
        var on = packet.Frequencies.Select((f, i) =>
            string.Create(CultureInfo.InvariantCulture,
                $"{f}/{(Modulation)packet.Modulations[i]}/{packet.Encryptions[i]}"));
        return
            $"#{packet.PacketNumber} {packet.Guid} original={packet.OriginalClientGuid} unit={packet.UnitId} hops={packet.RetransmissionCount} " +
            $"audio={Convert.ToHexString(packet.AudioPart1Bytes)} on {string.Join(", ", on)}";
    }

    private static string Describe(ClientAudio audio, ClientAudioReceiver on)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"#{audio.PacketNumber} from {Text(audio.ClientGuid)} original={Text(audio.OriginalClientGuid)} radio={on.ReceivedRadio} {on.Frequency}/{on.Modulation} " +
            $"key={on.Encryption} decryptable={on.Decryptable} volume={on.Volume:0.###} unit={audio.UnitId} power={on.ReceivedPowerDbm:0.#} " +
            $"secondary={on.IsSecondary} plain={on.NoAudioEffects} ambient={audio.Ambient?.abType} audio={Convert.ToHexString(audio.EncodedAudio)}");
    }
}
