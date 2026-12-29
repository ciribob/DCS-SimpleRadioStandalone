using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Core;
using SRS.Client.Net;
using SRS.Client.ViewModels;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.Presets;
using SRS.Radios.State;
using SRS.Settings;

namespace SRS.Client.Tests.ViewModels;

/// <summary>What the windows show and do, without the windows.</summary>
[TestClass]
public class ViewModelTests
{
    private readonly TestDialogs _dialogs = new();
    private DirectoryInfo _folder;
    private ClientSession _session;
    private ClientSettingsStore _settings;

    [TestInitialize]
    public void Init()
    {
        _folder = Directory.CreateTempSubdirectory("srs-viewmodels-");
        _settings = new ClientSettingsStore(_folder.FullName + Path.DirectorySeparatorChar);
        _settings.Update(s => s with { LastPresetsFolder = _folder.FullName });
        _session = new ClientSession(_settings);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _session.ExternalAWACS.Stop();
        _settings.Dispose();
        _folder.Delete(true);
    }

    // ---- favourites

    [TestMethod]
    public void FavouritesAreSavedAsTheyChange()
    {
        var favourites = Favourites();
        (favourites.NewName, favourites.NewAddress, favourites.NewPassword) = ("One", "1.1.1.1:5002", " ");
        favourites.AddCommand.Execute(null);
        (favourites.NewName, favourites.NewAddress, favourites.NewPassword) = ("Two", "2.2.2.2", "secret");
        favourites.AddCommand.Execute(null);
        CollectionAssert.AreEqual(new[] { "One,1.1.1.1:5002,True,", "Two,2.2.2.2,False,secret" }, FavouritesFile());

        favourites.MakeDefaultCommand.Execute(favourites.Addresses[1]);
        Assert.AreEqual("Two", favourites.Default.Name);
        favourites.Addresses[0].Name = "Uno";
        favourites.Move(favourites.Addresses[1], favourites.Addresses[0]);
        CollectionAssert.AreEqual(new[] { "Two,2.2.2.2,True,secret", "Uno,1.1.1.1:5002,False," }, FavouritesFile());

        var again = Favourites();
        Assert.AreEqual("secret", again.Addresses[0].EAMCoalitionPassword);
        Assert.IsNull(again.Addresses[1].EAMCoalitionPassword);
    }

    [TestMethod]
    public void RemovingTheLastFavouriteLeavesTheLastServer()
    {
        _settings.Update(s => s with { LastServer = "9.9.9.9:5002" });
        var favourites = Favourites();
        favourites.RemoveCommand.Execute(null); // nothing is selected
        favourites.NewName = favourites.NewAddress = "x";
        favourites.AddCommand.Execute(null);
        favourites.Selected = favourites.Addresses[0];
        favourites.RemoveCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { "9.9.9.9:5002,9.9.9.9:5002,True," }, FavouritesFile());
    }

    [TestMethod]
    public void NamesAndPasswordsCanHaveCommas() // was known bug #100
    {
        File.WriteAllLines(FavouritesPath,
        [
            "Hoggit, PvE,1.1.1.1,False,a,b", "Plain,2.2.2.2,True,", "Old,3.3.3.3,false", "broken", "x,maybe,yes"
        ]);
        var favourites = Favourites();
        Assert.AreEqual("Hoggit, PvE|1.1.1.1|a,b Plain|2.2.2.2| Old|3.3.3.3|",
            string.Join(' ', favourites.Addresses.Select(a => $"{a.Name}|{a.Address}|{a.EAMCoalitionPassword}")));
        Assert.AreEqual("Plain", favourites.Default.Name);
    }

    [TestMethod]
    public void TheUserIsToldWhenFavouritesCannotBeReadOrSaved()
    {
        File.WriteAllText(FavouritesPath, "One,1.1.1.1,True,");
        using (File.Open(FavouritesPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var favourites = Favourites();
            Assert.HasCount(1, _dialogs.Errors);
            favourites.AddCommand.Execute(null);
            Assert.HasCount(2, _dialogs.Errors);
        }
    }

    // ---- presets

    [TestMethod]
    public async Task PresetsAreLoadedChosenAndCreated()
    {
        _session.Player.Change(radios =>
        {
            var radio = radios.radios[1];
            (radio.name, radio.modulation, radio.freqMode) = ("ARC-210", Modulation.AM, Radio.FreqMode.OVERLAY);
            radios.LastUpdate = MonotonicClock.Ticks;
        });
        var presets = new PresetChannelsViewModel(_session, 1, _dialogs);
        _session.Presets[0].Load(200e6, 300e6);
        presets.Refresh();
        Assert.IsTrue(presets.CanCreate);

        _dialogs.Answer = true;
        await presets.CreateCommand.ExecuteAsync(null);
        Assert.AreEqual(_dialogs.Opened.Single(), Directory.GetFiles(_folder.FullName, "*.txt").Single());
        File.WriteAllLines(_dialogs.Opened[0], ["Tower|251.0", "Too low|30.0", "Ground|252.0"]);
        presets.ReloadCommand.Execute(null);
        Assert.AreEqual(2, presets.Channels.Count);
        Assert.IsFalse(presets.CanCreate);

        presets.TuneCommand.Execute(null);
        Assert.AreNotEqual(252e6, Radio1.freq);
        presets.SelectedPresetChannel = presets.Channels[1];
        presets.TuneCommand.Execute(null);
        Assert.AreEqual(252e6, Radio1.freq);

        presets.SelectedPresetChannel = null; // the list on the screen, when its channels are replaced
        Assert.AreEqual(presets.Channels[1], presets.SelectedPresetChannel);
        _settings.Profiles.Update(s => s with { ServerPresets = ServerPresetConfiguration.USE_SERVER_ONLY_IF_SET });
        presets.Refresh();
        Assert.IsNull(presets.SelectedPresetChannel, "Reloaded");
        _session.Presets[0].Clear();
        presets.Refresh();
        Assert.AreEqual(0, presets.Channels.Count);
    }

    [TestMethod]
    public void AProfileWithOtherServerPresetsCanBeChosen() // was known bug #187
    {
        var profiles = _settings.Profiles;
        profiles.Add("Hornet");
        profiles.Select("Hornet");
        profiles.Update(s => s with { ServerPresets = ServerPresetConfiguration.USE_SERVER_ONLY_IF_SET });
        var selected = 0;
        profiles.Selected += () => selected++;

        profiles.Select(ProfileStore.DefaultName);

        Assert.AreEqual(1, selected);
        Assert.AreEqual(_session.Player.Radios.radios.Length - 1, _session.Presets.Count, "The intercom has none");
    }

    // ---- instructor mode

    [TestMethod]
    public async Task InstructorModeLendsARadioAndGivesItBack()
    {
        AllowInstructorMode(true);
        Add("a", "Anna", 2, 100, "FA-18C");
        Add("b", "Ben", 2, 100, "FA-18C");
        Add("c", "Nobody", 2, 0, "");
        Add(_session.Guid, "Me", 2, 7, "EAM");
        _session.ExternalAWACS.Start(2);
        await WaitAsync(() => Radio1.freq > 1); // 1 is a radio that isn't there
        var before = Radio1.freq;

        var instructor = new InstructorModeViewModel(_session, 1);
        Assert.HasCount(2, instructor.Aircraft);
        Assert.AreEqual("None: Disabled", instructor.Aircraft[0].ToString());
        CollectionAssert.AreEquivalent(new[] { "Anna", "Ben" }, instructor.Aircraft[1].Crew);
        StringAssert.StartsWith(instructor.Aircraft[1].ToString(), "FA-18C: ");

        instructor.Selected = instructor.Aircraft[1];
        instructor.ApplyCommand.Execute(null);
        await WaitAsync(() => Radio1.modulation == Modulation.INTERCOM);
        Assert.AreEqual(100u, Radio1.IntercomUnitId);

        instructor.ApplyCommand.Execute(null); // twice, and it still knows the real radio
        instructor.StopCommand.Execute(null);
        await WaitAsync(() => Radio1.modulation != Modulation.INTERCOM && Radio1.freq == before);
        Assert.IsNull(instructor.Selected);
        instructor.ApplyCommand.Execute(null); // the list was opened and closed: was known bug #258
        Assert.AreNotEqual(Modulation.INTERCOM, Radio1.modulation);

        instructor.Selected = instructor.Aircraft[1];
        instructor.ApplyCommand.Execute(null);
        await WaitAsync(() => Radio1.modulation == Modulation.INTERCOM);
        AllowInstructorMode(false);
        await WaitAsync(() => Radio1.modulation != Modulation.INTERCOM && Radio1.freq == before);
    }

    [TestMethod]
    public async Task InstructorModeEndsWithExternalAWACSMode() // was known bug #101
    {
        AllowInstructorMode(true);
        Add("a", "Anna", 2, 100, "FA-18C");
        _session.ExternalAWACS.Start(2);
        await WaitAsync(() => Radio1.freq > 1); // 1 is a radio that isn't there
        var instructor = new InstructorModeViewModel(_session, 1);
        instructor.Selected = instructor.Aircraft[1];
        instructor.ApplyCommand.Execute(null);
        await WaitAsync(() => Radio1.modulation == Modulation.INTERCOM);

        _session.ExternalAWACS.Stop();
        await WaitAsync(() => Radio1.modulation == Modulation.DISABLED);
        instructor.Stop();
        Assert.AreEqual(Modulation.DISABLED, Radio1.modulation, "The old radio came back without External AWACS mode");
    }

    // ---- players and server

    [TestMethod]
    public void PlayersAreSortedAndCanBeMuted()
    {
        Add("1", "zoe", 1, 1, "");
        Add("2", "Ben", 2, 2, "");
        Add("3", "anna", 2, 3, "");
        Add("4", null, 0, 4, "");
        Add(_session.Guid, "Me", 2, 5, "");
        var list = new ClientListViewModel(_session);
        Assert.AreEqual("anna Ben Me zoe ---", string.Join(' ', list.Clients.Select(c => c.Name)));

        var ben = list.Clients[1];
        ben.ToggleMuteCommand.Execute(null);
        Assert.IsTrue(ben.IsMuted && _session.Clients[Id("2")].Muted);
        list.Clients[2].ToggleMuteCommand.Execute(null);
        Assert.IsFalse(list.Clients[2].IsMuted, "Muted themself");

        _session.Clients[Id("2")].AllowRecord = true;
        list.Refresh();
        Assert.AreSame(ben, list.Clients[1], "The rows were replaced although nobody came or went");
        Assert.AreEqual("R", ben.Recording);
        _session.Clients.TryRemove(Id("3"), out _);
        list.Refresh();
        Assert.AreEqual("Ben Me zoe ---", string.Join(' ', list.Clients.Select(c => c.Name)));
    }

    [TestMethod]
    public void StatusAndServerSettingsFollowTheSession()
    {
        var status = new ClientStatusViewModel(_session);
        var server = new ServerSettingsViewModel(_session);
        var changed = new List<string>();
        void OnChanged(object sender, PropertyChangedEventArgs e) => changed.Add(e.PropertyName);
        status.PropertyChanged += OnChanged;
        server.PropertyChanged += OnChanged;

        status.Refresh();
        server.Refresh();
        Assert.IsEmpty(changed);

        _session.Player.RadioSource.Seen();
        AllowInstructorMode(true);
        status.Refresh();
        server.Refresh();
        CollectionAssert.AreEquivalent(
            new[] { nameof(status.IsGameConnected), nameof(server.Settings) }, changed);
        Assert.IsTrue(server.Settings.InstructorModeAllowed);
    }

    private Radio Radio1 => _session.Player.Radios.radios[1];
    private string FavouritesPath => Path.Combine(_folder.FullName, "FavouriteServers.csv");

    private FavouriteServersViewModel Favourites()
    {
        return new FavouriteServersViewModel(new CsvFavouriteServerStore(_folder.FullName), _settings, _dialogs);
    }

    private string[] FavouritesFile()
    {
        return File.ReadAllLines(FavouritesPath);
    }

    private void AllowInstructorMode(bool allowed)
    {
        _session.Server.Decode(new Dictionary<string, string>
            { ["ALLOW_INSTRUCTOR_MODE"] = allowed.ToString(), ["EXTERNAL_AWACS_MODE"] = "true" });
    }

    private static string Id(string name) => name.PadRight(22, '-');

    private void Add(string guid, string name, int side, uint unit, string aircraft)
    {
        _session.Clients[Id(guid)] = new RemoteClient
        {
            ClientGuid = Id(guid), Name = name, Coalition = side,
            RadioInfo = new PlayerRadioData { unitId = unit, unit = aircraft }
        };
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 250 && !condition(); i++) await Task.Delay(20);
        Assert.IsTrue(condition());
    }

    private sealed class TestDialogs : IDialogs
    {
        public List<string> Errors { get; } = [];
        public List<string> Opened { get; } = [];
        public bool Answer { get; set; }

        public Task ShowErrorAsync(string title, string text)
        {
            Errors.Add(text);
            return Task.CompletedTask;
        }

        public Task<bool> AskAsync(string title, string text)
        {
            return Task.FromResult(Answer);
        }

        public void Open(string target)
        {
            Opened.Add(target);
        }
    }
}