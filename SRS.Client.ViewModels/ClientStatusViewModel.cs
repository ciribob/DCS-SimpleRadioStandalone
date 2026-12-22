using CommunityToolkit.Mvvm.ComponentModel;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>Which programs the client is linked to. They only stop sending, so refresh it all the time.</summary>
public sealed partial class ClientStatusViewModel : ObservableObject
{
    private readonly ClientSession _session;
    [ObservableProperty] private string _atcToolName;

    /// <summary>The name and password can't be changed then.</summary>
    [ObservableProperty] private bool _isExternalAwacsConnected;

    [ObservableProperty] private bool _isGameConnected;
    [ObservableProperty] private bool _isLotATCConnected;

    public ClientStatusViewModel(ClientSession session)
    {
        _session = session;
        Refresh();
    }

    public void Refresh()
    {
        IsGameConnected = _session.Player.IsGameConnected;
        IsLotATCConnected = _session.Player.IsLotATCConnected;
        AtcToolName = _session.AtcToolName;
        IsExternalAwacsConnected = _session.Player.ExternalAwacsConnected;
    }
}