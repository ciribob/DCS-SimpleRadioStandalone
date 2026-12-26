using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Tests.Support;
using SRS.Client.Core;
using SRS.Client.Net;
using SRS.Client.WPF.UI.ClientWindow.AWACSRadioOverlayWindow;
using SRS.Client.WPF.UI.ClientWindow.RadioOverlayWindow;
using SRS.Programs.Tests.State;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;
using AvaloniaAWACSOverlay = SRS.Client.Avalonia.Overlays.AWACSOverlayWindow;
using AvaloniaRadioOverlay = SRS.Client.Avalonia.Overlays.RadioOverlayWindow;

namespace SRS.Programs.Tests.UI;

/// <summary>
///     Changes a player's radios at random, presses what can be pressed in the real overlays, and compares everything
///     the user can see, and what the presses did, with a recording.
/// </summary>
[TestClass]
[DoNotParallelize]
public class OverlayRecordingTests
{
    private static readonly string[] Parts =
    [
        "RadioLabel", "RadioActive", "RadioFrequency", "RadioMetaData", "TransmitterName", "TunedClients",
        "RadioVolume", "Retransmit", "ToggleSimultaneousTransmissionButton", "Up10", "Up1", "Up01", "Up001", "Up0001",
        "Down10", "Down1", "Down01", "Down001", "Down0001", "ChannelTab", "InstructorTab", "EncryptionTab",
        "EncryptionKeySpinner", "EncryptionButton", "IntercomNumberSpinner", "Mode1", "Mode3", "Mode2Button",
        "Mode4Button", "Ident", "TransponderActive"
    ];

    private readonly Dictionary<string, string> _server = new()
    {
        ["RETRANSMISSION_NODE_LIMIT"] = "3", ["SHOW_TUNED_COUNT"] = "true", ["ALLOW_INSTRUCTOR_MODE"] = "true",
        ["EXTERNAL_AWACS_MODE"] = "true", ["COALITION_AUDIO_SECURITY"] = "false"
    };

    private static ClientSession Session => TestClient.Session;

    [TestMethod]
    [DataRow("radio", 1)]
    [DataRow("radio", 2)]
    [DataRow("awacs", 1)]
    [DataRow("awacs", 2)]
    public void TheOverlayGoesAsRecorded(string overlay, int seed)
    {
        WithPlayer(player => WPFThread.Run(() =>
        {
            using var driver = new WPFOverlayDriver(overlay == "radio"
                ? new RadioOverlayWindow(Session, new FakeDesktop())
                : new AWACSOverlayWindow(Session, new FakeDesktop()));
            Golden.AssertText($"overlay-{overlay}-{seed}.txt", Record(driver, player, new Random(seed)));
        }));
    }

    /// <summary>The same recordings: both clients must show the same and do the same.</summary>
    [TestMethod]
    [DataRow("radio", 1)]
    [DataRow("radio", 2)]
    [DataRow("awacs", 1)]
    [DataRow("awacs", 2)]
    public void TheAvaloniaOverlayGoesAsTheWPFOne(string overlay, int seed)
    {
        WithPlayer(player => AvaloniaThread.Run(() =>
        {
            using var driver = new AvaloniaOverlayDriver(overlay == "radio"
                ? new AvaloniaRadioOverlay(Session, new FakeDesktop())
                : new AvaloniaAWACSOverlay(Session, new FakeDesktop()));
            Golden.AssertText($"overlay-{overlay}-{seed}.txt", Record(driver, player, new Random(seed)));
        }));
    }

    private void WithPlayer(Action<PlayerDriver> test)
    {
        var folder = Directory.CreateTempSubdirectory("srs-presets-");
        try
        {
            using var player = new PlayerDriver(folder.FullName, 9);
            player.Change(r => r.control = PlayerRadios.RadioSwitchControls.HOTAS); // other tests leave these behind
            Session.Player.Receiving.AsSpan().Clear();
            Session.Player.Sending = new RadioSendingState();
            player.Server(_server);
            player.OtherClient(Other("a", 251e6, Modulation.AM));
            player.OtherClient(Other("b", 251e6, Modulation.AM));
            player.OtherClient(Other("c", 30e6, Modulation.FM));
            test(player);
        }
        finally
        {
            Session.Clients.Clear();
            Session.Player.Receiving.AsSpan().Clear();
            Session.Player.Sending = new RadioSendingState();
            folder.Delete(true);
        }
    }

    private string Record(OverlayDriver overlay, PlayerDriver player, Random random)
    {
        var log = new StringBuilder();
        var before = new Dictionary<string, string>();
        for (var step = 0; step < 400; step++)
        {
            Session.Player.Change(r => r.LastUpdate = MonotonicClock.Ticks);
            var action = step == 0 ? "start" : random.Next(3) == 0 ? Press(overlay, random) : Change(player, random);
            for (var i = 0; i < 2; i++)
            {
                foreach (var receiving in Session.Player.Receiving)
                    if (receiving is { LastReceivedAt: > 0 })
                        receiving.LastReceivedAt = MonotonicClock.Ticks;
                overlay.Refresh();
            }

            var now = Describe(overlay);
            log.Append(step).Append(' ').Append(action);
            foreach (var (key, value) in now)
                if (before.GetValueOrDefault(key) != value)
                    log.Append("\n    ").Append(key).Append(": ").Append(value);
            log.Append('\n');
            before = now;
        }

        return log.ToString();
    }

    private string Change(PlayerDriver player, Random random)
    {
        var what = "";
        player.Change(radios => what = Change(player, radios, random));
        return what;
    }

    private string Change(PlayerDriver player, PlayerRadios radios, Random random)
    {
        var id = random.Next(0, 4) == 0 ? random.Next(11) : random.Next(1, 4);
        var radio = radios.radios[id];
        switch (random.Next(22))
        {
            case < 9:
                // what a game does to a radio
                radio.name = $"R{id}";
                radio.modulation = id == 0
                    ? random.Next(4) == 0 ? Modulation.DISABLED : Modulation.INTERCOM
                    : One(random, Modulation.AM, Modulation.AM, Modulation.FM, Modulation.HAVEQUICK,
                        Modulation.SINCGARS, Modulation.MIDS, Modulation.DISABLED, Modulation.INTERCOM);
                radio.freq = radio.modulation == Modulation.MIDS
                    ? One(random, 1030100000.0, 1030500000.0, 1.0)
                    : One(random, 251e6, 251.0125e6, 30e6, 1);
                radio.freqMin = 1;
                radio.freqMax = radio.modulation == Modulation.MIDS ? 1.1e9 : 400e6;
                radio.freqMode = One(random, Radio.FreqMode.OVERLAY, Radio.FreqMode.OVERLAY, Radio.FreqMode.COCKPIT);
                radio.volMode = One(random, Radio.VolumeMode.OVERLAY, Radio.VolumeMode.COCKPIT);
                radio.encMode = (Radio.EncryptionMode)random.Next(4);
                radio.encKey = (byte)random.Next(4);
                radio.enc = random.Next(2) == 0;
                radio.rtMode = (Radio.RetransmitMode)random.Next(3);
                radio.secFreq = One(random, 0, 243e6);
                radio.channel = random.Next(-1, 3);
                radio.rxOnly = random.Next(5) == 0;
                radio.volume = random.Next(5) / 4f;
                return $"radio {id} is {radio.modulation} {radio.freq.ToString(CultureInfo.InvariantCulture)} " +
                       $"freq={radio.freqMode} vol={radio.volMode} enc={radio.encMode} rt={radio.rtMode}";
            case < 11:
                radios.selected = (short)id;
                return $"selected {id}";
            case < 13:
                player.Sending(random.Next(3) != 0, id);
                return $"sending {Session.Player.Sending.IsSending} on {id}";
            case < 15:
                Session.Player.Receiving[id] = new RadioReceivingState
                {
                    LastReceivedAt = random.Next(2), IsSecondary = random.Next(3) == 0,
                    SentBy = One(random, "", "Viper")
                };
                return $"receiving {Session.Player.Receiving[id].LastReceivedAt} on {id}";
            case 15:
                radios.simultaneousTransmissionControl =
                    (PlayerRadios.SimultaneousTransmissionControl)random.Next(2);
                return $"simultaneous {radios.simultaneousTransmissionControl}";
            case 16:
                radios.control = (PlayerRadios.RadioSwitchControls)random.Next(2);
                return $"control {radios.control}";
            case 17:
                radios.iff = new Transponder
                {
                    control = (Transponder.IFFControlMode)random.Next(3),
                    status = (Transponder.IFFStatus)random.Next(3), mode1 = random.Next(-1, 9),
                    mode2 = random.Next(-1, 1), mode3 = random.Next(-1, 500), mode4 = random.Next(2) == 0
                };
                return $"iff {radios.iff.control} {radios.iff.status}";
            case 18:
                Session.Player.IsConnected = random.Next(4) != 0;
                Session.Player.ExternalAWACSSelected = random.Next(3) != 0;
                player.Profile(p => p with { InstructorMode = random.Next(3) != 0 });
                return $"connected {Session.Player.IsConnected} awacs {Session.Player.ExternalAWACSConnected}";
            case 19:
                _server["RETRANSMISSION_NODE_LIMIT"] = One(random, "0", "3", "3");
                _server["SHOW_TUNED_COUNT"] = One(random, "false", "true", "true");
                player.Server(_server);
                return $"retransmission {_server["RETRANSMISSION_NODE_LIMIT"]}, tuned {_server["SHOW_TUNED_COUNT"]}";
            case 20:
                radios.unitId = One(random, 5u, 6u, PlayerRadios.UnitIdOffset + 1);
                Session.Player.IntercomOffset = 1;
                return $"unit {radios.unitId}";
            default:
                radios.LastUpdate = random.Next(2) == 0 ? 0 : radios.LastUpdate;
                return $"current {radios.IsCurrent()}";
        }
    }

    private static string Press(OverlayDriver overlay, Random random)
    {
        var groups = overlay.Groups.Where(overlay.IsShown).ToList();
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var group = groups[random.Next(groups.Count)];
            var name = Parts[random.Next(Parts.Length)];
            if (overlay.Find(group, name) is not { IsShown: true, IsEnabled: true } part) continue;

            var what = $"{group}.{name}";
            if (part.Press != null)
            {
                part.Press();
                return "press " + what;
            }

            if (part.Drag != null)
            {
                var volume = random.Next(5) * 25;
                part.Drag(volume);
                return $"drag {what} to {volume}";
            }

            if (part.SetNumber != null)
            {
                var number = random.Next(1, 6);
                part.SetNumber(number);
                return $"set {what} to {number}";
            }

            if (part.Type != null)
            {
                var typed = name.StartsWith("Mode")
                    ? One(random, "77", "12", "x", "")
                    : One(random, "251", "30,5", "1", "abc", "");
                part.Type(typed);
                return $"type '{typed}' in {what}";
            }

            if (part.Click != null)
            {
                var right = part.RightClick != null && random.Next(2) == 0;
                (right ? part.RightClick : part.Click)();
                return $"{(right ? "right-" : "")}click {what}";
            }
        }

        return "nothing to press";
    }

    /// <summary>Only what can be seen: what is hidden has no say.</summary>
    private static Dictionary<string, string> Describe(OverlayDriver overlay)
    {
        var all = new Dictionary<string, string>();
        foreach (var name in overlay.Groups)
        {
            if (!overlay.IsShown(name))
            {
                all[name] = "hidden";
                continue;
            }

            all[name] = "shown";
            foreach (var partName in Parts)
                if (overlay.Find(name, partName) is { } part)
                    all[$"{name}.{partName}"] = part.IsShown ? part.Description : "hidden";
            if (overlay.Tab(name) is { } tab) all[$"{name}.tab"] = $"{tab}";
        }

        all["window.height"] = $"{overlay.Height}";
        all["window.text"] = overlay.Text;
        if (overlay.Simultaneous is { } simultaneous) all["window.simultaneous"] = simultaneous;

        var radios = Session.Player.Radios;
        all["state"] = $"selected={radios.selected} unit={radios.unitId} intercom={Session.Player.IntercomOffset} " +
                       $"simul={radios.simultaneousTransmission} iff={radios.iff.mode1}/{radios.iff.mode3}/{radios.iff.mode4}/{radios.iff.status}";
        for (var i = 0; i < radios.radios.Length; i++)
        {
            var r = radios.radios[i];
            all[$"state.{i}"] = FormattableString.Invariant(
                $"{r.freq} {r.modulation} guard={r.secFreq} ch={r.channel} vol={r.volume} enc={r.enc}/{r.encKey} rt={r.retransmit} simul={r.simul}");
        }

        return all;
    }

    private static T One<T>(Random random, params T[] values)
    {
        return values[random.Next(values.Length)];
    }

    private static RemoteClient Other(string guid, double frequency, Modulation modulation)
    {
        var client = new RemoteClient
            { ClientGuid = guid, Name = guid, Coalition = 2, RadioInfo = new PlayerRadioData() };
        client.RadioInfo.radios[1].freq = frequency;
        client.RadioInfo.radios[1].modulation = modulation;
        return client;
    }
}