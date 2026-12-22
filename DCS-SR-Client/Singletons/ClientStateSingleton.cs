using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.VAICOM.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow.PresetChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using RadioReceivingState = Ciribob.DCS.SimpleRadio.Standalone.Common.Models.RadioReceivingState;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

public sealed class ClientStateSingleton : PropertyChangedBaseClass, IHandle<TCPClientStatusMessage>
{
    public delegate bool RadioUpdatedCallback();

    private static volatile ClientStateSingleton _instance;
    private static readonly object _lock = new();

    private static readonly DispatcherTimer _timer = new();
    private readonly DCSAutoConnectHandler _dcsAutoConnectHandler;
    

    private bool isConnectionErrored;

    private bool isVoipConnected;

    // The single, immutable default fallback name used across the application
    private const string DEFAULT_ATC_AWACS_TOOL_NAME = "LotATC";

    // Backing field to hold the dynamic tool name in real-time
    private string currentAtcAwacsToolName = DEFAULT_ATC_AWACS_TOOL_NAME;

    private ClientStateSingleton()
    {
        ShortGUID = ShortGuid.NewGuid();

        // The following members are not updated due to events. Therefore we need to setup a polling action so that they are
        // periodically checked.
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (s, e) =>
        {
            NotifyPropertyChanged("IsGameConnected");
            NotifyPropertyChanged("IsLotATCConnected");
            NotifyPropertyChanged("ExternalAWACSModeConnected");

            // Reset the tool display name to fallback default if the connection has timed out
            if (!IsLotATCConnected && ATCAWACSToolName != DEFAULT_ATC_AWACS_TOOL_NAME)
            {
                // Revert the public property back to the single immutable default reference
                ATCAWACSToolName = DEFAULT_ATC_AWACS_TOOL_NAME;
            }
        };
        _timer.Start();

        FixedChannels = new PresetChannelsViewModel[Constants.MAX_RADIOS];
        Controls = new RadioControls(Player, ClientSettingsStore.Instance.Profiles, FixedChannels);
        Transponder = new TransponderControls(Player);
        for (var i = 0; i < FixedChannels.Length; i++)
            FixedChannels[i] = new PresetChannelsViewModel(new FilePresetChannelsStore(ClientSettingsStore.Instance), i + 1,
                Player, Controls);

        IsConnected = false;
        Player.ExternalAwacsSelected = false;

        LastSeenName = ClientSettingsStore.Instance.Current.LastSeenName;

        EventBus.Instance.SubscribeOnUIThread(this);

        _dcsAutoConnectHandler = new DCSAutoConnectHandler();
    }

    /// <summary>The player, for code that needs no user interface.</summary>
    public PlayerState Player { get; } = new(() => CurrentServer.Settings.Current);
    public RadioControls Controls { get; }
    public TransponderControls Transponder { get; }

    public DCSPlayerRadioInfo DcsPlayerRadioInfo => Player.Radios;
    public PresetChannelsViewModel[] FixedChannels { get; }

    public RadioSendingState RadioSendingState => Player.Sending;
    public RadioReceivingState[] RadioReceivingState => Player.Receiving;

    public bool IsConnected
    {
        get => Player.IsConnected;
        set
        {
            Player.IsConnected = value;
            NotifyPropertyChanged();
        }
    }

    public bool IsVoipConnected
    {
        get => isVoipConnected;
        set
        {
            isVoipConnected = value;
            NotifyPropertyChanged();
        }
    }

    public string ShortGUID { get; }

    public bool IsConnectionErrored
    {
        get => isConnectionErrored;
        set
        {
            isConnectionErrored = value;
            NotifyPropertyChanged();
        }
    }

    // Whether we are actually connected in External Awacs Mode: the name and password can't be changed then
    public bool ExternalAWACSModeConnected => Player.ExternalAwacsConnected;

    public bool IsLotATCConnected => Player.IsLotATCConnected;
    public bool IsGameConnected => Player.IsGameConnected;

    public string LastSeenName
    {
        get
        {
            var name = ClientSettingsStore.Instance.Current.LastSeenName;
            if (string.IsNullOrEmpty(name))
            {
                name = "SRS Client";
            }

            return name;
        }
        set => ClientSettingsStore.Instance.Update(s => s with { LastSeenName = value });
    }

    public VAICOMMessageWrapper InhibitTX { get; set; } = new(); //used to temporarily stop PTT for VAICOM

    public static ClientStateSingleton Instance
    {
        get
        {
            if (_instance == null)
                lock (_lock)
                {
                    if (_instance == null)
                        _instance = new ClientStateSingleton();
                }

            return _instance;
        }
    }

    public Task HandleAsync(TCPClientStatusMessage message, CancellationToken cancellationToken)
    {
        IsConnected = message.Connected;

        if (!message.Connected && message.Error != TCPClientStatusMessage.ErrorCode.USER_DISCONNECTED)
        {
            IsConnectionErrored = true;
        }
        else
        {
            IsConnectionErrored = false;
        }

        return Task.CompletedTask;
    }

    public int ClientsOnFreq(double freq, Modulation modulation)
    {
        return Player.CountListeners(freq, modulation,
            CurrentServer.Clients.Clients.Where(c => c.Key != ShortGUID).Select(c => c.Value),
            CurrentServer.Settings.GlobalFrequencies);
    }

    // Holds the dynamic display name of the connected tool (e.g., "LotATC", "DCS Airspace").
    // Uses NotifyPropertyChanged with an explicit property name string to guarantee UI binding updates.
    public string ATCAWACSToolName
    {
        get => currentAtcAwacsToolName;
        set
        {
            if (currentAtcAwacsToolName != value)
            {
                currentAtcAwacsToolName = value;
                // Explicitly pass the property name string to ensure the WPF UI refreshes instantly
                NotifyPropertyChanged("ATCAWACSToolName");
            }
        }
    }

    public void Close()
    {
        _dcsAutoConnectHandler?.Stop();
    }
}