using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Core;
using SRS.Client.Core.Voice;
using SRS.Client.ViewModels;
using SRS.Protocol.Player;
using SRS.Settings;
using SRS.Tests.Support;
using SRS.Updates;

namespace SRS.Client.Tests.ViewModels;

/// <summary>The main window without the window: connecting, auto connect, External AWACS mode, preview.</summary>
[TestClass]
[DoNotParallelize]
public class MainViewModelTests
{
    private readonly MainDesktop _desktop = new();
    private FakeClient _client;
    private DirectoryInfo _folder;
    private MainViewModel _main;
    private ClientSettingsStore _settings;

    private ConnectionViewModel Connection => _main.Connection;
    private string Log => string.Join(", ", _desktop.Log.Concat(_client.Log));

    [TestInitialize]
    public void Init()
    {
        _folder = Directory.CreateTempSubdirectory("srs-main-");
        _settings = new ClientSettingsStore(_folder.FullName + Path.DirectorySeparatorChar);
        _settings.Update(s => s with
        {
            LastServer = "127.0.0.1:6000", PlayConnectionSounds = true, AudioOutputDeviceId = "a",
            MicOutputDeviceId = "b"
        });
        _client = new FakeClient(new ClientSession(_settings));
        _main = New(_client);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _settings.Dispose();
        _folder.Delete(true);
    }

    [TestMethod]
    public async Task ItConnectsAndLeaves()
    {
        await Connection.ToggleCommand.ExecuteAsync(null);
        Assert.AreEqual("127.0.0.1:6000", _client.Servers.Single().ToString());
        Assert.IsTrue(Connection is { IsConnected: true, CanConnect: true }, "It can be stopped while connecting");
        Assert.IsFalse(_main.Audio.CanChangeDevices);
        Assert.IsFalse(_main.Audio.CanPreview);

        await _client.RaiseConnected();
        Assert.AreEqual("connected", _desktop.Log.Last());

        await Connection.ToggleCommand.ExecuteAsync(null);
        Assert.IsFalse(Connection.IsConnected);
        Assert.IsTrue(_main.Audio.CanChangeDevices);
        await _client.RaiseDisconnected(SRSDisconnectReason.Requested);
        Assert.IsFalse(Connection.HasFailed);
        CollectionAssert.AreEqual(new[] { "connected", "disconnected" }, _desktop.Log.ToList(), "One sound for each");
        Assert.AreEqual(1, _client.Left);
    }

    [TestMethod]
    [DataRow(SRSDisconnectReason.NoConnection)]
    [DataRow(SRSDisconnectReason.Lost)]
    public async Task ItShowsThatAConnectionFailedUntilTheNextOne(SRSDisconnectReason why)
    {
        await Connection.ConnectAsync();
        await _client.RaiseDisconnected(why);
        Assert.IsTrue(Connection is { IsConnected: false, HasFailed: true, CanConnect: true });

        await Connection.ConnectAsync();
        await _client.RaiseConnected();
        Assert.IsFalse(Connection.HasFailed);
    }

    [TestMethod]
    [DataRow("127.0.0.1", "127.0.0.1:5002")]
    [DataRow(" 127.0.0.1:7 ", "127.0.0.1:7")]
    [DataRow("localhost:7", "127.0.0.1:7")]
    [DataRow("127.0.0.1:port", null)]
    [DataRow("127.0.0.1:99999", null)]
    [DataRow("[::1]:5002", null)]
    [DataRow("no such host", null)]
    public async Task AddressesAreCheckedFirst(string address, string expected)
    {
        Connection.ServerAddress = address;
        await Connection.ConnectAsync();
        Assert.AreEqual(expected, _client.Servers.SingleOrDefault()?.ToString());
        Assert.AreEqual(expected != null, Connection.IsConnected);
        Assert.AreEqual(expected == null ? "invalid address" : "", Log);
        Assert.IsTrue(Connection.CanConnect);
    }

    [TestMethod]
    public async Task ItWaitsForTheLastConnectionToEnd()
    {
        await Connection.ConnectAsync();
        await _client.RaiseConnected();
        _client.Leaving = new TaskCompletionSource();
        Connection.Leave();

        var connecting = Connection.ConnectAsync();
        await Task.Delay(50);
        Assert.HasCount(1, _client.Servers);
        Assert.IsFalse(Connection.CanConnect);
        await _client.RaiseDisconnected(SRSDisconnectReason.Requested);
        _client.Leaving.SetResult();
        await connecting;
        Assert.HasCount(2, _client.Servers);
        Assert.IsTrue(Connection.IsConnected);
    }

    [TestMethod]
    public async Task ItStaysDisconnectedWhenTheUserWasFaster()
    {
        await Connection.ConnectAsync();
        _client.Leaving = new TaskCompletionSource();
        Connection.Leave();
        await _client.RaiseConnected();
        Assert.IsFalse(Connection.IsConnected);
        Assert.DoesNotContain("connected", _desktop.Log.ToList());
    }

    [TestMethod]
    public async Task TheUserIsToldThatTheServerIsIncompatible() // was known bug #102
    {
        _client.Failure = new SRSDisconnect(SRSDisconnectReason.IncompatibleServer, "1.0.0.0");
        await Connection.ConnectAsync();
        Assert.AreEqual("incompatible 1.0.0.0", Log);
    }

    [TestMethod]
    public async Task TheGameCanChooseTheServer()
    {
        await Connection.OfferAsync("127.0.0.1:7000");
        Assert.AreEqual("127.0.0.1:7000", Connection.ServerAddress);
        await _client.RaiseConnected();

        await Connection.OfferAsync("127.0.0.1:7000");
        Assert.HasCount(1, _client.Servers);

        _desktop.Answer = false;
        await Connection.OfferAsync("127.0.0.1:8000");
        Assert.AreEqual("switch from 127.0.0.1:7000 to 127.0.0.1:8000", _desktop.Log.Last());
        Assert.AreEqual("127.0.0.1:7000", Connection.ServerAddress);
        Assert.IsTrue(Connection.IsConnected);

        _desktop.Answer = true;
        var switching = Connection.OfferAsync("127.0.0.1:8000");
        Assert.IsFalse(Connection.IsConnected);
        Assert.IsFalse(Connection.CanConnect, "Pressing Connect now would end the new connection");
        await switching;
        Assert.AreEqual("127.0.0.1:8000", _client.Servers.Last().ToString());

        _settings.Update(s => s with { AutoConnectMismatchPrompt = false });
        _desktop.Log.Clear();
        await Connection.OfferAsync("127.0.0.1:9000");
        Assert.AreEqual("127.0.0.1:9000", _client.Servers.Last().ToString());
        Assert.IsFalse(_desktop.Log.Any(entry => entry.StartsWith("switch")));
    }

    [TestMethod]
    public async Task ChoosingAnotherServerForLaterDoesNotConfuseAutoConnect() // was known bug #206
    {
        await Connection.OfferAsync("SRS.example.invalid:5002");
        Connection.ServerAddress = "127.0.0.1";
        await Connection.ConnectAsync();
        await _client.RaiseConnected();
        _desktop.Log.Clear();

        _main.SelectedFavourite = new ServerAddress("One", "1.1.1.1", "", false);
        await Connection.OfferAsync("127.0.0.1:5002");
        Assert.HasCount(1, _client.Servers);
        Assert.AreEqual("", Log);
        Assert.AreEqual("1.1.1.1", Connection.ServerAddress);

        _desktop.Answer = false;
        await Connection.OfferAsync("127.0.0.1:7000");
        Assert.AreEqual("switch from 127.0.0.1 to 127.0.0.1:7000", Log);
    }

    [TestMethod]
    public async Task WithoutAutoConnectTheGameChoosesNothing() // was known bug #136
    {
        _settings.Update(s => s with { AutoConnect = false, AutoConnectPrompt = true });
        var before = Connection.ServerAddress;
        await Connection.OfferAsync("127.0.0.1:7000");
        Assert.AreEqual(before, Connection.ServerAddress);

        await Connection.ConnectAsync();
        await _client.RaiseConnected();
        _desktop.Log.Clear();
        await Connection.OfferAsync("127.0.0.1:8000");
        Assert.HasCount(1, _client.Servers);
        Assert.IsTrue(Connection.IsConnected);
        Assert.AreEqual("", Log);
    }

    [TestMethod]
    public async Task TheAutoConnectPromptAsksFirst() // was known bug #136
    {
        _settings.Update(s => s with { AutoConnectPrompt = true });
        var before = Connection.ServerAddress;
        _desktop.Answer = false;
        await Connection.OfferAsync("127.0.0.1:7000");
        Assert.AreEqual("connect to 127.0.0.1:7000", Log);
        Assert.AreEqual(before, Connection.ServerAddress);
        Assert.IsEmpty(_client.Servers);

        _desktop.Answer = true;
        await Connection.OfferAsync("127.0.0.1:7000");
        Assert.AreEqual("127.0.0.1:7000", _client.Servers.Single().ToString());
    }

    [TestMethod]
    public async Task TheAutoConnectPromptAsksOnlyOnce()
    {
        _settings.Update(s => s with { AutoConnectPrompt = true });
        _desktop.ConnectAnswer = new TaskCompletionSource<bool>();
        var first = Connection.OfferAsync("127.0.0.1:7000");
        await Connection.OfferAsync("127.0.0.1:7000");
        Assert.AreEqual("connect to 127.0.0.1:7000", Log);

        // connected by hand meanwhile: the answer comes too late
        await Connection.ConnectAsync();
        await _client.RaiseConnected();
        _desktop.ConnectAnswer.SetResult(true);
        await first;
        Assert.HasCount(1, _client.Servers);
    }

    [TestMethod]
    public async Task OnlyTheLastServerCountsWhileTheUserIsAsked() // was known bug #172
    {
        await Connection.ConnectAsync();
        await _client.RaiseConnected();
        _desktop.Log.Clear();
        _desktop.SwitchAnswer = new TaskCompletionSource<bool>();
        var asked = Connection.OfferAsync("127.0.0.1:7000");
        await Connection.OfferAsync("127.0.0.1:7000"); // a change of slot
        await Connection.OfferAsync("127.0.0.1:7000");
        _desktop.Answer = false;
        _desktop.SwitchAnswer.SetResult(false);
        await asked;
        Assert.HasCount(1, _desktop.Log, "asked again after the answer");

        _desktop.SwitchAnswer = new TaskCompletionSource<bool>();
        asked = Connection.OfferAsync("127.0.0.1:7000");
        await Connection.OfferAsync("127.0.0.1:8000"); // another server
        _desktop.SwitchAnswer.SetResult(false);
        await asked;
        StringAssert.EndsWith(_desktop.Log.Last(), "to 127.0.0.1:8000");
    }

    [TestMethod]
    public async Task TheGameCanChooseAnotherServerDuringTheNameLookup() // was known bug #128
    {
        var slow = new TaskCompletionSource<IPAddress[]>();
        Connection.Lookup = _ => slow.Task;
        Connection.ServerAddress = "slow:6000";
        var connecting = Connection.ConnectAsync();

        Connection.Lookup = _ => Task.FromResult(new[] { IPAddress.Loopback });
        _desktop.Answer = true;
        var switching = Connection.OfferAsync("127.0.0.1:7000");
        slow.SetResult([IPAddress.Loopback]);
        await connecting;
        Assert.IsEmpty(_client.Servers, "nobody wants that one any more");
        Assert.IsFalse(Connection.CanConnect, "it is still switching");

        await switching;
        Assert.AreEqual("127.0.0.1:7000", _client.Servers.Single().ToString());
        Assert.IsTrue(Connection is { IsConnected: true, CanConnect: true });
    }

    [TestMethod]
    public async Task ItCanBeStoppedDuringTheNameLookup()
    {
        var slow = new TaskCompletionSource<IPAddress[]>();
        Connection.Lookup = _ => slow.Task;
        var connecting = Connection.ConnectAsync();
        Connection.Leave();
        slow.SetResult([IPAddress.Loopback]);
        await connecting;
        Assert.IsEmpty(_client.Servers);
        Assert.IsFalse(Connection.IsConnected);
    }

    [TestMethod]
    public async Task ThePreviewEndsWhenConnecting()
    {
        _main.Audio.OwnVoiceOutput = _desktop.OwnVoiceOutputs[1];
        await _main.Audio.PreviewCommand.ExecuteAsync(null);
        Assert.AreEqual("same device", Log);
        Assert.IsTrue(_main.Audio.IsPreviewing);
        Assert.IsFalse(_main.Audio.CanChangeDevices);
        await _main.Audio.PreviewCommand.ExecuteAsync(null);
        Assert.IsFalse(_desktop.IsPreviewing);

        await _main.Audio.PreviewCommand.ExecuteAsync(null);
        await Connection.ConnectAsync();
        Assert.IsFalse(_desktop.IsPreviewing || _main.Audio.IsPreviewing);

        _main.Audio.SpeakerBoost = 1;
        Assert.AreEqual(1, _settings.Current.SpeakerBoost);
        Assert.IsGreaterThan(1f, _desktop.SpeakerBoost);
    }

    [TestMethod]
    public async Task TheChosenDevicesAreUsedAndSaved()
    {
        var audio = _main.Audio;
        Assert.AreEqual("default, A, B", $"{audio.Microphone}, {audio.Speaker}, {audio.OwnVoiceOutput}");

        audio.Microphone = audio.Microphones[1];
        audio.Speaker = audio.Speakers[2];
        audio.OwnVoiceOutput = audio.OwnVoiceOutputs[1];
        await audio.PreviewCommand.ExecuteAsync(null);
        Assert.AreEqual(new ChosenDevices("m", "b", "a"), _desktop.Chosen);
        Assert.AreEqual(new ChosenDevices("m", "b", "a"), Saved());

        audio.Microphone = audio.Microphones[0];
        audio.Speaker = audio.Speakers[0];
        audio.OwnVoiceOutput = audio.OwnVoiceOutputs[0];
        Assert.AreEqual(new ChosenDevices("default", "default", ""), Saved(), "As 2.4.1.0 saves them");
        audio.StopPreview();
        _desktop.Log.Clear();
        await audio.PreviewCommand.ExecuteAsync(null);
        Assert.AreEqual(new ChosenDevices(null, null, null), _desktop.Chosen);
        Assert.AreEqual("", Log, "No own voice is not the same device as the default speakers");
    }

    /// <summary>Bug #79.</summary>
    [TestMethod]
    public async Task AnUnpluggedDeviceStaysTheChoice()
    {
        var gone = new ChosenDevices("headset", "headset out", "cable");
        _settings.Update(s => s with
        {
            AudioInputDeviceId = gone.Microphone, AudioOutputDeviceId = gone.Speakers, MicOutputDeviceId = gone.OwnVoice
        });
        var audio = New(_client).Audio;
        Assert.AreEqual("default, default, none",
            $"{audio.Microphone}, {audio.Speaker}, {audio.OwnVoiceOutput}".Replace(" - saved device not connected", ""));
        Assert.AreEqual(gone, Saved());
        await audio.PreviewCommand.ExecuteAsync(null);
        Assert.AreEqual(new ChosenDevices(null, null, null), _desktop.Chosen, "the default takes its place");
        audio.StopPreview();

        audio.Speaker = audio.Speakers[0]; // was known bug #197
        Assert.AreEqual("default", Saved().Speakers);
        audio.Speaker = audio.Speakers.Last();
        Assert.AreEqual(gone, Saved());

        _desktop.Microphones = [];
        audio = New(_client).Audio;
        Assert.IsNull(audio.Microphone);
        Assert.IsFalse(audio.IsMicrophoneAvailable || audio.CanPreview);
        Assert.AreEqual(gone, Saved());
    }

    [TestMethod]
    public async Task ASoundDeviceThatCannotBeUsedIsExplained() // was known bug #205
    {
        _desktop.SoundError = new SoundDeviceException(SoundDeviceKind.Microphone, "Headset",
            new UnauthorizedAccessException());
        await _main.Audio.PreviewCommand.ExecuteAsync(null);
        StringAssert.Contains(Log, "Microphone: Headset\nWindows doesn't let SRS use it");
        Assert.IsFalse(Log.Contains("disconnected"));
        Assert.IsFalse(_main.Audio.IsPreviewing);

        var problem = SoundProblem.From(new SoundDeviceException(SoundDeviceKind.Speakers, "TV", new IOException("odd")), true, new ClientWords());
        StringAssert.StartsWith(problem.Text, "SRS has disconnected from the server.\n\nSpeakers: TV\nodd (0x");
    }

    [TestMethod]
    public async Task TheGameCanChooseAServerWhileAnErrorIsOpen() // was known bug #190
    {
        _desktop.InvalidAddressRead = new TaskCompletionSource();
        Connection.ServerAddress = "no such host";
        await Connection.ConnectAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await Connection.OfferAsync("127.0.0.1:7000");
        Assert.AreEqual("127.0.0.1:7000", _client.Servers.Single().ToString());
        _desktop.InvalidAddressRead.SetResult();
        Assert.IsTrue(Connection is { IsConnected: true, CanConnect: true });
    }

    [TestMethod]
    public async Task ThePresetsFolderCanBeChosen()
    {
        Assert.IsNull(_main.PresetsFolderName);
        Assert.AreEqual(Directory.GetCurrentDirectory(), _main.PresetsFolder);

        var changed = new List<string>();
        _main.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        await _main.ChoosePresetsFolderCommand.ExecuteAsync(null);
        Assert.AreEqual($"folder from {Directory.GetCurrentDirectory()}", Log);
        Assert.IsEmpty(changed, "The user gave up");

        _desktop.Folder = _folder.FullName;
        await _main.ChoosePresetsFolderCommand.ExecuteAsync(null);
        Assert.AreEqual(_folder.FullName, _settings.Current.LastPresetsFolder);
        Assert.AreEqual(_folder.Name, _main.PresetsFolderName);
        CollectionAssert.AreEquivalent(new[] { "PresetsFolder", "PresetsFolderName" }, changed);

        _desktop.Folder = Path.GetPathRoot(_folder.FullName);
        await _main.ChoosePresetsFolderCommand.ExecuteAsync(null);
        Assert.AreEqual(_desktop.Folder, _main.PresetsFolderName, "A drive has no name of its own");

        _main.ResetPresetsFolderCommand.Execute(null);
        Assert.AreEqual("", _settings.Current.LastPresetsFolder);
        Assert.IsNull(_main.PresetsFolderName);
    }

    [TestMethod]
    [DataRow(UpdateAnswer.Later, "yes", "")]
    [DataRow(UpdateAnswer.ShowPage, "yes", ", open page")]
    [DataRow(UpdateAnswer.Install, "yes", "")]
    [DataRow(UpdateAnswer.Install, "no", ", update failed, open page")]
    [DataRow(UpdateAnswer.Install, "throws", ", update failed, open page")]
    public async Task AnUpdateIsOffered(UpdateAnswer answer, string installs, string expected)
    {
        await _main.CheckForUpdateAsync();
        Assert.AreEqual("beta False", Log, "There is none");

        _desktop.Log.Clear();
        AppSettings.In(_settings).Update(s => s with { CheckForBetaUpdates = true });
        _desktop.Update = new Update("beta", "page");
        _desktop.UpdateAnswer = answer;
        _desktop.Installing = () => installs == "throws" ? throw new InvalidOperationException() : installs == "yes";
        await _main.CheckForUpdateAsync();
        Assert.AreEqual("beta True, update to beta?" + expected, Log);
    }

    [TestMethod]
    public void AFavouriteFillsInItsAddressAndPassword()
    {
        _main.SelectedFavourite = new ServerAddress("One", "1.1.1.1", "secret", false);
        Assert.AreEqual("1.1.1.1", Connection.ServerAddress);
        Assert.AreEqual("secret", _main.ExternalAWACS.Password);
        _main.SelectedFavourite = null; // it was removed
        Assert.AreEqual("1.1.1.1", Connection.ServerAddress);
    }

    [TestMethod]
    [DataRow("Home,1.1.1.1,False,\nClub,2.2.2.2:5010,True,secret", "2.2.2.2:5010", "Club", "secret")]
    [DataRow("Home,1.1.1.1,False,", "127.0.0.1:6000", null, null, DisplayName = "None is marked: the last address")]
    [DataRow("", "127.0.0.1:6000", null, null, DisplayName = "No favourites")]
    public void ItStartsWithTheDefaultFavourite(string file, string address, string name, string password) // was known bug #248
    {
        File.WriteAllText(Path.Combine(_folder.FullName, "FavouriteServers.csv"), file);
        var main = New(_client);
        Assert.AreEqual(address, main.Connection.ServerAddress);
        Assert.AreEqual(name, main.SelectedFavourite?.Name);
        Assert.AreEqual(password ?? "", main.ExternalAWACS.Password ?? "");
    }

    [TestMethod]
    public void TheMapOpensAtThePositionInEveryLanguage() // was known bug #105
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            _client.Session.Player.Side.LngLngPosition = new LatLngPosition { lat = 41.5, lng = -2.25, alt = 1 };
            _main.ShowPositionCommand.Execute(null);
            Assert.AreEqual("open https://maps.google.com/maps?q=loc:41.5,-2.25", Log);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>With a user interface, the events of the server have to arrive on its thread.</summary>
    [TestMethod]
    public async Task EverythingHappensOnTheThreadOfTheWindow()
    {
        using var ui = new SingleThread();
        MainViewModel main = null;
        var threads = new ConcurrentBag<int>();
        await ui.RunAsync(() =>
        {
            main = New(_client);
            main.Connection.PropertyChanged += (_, _) => threads.Add(Environment.CurrentManagedThreadId);
            return main.Connection.ConnectAsync();
        });
        await Task.Run(_client.RaiseConnected);
        await Task.Run(() => _client.RaiseDisconnected(SRSDisconnectReason.Lost));
        await Task.Run(() => main.Connection.OfferAsync("127.0.0.1:7000"));
        Assert.IsTrue(main.Connection.IsConnected);
        CollectionAssert.AreEqual(new[] { ui.Id }, threads.Distinct().ToList());
    }

    [TestMethod]
    [TestCategory("Integration")]
    [Timeout(30000)]
    public async Task ExternalAWACSModeOnARealServer()
    {
        TestServer.EnsureStarted();
        TestServer.Settings.Update(s => s with { ExternalAWACSMode = true, ExternalAWACSBluePassword = "secret" });
        await using var client = new SRSClient(new ClientSession(_settings));
        var main = New(client);
        try
        {
            main.Refresh();
            Assert.IsFalse(main.ExternalAWACS.IsAvailable);
            main.Connection.ServerAddress = TestServer.Endpoint.ToString();
            await main.Connection.ConnectAsync();
            TestServer.WaitFor(() => Refreshed().ExternalAWACS.IsAvailable, "the server's settings");
            TestServer.WaitFor(() => main.Connection.IsVoiceConnected, "voice");
            Assert.Contains("audio", _desktop.Log.ToList());
            TestServer.WaitFor(() => client.Session.Clients.Total > 0 && Refreshed().PlayerCount == client.Session.Clients.Total,
                "the number of players");

            main.ExternalAWACS.Password = "wrong";
            await main.ExternalAWACS.ToggleCommand.ExecuteAsync(null);
            StringAssert.Contains(_desktop.Log.Last(), "didn't accept the password"); // was part of known bug #217
            Assert.IsFalse(main.ExternalAWACS.IsConnected);
            _desktop.Log.Clear();

            main.ExternalAWACS.Name = "Overlord";
            main.ExternalAWACS.Password = "secret";
            main.ExternalAWACS.ToggleCommand.Execute(null);
            TestServer.WaitFor(() => Refreshed().ExternalAWACS.IsConnected && main.Unit == "EAM", "the radios");
            TestServer.WaitFor(() => TestServer.Clients.Values.Any(c => c.Name == "Overlord"), "the name");

            main.ExternalAWACS.ToggleCommand.Execute(null);
            TestServer.WaitFor(() => !Refreshed().ExternalAWACS.IsConnected, "the end of it");
            Assert.IsEmpty(_desktop.Log);

            main.Connection.Leave();
            TestServer.WaitFor(() => !client.IsConnected && !Refreshed().ExternalAWACS.IsAvailable, "the end");
            Assert.IsFalse(main.Connection.IsVoiceConnected || main.Connection.HasFailed);
        }
        finally
        {
            TestServer.Settings.Update(s => s with { ExternalAWACSMode = false, ExternalAWACSBluePassword = "" });
        }

        MainViewModel Refreshed()
        {
            main.Refresh();
            return main;
        }
    }

    private ChosenDevices Saved()
    {
        var saved = _settings.Current;
        return new ChosenDevices(saved.AudioInputDeviceId, saved.AudioOutputDeviceId, saved.MicOutputDeviceId);
    }

    private MainViewModel New(ISRSClient client)
    {
        return new MainViewModel(client, _desktop, _desktop, _desktop, new CsvFavouriteServerStore(_folder.FullName),
            new FakeKeys(), _desktop);
    }

    private sealed class FakeClient(ClientSession session) : ISRSClient
    {
        public List<IPEndPoint> Servers { get; } = [];
        public List<string> Log { get; } = [];
        public int Left { get; private set; }
        public SRSDisconnect Failure { get; set; }
        public TaskCompletionSource Leaving { get; set; }

        public ClientSession Session => session;
        public bool IsConnected => false;
        public VoiceClient Voice => null;

        public event Func<IPEndPoint, Task> Connected;
        public event Func<SRSDisconnect, Task> Disconnected;

        public event Func<ClientData, bool, Task> ClientChanged
        {
            add { }
            remove { }
        }

        public event Func<int, Task> ExternalAWACSGranted
        {
            add { }
            remove { }
        }

        public event Func<Task> ExternalAWACSEnded
        {
            add { }
            remove { }
        }

        public Task ConnectAsync(IPEndPoint server, CancellationToken cancellationToken = default)
        {
            Servers.Add(server);
            return Failure == null ? Task.CompletedTask : Task.FromException(new SRSConnectionException(Failure));
        }

        public Task DisconnectAsync()
        {
            Left++;
            return Leaving?.Task ?? Task.CompletedTask;
        }

        public Task<bool> StartExternalAWACSAsync(string password, string name = null)
        {
            return Task.FromResult(false);
        }

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }

        public Task RaiseConnected()
        {
            return Task.WhenAll(Delegate.EnumerateInvocationList(Connected).ToArrayOf(call => call(Servers.Last())));
        }

        public Task RaiseDisconnected(SRSDisconnectReason why)
        {
            return Task.WhenAll(
                Delegate.EnumerateInvocationList(Disconnected).ToArrayOf(call => call(new SRSDisconnect(why))));
        }
    }

    internal class MainDesktop : FakeDesktop, IClientAudio, IClientDialogs, IUpdates
    {
        public ChosenDevices Chosen { get; private set; }
        public string Folder { get; set; }
        public SoundDeviceException SoundError { get; set; }
        public Update Update { get; set; }
        public UpdateAnswer UpdateAnswer { get; set; }
        public Func<bool> Installing { get; set; } = () => true;

        public IReadOnlyList<SoundDevice> Microphones { get; set; } = [new(null, "default"), new("m", "Mic")];
        public IReadOnlyList<SoundDevice> Speakers { get; } = [new(null, "default"), new("a", "A"), new("b", "B")];
        public IReadOnlyList<SoundDevice> OwnVoiceOutputs { get; } = [new(null, "none"), new("a", "A"), new("b", "B")];
        public bool IsPreviewing { get; private set; }
        public float MicrophoneLevel => -50;
        public float SpeakerLevel => -40;
        public float SpeakerBoost { get; set; }

        public void Start(VoiceClient voice, ChosenDevices devices)
        {
            Chosen = devices;
            Log.Enqueue("audio");
        }

        public void Stop()
        {
        }

        public void StartPreview(ChosenDevices devices)
        {
            Chosen = devices;
            if (SoundError != null) throw SoundError;
            IsPreviewing = true;
        }

        public void StopPreview()
        {
            IsPreviewing = false;
        }

        public void PlayConnected()
        {
            Log.Enqueue("connected");
        }

        public void PlayDisconnected()
        {
            Log.Enqueue("disconnected");
        }

        public TaskCompletionSource<bool> ConnectAnswer { get; set; }
        public TaskCompletionSource<bool> SwitchAnswer { get; set; }
        public TaskCompletionSource InvalidAddressRead { get; set; }

        public Task<bool> AskToConnectAsync(string address)
        {
            Log.Enqueue($"connect to {address}");
            return ConnectAnswer?.Task ?? Task.FromResult(Answer);
        }

        public Task<bool> AskToSwitchServerAsync(string advertised, string current)
        {
            Log.Enqueue($"switch from {current} to {advertised}");
            return SwitchAnswer?.Task ?? Task.FromResult(Answer);
        }

        public Task ShowInvalidAddressAsync()
        {
            _ = Add("invalid address");
            return InvalidAddressRead?.Task ?? Task.CompletedTask;
        }

        public Task ShowIncompatibleServerAsync(string serverVersion)
        {
            return Add($"incompatible {serverVersion}");
        }

        public Task ShowSameDeviceWarningAsync()
        {
            return Add("same device");
        }

        public Task ShowAudioProblemAsync(SoundProblem problem)
        {
            return Add(problem.Heading + " " + problem.Text);
        }

        public Task<string> AskFolderAsync(string start)
        {
            Add($"folder from {start}");
            return Task.FromResult(Folder);
        }

        public Task<UpdateAnswer> AskToUpdateAsync(Update update)
        {
            Add($"update to {update.Branch}?");
            return Task.FromResult(UpdateAnswer);
        }

        public Task ShowUpdateFailedAsync()
        {
            return Add("update failed");
        }

        public Task<Update> FindAsync(bool betaAllowed)
        {
            Add($"beta {betaAllowed}");
            return Task.FromResult(Update);
        }

        public bool Install(Update update)
        {
            return Installing();
        }
    }

    /// <summary>One thread with a queue, like the dispatcher of a window.</summary>
    private sealed class SingleThread : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback, object)> _queue = [];

        public SingleThread()
        {
            var thread = new Thread(() =>
            {
                SetSynchronizationContext(this);
                foreach (var (call, state) in _queue.GetConsumingEnumerable()) call(state);
            }) { IsBackground = true };
            thread.Start();
            Id = thread.ManagedThreadId;
        }

        public int Id { get; }

        public void Dispose()
        {
            _queue.CompleteAdding();
        }

        public override void Post(SendOrPostCallback d, object state)
        {
            _queue.Add((d, state));
        }

        public Task RunAsync(Func<Task> action)
        {
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Post(async _ =>
            {
                try
                {
                    await action();
                    done.SetResult();
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
            }, null);
            return done.Task;
        }
    }
}

internal static class InvocationListExtensions
{
    public static TResult[] ToArrayOf<T, TResult>(this Delegate.InvocationListEnumerator<T> list,
        Func<T, TResult> select)
        where T : Delegate
    {
        var results = new List<TResult>();
        foreach (var item in list) results.Add(select(item));
        return results.ToArray();
    }
}