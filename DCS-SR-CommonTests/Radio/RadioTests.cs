using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Radio;

/// <summary>What the client's recordings (RadioRecordingTests) don't reach. Needs no Windows.</summary>
[TestClass]
public class RadioTests
{
    private string _dir;
    private ClientSettingsStore _settings;

    [TestInitialize]
    public void Init()
    {
        _dir = Directory.CreateTempSubdirectory("srs-radio-tests-").FullName;
        _settings = new ClientSettingsStore(_dir);
        _settings.Update(s => s with { LastPresetsFolder = _dir });
    }

    [TestCleanup]
    public void Cleanup()
    {
        _settings.Dispose();
        Directory.Delete(_dir, true);
    }

    [TestMethod]
    [DataRow(ServerPresetConfiguration.USE_CLIENT_ONLY, true, "1: Tower")]
    [DataRow(ServerPresetConfiguration.USE_SERVER_ONLY_IF_SET, true, "1: Tanker")]
    [DataRow(ServerPresetConfiguration.USE_SERVER_ONLY_IF_SET, false, "1: Tower")]
    [DataRow(ServerPresetConfiguration.USE_CLIENT_AND_SERVER_IF_SET, true, "1: Tower,2: Tanker")]
    public void PresetsComeFromTheChosenSource(ServerPresetConfiguration use, bool serverHasPresets, string expected)
    {
        File.WriteAllLines(Path.Combine(_dir, "ARC-164.txt"), ["Tower|251", "Too high|401"]);
        List<ServerPresetChannel> server =
            [new() { Name = "Tanker", Frequency = 260 }, new() { Name = "Low", Frequency = 30 }];

        var presets = PresetList.Build("ARC-164 UHF", Modulation.AM, 225e6, 400e6, use,
            new FilePresetChannelsStore(_settings),
            serverHasPresets ? server : []);
        Assert.AreEqual(expected, string.Join(",", presets.Select(p => p.Text)));
    }

    [TestMethod]
    public void AMidsRadioWithoutPresetsOffersEveryChannel()
    {
        var files = new FilePresetChannelsStore(_settings);
        var all = PresetList.Build("MIDS", Modulation.MIDS, 1, 2, ServerPresetConfiguration.USE_CLIENT_ONLY, files, []);
        Assert.HasCount(126, all);
        Assert.AreEqual("MIDS 126", all[^1].Text);

        List<ServerPresetChannel> server =
            [new() { Name = "Flight", Frequency = 11 }, new() { Name = "None", Frequency = 127 }];
        var one = PresetList.Build("MIDS", Modulation.MIDS, 1, 2, ServerPresetConfiguration.USE_SERVER_ONLY_IF_SET,
            files, server);
        Assert.AreEqual("Flight | 11", one.Single().Text);
        Assert.AreEqual(1, one.Single().Channel);
    }

    [TestMethod]
    public void AwacsRadiosComeFromTheServerThenTheUserThenSRS()
    {
        var server = Enumerable.Range(0, 11).Select(i => new DCSRadioCustom { name = "server" + i }).ToList();
        server[1].modulation = Modulation.MIDS;
        Write(ExternalAwacsRadios.DefaultFile, "srs");
        Assert.AreEqual("srs", Name(null));
        Write(ExternalAwacsRadios.CustomFile, "user");
        Assert.AreEqual("user", Name(null));
        Assert.AreEqual("user", Name(server.Take(3).ToList()));
        Assert.AreEqual("server1", Name(server));
        Assert.AreEqual(1030100000, ExternalAwacsRadios.Load(_dir, server)[1].freq); // MIDS is always the same

        File.WriteAllText(Path.Combine(_dir, ExternalAwacsRadios.CustomFile), "[ {\"name\": ");
        Assert.AreEqual("srs", Name(null));
        File.WriteAllText(Path.Combine(_dir, ExternalAwacsRadios.DefaultFile), "null");
        Assert.HasCount(11, ExternalAwacsRadios.Load(_dir, null));
        Assert.AreEqual("No Radio", Name(null));

        void Write(string file, string name) =>
            File.WriteAllText(Path.Combine(_dir, file), $"[{{}}, {{\"name\": \"{name}\"}},]");

        string Name(List<DCSRadioCustom> custom) => ExternalAwacsRadios.Load(_dir, custom)[1].name;
    }

    [TestMethod]
    public async Task EncryptionEndsOnAServerThatForbidsIt() // was known bug #59
    {
        var server = new ServerSettings { RadioEncryptionAllowed = true };
        var player = new PlayerState(() => server);
        var presets = Enumerable.Range(0, 11).Select(_ => new NoPresets()).ToArray();
        var controls = new RadioControls(player, _settings.Profiles, presets);
        var updater = new RadioUpdater(player, controls, presets, _settings.Profiles, () => server);

        await updater.UpdateAsync(Aircraft());
        controls.ToggleEncryption(1);
        controls.SetEncryptionKey(1, 7);
        await updater.UpdateAsync(Aircraft());
        Assert.IsTrue(player.Radios.radios[1].enc);

        server = server with { RadioEncryptionAllowed = false };
        Assert.IsTrue(await updater.UpdateAsync(Aircraft()), "the server has to be told");
        Assert.IsFalse(player.Radios.radios[1].enc);
    }

    private static DCSPlayerRadioInfo Aircraft()
    {
        var aircraft = new DCSPlayerRadioInfo { name = "Pilot", unit = "MiG-29A", unitId = 7 };
        aircraft.radios[1] = new DCSRadio
        {
            name = "R-862", modulation = Modulation.AM, freq = 251e6, freqMin = 225e6, freqMax = 400e6,
            freqMode = DCSRadio.FreqMode.OVERLAY, encMode = DCSRadio.EncryptionMode.ENCRYPTION_JUST_OVERLAY
        };
        return aircraft;
    }

    private sealed class NoPresets : IRadioPresets
    {
        public IReadOnlyList<PresetChannel> Channels => [];
        public PresetChannel SelectedPresetChannel { get; set; }

        public void Load(double min, double max)
        {
        }

        public void Clear()
        {
        }
    }
}