using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Core;
using SRS.Client.Core.Voice;
using SRS.Protocol.Player;
using SRS.Radios.State;
using SRS.Settings;
using SRS.Settings.Input;

namespace SRS.Client.Tests.Session;

/// <summary>Keys of SRS and the button in the cockpit, together with the settings for them.</summary>
[TestClass]
public class PushToTalkTests
{
    private DirectoryInfo _folder;
    private PushToTalk _ptt;
    private ClientSession _session;
    private ClientSettingsStore _settings;

    [TestInitialize]
    public void Init()
    {
        _folder = Directory.CreateTempSubdirectory("srs-ptt-");
        _settings = new ClientSettingsStore(_folder.FullName + Path.DirectorySeparatorChar);
        _session = new ClientSession(_settings);
        _ptt = new PushToTalk(_session);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _settings.Dispose();
        _folder.Delete(true);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task EitherButtonIsEnough(bool allowed)
    {
        Profile(p => p with { AllowGamePTT = allowed });
        await Cockpit(ptt: false);
        Assert.IsFalse(_ptt.Radio);

        await Cockpit(ptt: true);
        Assert.AreEqual(allowed, _ptt.Radio);

        _ptt.Update([InputBinding.Ptt]);
        Assert.IsTrue(_ptt.Radio);
        _ptt.Update([]);
        Assert.AreEqual(allowed, _ptt.Radio, "the other one is still down");

        await Cockpit(ptt: false);
        Assert.IsFalse(_ptt.Radio);
    }

    [TestMethod]
    public async Task TheDelaysAreOnlyForKeys()
    {
        Profile(p => p with { PTTStartDelay = 10000, PTTReleaseDelay = 0 });
        await Cockpit(ptt: false);
        _ptt.Update([InputBinding.Ptt]);
        Assert.IsFalse(_ptt.Radio);
        await Cockpit(ptt: true);
        Assert.IsTrue(_ptt.Radio);
    }

    [TestMethod]
    [DataRow(false, false, 2, false)] // the cockpit has the switch: the key does nothing
    [DataRow(false, true, 2, true)] // but it can still talk
    [DataRow(true, false, 3, false)] // the user wants the keys of SRS anyway
    [DataRow(true, true, 3, true)]
    public async Task WhoHasTheRadioSwitch(bool always, bool switchTalks, int selected, bool talks)
    {
        Profile(p => p with { AlwaysAllowHotasControls = always, RadioSwitchIsPTT = switchTalks });
        await Cockpit(ptt: false, selected: 2);
        _ptt.Update([InputBinding.Switch3]);
        Assert.AreEqual(selected, _session.Player.Radios.selected);
        Assert.AreEqual(talks, _ptt.Radio);

        // the next message from the cockpit takes its switch back, unless the user has it
        await Cockpit(ptt: false, selected: 1);
        Assert.AreEqual(always ? 3 : 1, _session.Player.Radios.selected);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, false)]
    public async Task ASwitchThatOnlyTalksWhenItCanSelect(bool always, bool talks)
    {
        Profile(p => p with { AlwaysAllowHotasControls = always, RadioSwitchIsPTTOnlyWhenValid = true });
        await Cockpit(ptt: false);
        _ptt.Update([InputBinding.Switch3]);
        Assert.AreEqual(talks, _ptt.Radio);
    }

    private void Profile(Func<ProfileSettings, ProfileSettings> change)
    {
        _settings.Profiles.Update(change);
    }

    /// <summary>What an aircraft whose cockpit has the radio switch reports.</summary>
    private Task Cockpit(bool ptt, short selected = 2)
    {
        var radios = new PlayerRadios
        {
            name = "Pilot", unit = "A-10C_2", unitId = 7, inAircraft = true, ptt = ptt, selected = selected,
            control = PlayerRadios.RadioSwitchControls.IN_COCKPIT
        };
        for (var i = 1; i < 4; i++) radios.radios[i] = new Radio { name = $"R{i}", modulation = Modulation.AM, freq = 251e6 };
        return _session.UpdateRadiosAsync(radios);
    }
}
