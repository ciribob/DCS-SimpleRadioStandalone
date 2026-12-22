using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.State;

/// <summary>
///     Everything a test does to one player's radios goes through here, so the tests and their recordings stay the same
///     while the code behind them changes.
/// </summary>
internal sealed class PlayerDriver : IDisposable
{
    private readonly ClientSession _state = CurrentClient.Session;
    private readonly DCSExport _dcs = new(CurrentClient.Session);

    public PlayerDriver(string presetsFolder, int dcsPort)
    {
        ClientSettingsStore.Instance.Update(_ => new ClientSettings
        {
            LastPresetsFolder = presetsFolder, DCSIncomingPort = 0, DCSOutgoingInfoPort = dcsPort, DCSOutgoingOtherPort = dcsPort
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
        _state.Player.IsConnected = true;
        _state.Player.ExternalAwacsSelected = false;
        CurrentClient.Session.Clients.Clear();
        foreach (var channels in CurrentClient.Presets)
        {
            channels.Clear();
            channels.SelectedPresetChannel = null;
        }

        _state.PlayerChanged += OnPlayerChangedAsync;
        _dcs.Start();
    }

    public DCSPlayerRadioInfo Radios => _state.Player.Radios;

    /// <summary>What was sent to the server since the last look.</summary>
    public List<SRClientBase> Sent { get; } = new();

    public bool MustSend => _state.Player.LastSent == 0;

    public void Dispose()
    {
        _state.PlayerChanged -= OnPlayerChangedAsync;
        _dcs.Dispose();
    }

    private Task OnPlayerChangedAsync(SRClientBase client, bool full)
    {
        Sent.Add(client);
        return Task.CompletedTask;
    }

    public void Profile(Func<ProfileSettings, ProfileSettings> change)
    {
        ClientSettingsStore.Instance.Profiles.Update(change);
    }

    public void Server(Dictionary<string, string> settings)
    {
        CurrentClient.Session.Server.Decode(settings);
    }

    public void Receive(DCSPlayerRadioInfo message)
    {
        _state.UpdateRadiosAsync(message).GetAwaiter().GetResult();
    }

    public void OtherClient(SRClientBase client)
    {
        CurrentClient.Session.Clients[client.ClientGuid] = client;
    }

    public int ClientsOnFreq(double frequency, Modulation modulation)
    {
        return _state.CountListeners(frequency, modulation);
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
        _state.ExternalAwacs.Start(side);
    }

    public void DisconnectEam()
    {
        _state.ExternalAwacs.Stop();
    }

    public string Channels(int radio)
    {
        var channels = CurrentClient.Presets[radio - 1];
        return $"{channels.PresetChannels.Count}:{channels.SelectedPresetChannel?.Text}";
    }

    public void ReloadChannels(int radio)
    {
        CurrentClient.Presets[radio - 1].Reload();
    }

    public int Intercom => _state.Player.IntercomOffset;

    // the controls
    public object Frequency(double value, int radio, bool delta, bool mhz) =>
        CurrentClient.Session.Controls.UpdateRadioFrequency(value, radio, delta, mhz);

    public object Select(int radio) => CurrentClient.Session.Controls.SelectRadio(radio);
    public void SelectNext() => CurrentClient.Session.Controls.SelectNextRadio();
    public void SelectPrevious() => CurrentClient.Session.Controls.SelectPreviousRadio();
    public void ToggleGuard(int radio) => CurrentClient.Session.Controls.ToggleGuard(radio);
    public void SetGuard(int radio, bool on) => CurrentClient.Session.Controls.SetGuard(radio, on);
    public void ToggleEncryption(int radio) => CurrentClient.Session.Controls.ToggleEncryption(radio);
    public void SetKey(int radio, int key) => CurrentClient.Session.Controls.SetEncryptionKey(radio, key);
    public void KeyUp(int radio) => CurrentClient.Session.Controls.IncreaseEncryptionKey(radio);
    public void KeyDown(int radio) => CurrentClient.Session.Controls.DecreaseEncryptionKey(radio);
    public void ChannelUp(int radio) => CurrentClient.Session.Controls.RadioChannelUp(radio);
    public void ChannelDown(int radio) => CurrentClient.Session.Controls.RadioChannelDown(radio);
    public void Volume(float volume, int radio) => CurrentClient.Session.Controls.SetRadioVolume(volume, radio);
    public void VolumeUp(int radio) => CurrentClient.Session.Controls.RadioVolumeUp((short)radio);
    public void VolumeDown(int radio) => CurrentClient.Session.Controls.RadioVolumeDown((short)radio);
    public void ToggleRetransmit(int radio) => CurrentClient.Session.Controls.ToggleRetransmit(radio);
    public void SetRetransmit(int radio, bool on) => CurrentClient.Session.Controls.SetRetransmit(radio, on);
    public void ToggleSimultaneous() => CurrentClient.Session.Controls.ToggleGlobalSimultaneousTransmission();

    public void SetSimultaneous(bool on) =>
        CurrentClient.Session.Controls.SetGlobalSimultaneousTransmission(on);

    public void ToggleSimultaneous(int radio) => CurrentClient.Session.Controls.ToggleSimultaneous(radio);

    public void SetSimultaneous(int radio, bool on) =>
        CurrentClient.Session.Controls.SetSimultaneous(radio, on);

    public void SetIntercom(int channel) => CurrentClient.Session.Controls.SetIntercom(channel);
    public object ToggleIdent() => CurrentClient.Session.Transponder.ToggleIdent();
    public object SetIdent(bool on) => CurrentClient.Session.Transponder.SetIdent(on);
    public object TogglePower() => CurrentClient.Session.Transponder.TogglePower();
    public object SetPower(bool on) => CurrentClient.Session.Transponder.SetPower(on);
    public object ToggleMode4() => CurrentClient.Session.Transponder.Mode4Toggle();
    public object SetMode4(bool on) => CurrentClient.Session.Transponder.SetMode4(on);
    public object SetMode1(int code) => CurrentClient.Session.Transponder.SetMode1(code);
    public object SetMode2(int code) => CurrentClient.Session.Transponder.SetMode2(code);
    public object SetMode3(int code) => CurrentClient.Session.Transponder.SetMode3(code);
}