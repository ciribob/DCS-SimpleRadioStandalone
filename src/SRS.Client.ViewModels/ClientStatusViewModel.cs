using CommunityToolkit.Mvvm.ComponentModel;
using SRS.Client.Core;

namespace SRS.Client.ViewModels;

/// <summary>Which programs the client is linked to. They only stop sending, so refresh it all the time.</summary>
public sealed partial class ClientStatusViewModel : ObservableObject
{
    private readonly ClientSession _session;
    /// <summary>What a controller's program calls itself; null if it doesn't say or isn't there.</summary>
    [ObservableProperty] private string? _controllerToolName;

    [ObservableProperty] private bool _isControllerToolConnected;
    [ObservableProperty] private bool _isGameConnected;

    public ClientStatusViewModel(ClientSession session)
    {
        _session = session;
        Refresh();
    }

    public void Refresh()
    {
        IsGameConnected = _session.Player.IsGameConnected;
        IsControllerToolConnected = _session.Player.PositionSource.IsConnected;
        ControllerToolName = _session.Player.PositionSource.Name;
    }
}