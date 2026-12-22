using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NLog;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;

public class DCSRadioSyncHandler : IHandle<EAMConnectedMessage>, IHandle<EAMDisconnectMessage>,
    IHandle<TCPClientStatusMessage>, IHandle<InstructorModeMessage>
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static readonly int RADIO_UPDATE_PING_INTERVAL = 60; //send update regardless of change every X seconds
    private readonly ConnectedClientsSingleton _clients = ConnectedClientsSingleton.Instance;

    private readonly ClientStateSingleton _clientStateSingleton = ClientStateSingleton.Instance;
    private readonly PlayerState _player = ClientStateSingleton.Instance.Player;
    private readonly RadioUpdater _updater;

    private readonly ClientSettingsStore _globalSettings = ClientSettingsStore.Instance;

    private readonly SyncedServerSettings _serverSettings = SyncedServerSettings.Instance;
    private UdpClient _dcsRadioUpdateSender;

    private UdpClient _dcsUdpListener;

    private volatile bool _stop;

    private readonly object _externalAwacsLock = new();
    private Task _externalAwacsLoop = Task.CompletedTask;
    private CancellationTokenSource _externalAwacsStop;
    private DCSRadio[] _awacsRadios;

    public DCSRadioSyncHandler()
    {
        _updater = new RadioUpdater(_player, _clientStateSingleton.Controls, _clientStateSingleton.FixedChannels,
            _globalSettings.Profiles, () => _serverSettings.Current) { NewAircraft = AnnounceNewAircraftAsync };
    }

    private async Task AnnounceNewAircraftAsync(DCSPlayerRadioInfo message)
    {
        if (_globalSettings.Current.AutoSelectProfile)
            await EventBus.Instance.PublishOnUIThreadAsync(new NewUnitEnteredMessage
                { Unit = message.unit, Seat = message.seat });
    }

    public Task HandleAsync(EAMConnectedMessage message, CancellationToken cancellationToken)
    {
        StartExternalAWACSModeLoop(message.ClientCoalition);
        return Task.CompletedTask;
    }

    public Task HandleAsync(EAMDisconnectMessage message, CancellationToken cancellationToken)
    {
        StopExternalAWACSModeLoop();
        return Task.CompletedTask;
    }

    public Task HandleAsync(TCPClientStatusMessage message, CancellationToken cancellationToken)
    {
        if (!message.Connected)
        {
            StopExternalAWACSModeLoop();
        }

        return Task.CompletedTask;
    }

    public void Start()
    {
        EventBus.Instance.SubscribeOnUIThread(this);

        //reset last sent
        _clientStateSingleton.Player.LastSent = 0;

        Task.Run(async Task () =>
        {
            while (!_stop)
                try
                {
                    var localEp = new IPEndPoint(IPAddress.Any,
                        _globalSettings.Current.DCSIncomingPort);
                    _dcsUdpListener = new UdpClient(localEp);
                    break;
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex,
                        $"Unable to bind to the DCS Export Listener Socket Port: {_globalSettings.Current.DCSIncomingPort}");
                    await Task.Delay(TimeSpan.FromMilliseconds(500));
                }

            while (!_stop)
                try
                {
                    var result = await _dcsUdpListener.ReceiveAsync();
                    var bytes = result.Buffer;
                    var groupEp = result.RemoteEndPoint;
                    var str = Encoding.UTF8.GetString(
                        bytes, 0, bytes.Length).Trim();

                    var message =
                        JsonSerializer.Deserialize<DCSPlayerRadioInfo>(str, Json);

                    Logger.Debug($"Recevied Message from DCS {str}");

                    if (!string.IsNullOrWhiteSpace(message.name) && message.name != "Unknown" &&
                        message.name != _clientStateSingleton.LastSeenName)
                        _clientStateSingleton.LastSeenName = message.name;

                    _clientStateSingleton.Player.GameExportLastReceived = Common.MonotonicClock.Ticks;

                    //Ignore DCS if we're in EAM mode
                    if (!_clientStateSingleton.Player.ExternalAwacsSelected)
                    {
                        //sync with others
                        //Radio info is marked as Stale for FC3 aircraft after every frequency change
                        await ProcessRadioInfoAsync(message);
                    }
                }
                catch (SocketException e)
                {
                    // SocketException is raised when closing app/disconnecting, ignore so we don't log "irrelevant" exceptions
                    if (!_stop) Logger.Error(e, "SocketException Handling DCS Message");
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Exception Handling DCS Message");
                }

            try
            {
                _dcsUdpListener.Close();
            }
            catch (Exception e)
            {
                Logger.Error(e, "Exception stopping DCS listener ");
            }
        });
    }


    public async Task ProcessRadioInfoAsync(DCSPlayerRadioInfo message)
    {
        // determine if its changed by comparing old to new
        var update = await _updater.UpdateAsync(message);

        //send to DCS UI
        await SendRadioUpdateToDCSAsync();

        Logger.Debug("Update sent to DCS");

        var diff = new TimeSpan(Common.MonotonicClock.Ticks - _clientStateSingleton.Player.LastSent);

        if (update
            || _clientStateSingleton.Player.LastSent < 1
            || diff.TotalSeconds > RADIO_UPDATE_PING_INTERVAL)
        {
            Logger.Debug("Sending Radio Info To Server - Update");
            _clientStateSingleton.Player.LastSent = Common.MonotonicClock.Ticks;

            //TODO do this through the singleton so its not a mess
            //Full Update send over TCP
            await EventBus.Instance.PublishOnCurrentThreadAsync(new UnitUpdateMessage()
            {
                FullUpdate = true,
                UnitUpdate = new SRClientBase()
                {
                    RadioInfo = _clientStateSingleton.DcsPlayerRadioInfo.ConvertToRadioBase(),
                    ClientGuid = _clientStateSingleton.ShortGUID,
                    Coalition = _clientStateSingleton.Player.Side.side,
                    LatLngPosition = _clientStateSingleton.Player.Side.LngLngPosition,
                    Seat = _clientStateSingleton.Player.Side.seat,
                    Name = _clientStateSingleton.LastSeenName,
                    AllowRecord = _globalSettings.Current.AllowRecording,
                    DISEntityId = _globalSettings.Current.DisEntityId
                }
            });
        }
    }

    //send updated radio info back to DCS for ingame GUI
    private async Task SendRadioUpdateToDCSAsync()
    {
        if (_dcsRadioUpdateSender == null) _dcsRadioUpdateSender = new UdpClient();

        try
        {
            var tunedClients = new int[11];

            if (_clientStateSingleton.IsConnected
                && _clientStateSingleton.DcsPlayerRadioInfo != null
                && _clientStateSingleton.DcsPlayerRadioInfo.IsCurrent())
                for (var i = 0; i < tunedClients.Length; i++)
                {
                    var clientRadio = _clientStateSingleton.DcsPlayerRadioInfo.radios[i];

                    if (clientRadio.modulation != Modulation.DISABLED)
                        tunedClients[i] =
                            _clientStateSingleton.ClientsOnFreq(clientRadio.freq, clientRadio.modulation);
                }

            //get currently transmitting or receiving
            var combinedState = new CombinedRadioState
            {
                RadioInfo = _clientStateSingleton.DcsPlayerRadioInfo,
                RadioSendingState = _clientStateSingleton.RadioSendingState,
                RadioReceivingState = _clientStateSingleton.RadioReceivingState,
                ClientCountConnected = _clients.Total,
                TunedClients = tunedClients
            };

            var message = JsonSerializer.Serialize(combinedState, Json) + "\n";

            var byteData =
                Encoding.UTF8.GetBytes(message);

            //Logger.Info("Sending Update over UDP 7080 DCS - 7082 Flight Panels: \n"+message);

            await _dcsRadioUpdateSender.SendAsync(byteData, byteData.Length,
                new IPEndPoint(IPAddress.Parse("127.0.0.1"),
                    _globalSettings.Current.DCSOutgoingInfoPort)); //send to DCS
            await _dcsRadioUpdateSender.SendAsync(byteData, byteData.Length,
                new IPEndPoint(IPAddress.Parse("127.0.0.1"),
                    _globalSettings.Current.DCSOutgoingOtherPort)); // send to Flight Control Panels
        }
        catch (ObjectDisposedException) when (_stop)
        {
            // Eat, we're stopping.
        }
        catch (Exception e) when (!_stop)
        {
            Logger.Error(e, "Exception Sending DCS Radio Update Message");
        }
    }

    public void Stop()
    {
        EventBus.Instance.Unsubscribe(this);
        StopExternalAWACSModeLoop();
        _stop = true;
        try
        {
            _dcsUdpListener?.Close();
        }
        catch (Exception)
        {
        }

        try
        {
            _dcsRadioUpdateSender?.Close();
        }
        catch (Exception)
        {
            //IGNORE
        }

        _clientStateSingleton.Player.GameExportLastReceived = -1;
    }


    private void StartExternalAWACSModeLoop(int coalition)
    {
        lock (_externalAwacsLock)
        {
            _externalAwacsStop?.Cancel();
            var stop = _externalAwacsStop = new CancellationTokenSource();

            _awacsRadios = ExternalAwacsRadios.Load(_globalSettings.Current.LastPresetsFolder,
                _globalSettings.Profiles.Current.AllowServerEamRadioPreset ? _serverSettings.CustomEAMRadios : null);
            _player.ExternalAwacsSelected = true;

            // Force an immediate update of radio information
            _player.SendSoon();
            _player.Radios.LastUpdate = Common.MonotonicClock.Ticks;

            // one at a time: an earlier connection clears its radios before this one sets them
            var previous = _externalAwacsLoop;
            _externalAwacsLoop = Task.Run(() => RunExternalAWACSModeAsync(previous, coalition, stop.Token));
        }
    }

    private async Task RunExternalAWACSModeAsync(Task previous, int coalition, CancellationToken stop)
    {
        await previous;
        Logger.Debug("Starting external AWACS mode loop");

        _player.IntercomOffset = 1;
        while (!stop.IsCancellationRequested)
        {
            _player.Side.side = coalition;

            // we want at most a 200ms delay between updates, make sure the delay task starts early.
            var delayTask = Task.Delay(TimeSpan.FromMilliseconds(200), stop);
            await TryProcessRadioInfoAsync(new DCSPlayerRadioInfo
            {
                LastUpdate = 0,
                control = DCSPlayerRadioInfo.RadioSwitchControls.HOTAS,
                name = _clientStateSingleton.LastSeenName,
                ptt = false,
                radios = _awacsRadios,
                selected = 1,
                latLng = new LatLngPosition { lat = 0, lng = 0, alt = 0 },
                simultaneousTransmission = false,
                simultaneousTransmissionControl =
                    DCSPlayerRadioInfo.SimultaneousTransmissionControl.ENABLED_INTERNAL_SRS_CONTROLS,
                unit = "EAM",
                //TODO set this to the same for intercom
                unitId = (uint)(DCSPlayerRadioInfo.UnitIdOffset + _player.IntercomOffset),
                inAircraft = false
            });

            await delayTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        var radio = new DCSPlayerRadioInfo();
        radio.Reset();
        await TryProcessRadioInfoAsync(radio);
        _player.IntercomOffset = 1;

        Logger.Debug("Stopping external AWACS mode loop");
    }

    private async Task TryProcessRadioInfoAsync(DCSPlayerRadioInfo message)
    {
        try
        {
            await ProcessRadioInfoAsync(message);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Exception updating the external AWACS radios");
        }
    }

    public void StopExternalAWACSModeLoop()
    {
        lock (_externalAwacsLock)
        {
            _player.ExternalAwacsSelected = false;
            _externalAwacsStop?.Cancel();
        }
    }

    public async Task HandleAsync(InstructorModeMessage message, CancellationToken cancellationToken)
    {
        if (_awacsRadios != null && _awacsRadios.Length > message.RadioId)
        {
            _awacsRadios[message.RadioId] = message.Radio.DeepClone();

            _player.SendSoon();
        }
    }
}