using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SRS.Client.Core;

namespace SRS.Client.ViewModels;

/// <summary>Radios without a game, for the password of a side.</summary>
public sealed partial class ExternalAWACSViewModel : ObservableObject
{
    private readonly ISRSClient _client;

    /// <summary>The server allows it.</summary>
    [ObservableProperty] private bool _isAvailable;

    /// <summary>The name, password and radios can't be changed then.</summary>
    [ObservableProperty] private bool _isConnected;

    private string _name;
    [ObservableProperty] private string? _password;

    public ExternalAWACSViewModel(ISRSClient client)
    {
        _client = client;
        _name = client.Session.Name;
        client.Session.Player.Change(radios => radios.name = _name);
        Refresh();
    }

    /// <summary>What everyone on the server sees. The game can change it.</summary>
    public string Name
    {
        get => _name;
        set
        {
            if (value == null) return;

            _client.Session.Name = value;
            SetProperty(ref _name, _client.Session.Name);
        }
    }

    public void Refresh()
    {
        var session = _client.Session;
        IsAvailable = session.Player.IsConnected && session.Server.Current.ExternalAWACSMode;
        IsConnected = IsAvailable && session.Player.ExternalAWACSSelected; // also while a game has radios
        SetProperty(ref _name, session.Name, nameof(Name));
    }

    [RelayCommand]
    private void Toggle()
    {
        // the answer of the server shows with the next refresh
        if (_client.Session.Player.ExternalAWACSSelected) _client.Session.ExternalAWACS.Stop();
        else _ = _client.StartExternalAWACSAsync(Password, Name);
        Refresh();
    }
}