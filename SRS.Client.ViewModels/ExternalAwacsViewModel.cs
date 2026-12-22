using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>Radios without a game, for the password of a side.</summary>
public sealed partial class ExternalAwacsViewModel : ObservableObject
{
    private readonly ISRSClient _client;

    /// <summary>The server allows it.</summary>
    [ObservableProperty] private bool _isAvailable;

    /// <summary>The name, password and radios can't be changed then.</summary>
    [ObservableProperty] private bool _isConnected;

    private string _name;
    [ObservableProperty] private string _password;

    public ExternalAwacsViewModel(ISRSClient client)
    {
        _client = client;
        _name = client.Session.Name;
        client.Session.Player.Radios.name = _name;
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
        IsAvailable = session.Player.IsConnected && session.Server.Current.ExternalAwacsMode;
        IsConnected = session.Player.ExternalAwacsConnected;
        SetProperty(ref _name, session.Name, nameof(Name));
    }

    [RelayCommand]
    private void Toggle()
    {
        // the answer of the server shows with the next refresh
        if (_client.Session.Player.ExternalAwacsConnected) _client.Session.ExternalAwacs.Stop();
        else _ = _client.StartExternalAwacsAsync(Password, Name);
        Refresh();
    }
}