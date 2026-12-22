using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>
///     Brings a player's radios in line with what the game (or External AWACS mode) reports, keeping what the user
///     controls in SRS.
/// </summary>
public sealed class RadioUpdater
{
    private static readonly TimeSpan IdentDuration = TimeSpan.FromSeconds(40);
    private readonly RadioControls _controls;
    private readonly PlayerState _player;
    private readonly IReadOnlyList<IRadioPresets> _presets;
    private readonly ISettingsStore<ProfileSettings> _profile;
    private readonly Func<ServerSettings> _server;
    private long _identStart;

    public RadioUpdater(PlayerState player, RadioControls controls, IReadOnlyList<IRadioPresets> presets,
        ISettingsStore<ProfileSettings> profile, Func<ServerSettings> server)
    {
        _player = player;
        _controls = controls;
        _presets = presets;
        _profile = profile;
        _server = server;
    }

    /// <summary>
    ///     Called when the player has a different aircraft or seat, before its radios are set up, so that a profile
    ///     selected here already applies to them.
    /// </summary>
    public Func<DCSPlayerRadioInfo, Task> NewAircraft { get; init; } = _ => Task.CompletedTask;

    /// <returns>Whether anything changed that the server should know.</returns>
    public async Task<bool> UpdateAsync(DCSPlayerRadioInfo message)
    {
        var radios = _player.Radios;
        var before = radios.DeepClone();
        var expansion = _server().RadioExpansion && !_profile.Current.DisableExpansionRadios;

        radios.name = message.name;
        radios.inAircraft = message.inAircraft;
        radios.intercomHotMic = message.intercomHotMic;
        radios.capabilities = message.capabilities;
        radios.ambient = message.ambient;
        radios.control = _profile.Current.AlwaysAllowHotasControls
            ? DCSPlayerRadioInfo.RadioSwitchControls.HOTAS
            : message.control;
        radios.simultaneousTransmissionControl = message.simultaneousTransmissionControl;

        if (!_player.ShouldUseLotATCPosition()) _player.UpdatePosition(message.latLng);

        var newUnit = radios.unitId != message.unitId;
        var newAircraft = newUnit || radios.seat != message.seat || radios.unit != message.unit || !radios.IsCurrent();
        radios.unit = message.unit;
        radios.unitId = message.unitId;
        radios.seat = message.seat;

        if (newAircraft)
        {
            await NewAircraft(message);
            radios.iff = message.iff;
        }

        if (newUnit || radios.control == DCSPlayerRadioInfo.RadioSwitchControls.IN_COCKPIT)
            radios.selected = message.selected;

        var simultaneous = false;
        for (var i = 0; i < radios.radios.Length; i++)
        {
            var radio = radios.radios[i];
            var update = i < message.radios.Length ? message.radios[i] : null;
            if (update == null || update.modulation == Modulation.DISABLED || (update.expansion && !expansion))
            {
                Disable(radio);
                continue;
            }

            simultaneous |= update.simul;
            UpdateRadio(radio, update, newAircraft, newUnit);
            if (newAircraft && i > 0) LoadPresets(i, radio);
        }

        if (SimultaneousIsUpToGame(radios)) radios.simultaneousTransmission = simultaneous;

        // PTT last
        radios.ptt = _profile.Current.AllowDCSPtt && message.ptt;

        UpdateTransponder(radios, message.iff);
        radios.LastUpdate = MonotonicClock.Ticks;
        return !before.Equals(radios);
    }

    private static bool SimultaneousIsUpToGame(DCSPlayerRadioInfo radios)
    {
        return radios.simultaneousTransmissionControl ==
               DCSPlayerRadioInfo.SimultaneousTransmissionControl.EXTERNAL_DCS_CONTROL;
    }

    private static void Disable(DCSRadio radio)
    {
        radio.freq = 1;
        radio.freqMin = 1;
        radio.freqMax = 1;
        radio.secFreq = 0;
        radio.retransmit = false;
        radio.modulation = Modulation.DISABLED;
        radio.name = "No Radio";
        radio.rxOnly = false;
        radio.IntercomUnitId = 0;

        radio.freqMode = DCSRadio.FreqMode.COCKPIT;
        radio.guardFreqMode = DCSRadio.FreqMode.COCKPIT;
        radio.encMode = DCSRadio.EncryptionMode.NO_ENCRYPTION;
        radio.volMode = DCSRadio.VolumeMode.COCKPIT;
        radio.rtMode = DCSRadio.RetransmitMode.DISABLED;
    }

    private void UpdateRadio(DCSRadio radio, DCSRadio update, bool newAircraft, bool newUnit)
    {
        radio.name = update.name;
        radio.model = update.model;
        radio.modulation = update.modulation;
        radio.rxOnly = update.rxOnly;
        if (radio.modulation == Modulation.INTERCOM) radio.IntercomUnitId = update.IntercomUnitId;
        if (SimultaneousIsUpToGame(_player.Radios)) radio.simul = update.simul;

        UpdateFrequency(radio, update, newAircraft, newUnit);
        UpdateEncryption(radio, update, newUnit);

        radio.volMode = update.volMode;
        if (update.volMode == DCSRadio.VolumeMode.COCKPIT || newUnit) radio.volume = update.volume;

        radio.rtMode = update.rtMode;
        if (update.rtMode == DCSRadio.RetransmitMode.COCKPIT) radio.retransmit = update.retransmit;
        else if (update.rtMode == DCSRadio.RetransmitMode.DISABLED) radio.retransmit = false;
    }

    private static void UpdateFrequency(DCSRadio radio, DCSRadio update, bool newAircraft, bool newUnit)
    {
        radio.freqMin = update.freqMin;
        radio.freqMax = update.freqMax;
        radio.freqMode = update.freqMode;
        radio.guardFreqMode = update.guardFreqMode;

        var fromGame = update.freqMode == DCSRadio.FreqMode.COCKPIT || newUnit;
        if (fromGame)
        {
            radio.freq = update.freq;
            radio.channel = update.channel;
        }
        else if (radio.freq > radio.freqMax)
        {
            radio.freq = radio.freqMax;
        }
        else if (radio.freq < radio.freqMin)
        {
            radio.freq = radio.freqMin;
        }

        // a guard frequency of 0 means the user switched it off; anything else is replaced by the real one
        if (fromGame && update.guardFreqMode == DCSRadio.FreqMode.COCKPIT) radio.secFreq = update.secFreq;
        else if (fromGame && newAircraft) radio.secFreq = 0;
        else if (radio.secFreq != 0) radio.secFreq = update.secFreq;
    }

    private void UpdateEncryption(DCSRadio radio, DCSRadio update, bool newUnit)
    {
        radio.encMode = _server().RadioEncryptionAllowed ? update.encMode : DCSRadio.EncryptionMode.NO_ENCRYPTION;
        if (newUnit)
        {
            radio.enc = false;
            radio.encKey = 0;
        }

        if (update.encMode == DCSRadio.EncryptionMode.ENCRYPTION_JUST_OVERLAY)
        {
            if (radio.encKey == 0) radio.encKey = 1;
        }
        else if (radio.encMode == DCSRadio.EncryptionMode.ENCRYPTION_COCKPIT_TOGGLE_OVERLAY_CODE)
        {
            radio.enc = update.enc;
            if (radio.encKey == 0) radio.encKey = 1;
        }
        else if (radio.encMode == DCSRadio.EncryptionMode.ENCRYPTION_FULL)
        {
            radio.enc = update.enc;
            radio.encKey = update.encKey;
        }
        else
        {
            radio.enc = false;
            radio.encKey = 0;
        }
    }

    private void LoadPresets(int radioId, DCSRadio radio)
    {
        var presets = _presets[radioId - 1];
        if (radio.freqMode != DCSRadio.FreqMode.OVERLAY)
        {
            presets.Clear();
            return;
        }

        presets.Load(radio.freqMin, radio.freqMax);
        var channel = radio.channel;
        radio.channel = -1;

        if (_profile.Current.AutoSelectPresetChannel)
        {
            _controls.RadioChannelUp(radioId);
        }
        else if (_player.ExternalAwacsConnected && channel > 0 && channel <= presets.Channels.Count)
        {
            // the channel from the External AWACS radio file
            presets.SelectedPresetChannel = presets.Channels[channel - 1];
            _controls.SelectRadioChannel(presets.SelectedPresetChannel, radioId);
        }
    }

    private void UpdateTransponder(DCSPlayerRadioInfo radios, Transponder update)
    {
        if (_profile.Current.AlwaysAllowTransponderOverlay && update.control != Transponder.IFFControlMode.DISABLED)
            radios.iff.control = Transponder.IFFControlMode.OVERLAY;
        else if (update.control == Transponder.IFFControlMode.COCKPIT)
            radios.iff = update;

        // transmitting on the radio linked to the transponder idents
        if (!radios.ptt && radios.iff.mic > 0 && _player.Sending.IsSending &&
            _player.Sending.SendingOn == radios.iff.mic)
            radios.iff.status = Transponder.IFFStatus.IDENT;

        if (radios.iff.status != Transponder.IFFStatus.IDENT)
        {
            _identStart = 0;
            return;
        }

        if (_identStart == 0) _identStart = MonotonicClock.Ticks;
        if (MonotonicClock.Ticks - _identStart > IdentDuration.Ticks) radios.iff.status = Transponder.IFFStatus.NORMAL;
    }
}