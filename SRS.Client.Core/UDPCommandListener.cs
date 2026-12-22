using System.Text.Json;
using System.Threading.Tasks;
using NLog;
using Command = Ciribob.DCS.SimpleRadio.Standalone.Client.UDPInterfaceCommand.UDPCommandType;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>Lets other programs, such as button boxes, work the radios.</summary>
public sealed class UDPCommandListener : IGameAdapter
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly JsonSerializerOptions Json = new()
        { IncludeFields = true, PropertyNameCaseInsensitive = true };

    private readonly RadioControls _controls;
    private readonly UDPListener _listener;
    private readonly TransponderControls _transponder;

    public UDPCommandListener(ClientSession session)
    {
        _controls = session.Controls;
        _transponder = session.Transponder;
        _listener = new UDPListener("a command program", () => session.Settings.Current.CommandListenerPort,
            ReceiveAsync);
    }

    public void Start()
    {
        _listener.Start();
    }

    public void Dispose()
    {
        _listener.Dispose();
    }

    private Task ReceiveAsync(string json)
    {
        var message = JsonSerializer.Deserialize<UDPInterfaceCommand>(json, Json);
        switch (message?.Command)
        {
            case Command.FREQUENCY_DELTA: _controls.UpdateRadioFrequency(message.Frequency, message.RadioId); break;
            case Command.FREQUENCY_SET:
                _controls.UpdateRadioFrequency(message.Frequency, message.RadioId, false); break;
            case Command.ACTIVE_RADIO: _controls.SelectRadio(message.RadioId); break;
            case Command.TOGGLE_GUARD: _controls.ToggleGuard(message.RadioId); break;
            case Command.GUARD: _controls.SetGuard(message.RadioId, message.Enabled); break;
            case Command.CHANNEL_UP: _controls.RadioChannelUp(message.RadioId); break;
            case Command.CHANNEL_DOWN: _controls.RadioChannelDown(message.RadioId); break;
            case Command.SET_VOLUME: _controls.SetRadioVolume(message.Volume, message.RadioId); break;
            case Command.TRANSPONDER_POWER: _transponder.SetPower(message.Enabled); break;
            case Command.TRANSPONDER_M1_CODE: _transponder.SetMode1(message.Code); break;
            case Command.TRANSPONDER_M2_CODE: _transponder.SetMode2(message.Code); break;
            case Command.TRANSPONDER_M3_CODE: _transponder.SetMode3(message.Code); break;
            case Command.TRANSPONDER_M4: _transponder.SetMode4(message.Enabled); break;
            case Command.TRANSPONDER_IDENT: _transponder.SetIdent(message.Enabled); break;
            case Command.TOGGLE_RADIO_RETRANSMIT: _controls.ToggleRetransmit(message.RadioId); break;
            case Command.RADIO_RETRANSMIT: _controls.SetRetransmit(message.RadioId, message.Enabled); break;
            case Command.TOGGLE_GLOBAL_SIMULTANEOUS_TRANSMISSION:
                _controls.ToggleGlobalSimultaneousTransmission(); break;
            case Command.GLOBAL_SIMULTANEOUS_TRANSMISSION:
                _controls.SetGlobalSimultaneousTransmission(message.Enabled); break;
            case Command.TOGGLE_SIMULTANEOUS_RADIO: _controls.ToggleSimultaneous(message.RadioId); break;
            case Command.SIMULTANEOUS_RADIO: _controls.SetSimultaneous(message.RadioId, message.Enabled); break;
            case Command.INTERCOM_CHANNEL: _controls.SetIntercom(message.RadioId); break;
            default: Logger.Error("Unknown UDP Command!"); break;
        }

        return Task.CompletedTask;
    }
}