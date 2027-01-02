using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SRS.Client.Core;

namespace SRS.Client.ViewModels;

/// <summary>Radios without a game, for the password of a side.</summary>
public sealed partial class ExternalAWACSViewModel : ObservableObject
{
    private readonly ISRSClient _client;
    private readonly IDialogs _dialogs;
    private readonly ClientWords _words;

    /// <summary>The server allows it.</summary>
    [ObservableProperty] private bool _isAvailable;

    /// <summary>The name, password and radios can't be changed then.</summary>
    [ObservableProperty] private bool _isConnected;

    private string _name;
    [ObservableProperty] private string? _password;

    public ExternalAWACSViewModel(ISRSClient client, IDialogs dialogs, ClientWords? words = null)
    {
        _client = client;
        _dialogs = dialogs;
        _words = words ?? new ClientWords();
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
    private async Task ToggleAsync()
    {
        var isRefused = false;
        if (_client.Session.Player.ExternalAWACSSelected) _client.Session.ExternalAWACS.Stop();
        else isRefused = !await _client.StartExternalAWACSAsync(Password, Name);
        Refresh();

        // not when the connection ended or the server switched the mode off meanwhile
        if (isRefused && IsAvailable) await _dialogs.ShowErrorAsync(_words.Error, _words.PasswordRefused);
    }
}