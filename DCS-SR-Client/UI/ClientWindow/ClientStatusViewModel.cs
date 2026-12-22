using System;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow;

/// <summary>Which programs the client is linked to. They only stop sending, so this looks every second.</summary>
public sealed class ClientStatusViewModel : PropertyChangedBaseClass
{
    private readonly ClientSession _session;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public ClientStatusViewModel(ClientSession session)
    {
        _session = session;
        _timer.Tick += (_, _) =>
        {
            NotifyPropertyChanged(nameof(IsGameConnected));
            NotifyPropertyChanged(nameof(IsLotATCConnected));
            NotifyPropertyChanged(nameof(ATCAWACSToolName));
            NotifyPropertyChanged(nameof(ExternalAWACSModeConnected));
        };
        _timer.Start();
    }

    public bool IsGameConnected => _session.Player.IsGameConnected;
    public bool IsLotATCConnected => _session.Player.IsLotATCConnected;
    public string ATCAWACSToolName => _session.AtcToolName;

    /// <summary>The name and password can't be changed then.</summary>
    public bool ExternalAWACSModeConnected => _session.Player.ExternalAwacsConnected;
}