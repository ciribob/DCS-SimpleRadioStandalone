using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.State;

/// <summary>
///     Everything a test does to one player's radios goes through here, so the tests and their recordings stay the same
///     while the code behind them changes.
/// </summary>
internal sealed class PlayerDriver : IHandle<UnitUpdateMessage>, IDisposable
{
    private readonly DCSRadioSyncHandler _sync = new();
    private readonly ClientStateSingleton _state = ClientStateSingleton.Instance;

    public PlayerDriver(string presetsFolder, int dcsPort)
    {
        ClientSettingsStore.Instance.Update(_ => new ClientSettings
        {
            LastPresetsFolder = presetsFolder, DCSOutgoingInfoPort = dcsPort, DCSOutgoingOtherPort = dcsPort
        });
        Profile(_ => new ProfileSettings());
        Server(new Dictionary<string, string>
        {
            ["RADIO_EXPANSION"] = "false", ["ALLOW_RADIO_ENCRYPTION"] = "true", ["SHOW_TUNED_COUNT"] = "true",
            ["COALITION_AUDIO_SECURITY"] = "false", ["EXTERNAL_AWACS_MODE"] = "true", ["SERVER_PRESETS"] = "{}",
            ["GLOBAL_LOBBY_FREQUENCIES"] = "248.22"
        });
        Radios.Reset();
        Radios.unitId = 0;
        Radios.iff = new Transponder();
        _state.Player.Side.Reset();
        _state.Player.LastSent = 0;
        _state.Player.IntercomOffset = 0;
        _state.IsConnected = true;
        _state.Player.ExternalAwacsSelected = false;
        ConnectedClientsSingleton.Instance.Clear();
        foreach (var channels in _state.FixedChannels)
        {
            channels.Clear();
            channels.SelectedPresetChannel = null;
        }

        EventBus.Instance.SubscribeOnPublishedThread(this);
    }

    public DCSPlayerRadioInfo Radios => _state.DcsPlayerRadioInfo;

    /// <summary>What was sent to the server since the last look.</summary>
    public List<SRClientBase> Sent { get; } = new();

    public bool MustSend => _state.Player.LastSent == 0;

    public void Dispose()
    {
        EventBus.Instance.Unsubscribe(this);
    }

    public Task HandleAsync(UnitUpdateMessage message, CancellationToken cancellationToken)
    {
        Sent.Add(message.UnitUpdate);
        return Task.CompletedTask;
    }

    public void Profile(Func<ProfileSettings, ProfileSettings> change)
    {
        ClientSettingsStore.Instance.Profiles.Update(change);
    }

    public void Server(Dictionary<string, string> settings)
    {
        SyncedServerSettings.Instance.Decode(settings);
    }

    public void Receive(DCSPlayerRadioInfo message)
    {
        _sync.ProcessRadioInfoAsync(message).GetAwaiter().GetResult();
    }

    public void OtherClient(SRClientBase client)
    {
        ConnectedClientsSingleton.Instance[client.ClientGuid] = client;
    }

    public int ClientsOnFreq(double frequency, Modulation modulation)
    {
        return _state.ClientsOnFreq(frequency, modulation);
    }

    public int CurrentSide => _state.Player.Side.side;
    public bool ExternalAwacsSelected => _state.Player.ExternalAwacsSelected;

    public void Side(int side)
    {
        _state.Player.Side.side = side;
    }

    public void Sending(bool sending, int radio)
    {
        _state.Player.Sending = new Client.Network.Models.RadioSendingState
            { IsSending = sending, SendingOn = radio };
    }

    public void ExternalAwacs(bool on)
    {
        _state.Player.GameExportLastReceived = 0;
        _state.Player.ExternalAwacsSelected = on;
    }

    public void ConnectEam(int side)
    {
        _state.Player.GameExportLastReceived = 0;
        _sync.HandleAsync(new EAMConnectedMessage(side), default).GetAwaiter().GetResult();
    }

    public void DisconnectEam()
    {
        _sync.HandleAsync(new EAMDisconnectMessage(), default).GetAwaiter().GetResult();
    }

    public string Channels(int radio)
    {
        var channels = _state.FixedChannels[radio - 1];
        return $"{channels.PresetChannels.Count}:{channels.SelectedPresetChannel?.Text}";
    }

    public void ReloadChannels(int radio)
    {
        _state.FixedChannels[radio - 1].Reload();
    }

    public int Intercom => _state.Player.IntercomOffset;

    // the controls
    public object Frequency(double value, int radio, bool delta, bool mhz) =>
        ClientStateSingleton.Instance.Controls.UpdateRadioFrequency(value, radio, delta, mhz);

    public object Select(int radio) => ClientStateSingleton.Instance.Controls.SelectRadio(radio);
    public void SelectNext() => ClientStateSingleton.Instance.Controls.SelectNextRadio();
    public void SelectPrevious() => ClientStateSingleton.Instance.Controls.SelectPreviousRadio();
    public void ToggleGuard(int radio) => ClientStateSingleton.Instance.Controls.ToggleGuard(radio);
    public void SetGuard(int radio, bool on) => ClientStateSingleton.Instance.Controls.SetGuard(radio, on);
    public void ToggleEncryption(int radio) => ClientStateSingleton.Instance.Controls.ToggleEncryption(radio);
    public void SetKey(int radio, int key) => ClientStateSingleton.Instance.Controls.SetEncryptionKey(radio, key);
    public void KeyUp(int radio) => ClientStateSingleton.Instance.Controls.IncreaseEncryptionKey(radio);
    public void KeyDown(int radio) => ClientStateSingleton.Instance.Controls.DecreaseEncryptionKey(radio);
    public void ChannelUp(int radio) => ClientStateSingleton.Instance.Controls.RadioChannelUp(radio);
    public void ChannelDown(int radio) => ClientStateSingleton.Instance.Controls.RadioChannelDown(radio);
    public void Volume(float volume, int radio) => ClientStateSingleton.Instance.Controls.SetRadioVolume(volume, radio);
    public void VolumeUp(int radio) => ClientStateSingleton.Instance.Controls.RadioVolumeUp((short)radio);
    public void VolumeDown(int radio) => ClientStateSingleton.Instance.Controls.RadioVolumeDown((short)radio);
    public void ToggleRetransmit(int radio) => ClientStateSingleton.Instance.Controls.ToggleRetransmit(radio);
    public void SetRetransmit(int radio, bool on) => ClientStateSingleton.Instance.Controls.SetRetransmit(radio, on);
    public void ToggleSimultaneous() => ClientStateSingleton.Instance.Controls.ToggleGlobalSimultaneousTransmission();

    public void SetSimultaneous(bool on) =>
        ClientStateSingleton.Instance.Controls.SetGlobalSimultaneousTransmission(on);

    public void ToggleSimultaneous(int radio) => ClientStateSingleton.Instance.Controls.ToggleSimultaneous(radio);

    public void SetSimultaneous(int radio, bool on) =>
        ClientStateSingleton.Instance.Controls.SetSimultaneous(radio, on);

    public void SetIntercom(int channel) => ClientStateSingleton.Instance.Controls.SetIntercom(channel);
    public object ToggleIdent() => ClientStateSingleton.Instance.Transponder.ToggleIdent();
    public object SetIdent(bool on) => ClientStateSingleton.Instance.Transponder.SetIdent(on);
    public object TogglePower() => ClientStateSingleton.Instance.Transponder.TogglePower();
    public object SetPower(bool on) => ClientStateSingleton.Instance.Transponder.SetPower(on);
    public object ToggleMode4() => ClientStateSingleton.Instance.Transponder.Mode4Toggle();
    public object SetMode4(bool on) => ClientStateSingleton.Instance.Transponder.SetMode4(on);
    public object SetMode1(int code) => ClientStateSingleton.Instance.Transponder.SetMode1(code);
    public object SetMode2(int code) => ClientStateSingleton.Instance.Transponder.SetMode2(code);
    public object SetMode3(int code) => ClientStateSingleton.Instance.Transponder.SetMode3(code);
}