using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Tests.Support;
using SRS.Client.Core;
using SRS.Client.ViewModels;
using SRS.Client.ViewModels.Overlays;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;
using SRS.Settings;

namespace SRS.Client.Tests.ViewModels;

/// <summary>
///     The overlays without their windows. OverlayRecordingTests in the client tests goes through everything else they
///     show.
/// </summary>
[TestClass]
public class OverlayViewModelTests
{
    private static readonly ClientWords Words = new();
    private DirectoryInfo _folder;
    private ClientSession _session;
    private ClientSettingsStore _settings;

    private PlayerRadios Radios => _session.Player.Radios;
    private void Change(Action<PlayerRadios> change) => _session.Player.Change(change);

    [TestInitialize]
    public void Init()
    {
        _folder = Directory.CreateTempSubdirectory("srs-overlays-");
        _settings = new ClientSettingsStore(_folder.FullName + Path.DirectorySeparatorChar);
        _session = new ClientSession(_settings);
        _session.Player.IsConnected = true;
        Change(r => r.LastUpdate = MonotonicClock.Ticks);
        for (var i = 1; i <= 3; i++)
            Change(r => r.radios[i] = new Radio
            {
                name = $"R{i}", modulation = Modulation.AM, freq = 251e6, freqMin = 1, freqMax = 400e6, channel = 4,
                freqMode = Radio.FreqMode.OVERLAY, volMode = Radio.VolumeMode.OVERLAY, secFreq = 0, volume = 0.5f
            });
        Change(r => r.selected = 1);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _settings.Dispose();
        _folder.Delete(true);
    }

    [TestMethod]
    [DataRow("124,8", 124.8e6)]
    [DataRow(" 30 ", 30e6)]
    [DataRow("abc", 251e6)]
    [DataRow("", 251e6)]
    public void AFrequencyCanBeTyped(string typed, double expected)
    {
        var radio = AWACS(1);
        Assert.IsTrue(radio.BeginEdit());
        radio.Frequency = typed;
        radio.Refresh();
        Assert.AreEqual(typed, radio.Frequency, "Left alone while typing");
        radio.EndEdit();

        Assert.AreEqual(expected, Radios.radios[1].freq);
        Assert.AreEqual((expected / 1e6).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture),
            radio.Frequency);
    }

    [TestMethod]
    public void ClickingInTheFrequencyKeepsTheChannel() // was known bug #112
    {
        var radio = AWACS(1);
        radio.BeginEdit();
        Change(r => r.radios[1].freq = 252e6); // another program tunes it meanwhile
        radio.EndEdit();
        Assert.AreEqual(4, Radios.radios[1].channel);
        Assert.AreEqual("252.000", radio.Frequency);
    }

    [TestMethod]
    public void AReceiveOnlyFrequencyIsLeftAloneWhileTyping() // was known bug #113
    {
        Change(r => r.radios[1].rxOnly = true);
        var radio = AWACS(1);
        Assert.AreEqual("251.000 RX", radio.Frequency);
        radio.BeginEdit();
        radio.Frequency = "30";
        for (var i = 0; i < 3; i++) radio.Refresh();
        Assert.AreEqual("30", radio.Frequency);
    }

    [TestMethod]
    public void ACallDoesNotInterruptTyping() // was known bug #137
    {
        var radio = AWACS(1);
        radio.BeginEdit();
        radio.Frequency = "13";

        var call = RadioReceivingState.Now(1, false);
        call.SentBy = "Anna";
        _session.Player.Receiving[1] = call;
        radio.Refresh();
        Assert.AreEqual("", radio.Sender, "It hides the text box, which ends typing");

        radio.Frequency = "133";
        radio.EndEdit();
        Assert.AreEqual(133e6, Radios.radios[1].freq);
        Assert.AreEqual("Anna", radio.Sender);
    }

    [TestMethod]
    public void ADataLinkThatIsOffCanBeTunedByTyping() // was known bug #113
    {
        Change(r => r.radios[1].modulation = Modulation.MIDS);
        Change(r => r.radios[1].freq = 1);
        Change(r => r.radios[1].freqMax = 2e9);
        var radio = AWACS(1);
        Assert.AreEqual(("", "OFF"), (radio.Frequency, radio.Details));
        radio.BeginEdit();
        radio.Frequency = "5";
        radio.Refresh();
        radio.EndEdit();
        Assert.AreEqual(("5", "DL"), (radio.Frequency, radio.Details));
        Assert.IsTrue(radio.CanTune);
        Assert.IsFalse(radio.CanTuneFinely);
    }

    [TestMethod]
    public void TheDetailsOfASatelliteRadioDoNotGrow() // was known bug #113
    {
        Change(r => r.radios[1].modulation = Modulation.SATCOM);
        var radio = AWACS(1);
        for (var i = 0; i < 3; i++) radio.Refresh();
        Assert.AreEqual(" C4", radio.Details);
    }

    [TestMethod]
    public void TheLightsFollowTheTransmission() // was known bug #110
    {
        Change(r => r.simultaneousTransmission = true);
        Change(r => r.radios[3].simul = true);
        var awacs = new AWACSOverlayViewModel(_session, Words, new FakeDesktop());
        Send(1);
        AssertLights(RadioLight.Active, RadioLight.Idle, RadioLight.ActiveSimultaneous);
        Change(r => r.selected = 2);
        Send(2);
        AssertLights(RadioLight.Idle, RadioLight.Active, RadioLight.ActiveSimultaneous);
        _session.Player.Sending = new RadioSendingState();
        AssertLights(RadioLight.Idle, RadioLight.Selected, RadioLight.Simultaneous);

        void AssertLights(params RadioLight[] lights)
        {
            awacs.Refresh();
            CollectionAssert.AreEqual(lights, awacs.Radios.Take(3).Select(r => r.Light).ToArray());
        }
    }

    [TestMethod]
    public void TheVolumeIsSetAtOnce() // was known bug #111
    {
        var radio = new OverlayRadioViewModel(_session, 1, Words, new FakeDesktop());
        Assert.AreEqual(50, radio.Volume);
        radio.Volume = 25;
        radio.Refresh();
        Assert.AreEqual(25, radio.Volume);
        Assert.AreEqual(0.25f, Radios.radios[1].volume);

        Change(r => r.radios[1].volMode = Radio.VolumeMode.COCKPIT);
        radio.Refresh();
        Assert.IsFalse(radio.CanChangeVolume);
        radio.Volume = 75;
        radio.Refresh();
        Assert.AreEqual(25, radio.Volume);
    }

    [TestMethod]
    public void AnInstructorsIntercomHasAVolume() // was known bug #111
    {
        Change(r => r.radios[2] = new Radio
            { modulation = Modulation.INTERCOM, volMode = Radio.VolumeMode.OVERLAY, volume = 0.5f });
        var radio = AWACS(2);
        Assert.IsTrue(radio.CanChangeVolume);
        Assert.IsFalse(radio.CanTune);
        Assert.AreEqual(50, radio.Volume);
        Assert.AreEqual(("INSTR. INT. 2", "INT. 2", ""), (radio.Label, radio.Frequency, radio.Details));
    }

    [TestMethod]
    public void ClearedNumbersChangeNothing()
    {
        Change(r => r.radios[1].encMode = Radio.EncryptionMode.ENCRYPTION_JUST_OVERLAY);
        Change(r => r.radios[1].encKey = 7);
        var radio = new OverlayRadioViewModel(_session, 1, Words, new FakeDesktop()) { EncryptionKey = null };
        Assert.AreEqual(7, radio.EncryptionKey);
        radio.EncryptionKey = 9;
        radio.ToggleEncryptionCommand.Execute(null);
        Assert.IsTrue(radio.IsEncrypted);
        Assert.AreEqual("251.000AM C4 E9", radio.Frequency);
    }

    [TestMethod]
    public void OnlySomeoneWithoutAnAircraftChoosesAnIntercom()
    {
        Change(r => r.radios[0].modulation = Modulation.INTERCOM);
        Change(r => r.unitId = PlayerRadios.UnitIdOffset + 1);
        _session.Player.IntercomOffset = 1;
        var intercom = new IntercomViewModel(_session, Words, true);
        Assert.IsTrue(intercom.CanChangeNumber);
        intercom.Number = 5;
        Assert.AreEqual(PlayerRadios.UnitIdOffset + 5, Radios.unitId);

        Change(r => r.unitId = 16777474);
        intercom.Refresh();
        Assert.IsFalse(intercom.CanChangeNumber);
        Assert.AreEqual(1, intercom.Number);
        Assert.AreEqual(16777474u, Radios.unitId);
    }

    [TestMethod]
    public void TransponderCodesAreTypedWhileItIsOnAndHere()
    {
        Change(r => r.iff = new Transponder
        {
            control = Transponder.IFFControlMode.OVERLAY, status = Transponder.IFFStatus.NORMAL, mode1 = 3, mode2 = 1,
            mode3 = 1200
        });
        var transponder = new TransponderViewModel(_session);
        Assert.AreEqual(("03", "1200", true), (transponder.Mode1.Text, transponder.Mode3.Text, transponder.HasMode2));

        Assert.IsTrue(transponder.Mode3.BeginEdit());
        transponder.Mode3.Text = "7";
        transponder.Refresh();
        Assert.AreEqual("7", transponder.Mode3.Text);
        transponder.Mode3.EndEdit();
        Assert.AreEqual("0007", transponder.Mode3.Text);
        transponder.Mode3.BeginEdit();
        transponder.Mode3.Text = "x";
        transponder.Mode3.EndEdit();
        Assert.AreEqual(("--", -1), (transponder.Mode3.Text, Radios.iff.mode3));

        Change(r => r.iff.control = Transponder.IFFControlMode.DISABLED);
        transponder.Refresh();
        Assert.IsFalse(transponder.HasMode2); // was known bug #114
        Assert.IsFalse(transponder.Mode1.BeginEdit());
    }

    [TestMethod]
    [DataRow(1, 3, "HOTAS Controls")]
    [DataRow(3, 3, "HOTAS Controls")]
    [DataRow(4, 4, "HOTAS Controls")]
    [DataRow(5, 5, "HOTAS Controls")]
    [DataRow(0, 3, "")]
    public void TheOverlayGrowsWithTheAircraft(int radios, int shown, string controls)
    {
        Change(r => r.radios[0].modulation = Modulation.INTERCOM);
        for (var i = 1; i < 11; i++) Change(r => r.radios[i].modulation = i <= radios ? Modulation.AM : Modulation.DISABLED);
        var overlay = new RadioOverlayViewModel(_session, Words, new FakeDesktop());
        Assert.AreEqual((shown, controls), (overlay.RadioCount, overlay.Controls));

        Change(r => r.LastUpdate = 0);
        overlay.Refresh();
        Assert.AreEqual((3, ""), (overlay.RadioCount, overlay.Controls));
        Assert.AreEqual(("No Radio", "Unknown"), (overlay.Radios[0].Label, overlay.Radios[0].Frequency));
    }

    [TestMethod]
    public void CapabilitiesSayWhatTheProfileTurnsOff()
    {
        Change(r => r.capabilities = new AircraftCapabilities
            { desc = "Huey", pushToTalk = true, radioSwitch = true, intercomHotMic = true });
        _settings.Profiles.Update(p => p with { AllowGamePTT = false, AlwaysAllowHotasControls = false });
        var capabilities = new RadioCapabilitiesViewModel(_session, Words);
        Assert.AreEqual("Huey", capabilities.Description);
        Assert.AreEqual("Available in Cockpit - Disabled in SRS", capabilities.PushToTalk);
        Assert.AreEqual("Available in Cockpit", capabilities.RadioSwitch);
        Assert.AreEqual("Not Available - SRS Overlay Controls Only", capabilities.Transponder);
        Assert.AreEqual("Available in Cockpit", capabilities.HotMic, "no setting turns it off");

        _settings.Profiles.Update(p => p with { AlwaysAllowHotasControls = true });
        capabilities.Refresh();
        Assert.AreEqual("Available in Cockpit - Disabled in SRS", capabilities.RadioSwitch);
        Assert.AreEqual("Available in Cockpit", capabilities.HotMic, "no setting turns it off");

        Change(r => r.LastUpdate = 0);
        capabilities.Refresh();
        Assert.AreEqual(("", "Unknown"), (capabilities.Description, capabilities.HotMic));
    }

    private AWACSRadioViewModel AWACS(int radio)
    {
        return new AWACSRadioViewModel(_session, radio, Words, new FakeDesktop());
    }

    private void Send(int radio)
    {
        _session.Player.Sending = new RadioSendingState { IsSending = true, SendingOn = radio };
    }
}