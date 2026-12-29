using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.VAICOM.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow.PresetChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using RadioReceivingState = Ciribob.DCS.SimpleRadio.Standalone.Common.Models.RadioReceivingState;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

public sealed class ClientStateSingleton : PropertyChangedBaseClass, IHandle<TCPClientStatusMessage>
{
    public delegate bool RadioUpdatedCallback();

    private static readonly DispatcherTimer _timer = new();
    private readonly DCSAutoConnectHandler _dcsAutoConnectHandler;
    

    private bool isConnected;

    private bool isConnectionErrored;

    private bool isVoipConnected;

    // The single, immutable default fallback name used across the application
    private const string DEFAULT_ATC_AWACS_TOOL_NAME = "LotATC";

    // Backing field to hold the dynamic tool name in real-time
    private string currentAtcAwacsToolName = DEFAULT_ATC_AWACS_TOOL_NAME;

    private ClientStateSingleton()
    {
        _shortGuid = ShortGuid.NewGuid();
        DcsPlayerRadioInfo = new DCSPlayerRadioInfo();
        PlayerCoaltionLocationMetadata = new DCSPlayerSideInfo();

        // The following members are not updated due to events. Therefore we need to setup a polling action so that they are
        // periodically checked.
        DcsGameGuiLastReceived = 0;
        DcsExportLastReceived = 0;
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

        for (var i = 0; i < FixedChannels.Length; i++)
            FixedChannels[i] = new PresetChannelsViewModel(new FilePresetChannelsStore(), i + 1);

        LastSent = 0;

        IsConnected = false;
        ExternalAWACSModelSelected = false;

        LastSeenName = GlobalSettingsStore.Instance.GetClientSetting(GlobalSettingsKeys.LastSeenName).RawValue;

        EventBus.Instance.SubscribeOnUIThread(this);

        _dcsAutoConnectHandler = new DCSAutoConnectHandler();
    }

    public int SelectedRadioIndex => DcsPlayerRadioInfo.selected;
    public DCSRadio SelectedRadio
    {
        get
        {
            var selected = SelectedRadioIndex;
            if (0 <= selected && selected < DcsPlayerRadioInfo.radios.Length)
            {
                return DcsPlayerRadioInfo.radios[selected];
            }

            return null;
        }
    }

    public DCSPlayerRadioInfo DcsPlayerRadioInfo { get; }
    public DCSPlayerSideInfo PlayerCoaltionLocationMetadata { get; set; }

    // Timestamp the last UDP Game GUI broadcast was received from DCS, used for determining active game connection
    public long DcsGameGuiLastReceived { get; set; }

    // Timestamp the last UDP Export broadcast was received from DCS, used for determining active game connection
    public long DcsExportLastReceived { get; set; }

    // Timestamp for the last time 
    public long LotATCLastReceived { get; set; }

    //store radio channels here?
    public PresetChannelsViewModel[] FixedChannels { get; }

    public long LastSent { get; set; }

    public long LastPostionCoalitionSent { get; set; }
    public bool IsConnected
    {
        get => isConnected;
        set
        {
            isConnected = value;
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

    private ShortGuid _shortGuid;
    public string ShortGUID => _shortGuid.Value;
    public Guid Guid => _shortGuid.Guid;

    public bool IsConnectionErrored
    {
        get => isConnectionErrored;
        set
        {
            isConnectionErrored = value;
            NotifyPropertyChanged();
        }
    }

    // Indicates the user's desire to be in External Awacs Mode or not
    public bool ExternalAWACSModelSelected { get; set; }

    // Indicates whether we are *actually* connected in External Awacs Mode
    // Used by the Name and Password related UI elements to determine if they are editable or not
    public bool ExternalAWACSModeConnected
    {
        get
        {
            var EamEnabled = SyncedServerSettings.Instance.GetSettingAsBool(ServerSettingsKeys.EXTERNAL_AWACS_MODE);
            return IsConnected && EamEnabled && ExternalAWACSModelSelected && !IsGameExportConnected;
        }
    }

    public bool IsLotATCConnected => LotATCLastReceived >= DateTime.Now.Ticks - 50000000;

    public bool IsGameGuiConnected => DcsGameGuiLastReceived >= DateTime.Now.Ticks - 100000000;

    public bool IsGameExportConnected => DcsExportLastReceived >= DateTime.Now.Ticks - 100000000;

    // Indicates an active game connection has been detected (1 tick = 100ns, 100000000 ticks = 10s stale timer), not updated by EAM
    public bool IsGameConnected => IsGameGuiConnected && IsGameExportConnected;

    public string LastSeenName
    {
        get
        {
            var name = GlobalSettingsStore.Instance.GetClientSetting(GlobalSettingsKeys.LastSeenName).RawValue;
            if (string.IsNullOrEmpty(name))
            {
                name = "SRS Client";
            }

            return name;
        }
        set => GlobalSettingsStore.Instance.SetClientSetting(GlobalSettingsKeys.LastSeenName, value, true);
    }

    public VAICOMMessageWrapper InhibitTX { get; set; } = new(); //used to temporarily stop PTT for VAICOM

    public static ClientStateSingleton Instance { get; } = new();

    public int IntercomOffset { get; set; }

    public async Task HandleAsync(TCPClientStatusMessage message, CancellationToken cancellationToken)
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
    }

    public bool ShouldUseLotATCPosition()
    {
        if (!IsLotATCConnected) return false;

        if (IsGameExportConnected)
            if (DcsPlayerRadioInfo.inAircraft)
                return false;

        return true;
    }

    public void ClearPositionsIfExpired()
    {
        //not game or Lotatc - clear it!
        if (!IsLotATCConnected && !IsGameExportConnected)
            PlayerCoaltionLocationMetadata.LngLngPosition = new LatLngPosition();
    }

    public void UpdatePlayerPosition(LatLngPosition latLngPosition)
    {
        PlayerCoaltionLocationMetadata.LngLngPosition = latLngPosition;
        DcsPlayerRadioInfo.latLng = latLngPosition;
    }


    public int ClientsOnFreq(double freq, Modulation modulation)
    {
        if (!SyncedServerSettings.Instance.GetSettingAsBool(ServerSettingsKeys.SHOW_TUNED_COUNT)) return 0;
        var currentClientPos = PlayerCoaltionLocationMetadata;
        var currentUnitId = DcsPlayerRadioInfo.unitId;
        var coalitionSecurity =
            SyncedServerSettings.Instance.GetSettingAsBool(ServerSettingsKeys.COALITION_AUDIO_SECURITY);
        var globalFrequencies = SyncedServerSettings.Instance.GlobalFrequencies;
        var global = globalFrequencies.Contains(freq);
        var count = 0;

        foreach (var client in ConnectedClientsSingleton.Instance.Clients)
            if (!client.Key.Equals(Guid))
                // check that either coalition radio security is disabled OR the coalitions match
                if (global || !coalitionSecurity || client.Value.Coalition == currentClientPos.side)
                {
                    var radioInfo = client.Value.RadioInfo;

                    if (radioInfo != null)
                    {
                        RadioReceivingState radioReceivingState = null;
                        bool decryptable;
                        var receivingRadio = radioInfo.CanHearTransmission(freq,
                            modulation,
                            0,
                            false,
                            currentUnitId,
                            new List<int>(),
                            out radioReceivingState,
                            out decryptable);

                        //only send if we can hear!
                        if (receivingRadio != null) count++;
                    }
                }

        return count;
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

    #region Radio Devices
    public List<int> CurrentlyBlockedRadios()
    {
        var transmitting = new List<int>();
        if (!SyncedServerSettings.Instance.GetSettingAsBool(ServerSettingsKeys.IRL_RADIO_TX)) return transmitting;

        if (!IsPttPressed) return transmitting;

        //Currently transmitting - PTT must be true - figure out if we can hear on those radios

        // Some aircraft (A-10C, C-101...) report -1 when no radio is selected.
        var currentRadio = SelectedRadio;

        if (currentRadio != null
            && (currentRadio.modulation == Modulation.FM
                || currentRadio.modulation == Modulation.SINCGARS
                || currentRadio.modulation == Modulation.AM
                || currentRadio.modulation == Modulation.MIDS
                || currentRadio.modulation == Modulation.HAVEQUICK))
            //only AM and FM block - SATCOM etc dont
            transmitting.Add(DcsPlayerRadioInfo.selected);


        if (DcsPlayerRadioInfo.simultaneousTransmission)
            // Skip intercom
            for (var i = 1; i < 11; i++)
            {
                var radio = DcsPlayerRadioInfo.radios[i];
                if ((radio.modulation == Modulation.FM || radio.modulation == Modulation.SINCGARS ||
                     radio.modulation == Modulation.AM) && radio.simul &&
                    i != DcsPlayerRadioInfo.selected)
                    transmitting.Add(i);
            }

        return transmitting;
    }
    #endregion Radio Devices

    #region PTT
    private long _firstPTTPress; // to delay start PTT time
    private volatile bool _intercomPtt;
    private long _lastPTTPress; // to handle dodgy PTT - release time
    private volatile bool _ptt;
    private long _lastVOXSend;

    public bool IsPttPressed => _ptt || DcsPlayerRadioInfo.ptt;
    public bool IsIntercomPttPressed => _intercomPtt;

    public void UpdatePTTState()
    {
        //inhibit for up to 5 seconds since the last message from VAICOM if active.
        var pttActive = !InhibitTX.InhibitTX || (TimeSpan.FromTicks(DateTime.Now.Ticks - InhibitTX.LastReceivedAt) >= TimeSpan.FromSeconds(5));

        DcsPlayerRadioInfo.UpdatePTT(pttActive && IsPttPressed, pttActive && _intercomPtt);
    }

    public void StartPTTListening()
    {
        _ptt = false;
        _intercomPtt = false;
        InputDeviceManager.Instance.StartPTTListening(PTTHandler);
    }

    public void StopPTTListening()
    {
        InputDeviceManager.Instance.StopListening();
        _ptt = false;
        _intercomPtt = false;
        DcsPlayerRadioInfo.UpdatePTT(_ptt, _intercomPtt);
    }

    //TODO add support for HotMic and Intercom PTT
    //See UDPVoiceHandler in SRS
    public List<DCSRadio> PTTPressed(out int sendingOn, bool voice)
    {
        sendingOn = -1;
        if (InhibitTX.InhibitTX)
        {
            var time = new TimeSpan(DateTime.Now.Ticks - InhibitTX.LastReceivedAt);

            //inhibit for up to 5 seconds since the last message from VAICOM
            if (time.TotalSeconds < 5) return new List<DCSRadio>();
        }

        var radioInfo = DcsPlayerRadioInfo;
        //If its a hot intercom and thats not the currently selected radio
        //this is special logic currently for the gazelle as it has a hot mic, but no way of knowing if you're transmitting from the module itself
        //so we have to figure out what you're transmitting on in SRS
        if ((radioInfo.intercomHotMic
             && radioInfo.selected != 0
             && !IsPttPressed
            //remove restriction on hotmic
            //   && radioInfo.control == DCSPlayerRadioInfo.RadioSwitchControls.IN_COCKPIT
            )
            || IsIntercomPttPressed)
            if (radioInfo.radios[0].modulation == Modulation.INTERCOM)
            {
                var intercom = new List<DCSRadio>();
                intercom.Add(radioInfo.radios[0]);
                sendingOn = 0;

                //check if hot mic ONLY activation
                if (radioInfo.intercomHotMic && voice)
                {
                    //only send on hotmic and voice 
                    //voice is always true is voice detection is disabled
                    //now check for lastHotmicVoice
                    _lastVOXSend = DateTime.Now.Ticks;
                    radioInfo.IntercomVOX = true;
                    return intercom;
                }

                if (radioInfo.intercomHotMic && !voice)
                {
                    var lastVOXSendDiff = new TimeSpan(DateTime.Now.Ticks - _lastVOXSend);
                    if (lastVOXSendDiff.TotalMilliseconds <
                        GlobalSettingsStore.Instance.GetClientSettingInt(GlobalSettingsKeys.VOXMinimumTime)) return intercom;

                    //VOX no longer detected
                    radioInfo.IntercomVOX = false;
                    return new List<DCSRadio>();
                }

                return intercom;
            }

        var transmittingRadios = new List<DCSRadio>();
        if (IsPttPressed)
        {
            // Always add currently selected radio (if valid)
            var currentSelected = DcsPlayerRadioInfo.selected;
            DCSRadio currentlySelectedRadio = null;
            if (currentSelected >= 0
                && currentSelected < DcsPlayerRadioInfo.radios.Length)
            {
                currentlySelectedRadio = DcsPlayerRadioInfo.radios[currentSelected];

                if (currentlySelectedRadio != null && currentlySelectedRadio.modulation !=
                                                   Modulation.DISABLED
                                                   && (currentlySelectedRadio.freq > 100 ||
                                                       currentlySelectedRadio.modulation ==
                                                       Modulation.INTERCOM)
                                                   && currentlySelectedRadio.rxOnly == false)
                {
                    sendingOn = currentSelected;
                    transmittingRadios.Add(currentlySelectedRadio);
                }
            }

            // Add all radios toggled for simultaneous transmission if the global flag has been set
            if (DcsPlayerRadioInfo.simultaneousTransmission)
            {
                //dont transmit on all if the INTERCOM is selected & AWACS
                if (currentSelected == 0 && currentlySelectedRadio.modulation == Modulation.INTERCOM &&
                    DcsPlayerRadioInfo.inAircraft == false)
                {
                    //even if simul transmission is enabled - if we're an AWACS we probably dont want this
                    var intercom = new List<DCSRadio>()
                    {
                        radioInfo.radios[0]
                    };
                    sendingOn = 0;
                    return intercom;
                }

                var i = 0;
                foreach (var radioBase in DcsPlayerRadioInfo.radios)
                {
                    var radio = radioBase;
                    if (radio != null && radio.simul && radio.modulation != Modulation.DISABLED
                        && (radio.freq > 100 || radio.modulation == Modulation.INTERCOM)
                        && radio.rxOnly == false
                        && !transmittingRadios.Contains(radio)
                       ) // Make sure we don't add the selected radio twice
                    {
                        if (sendingOn == -1) sendingOn = i;
                        transmittingRadios.Add(radio);
                    }

                    i++;
                }
            }
        }

        return transmittingRadios;
    }

    private void PTTHandler(List<InputBindState> pressed)
    {
        var radios = DcsPlayerRadioInfo;

        var radioSwitchPtt =
            GlobalSettingsStore.Instance.ProfileSettingsStore.GetClientSettingBool(ProfileSettingsKeys.RadioSwitchIsPTT);
        var radioSwitchPttWhenValid =
            GlobalSettingsStore.Instance.ProfileSettingsStore.GetClientSettingBool(ProfileSettingsKeys
                .RadioSwitchIsPTTOnlyWhenValid);

        //store the current PTT state and radios
        var currentRadioId = radios.selected;
        var currentPtt = _ptt;

        var ptt = false;
        var intercomPtt = false;
        foreach (var inputBindState in pressed)
            if (inputBindState.IsActive)
            {
                //radio switch?
                if ((int)inputBindState.MainDevice.InputBind >= (int)InputBinding.Intercom &&
                    (int)inputBindState.MainDevice.InputBind <= (int)InputBinding.Switch10)
                {
                    //gives you radio id if you minus 100
                    var radioId = (int)inputBindState.MainDevice.InputBind - 100;

                    if (radioId < DcsPlayerRadioInfo.radios.Length)
                    {
                        var clientRadio = DcsPlayerRadioInfo.radios[radioId];

                        if (RadioHelper.SelectRadio(radioId))
                        {
                            //turn on PTT
                            if (radioSwitchPttWhenValid || radioSwitchPtt)
                            {
                                _lastPTTPress = DateTime.Now.Ticks;
                                ptt = true;
                                //Store last release time
                            }
                        }
                        else
                        {
                            //turn on PTT even if not valid radio switch
                            if (radioSwitchPtt)
                            {
                                _lastPTTPress = DateTime.Now.Ticks;
                                ptt = true;
                            }
                        }
                    }
                }
                else if (inputBindState.MainDevice.InputBind == InputBinding.Ptt)
                {
                    _lastPTTPress = DateTime.Now.Ticks;
                    ptt = true;
                }
                else if (inputBindState.MainDevice.InputBind == InputBinding.IntercomPTT)
                {
                    intercomPtt = true;
                }
            }

        /**
     * Handle DELAYING PTT START
     */

        if (!ptt)
            //reset
            _firstPTTPress = -1;

        if (_firstPTTPress == -1 && ptt) _firstPTTPress = DateTime.Now.Ticks;

        if (ptt)
        {
            //should inhibit for a bit
            var startDiff = new TimeSpan(DateTime.Now.Ticks - _firstPTTPress);

            var startInhibit = GlobalSettingsStore.Instance.ProfileSettingsStore
                .GetClientSettingFloat(ProfileSettingsKeys.PTTStartDelay);

            if (startDiff.TotalMilliseconds < startInhibit)
            {
                _ptt = false;
                _lastPTTPress = -1;
                return;
            }
        }

        /**
         * End Handle DELAYING PTT START
         */


        /**
         * Start Handle PTT HOLD after release
         */

        //if length is zero - no keybinds or no PTT pressed set to false
        var diff = new TimeSpan(DateTime.Now.Ticks - _lastPTTPress);

        //Release the PTT ONLY if X ms have passed and we didnt switch radios to handle
        //shitty buttons
        var releaseTime = GlobalSettingsStore.Instance.ProfileSettingsStore
            .GetClientSettingFloat(ProfileSettingsKeys.PTTReleaseDelay);

        if (!ptt
            && releaseTime > 0
            && diff.TotalMilliseconds <= releaseTime
            && currentRadioId == radios.selected)
            ptt = true;

        /**
         * End Handle PTT HOLD after release
         */


        _intercomPtt = intercomPtt;
        _ptt = ptt;

        UpdatePTTState();
    }
    #endregion
}