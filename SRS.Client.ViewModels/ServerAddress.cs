using CommunityToolkit.Mvvm.ComponentModel;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.Favourites;

/// <summary>A favourite server.</summary>
public sealed partial class ServerAddress : ObservableObject
{
    [ObservableProperty] private string _address;
    [ObservableProperty] private string _eAMCoalitionPassword;
    [ObservableProperty] private bool _isDefault;
    [ObservableProperty] private string _name;

    public ServerAddress(string name, string address, string eamCoalitionPassword, bool isDefault)
    {
        _name = name;
        _address = address;
        _eAMCoalitionPassword = eamCoalitionPassword;
        _isDefault = isDefault;
    }
}