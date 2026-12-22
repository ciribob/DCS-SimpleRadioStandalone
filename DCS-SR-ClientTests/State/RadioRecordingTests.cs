using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.State;

/// <summary>
///     Plays random but repeatable sequences of DCS messages, button presses and setting changes, and compares every
///     change to the player's radios with a recording. It shows that a refactoring changed nothing, not that the
///     recorded behaviour is right.
/// </summary>
[TestClass]
[DoNotParallelize]
public class RadioRecordingTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private readonly UdpClient _dcs = new(new IPEndPoint(IPAddress.Loopback, 0));
    private PlayerDriver _player;
    private string _presets;

    [TestInitialize]
    public void Init()
    {
        _presets = Directory.CreateTempSubdirectory("srs-presets-").FullName;
        File.WriteAllLines(Path.Combine(_presets, "ARC-164.txt"),
            ["Tower|251.0", "Ground|251.5", "Tanker|260", "bad|x"]);
        File.WriteAllLines(Path.Combine(_presets, "ARC-222.txt"), ["124.8", "Out of range|400"]);
        _player = new PlayerDriver(_presets, ((IPEndPoint)_dcs.Client.LocalEndPoint!).Port);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _player.Dispose();
        _dcs.Dispose();
        Directory.Delete(_presets, true);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    public void ARandomFlightGoesAsRecorded(int seed)
    {
        var random = new Random(seed);
        var log = new StringBuilder();
        var before = Describe();
        var message = Message(random);

        for (var step = 0; step < 250; step++)
        {
            string outcome;
            var action = "";
            try
            {
                outcome = Act(random, ref message, out action);
            }
            catch (Exception ex)
            {
                outcome = "THROWS " + ex.GetType().Name;
            }

            var after = Describe();
            var changes = after.Where(kv => before[kv.Key] != kv.Value).Select(kv => $"{kv.Key}={kv.Value}");
            log.Append(step).Append(' ').Append(action);
            if (outcome != "") log.Append(" -> ").Append(outcome);
            foreach (var change in changes) log.Append(" | ").Append(change);
            foreach (var sent in _player.Sent) log.Append(" | SENT ").Append(Summary(sent));
            log.Append('\n');
            _player.Sent.Clear();
            before = after;
        }

        Golden.AssertText($"flight-{seed}.txt", log.ToString());
    }

    [TestMethod]
    public void DCSIsSentTheRadioState()
    {
        _player.Receive(Message(new Random(1)));
        var remote = new IPEndPoint(IPAddress.Any, 0);
        _dcs.Client.ReceiveTimeout = 5000;
        using var sent = JsonDocument.Parse(_dcs.Receive(ref remote));
        Golden.AssertText("to-dcs.json",
            JsonSerializer.Serialize(sent, new JsonSerializerOptions { WriteIndented = true }));
    }

    private string Act(Random random, ref DCSPlayerRadioInfo message, out string action)
    {
        var radio = random.Next(-1, 12);
        var on = random.Next(2) == 0;
        switch (random.Next(44))
        {
            case < 9:
                // the same aircraft sends most of the time
                if (random.Next(4) == 0) message = Message(random);
                else Vary(random, message);
                action =
                    $"DCS {message.unit}/{message.unitId}/{message.seat} control={message.control} iff={message.iff.control}";
                _player.Receive(
                    JsonSerializer.Deserialize<DCSPlayerRadioInfo>(JsonSerializer.Serialize(message, Json), Json));
                return "";
            case < 14:
                double[] steps = [10, 1, 0.1, 0.01, 0.001, -10, -1, -0.1, -0.01, -0.001];
                var step = steps[random.Next(steps.Length)];
                action = $"tune {radio} by {step.ToString(CultureInfo.InvariantCulture)}";
                return $"{_player.Frequency(step, radio, true, true)}";
            case 14:
                double[] values = [251, 30, 500, 7, 124.8, 0, 126];
                var value = values[random.Next(values.Length)];
                action = $"tune {radio} to {value.ToString(CultureInfo.InvariantCulture)}";
                return $"{_player.Frequency(value, radio, false, true)}";
            case 15:
                action = $"select {radio}";
                return $"{_player.Select(radio)}";
            case 16:
                action = "next radio";
                _player.SelectNext();
                return "";
            case 17:
                action = "previous radio";
                _player.SelectPrevious();
                return "";
            case 18:
                action = $"toggle guard {radio}";
                _player.ToggleGuard(radio);
                return "";
            case 19:
                action = $"guard {radio} {on}";
                _player.SetGuard(radio, on);
                return "";
            case 20:
                action = $"toggle encryption {radio}";
                _player.ToggleEncryption(radio);
                return "";
            case 21:
                var key = random.Next(-5, 300);
                action = $"key {radio} {key}";
                _player.SetKey(radio, key);
                return "";
            case 22:
                action = $"key up {radio}";
                _player.KeyUp(radio);
                return "";
            case 23:
                action = $"key down {radio}";
                _player.KeyDown(radio);
                return "";
            case 24 or 25:
                action = $"channel up {radio}";
                _player.ChannelUp(radio);
                return Channel(radio);
            case 26 or 27:
                action = $"channel down {radio}";
                _player.ChannelDown(radio);
                return Channel(radio);
            case 28:
                var volume = random.Next(-2, 13) / 10f;
                action = $"volume {radio} {volume.ToString(CultureInfo.InvariantCulture)}";
                _player.Volume(volume, radio);
                return "";
            case 29:
                action = $"volume up {radio}";
                _player.VolumeUp(radio);
                return "";
            case 30:
                action = $"volume down {radio}";
                _player.VolumeDown(radio);
                return "";
            case 31:
                action = $"retransmit {radio} {on}";
                if (random.Next(2) == 0) _player.ToggleRetransmit(radio);
                else _player.SetRetransmit(radio, on);
                return "";
            case 32:
                action = $"simultaneous {on}";
                if (random.Next(2) == 0) _player.ToggleSimultaneous();
                else _player.SetSimultaneous(on);
                return "";
            case 33:
                action = $"simultaneous {radio} {on}";
                if (random.Next(2) == 0) _player.ToggleSimultaneous(radio);
                else _player.SetSimultaneous(radio, on);
                return "";
            case 34:
                action = $"intercom {radio}";
                _player.SetIntercom(radio);
                return $"{_player.Intercom}";
            case 35:
                action = "ident";
                return $"{(random.Next(2) == 0 ? _player.ToggleIdent() : _player.SetIdent(on))}";
            case 36:
                action = "iff power";
                return $"{(random.Next(2) == 0 ? _player.TogglePower() : _player.SetPower(on))}";
            case 37:
                action = "mode 4";
                return $"{(random.Next(2) == 0 ? _player.ToggleMode4() : _player.SetMode4(on))}";
            case 38:
                var code = random.Next(-10, 9999);
                action = $"modes {code}";
                return $"{_player.SetMode1(code % 100)} {_player.SetMode2(code)} {_player.SetMode3(code)}";
            case 39:
                action = $"sending {on} {radio}";
                _player.Sending(on, radio);
                return "";
            case 40:
                action = $"external awacs {on}";
                _player.ExternalAwacs(on);
                return "";
            case 41:
                action = "stale";
                _player.Radios.LastUpdate = 1;
                return "";
            case 42:
                var client = OtherClient(random);
                action = $"client {Summary(client)}";
                _player.OtherClient(client);
                _player.Side(random.Next(3));
                _player.Server(new Dictionary<string, string> { ["COALITION_AUDIO_SECURITY"] = on ? "true" : "false" });
                return string.Join(",", _player.Radios.radios.Select(r => _player.ClientsOnFreq(r.freq, r.modulation)));
            default: return Setting(random, on, out action);
        }
    }

    private string Channel(int radio)
    {
        return radio is > 0 and < 11 ? _player.Channels(radio) : "";
    }

    private string Setting(Random random, bool on, out string action)
    {
        var which = random.Next(9);
        action = $"setting {which} {on}";
        switch (which)
        {
            case 0: _player.Profile(p => p with { AlwaysAllowHotasControls = on }); break;
            case 1: _player.Profile(p => p with { AlwaysAllowTransponderOverlay = on }); break;
            case 2: _player.Profile(p => p with { RotaryStyleIncrement = on }); break;
            case 3: _player.Profile(p => p with { AutoSelectPresetChannel = on }); break;
            case 4: _player.Profile(p => p with { AllowDCSPtt = on }); break;
            case 5: _player.Profile(p => p with { DisableExpansionRadios = on }); break;
            case 6:
                _player.Server(new Dictionary<string, string> { ["RADIO_EXPANSION"] = on ? "true" : "false" }); break;
            case 7:
                _player.Server(new Dictionary<string, string>
                    { ["ALLOW_RADIO_ENCRYPTION"] = on ? "true" : "false" }); break;
            case 8:
                var radio = random.Next(1, 11);
                action = $"presets change {radio} {on}";
                File.WriteAllLines(Path.Combine(_presets, "ARC-164.txt"),
                    on ? ["Only|252"] : ["A|251", "B|252", "C|253", "D|254"]);
                _player.ReloadChannels(radio);
                return Channel(radio);
        }

        return "";
    }

    private static DCSPlayerRadioInfo Message(Random random)
    {
        string[] units = ["A-10C", "FA-18C_hornet", "UH-1H", "EAM"];
        var message = new DCSPlayerRadioInfo
        {
            name = "Pilot", unit = units[random.Next(units.Length)],
            unitId = random.Next(5) == 0 ? DCSPlayerRadioInfo.UnitIdOffset + 1 : (uint)random.Next(1, 4),
            seat = random.Next(2), inAircraft = random.Next(4) != 0, selected = (short)random.Next(-1, 11),
            control = (DCSPlayerRadioInfo.RadioSwitchControls)random.Next(2),
            simultaneousTransmissionControl = (DCSPlayerRadioInfo.SimultaneousTransmissionControl)random.Next(2),
            radios = Enumerable.Range(0, random.Next(4) == 0 ? 5 : 11).Select(i => Radio(random, i)).ToArray()
        };
        message.ambient.abType = "jet";
        message.latLng = new LatLngPosition { lat = 42.1, lng = 41.7, alt = 1000 };
        message.iff = new Transponder
        {
            control = (Transponder.IFFControlMode)random.Next(3), status = (Transponder.IFFStatus)random.Next(3),
            mic = random.Next(-1, 3), mode1 = 51, mode3 = random.Next(7777), mode4 = random.Next(2) == 0
        };
        return message;
    }

    private static DCSRadio Radio(Random random, int index)
    {
        if (index == 0)
            return new DCSRadio
            {
                name = "Intercom", freq = 100, freqMin = 100, freqMax = 100, secFreq = 0,
                modulation = Modulation.INTERCOM,
                volume = 0.8f, IntercomUnitId = (uint)random.Next(2)
            };
        if (index > 4 && random.Next(3) != 0)
            return new DCSRadio { name = "No Radio", modulation = Modulation.DISABLED };

        var mids = random.Next(6) == 0;
        var vhf = random.Next(3) == 0;
        return new DCSRadio
        {
            name = mids ? "MIDS" : vhf ? "ARC-222" : "ARC-164 UHF", model = "arc210",
            freq = mids ? 1030100000 :
                vhf ? 124800000 + random.Next(4) * 100000 : 225000000 + random.Next(100) * 1000000,
            freqMin = mids ? 1030000000 : vhf ? 116000000 : 225000000,
            freqMax = mids ? 1060000000 : vhf ? 151975000 : 399975000,
            secFreq = random.Next(2) * 243000000, volume = random.Next(11) / 10f, channel = random.Next(-1, 9),
            modulation = mids ? Modulation.MIDS : (Modulation)random.Next(2),
            freqMode = (DCSRadio.FreqMode)random.Next(2), guardFreqMode = (DCSRadio.FreqMode)random.Next(2),
            volMode = (DCSRadio.VolumeMode)random.Next(2), encMode = (DCSRadio.EncryptionMode)random.Next(4),
            rtMode = (DCSRadio.RetransmitMode)random.Next(3), enc = random.Next(2) == 0, encKey = (byte)random.Next(6),
            retransmit = random.Next(2) == 0, simul = random.Next(4) == 0, rxOnly = random.Next(6) == 0,
            expansion = random.Next(5) == 0
        };
    }

    private static void Vary(Random random, DCSPlayerRadioInfo message)
    {
        var radio = message.radios[random.Next(message.radios.Length)];
        switch (random.Next(8))
        {
            case 0: message.selected = (short)random.Next(0, 5); break;
            case 1: message.ptt = !message.ptt; break;
            case 2: radio.volume = random.Next(11) / 10f; break;
            case 3 when radio.modulation is Modulation.AM or Modulation.FM: radio.freq += 25000; break;
            case 4: message.iff.status = (Transponder.IFFStatus)random.Next(3); break;
            case 5: radio.enc = !radio.enc; break;
            case 6: message.ambient.vol = random.Next(11) / 10f; break;
        }
    }

    private static SRClientBase OtherClient(Random random)
    {
        var radios = Enumerable.Range(0, 11).Select(_ => new RadioBase()).ToArray();
        radios[1] = new RadioBase
            { freq = 225000000 + random.Next(100) * 1000000, modulation = (Modulation)random.Next(2) };
        radios[2] = new RadioBase
            { freq = 124800000 + random.Next(4) * 100000, modulation = (Modulation)random.Next(2) };
        radios[3] = new RadioBase { freq = 1030100000, modulation = Modulation.MIDS };
        return new SRClientBase
        {
            ClientGuid = "client" + random.Next(6), Coalition = random.Next(3),
            RadioInfo = new PlayerRadioInfoBase { radios = radios, unitId = 77 }
        };
    }

    private Dictionary<string, string> Describe()
    {
        var radios = _player.Radios;
        var state = new Dictionary<string, string>
        {
            ["current"] = $"{radios.IsCurrent()}", ["mustSend"] = $"{_player.MustSend}", ["name"] = radios.name,
            ["unit"] = $"{radios.unit}/{radios.unitId}/{radios.seat}/{radios.inAircraft}", ["ptt"] = $"{radios.ptt}",
            ["selected"] = $"{radios.selected}", ["control"] = $"{radios.control}", ["position"] = $"{radios.latLng}",
            ["simul"] = $"{radios.simultaneousTransmission}/{radios.simultaneousTransmissionControl}",
            ["ambient"] = $"{radios.ambient.abType}/{radios.ambient.vol.ToString(CultureInfo.InvariantCulture)}",
            ["iff"] = JsonSerializer.Serialize(radios.iff, Json)
        };
        for (var i = 0; i < radios.radios.Length; i++)
            foreach (var field in typeof(DCSRadio).GetFields().Where(f => !f.IsStatic))
                state[$"{i}.{field.Name}"] =
                    string.Create(CultureInfo.InvariantCulture, $"{field.GetValue(radios.radios[i])}");
        for (var i = 0; i < radios.radios.Length; i++)
            state[$"{i}.intercomUnit"] = $"{radios.radios[i].IntercomUnitId}";
        return state;
    }

    private static string Summary(SRClientBase client)
    {
        var radios = client.RadioInfo?.radios?.Select((r, i) => (r, i))
            .Where(x => x.r.modulation != Modulation.DISABLED)
            .Select(x => string.Create(CultureInfo.InvariantCulture,
                $"{x.i}:{x.r.freq}/{x.r.secFreq}/{x.r.modulation}/{(x.r.enc ? x.r.encKey : 0)}{(x.r.retransmit ? "/R" : "")}"));
        return
            $"{client.Name} side={client.Coalition} {client.RadioInfo?.unit}/{client.RadioInfo?.unitId} [{string.Join(" ", radios ?? [])}]";
    }
}