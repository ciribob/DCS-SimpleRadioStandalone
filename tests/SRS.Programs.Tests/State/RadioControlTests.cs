using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.WPF;
using SRS.Protocol.Player;
using SRS.Radios.Presets;
using SRS.Radios.State;
using SRS.Settings;

namespace SRS.Programs.Tests.State;

[TestClass]
[DoNotParallelize]
public class RadioControlTests
{
    private const string CustomFile = "awacs-radios-custom.json";
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private PlayerDriver _player;
    private string _presets;

    [TestInitialize]
    public void Init()
    {
        _presets = Directory.CreateTempSubdirectory("srs-presets-").FullName;
        File.WriteAllLines(Path.Combine(_presets, "UHF.txt"), ["Tower|251.0", "Ground|251.5"]);
        _player = new PlayerDriver(_presets, 9);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _player.DisconnectEAM();
        Thread.Sleep(300); // its last update
        _player.Dispose();
        Directory.Delete(_presets, true);
    }

    [TestMethod]
    public void ChannelDownFromAChannelBeyondThePresetsGoesToTheLastOne() // was known bug #55
    {
        _player.Profile(p => p with { AutoSelectPresetChannel = false });
        _player.Receive(Aircraft());
        _player.Change(r => r.radios[1].channel = 20); // as after the preset file got shorter

        _player.ChannelDown(1);
        Assert.AreEqual(2, _player.Radios.radios[1].channel);
        Assert.AreEqual(251500000, _player.Radios.radios[1].freq);
    }

    [TestMethod]
    [DataRow("no folder")]
    [DataRow("no access")]
    public void TheRadiosWorkWithoutReadablePresets(string problem) // was known bug #134
    {
        var folder = problem == "no folder" ? Path.Combine(_presets, "gone") : _presets;
        TestClient.Settings.Update(s => s with { LastPresetsFolder = folder });
        using var locked = File.Open(Path.Combine(_presets, "UHF.txt"), FileMode.Open, FileAccess.Read, FileShare.None);

        _player.Receive(Aircraft());
        Assert.IsTrue(_player.Radios.IsCurrent());
        Assert.AreEqual(260000000, _player.Radios.radios[1].freq);
        Assert.AreEqual(Modulation.AM, _player.Radios.radios[2].modulation, "the radios after it, too");
        Assert.IsEmpty(TestClient.Presets[0].Channels);
        if (problem == "no folder")
            Assert.IsNull(new FilePresetChannelsStore(TestClient.Settings).CreatePresetFile("VHF"));
    }

    [TestMethod]
    [DataRow(9, -1)]
    [DataRow(0, -1)]
    [DataRow(2, 2)]
    public void AnAWACSRadioFileWithAnyChannelWorks(int channel, int expected) // was known bug #56
    {
        _player.Profile(p => p with { AutoSelectPresetChannel = false });
        WriteAWACSRadios("UHF", channel);

        _player.ConnectEAM(2);
        // the names come first, then the presets are read, then the server is told
        WaitFor(() => _player.Sent.Count > 0, "the first update");
        Assert.AreEqual("UHF 2", _player.Radios.radios[2].name);
        Assert.AreEqual(expected, _player.Radios.radios[1].channel);

        // still being updated
        var last = _player.Radios.LastUpdate;
        WaitFor(() => _player.Radios.LastUpdate > last && _player.Sent.Count > 0, "another update");
        Assert.AreEqual(2, _player.Sent[0].Coalition);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ReconnectingReadsTheAWACSRadioFileAgain(bool allowServerPreset) // was known bug #57
    {
        _player.Profile(p => p with { AllowServerEAMRadioPreset = allowServerPreset });
        WriteAWACSRadios("UHF", -1);
        _player.ConnectEAM(2);
        WaitFor(() => _player.Radios.radios[1].name == "UHF 1", "the first radio");
        _player.DisconnectEAM();
        WaitFor(() => _player.Radios.radios[1].modulation == Modulation.DISABLED, "the radios to go");

        WriteAWACSRadios("VHF", -1);
        _player.ConnectEAM(2);
        WaitFor(() => _player.Radios.radios[1].modulation == Modulation.AM, "the first radio");
        Assert.AreEqual("VHF 1", _player.Radios.radios[1].name);
    }

    [TestMethod]
    public void ReconnectingAtOnceLeavesOneSide() // was known bug #60
    {
        WriteAWACSRadios("UHF", -1);
        _player.ConnectEAM(1);
        WaitFor(() => _player.Radios.radios[1].name == "UHF 1", "the first radio");
        _player.DisconnectEAM();
        _player.ConnectEAM(2);

        Thread.Sleep(500);
        _player.Sent.Clear();
        var sides = Enumerable.Range(0, 60).Select(_ =>
        {
            Thread.Sleep(10);
            return _player.CurrentSide;
        }).Distinct();
        Assert.AreEqual("2", string.Join(",", sides));
        Assert.AreEqual("UHF 1", _player.Radios.radios[1].name);
    }

    [TestMethod]
    public void DisconnectingAtOnceGivesTheRadiosBackToDCS() // was known bug #60
    {
        WriteAWACSRadios("UHF", -1);
        for (var i = 0; i < 20; i++)
        {
            _player.ConnectEAM(1);
            _player.DisconnectEAM();
        }

        Thread.Sleep(500);
        Assert.IsFalse(_player.ExternalAWACSSelected);
    }

    private void WriteAWACSRadios(string name, int channel)
    {
        var radios = Aircraft().radios;
        for (var i = 1; i < 3; i++)
        {
            radios[i].name = $"{name} {i}";
            radios[i].channel = channel;
        }

        File.WriteAllText(Path.Combine(_presets, CustomFile), JsonSerializer.Serialize(radios, Json));
    }

    private static PlayerRadios Aircraft()
    {
        return new PlayerRadios
        {
            name = "Pilot", unit = "UH-1H", unitId = 7, inAircraft = true,
            radios = Enumerable.Range(0, 11).Select(i => i is 1 or 2
                ? new Radio
                {
                    name = $"UHF {i}", modulation = Modulation.AM, freq = 260000000, freqMin = 225000000,
                    freqMax = 400000000, secFreq = 0, freqMode = Radio.FreqMode.OVERLAY
                }
                : new Radio()).ToArray()
        };
    }

    private static void WaitFor(Func<bool> condition, string what)
    {
        if (!SpinWait.SpinUntil(condition, 5000)) Assert.Fail("Timed out waiting for " + what);
    }
}
