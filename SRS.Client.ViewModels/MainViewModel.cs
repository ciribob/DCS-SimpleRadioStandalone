using System;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.Favourites;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>The main window. Refresh it several times a second: the level meters depend on it.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly IClientDialogs _dialogs;
    private readonly ClientSession _session;
    private readonly IClientWindows _windows;

    [ObservableProperty] private int _playerCount;
    [ObservableProperty] private string _position;
    [ObservableProperty] private string _profile;
    [ObservableProperty] private string _unit;

    /// <summary>Make it on the thread of the user interface.</summary>
    public MainViewModel(ISRSClient client, IClientAudio audio, IClientDialogs dialogs, IClientWindows windows,
        IFavouriteServerStore favourites, IKeys keys)
    {
        _session = client.Session;
        _dialogs = dialogs;
        _windows = windows;
        Audio = new AudioViewModel(audio, _session.Settings, dialogs);
        Connection = new ConnectionViewModel(client, Audio, dialogs);
        ExternalAwacs = new ExternalAwacsViewModel(client);
        Status = new ClientStatusViewModel(_session);
        Favourites = new FavouriteServersViewModel(favourites, _session.Settings, dialogs);
        Settings = new SettingsViewModel(_session.Settings, dialogs, windows);
        Keys = new KeysViewModel(_session.Settings, keys, dialogs);
        Refresh();
    }

    public AudioViewModel Audio { get; }
    public ConnectionViewModel Connection { get; }
    public ExternalAwacsViewModel ExternalAwacs { get; }
    public FavouriteServersViewModel Favourites { get; }
    public KeysViewModel Keys { get; }
    public SettingsViewModel Settings { get; }
    public ClientStatusViewModel Status { get; }

    /// <summary>Choosing one fills in its address and External AWACS password.</summary>
    public ServerAddress SelectedFavourite
    {
        get;
        set
        {
            if (!SetProperty(ref field, value) || value == null) return;

            Connection.ServerAddress = value.Address;
            ExternalAwacs.Password = value.EAMCoalitionPassword;
        }
    }

    public void Refresh()
    {
        Audio.Refresh();
        ExternalAwacs.Refresh();
        Status.Refresh();
        PlayerCount = _session.Clients.Total;
        Position = _session.Player.Side.LngLngPosition.ToString();
        Profile = _session.Settings.Profiles.SelectedName;
        Unit = _session.Player.Radios.unit;
    }

    /// <summary>The program ends.</summary>
    public void Close()
    {
        Connection.Leave();
        Audio.StopPreview();
    }

    [RelayCommand]
    private void ShowPosition()
    {
        var position = _session.Player.Side.LngLngPosition;
        _dialogs.Open(FormattableString.Invariant(
            $"https://maps.google.com/maps?q=loc:{position.lat},{position.lng}"));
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
    private void ToggleAwacsOverlay()
    {
        _windows.ToggleAwacsOverlay();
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