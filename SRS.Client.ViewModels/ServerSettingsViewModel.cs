using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>The settings of the server the client is on.</summary>
public sealed partial class ServerSettingsViewModel : ObservableObject
{
    private readonly ClientSession _session;
    [ObservableProperty] private ServerSettings _settings;
    [ObservableProperty] private string _version;

    public ServerSettingsViewModel(ClientSession session)
    {
        _session = session;
        Refresh();
    }

    public void Refresh()
    {
        Settings = _session.Server.Current;
        Version = _session.Server.ServerVersion;
    }
}