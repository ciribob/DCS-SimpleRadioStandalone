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
        _state.PlayerCoaltionLocationMetadata.Reset();
        _state.LastSent = 0;
        _state.IntercomOffset = 0;
        _state.IsConnected = true;
        _state.ExternalAWACSModelSelected = false;
        ConnectedClientsSingleton.Instance.Clear();
        foreach (var channels in _state.FixedChannels) channels.Clear();
        EventBus.Instance.SubscribeOnPublishedThread(this);
    }

    public DCSPlayerRadioInfo Radios => _state.DcsPlayerRadioInfo;

    /// <summary>What was sent to the server since the last look.</summary>
    public List<SRClientBase> Sent { get; } = new();

    public bool MustSend => _state.LastSent == 0;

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

    public void Side(int side)
    {
        _state.PlayerCoaltionLocationMetadata.side = side;
    }

    public void Sending(bool sending, int radio)
    {
        _state.RadioSendingState = new Client.Network.Models.RadioSendingState
            { IsSending = sending, SendingOn = radio };
    }

    public void ExternalAwacs(bool on)
    {
        _state.DcsExportLastReceived = 0;
        _state.ExternalAWACSModelSelected = on;
    }

    public void ConnectEam(int side)
    {
        _state.DcsExportLastReceived = 0;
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

    public int Intercom => _state.IntercomOffset;

    // the controls
    public object Frequency(double value, int radio, bool delta, bool mhz) => RadioHelper.UpdateRadioFrequency(value, radio, delta, mhz);
    public object Select(int radio) => RadioHelper.SelectRadio(radio);
    public void SelectNext() => RadioHelper.SelectNextRadio();
    public void SelectPrevious() => RadioHelper.SelectPreviousRadio();
    public void ToggleGuard(int radio) => RadioHelper.ToggleGuard(radio);
    public void SetGuard(int radio, bool on) => RadioHelper.SetGuard(radio, on);
    public void ToggleEncryption(int radio) => RadioHelper.ToggleEncryption(radio);
    public void SetKey(int radio, int key) => RadioHelper.SetEncryptionKey(radio, key);
    public void KeyUp(int radio) => RadioHelper.IncreaseEncryptionKey(radio);
    public void KeyDown(int radio) => RadioHelper.DecreaseEncryptionKey(radio);
    public void ChannelUp(int radio) => RadioHelper.RadioChannelUp(radio);
    public void ChannelDown(int radio) => RadioHelper.RadioChannelDown(radio);
    public void Volume(float volume, int radio) => RadioHelper.SetRadioVolume(volume, radio);
    public void VolumeUp(int radio) => RadioHelper.RadioVolumeUp((short)radio);
    public void VolumeDown(int radio) => RadioHelper.RadioVolumeDown((short)radio);
    public void ToggleRetransmit(int radio) => RadioHelper.ToggleRetransmit(radio);
    public void SetRetransmit(int radio, bool on) => RadioHelper.SetRetransmit(radio, on);
    public void ToggleSimultaneous() => RadioHelper.ToggleGlobalSimultaneousTransmission();
    public void SetSimultaneous(bool on) => RadioHelper.SetGlobalSimultaneousTransmission(on);
    public void ToggleSimultaneous(int radio) => RadioHelper.ToggleSimultaneous(radio);
    public void SetSimultaneous(int radio, bool on) => RadioHelper.SetSimultaneous(radio, on);
    public void SetIntercom(int channel) => RadioHelper.SetIntercom(channel);
    public object ToggleIdent() => TransponderHelper.ToggleIdent();
    public object SetIdent(bool on) => TransponderHelper.SetIdent(on);
    public object TogglePower() => TransponderHelper.TogglePower();
    public object SetPower(bool on) => TransponderHelper.SetPower(on);
    public object ToggleMode4() => TransponderHelper.Mode4Toggle();
    public object SetMode4(bool on) => TransponderHelper.SetMode4(on);
    public object SetMode1(int code) => TransponderHelper.SetMode1(code);
    public object SetMode2(int code) => TransponderHelper.SetMode2(code);
    public object SetMode3(int code) => TransponderHelper.SetMode3(code);
}
