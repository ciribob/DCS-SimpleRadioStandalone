using System;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SRS.Client.Core;
using SRS.Updates;

namespace SRS.Client.ViewModels;

/// <summary>The main window. Refresh it several times a second: the level meters depend on it.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly IClientDialogs _dialogs;
    private readonly ISRSClient _client;
    private readonly ClientSession _session;
    private readonly IUpdates _updates;
    private readonly IClientWindows _windows;

    [ObservableProperty] private int _playerCount;
    [ObservableProperty] private string? _position;
    [ObservableProperty] private string? _profile;
    [ObservableProperty] private string? _unit;

    /// <summary>Make it on the thread of the user interface.</summary>
    public MainViewModel(ISRSClient client, IClientAudio audio, IClientDialogs dialogs, IClientWindows windows,
        CsvFavouriteServerStore favourites, IKeys keys, IUpdates updates, ClientWords? words = null)
    {
        words ??= new ClientWords();
        _client = client;
        _session = client.Session;
        _dialogs = dialogs;
        _windows = windows;
        _updates = updates;
        Audio = new AudioViewModel(audio, _session.Settings, dialogs, words);
        Connection = new ConnectionViewModel(client, Audio, dialogs);
        ExternalAWACS = new ExternalAWACSViewModel(client, dialogs, words);
        Status = new ClientStatusViewModel(_session);
        Favourites = new FavouriteServersViewModel(favourites, _session.Settings, dialogs, words);
        Settings = new SettingsViewModel(_session.Settings, _session.Sounds, dialogs, windows, words);
        Keys = new KeysViewModel(_session.Settings, keys, dialogs);
        SelectedFavourite = Favourites.Default;
        Refresh();
    }

    public AudioViewModel Audio { get; }
    public ConnectionViewModel Connection { get; }
    public ExternalAWACSViewModel ExternalAWACS { get; }
    public FavouriteServersViewModel Favourites { get; }
    public KeysViewModel Keys { get; }
    public SettingsViewModel Settings { get; }
    public ClientStatusViewModel Status { get; }

    /// <summary>Choosing one fills in its address and External AWACS password.</summary>
    public ServerAddress? SelectedFavourite
    {
        get;
        set
        {
            if (!SetProperty(ref field, value) || value == null) return;

            Connection.ServerAddress = value.Address;
            ExternalAWACS.Password = value.EAMCoalitionPassword;
        }
    }

    /// <summary>Where the files with preset channels are.</summary>
    public string PresetsFolder => IsPresetsFolderChosen
        ? _session.Settings.Current.LastPresetsFolder
        : Directory.GetCurrentDirectory();

    /// <summary>Null for the folder of the program.</summary>
    public string? PresetsFolderName
    {
        get
        {
            if (!IsPresetsFolderChosen) return null;
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(PresetsFolder));
            return name == "" ? PresetsFolder : name; // a whole drive
        }
    }

    private bool IsPresetsFolderChosen => !string.IsNullOrWhiteSpace(_session.Settings.Current.LastPresetsFolder);

    public void Refresh()
    {
        Audio.Refresh();
        ExternalAWACS.Refresh();
        Status.Refresh();
        PlayerCount = _session.Clients.Total;
        Position = _session.Player.Side.LngLngPosition.ToString();
        Profile = _session.Settings.Profiles.SelectedName;
        Unit = _session.Player.Radios.unit;
    }

    /// <summary>Offers a new release, if there is one. Don't wait for it: it can take several seconds.</summary>
    public async Task CheckForUpdateAsync()
    {
        if (await UpdateOffer.MakeAsync(_updates, AppSettings.In(_session.Settings).Current.CheckForBetaUpdates, _dialogs) is { } page)
            _dialogs.Open(page);
    }

    /// <summary>The program ends.</summary>
    public void Close()
    {
        var voice = _client.Voice;
        Connection.Leave();
        Audio.StopPreview();
        voice?.StopRecording();
    }

    [RelayCommand]
    private void ShowPosition()
    {
        var position = _session.Player.Side.LngLngPosition;
        _dialogs.Open(FormattableString.Invariant(
            $"https://maps.google.com/maps?q=loc:{position.lat},{position.lng}"));
    }

    [RelayCommand]
    private async Task ChoosePresetsFolderAsync()
    {
        if (await _dialogs.AskFolderAsync(PresetsFolder) is { } folder) SetPresetsFolder(folder);
    }

    [RelayCommand]
    private void ResetPresetsFolder()
    {
        SetPresetsFolder("");
    }

    private void SetPresetsFolder(string folder)
    {
        _session.Settings.Update(s => s with { LastPresetsFolder = folder });
        OnPropertyChanged(nameof(PresetsFolder));
        OnPropertyChanged(nameof(PresetsFolderName));
    }

    [RelayCommand]
    private void Donate()
    {
        _dialogs.Open("https://www.patreon.com/ciribob");
    }

    [RelayCommand]
    private void ToggleRadioOverlay()
    {
        _windows.ToggleRadioOverlay();
    }

    [RelayCommand]
    private void ToggleAWACSOverlay()
    {
        _windows.ToggleAWACSOverlay();
    }

    [RelayCommand]
    private void ToggleServerSettings()
    {
        _windows.ToggleServerSettings();
    }

    [RelayCommand]
    private void ToggleClientList()
    {
        _windows.ToggleClientList();
    }
}