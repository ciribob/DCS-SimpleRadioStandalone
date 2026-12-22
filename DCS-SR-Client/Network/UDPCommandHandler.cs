using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network;

public class UDPCommandHandler
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ClientSettingsStore _globalSettings = ClientSettingsStore.Instance;
    private readonly RadioControls _controls;
    private readonly TransponderControls _transponder;
    private volatile bool _stop;
    private UdpClient _udpCommandListener;

    public UDPCommandHandler(RadioControls controls, TransponderControls transponder)
    {
        _controls = controls;
        _transponder = transponder;
    }

    public void Start()
    {
        StartUDPCommandListener();
    }

    private void StartUDPCommandListener()
    {
        Task.Run(async Task () =>
        {
            while (!_stop)
                try
                {
                    var localEp = new IPEndPoint(IPAddress.Any,
                        _globalSettings.Current.CommandListenerPort);
                    _udpCommandListener = new UdpClient(localEp);
                    break;
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex,
                        $"Unable to bind to the UDP Command Listener Socket Port: {_globalSettings.Current.CommandListenerPort}");
                    await Task.Delay(TimeSpan.FromMilliseconds(500));
                }

            while (!_stop)
                try
                {
                    var result = await _udpCommandListener.ReceiveAsync();
                    var bytes = result.Buffer;

                    //Logger.Info("Recevied Message from UDP COMMAND INTERFACE: "+ Encoding.UTF8.GetString(
                    //          bytes, 0, bytes.Length));
                    var message =
                        JsonSerializer.Deserialize<UDPInterfaceCommand>(Encoding.UTF8.GetString(
                            bytes, 0, bytes.Length), new JsonSerializerOptions() { IncludeFields = true, PropertyNameCaseInsensitive = true, });

                    if (message?.Command == UDPInterfaceCommand.UDPCommandType.FREQUENCY_DELTA)
                        _controls.UpdateRadioFrequency(message.Frequency, message.RadioId);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.FREQUENCY_SET)
                        _controls.UpdateRadioFrequency(message.Frequency, message.RadioId, false);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.ACTIVE_RADIO)
                        _controls.SelectRadio(message.RadioId);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.TOGGLE_GUARD)
                        _controls.ToggleGuard(message.RadioId);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.GUARD)
                        _controls.SetGuard(message.RadioId, message.Enabled);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.CHANNEL_UP)
                        _controls.RadioChannelUp(message.RadioId);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.CHANNEL_DOWN)
                        _controls.RadioChannelDown(message.RadioId);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.SET_VOLUME)
                        _controls.SetRadioVolume(message.Volume, message.RadioId);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.TRANSPONDER_POWER)
                        _transponder.SetPower(message.Enabled);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.TRANSPONDER_M1_CODE)
                        _transponder.SetMode1(message.Code);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.TRANSPONDER_M2_CODE)
                        _transponder.SetMode2(message.Code);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.TRANSPONDER_M3_CODE)
                        _transponder.SetMode3(message.Code);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.TRANSPONDER_M4)
                        _transponder.SetMode4(message.Enabled);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.TRANSPONDER_IDENT)
                        _transponder.SetIdent(message.Enabled);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.TOGGLE_RADIO_RETRANSMIT)
                        _controls.ToggleRetransmit(message.RadioId);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.RADIO_RETRANSMIT)
                        _controls.SetRetransmit(message.RadioId, message.Enabled);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.TOGGLE_GLOBAL_SIMULTANEOUS_TRANSMISSION)
                        _controls.ToggleGlobalSimultaneousTransmission();
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.GLOBAL_SIMULTANEOUS_TRANSMISSION)
                        _controls.SetGlobalSimultaneousTransmission(message.Enabled);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.TOGGLE_SIMULTANEOUS_RADIO)
                        _controls.ToggleSimultaneous(message.RadioId);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.SIMULTANEOUS_RADIO)
                        _controls.SetSimultaneous(message.RadioId, message.Enabled);
                    else if (message?.Command == UDPInterfaceCommand.UDPCommandType.INTERCOM_CHANNEL)
                        _controls.SetIntercom(message.RadioId);
                    else
                        Logger.Error("Unknown UDP Command!");
                }
                catch (SocketException e)
                {
                    // SocketException is raised when closing app/disconnecting, ignore so we don't log "irrelevant" exceptions
                    if (!_stop) Logger.Error(e, "SocketException Handling DCS  Message");
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Exception Handling DCS  Message");
                }

            try
            {
                _udpCommandListener.Close();
            }
            catch (Exception e)
            {
                Logger.Error(e, "Exception stoping DCS listener ");
            }
        });
    }

    public void Stop()
    {
        _stop = true;

        try
        {
            _udpCommandListener?.Close();
        }
        catch (Exception)
        {
            //IGNORE
        }
    }
}