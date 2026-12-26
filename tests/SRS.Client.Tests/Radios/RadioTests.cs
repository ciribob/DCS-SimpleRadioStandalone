using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Core;
using SRS.Protocol.Player;
using SRS.Radios;
using SRS.Radios.Presets;
using SRS.Radios.State;
using SRS.Settings;

namespace SRS.Client.Tests.Radios;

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
    public void DueNorthOrEastIsNotNextDoor() // was known bug #157
    {
        var here = new LatLngPosition { lat = 42, lng = 41, alt = 100 };
        double To(double lat, double lng) => RadioCalculator.CalculateDistanceHaversine(here,
            new LatLngPosition { lat = lat, lng = lng, alt = 100 });

        Assert.AreEqual(111_195, To(43, 41), 100);
        Assert.AreEqual(82_600, To(42, 42), 100);
        Assert.AreEqual(0, To(42, 41));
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
    public void AWACSRadiosComeFromTheServerThenTheUserThenSRS()
    {
        var server = Enumerable.Range(0, 11).Select(i => new AWACSRadioPreset { name = "server" + i }).ToList();
        server[1].modulation = Modulation.MIDS;
        Write(ExternalAWACSRadios.DefaultFile, "srs");
        Assert.AreEqual("srs", Name(null));
        Write(ExternalAWACSRadios.CustomFile, "user");
        Assert.AreEqual("user", Name(null));
        Assert.AreEqual("user", Name(server.Take(3).ToList()));
        Assert.AreEqual("server1", Name(server));
        Assert.AreEqual(1030100000, ExternalAWACSRadios.Load(_dir, server)[1].freq); // MIDS is always the same

        File.WriteAllText(Path.Combine(_dir, ExternalAWACSRadios.CustomFile), "[ {\"name\": ");
        Assert.AreEqual("srs", Name(null));
        File.WriteAllText(Path.Combine(_dir, ExternalAWACSRadios.DefaultFile), "null");
        Assert.HasCount(11, ExternalAWACSRadios.Load(_dir, null));
        Assert.AreEqual("UHF Guard", Name(null)); // the file beside the program

        void Write(string file, string name) =>
            File.WriteAllText(Path.Combine(_dir, file), $"[{{}}, {{\"name\": \"{name}\"}},]");

        string Name(List<AWACSRadioPreset> custom) => ExternalAWACSRadios.Load(_dir, custom)[1].name;
    }

    [TestMethod]
    public async Task EncryptionEndsOnAServerThatForbidsIt() // was known bug #59
    {
        var server = new ServerRules { RadioEncryptionAllowed = true };
        var player = new PlayerState(() => server);
        var presets = new ClientSession(_settings).Presets;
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

    [TestMethod]
    public async Task TheProfileOfTheNewAircraftDecidesAboutExpansionRadios() // was known bug #209
    {
        _settings.Profiles.Update(s => s with { DisableExpansionRadios = true });
        var player = new PlayerState(() => new ServerRules { RadioExpansion = true });
        var presets = new ClientSession(_settings).Presets;
        var updater = new RadioUpdater(player, new RadioControls(player, _settings.Profiles, presets), presets,
            _settings.Profiles, () => new ServerRules { RadioExpansion = true })
        {
            NewAircraft = _ =>
            {
                _settings.Profiles.Update(s => s with { DisableExpansionRadios = false });
                return Task.CompletedTask;
            }
        };
        var aircraft = Aircraft();
        aircraft.radios[1].expansion = true;
        await updater.UpdateAsync(aircraft);
        Assert.AreEqual(251e6, player.Radios.radios[1].freq);
    }

    [TestMethod]
    public async Task ChangesFromSeveralThreadsAllCount()
    {
        var session = new ClientSession(_settings);
        await session.UpdateRadiosAsync(Aircraft());
        using var stop = new CancellationTokenSource();
        var game = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested) await session.UpdateRadiosAsync(Aircraft());
        });
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 2000; i++) session.Controls.UpdateRadioFrequency(0.001, 1);
        })));
        await stop.CancelAsync();
        await game;
        Assert.AreEqual(259e6, session.Player.Radios.radios[1].freq);
    }

    private static PlayerRadios Aircraft()
    {
        var aircraft = new PlayerRadios { name = "Pilot", unit = "MiG-29A", unitId = 7 };
        aircraft.radios[1] = new Radio
        {
            name = "R-862", modulation = Modulation.AM, freq = 251e6, freqMin = 225e6, freqMax = 400e6,
            freqMode = Radio.FreqMode.OVERLAY, encMode = Radio.EncryptionMode.ENCRYPTION_JUST_OVERLAY
        };
        return aircraft;
    }
}
