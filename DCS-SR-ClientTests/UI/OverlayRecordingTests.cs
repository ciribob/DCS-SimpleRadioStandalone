using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.State;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.AwacsRadioOverlayWindow;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Path = System.IO.Path;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.UI;

/// <summary>
///     Changes a player's radios at random, presses what can be pressed in the real overlays, and compares everything
///     the user can see, and what the presses did, with a recording.
/// </summary>
[TestClass]
[DoNotParallelize]
public class OverlayRecordingTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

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

    private static ClientSession Session => CurrentClient.Session;

    [TestMethod]
    [DataRow("radio", 1)]
    [DataRow("radio", 2)]
    [DataRow("awacs", 1)]
    [DataRow("awacs", 2)]
    public void TheOverlayGoesAsRecorded(string overlay, int seed)
    {
        var folder = Directory.CreateTempSubdirectory("srs-presets-");
        try
        {
            using var player = new PlayerDriver(folder.FullName, 9);
            player.Radios.control = PlayerRadioInfo.RadioSwitchControls.HOTAS; // other tests leave these behind
            Session.Player.Receiving.AsSpan().Clear();
            Session.Player.Sending = new RadioSendingState();
            player.Server(_server);
            player.OtherClient(Other("a", 251e6, Modulation.AM));
            player.OtherClient(Other("b", 251e6, Modulation.AM));
            player.OtherClient(Other("c", 30e6, Modulation.FM));
            WPFThread.Run(() =>
            {
                Window window = overlay == "radio" ? new RadioOverlayWindow() : new AwaRadioOverlayWindow();
                ((DispatcherTimer)typeof(OverlayWindow).GetField("_updateTimer", Private)!.GetValue(window)!).Stop();
                window.ShowInTaskbar = false;
                window.ShowActivated = false;
                window.Left = -5000;
                foreach (var (_, group) in Groups(window))
                    group.MouseDown += (_, e) => e.Handled = true; // or the window wants to be dragged
                window.Show();
                try
                {
                    Golden.AssertText($"overlay-{overlay}-{seed}.txt", Record(window, player, new Random(seed)));
                }
                finally
                {
                    window.Close();
                }
            });
        }
        finally
        {
            Session.Clients.Clear();
            Session.Player.Receiving.AsSpan().Clear();
            Session.Player.Sending = new RadioSendingState();
            folder.Delete(true);
        }
    }

    private string Record(Window window, PlayerDriver player, Random random)
    {
        var log = new StringBuilder();
        var before = new Dictionary<string, string>();
        for (var step = 0; step < 400; step++)
        {
            Session.Player.Radios.LastUpdate = MonotonicClock.Ticks;
            var action = step == 0 ? "start" : random.Next(3) == 0 ? Press(window, random) : Change(player, random);
            for (var i = 0; i < 2; i++)
            {
                foreach (var receiving in Session.Player.Receiving)
                    if (receiving is { LastReceivedAt: > 0 })
                        receiving.LastReceivedAt = MonotonicClock.Ticks;
                ((OverlayWindow)window).Refresh();
                WPFThread.Pump();
            }

            var now = Describe(window);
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
        var radios = player.Radios;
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
                    (PlayerRadioInfo.SimultaneousTransmissionControl)random.Next(2);
                return $"simultaneous {radios.simultaneousTransmissionControl}";
            case 16:
                radios.control = (PlayerRadioInfo.RadioSwitchControls)random.Next(2);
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
                Session.Player.ExternalAwacsSelected = random.Next(3) != 0;
                player.Profile(p => p with { InstructorMode = random.Next(3) != 0 });
                return $"connected {Session.Player.IsConnected} awacs {Session.Player.ExternalAwacsConnected}";
            case 19:
                _server["RETRANSMISSION_NODE_LIMIT"] = One(random, "0", "3", "3");
                _server["SHOW_TUNED_COUNT"] = One(random, "false", "true", "true");
                player.Server(_server);
                return $"retransmission {_server["RETRANSMISSION_NODE_LIMIT"]}, tuned {_server["SHOW_TUNED_COUNT"]}";
            case 20:
                radios.unitId = One(random, 5u, 6u, PlayerRadioInfo.UnitIdOffset + 1);
                Session.Player.IntercomOffset = 1;
                return $"unit {radios.unitId}";
            default:
                radios.LastUpdate = random.Next(2) == 0 ? 0 : radios.LastUpdate;
                return $"current {radios.IsCurrent()}";
        }
    }

    private static string Press(Window window, Random random)
    {
        var groups = Groups(window).Where(g => g.Group.Visibility == Visibility.Visible).ToList();
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var (group, element) = groups[random.Next(groups.Count)];
            var name = Parts[random.Next(Parts.Length)];
            var part = element.FindName(name) as FrameworkElement;
            if (part == null || !IsShown(element, part) || !part.IsEnabled) continue;

            var what = $"{group}.{name}";
            switch (part)
            {
                case ButtonBase button:
                    typeof(ButtonBase).GetMethod("OnClick", Private)!.Invoke(button, null);
                    return "press " + what;
                case Slider slider:
                    var volume = random.Next(5) * 25;
                    slider.RaiseEvent(new DragStartedEventArgs(0, 0));
                    slider.Value = volume;
                    slider.RaiseEvent(new DragCompletedEventArgs(0, 0, false));
                    return $"drag {what} to {volume}";
                case Xceed.Wpf.Toolkit.IntegerUpDown number:
                    number.Value = random.Next(1, 6);
                    return $"set {what} to {number.Value}";
                case TextBox text when text.Focusable:
                    text.RaiseEvent(new RoutedEventArgs(UIElement.GotFocusEvent));
                    var typed = name.StartsWith("Mode")
                        ? One(random, "77", "12", "x", "")
                        : One(random, "251", "30,5", "1", "abc", "");
                    text.Text = typed;
                    text.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
                    return $"type '{typed}' in {what}";
                case Ellipse or TextBlock:
                    var right = part is TextBlock && random.Next(2) == 0;
                    part.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0,
                            right ? MouseButton.Right : MouseButton.Left)
                        { RoutedEvent = right ? UIElement.MouseRightButtonDownEvent : UIElement.MouseDownEvent });
                    return $"{(right ? "right-" : "")}click {what}";
            }
        }

        return "nothing to press";
    }

    private static IEnumerable<(string Name, FrameworkElement Group)> Groups(Window window)
    {
        var names = window is RadioOverlayWindow
            ? Enumerable.Range(1, 5).Select(i => $"Radio{i}").Append("Intercom").Append("TransponderPanel")
            : Enumerable.Range(1, 10).Select(i => $"radio{i}").Append("intercom");
        return names.Select(name => (name, (FrameworkElement)window.FindName(name)));
    }

    /// <summary>Only what can be seen: what is hidden has no say.</summary>
    private static Dictionary<string, string> Describe(Window window)
    {
        var all = new Dictionary<string, string>();
        foreach (var (name, group) in Groups(window))
        {
            if (group.Visibility != Visibility.Visible)
            {
                all[name] = "hidden";
                continue;
            }

            all[name] = "shown";
            foreach (var partName in Parts)
                if (group.FindName(partName) is FrameworkElement part)
                    all[$"{name}.{partName}"] = IsShown(group, part) ? Describe(part) : "hidden";
            if (group.FindName("TabControl") is TabControl tabs) all[$"{name}.tab"] = $"{tabs.SelectedIndex}";
        }

        all["window.height"] = $"{window.MinHeight}";
        all["window.text"] = ((TextBlock)window.FindName("ControlText")).Text;
        if (window.FindName("ToggleGlobalSimultaneousTransmissionButton") is Button button)
            all["window.simultaneous"] = Describe(button);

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

    private static bool IsShown(FrameworkElement group, FrameworkElement part)
    {
        if (part.Visibility != Visibility.Visible) return false;
        return !part.Name.StartsWith("Encryption") || part.Name == "EncryptionTab" ||
               ((FrameworkElement)group.FindName("EncryptionTab")).Visibility == Visibility.Visible;
    }

    private static string Describe(FrameworkElement part)
    {
        var able = part.IsEnabled ? "" : " disabled";
        return part switch
        {
            Ellipse light => Colour(light.Fill),
            TextBlock text => $"'{text.Text}' {Colour(text.Foreground)}",
            TextBox text => $"'{text.Text}' {Colour(text.Foreground)}{able}",
            Slider slider => $"{slider.Value.ToString("0.##", CultureInfo.InvariantCulture)}{able}",
            Xceed.Wpf.Toolkit.IntegerUpDown number => $"{number.Value}{able}",
            Button { Name: "EncryptionButton" } button => $"'{button.Content}'{able}",
            Button { Name: ['U', 'p', ..] or ['D', 'o', 'w', 'n', ..] } => $"shown{able}",
            Button button => $"'{button.Content}' {Colour(button.Foreground)}{able}",
            _ => "shown"
        };
    }

    private static string Colour(Brush brush)
    {
        return ((SolidColorBrush)brush).Color.ToString();
    }

    private static T One<T>(Random random, params T[] values)
    {
        return values[random.Next(values.Length)];
    }

    private static SRClientBase Other(string guid, double frequency, Modulation modulation)
    {
        var client = new SRClientBase
            { ClientGuid = guid, Name = guid, Coalition = 2, RadioInfo = new PlayerRadioInfoBase() };
        client.RadioInfo.radios[1].freq = frequency;
        client.RadioInfo.radios[1].modulation = modulation;
        return client;
    }
}