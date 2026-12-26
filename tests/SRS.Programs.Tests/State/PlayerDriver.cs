using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using SRS.Adapters.DCS;
using SRS.Client.Core;
using SRS.Client.Net;
using SRS.Client.WPF;
using SRS.Client.WPF.Utils;
using SRS.Protocol.Player;
using SRS.Radios.State;
using SRS.Settings;

namespace SRS.Programs.Tests.State;

/// <summary>
///     Everything a test does to one player's radios goes through here, so the tests and their recordings stay the same
///     while the code behind them changes.
/// </summary>
internal sealed class PlayerDriver : IDisposable
{
    private readonly ClientSession _state = TestClient.Session;
    private readonly DCSExport _dcs = new(TestClient.Session);

    public PlayerDriver(string presetsFolder, int dcsPort)
    {
        TestClient.Settings.Update(_ => new ClientSettings { LastPresetsFolder = presetsFolder });
        DCSSettings.In(TestClient.Settings).Update(_ => new DCSSettings
        {
            DCSIncomingPort = 0, DCSOutgoingInfoPort = dcsPort, DCSOutgoingOtherPort = dcsPort
        });
        Profile(_ => new ProfileSettings());
        Server(new Dictionary<string, string>
        {
            ["RADIO_EXPANSION"] = "false", ["ALLOW_RADIO_ENCRYPTION"] = "true", ["SHOW_TUNED_COUNT"] = "true",
            ["COALITION_AUDIO_SECURITY"] = "false", ["EXTERNAL_AWACS_MODE"] = "true", ["SERVER_PRESETS"] = "{}",
            ["GLOBAL_LOBBY_FREQUENCIES"] = "248.22"
        });
        Change(r => r.Reset());
        Change(r => r.unitId = 0);
        Change(r => r.iff = new Transponder());
        _state.Player.Side.Reset();
        _state.Player.LastSent = 0;
        _state.Player.IntercomOffset = 0;
        _state.Player.IsConnected = true;
        _state.Player.ExternalAWACSSelected = false;
        TestClient.Session.Clients.Clear();
        foreach (var channels in TestClient.Presets)
        {
            channels.Clear();
        }

        _state.PlayerChanged += OnPlayerChangedAsync;
        _dcs.Start();
    }

    public void Change(Action<PlayerRadios> change) => _state.Player.Change(change);
    public PlayerRadios Radios => _state.Player.Radios;

    /// <summary>What was sent to the server since the last look.</summary>
    public List<ClientData> Sent { get; } = new();

    public bool MustSend => _state.Player.LastSent == 0;

    public void Dispose()
    {
        _state.PlayerChanged -= OnPlayerChangedAsync;
        _dcs.Dispose();
    }

    private Task OnPlayerChangedAsync(ClientData client, bool full)
    {
        Sent.Add(client);
        return Task.CompletedTask;
    }

    public void Profile(Func<ProfileSettings, ProfileSettings> change)
    {
        TestClient.Settings.Profiles.Update(change);
    }

    public void Server(Dictionary<string, string> settings)
    {
        TestClient.Session.Server.Decode(settings);
    }

    public void Receive(PlayerRadios message)
    {
        _state.UpdateRadiosAsync(message).GetAwaiter().GetResult();
    }

    public void OtherClient(RemoteClient client)
    {
        TestClient.Session.Clients[client.ClientGuid] = client;
    }

    public int ClientsOnFreq(double frequency, Modulation modulation)
    {
        return _state.CountListeners(frequency, modulation);
    }

    public int CurrentSide => _state.Player.Side.side;
    public bool ExternalAWACSSelected => _state.Player.ExternalAWACSSelected;

    public void Side(int side)
    {
        _state.Player.Side.side = side;
    }

    public void Sending(bool sending, int radio)
    {
        _state.Player.Sending = new RadioSendingState
            { IsSending = sending, SendingOn = radio };
    }

    public void ExternalAWACS(bool on)
    {
        _state.Player.RadioSource.Lost();
        _state.Player.ExternalAWACSSelected = on;
    }

    public void ConnectEAM(int side)
    {
        _state.Player.RadioSource.Lost();
        _state.ExternalAWACS.Start(side);
    }

    public void DisconnectEAM()
    {
        _state.ExternalAWACS.Stop();
    }

    public string Channels(int radio)
    {
        var channels = TestClient.Presets[radio - 1];
        return $"{channels.Channels.Count}:{channels.Selected?.Text}";
    }

    public void ReloadChannels(int radio)
    {
        TestClient.Presets[radio - 1].Reload();
    }

    public int Intercom => _state.Player.IntercomOffset;

    // the controls
    public object Frequency(double value, int radio, bool delta, bool mhz) =>
        TestClient.Session.Controls.UpdateRadioFrequency(value, radio, delta, mhz);

    public object Select(int radio) => TestClient.Session.Controls.SelectRadio(radio);
    public void SelectNext() => TestClient.Session.Controls.SelectNextRadio();
    public void SelectPrevious() => TestClient.Session.Controls.SelectPreviousRadio();
    public void ToggleGuard(int radio) => TestClient.Session.Controls.ToggleGuard(radio);
    public void SetGuard(int radio, bool on) => TestClient.Session.Controls.SetGuard(radio, on);
    public void ToggleEncryption(int radio) => TestClient.Session.Controls.ToggleEncryption(radio);
    public void SetKey(int radio, int key) => TestClient.Session.Controls.SetEncryptionKey(radio, key);
    public void KeyUp(int radio) => TestClient.Session.Controls.IncreaseEncryptionKey(radio);
    public void KeyDown(int radio) => TestClient.Session.Controls.DecreaseEncryptionKey(radio);
    public void ChannelUp(int radio) => TestClient.Session.Controls.RadioChannelUp(radio);
    public void ChannelDown(int radio) => TestClient.Session.Controls.RadioChannelDown(radio);
    public void Volume(float volume, int radio) => TestClient.Session.Controls.SetRadioVolume(volume, radio);
    public void VolumeUp(int radio) => TestClient.Session.Controls.RadioVolumeUp(radio);
    public void VolumeDown(int radio) => TestClient.Session.Controls.RadioVolumeDown(radio);
    public void ToggleRetransmit(int radio) => TestClient.Session.Controls.ToggleRetransmit(radio);
    public void SetRetransmit(int radio, bool on) => TestClient.Session.Controls.SetRetransmit(radio, on);
    public void ToggleSimultaneous() => TestClient.Session.Controls.ToggleGlobalSimultaneousTransmission();

    public void SetSimultaneous(bool on) =>
        TestClient.Session.Controls.SetGlobalSimultaneousTransmission(on);

    public void ToggleSimultaneous(int radio) => TestClient.Session.Controls.ToggleSimultaneous(radio);

    public void SetSimultaneous(int radio, bool on) =>
        TestClient.Session.Controls.SetSimultaneous(radio, on);

    public void SetIntercom(int channel) => TestClient.Session.Controls.SetIntercom(channel);
    public object ToggleIdent() => TestClient.Session.Transponder.ToggleIdent();
    public object SetIdent(bool on) => TestClient.Session.Transponder.SetIdent(on);
    public object TogglePower() => TestClient.Session.Transponder.TogglePower();
    public object SetPower(bool on) => TestClient.Session.Transponder.SetPower(on);
    public object ToggleMode4()
    {
        TestClient.Session.Transponder.ToggleMode4();
        return false; // what it said when this was recorded
    }

    public object SetMode4(bool on) => TestClient.Session.Transponder.SetMode4(on);
    public object SetMode1(int code) => TestClient.Session.Transponder.SetMode1(code);
    public object SetMode2(int code) => TestClient.Session.Transponder.SetMode2(code);
    public object SetMode3(int code) => TestClient.Session.Transponder.SetMode3(code);
}