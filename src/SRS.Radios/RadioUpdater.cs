using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.Presets;
using SRS.Radios.State;
using SRS.Settings;

namespace SRS.Radios;

/// <summary>
///     Brings a player's radios in line with what the game (or External AWACS mode) reports, keeping what the user
///     controls in SRS.
/// </summary>
public sealed class RadioUpdater
{
    private static readonly TimeSpan IdentDuration = TimeSpan.FromSeconds(40);
    private readonly RadioControls _controls;
    private readonly PlayerState _player;
    private readonly IReadOnlyList<RadioPresets> _presets;
    private readonly ISettingsStore<ProfileSettings> _profile;
    private readonly Func<ServerRules> _server;
    private long _identStart;

    public RadioUpdater(PlayerState player, RadioControls controls, IReadOnlyList<RadioPresets> presets,
        ISettingsStore<ProfileSettings> profile, Func<ServerRules> server)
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
    public Func<PlayerRadios, Task> NewAircraft { get; init; } = _ => Task.CompletedTask;

    /// <returns>Whether anything changed that the server should know.</returns>
    public async Task<bool> UpdateAsync(PlayerRadios message)
    {
        // not while the radios are being changed: it can take a while
        if (IsNewAircraft(message)) await NewAircraft(message);

        var before = _player.Radios;
        var newAircraft = Update(message);

        // these read files, so others can change the radios meanwhile
        if (newAircraft)
            for (var i = 1; i < Constants.MAX_RADIOS; i++)
                if (_player.Radios.radios[i] is { modulation: not Modulation.DISABLED } radio)
                    LoadPresets(i, radio);

        using var _ = _player.Changing();
        var radios = _player.Live;
        // PTT last
        radios.ptt = _profile.Current.AllowGamePTT && message.ptt;

        UpdateTransponder(radios, message.iff);
        radios.LastUpdate = MonotonicClock.Ticks;
        return !before.Equals(radios);
    }

    private bool IsNewAircraft(PlayerRadios message)
    {
        var radios = _player.Radios;
        return radios.unitId != message.unitId || radios.seat != message.seat || radios.unit != message.unit ||
               !radios.IsCurrent();
    }

    /// <returns>Whether it is another aircraft or seat than before.</returns>
    private bool Update(PlayerRadios message)
    {
        using var _ = _player.Changing();
        var radios = _player.Live;
        var expansion = _server().RadioExpansion && !_profile.Current.DisableExpansionRadios;

        radios.name = message.name;
        radios.inAircraft = message.inAircraft;
        radios.intercomHotMic = message.intercomHotMic;
        radios.capabilities = message.capabilities;
        radios.ambient = message.ambient;
        radios.control = _profile.Current.AlwaysAllowHotasControls
            ? PlayerRadios.RadioSwitchControls.HOTAS
            : message.control;
        radios.simultaneousTransmissionControl = message.simultaneousTransmissionControl;

        if (!_player.UsesPositionSource) _player.UpdatePosition(message.latLng);

        var newUnit = radios.unitId != message.unitId;
        var newAircraft = IsNewAircraft(message);
        radios.unit = message.unit;
        radios.unitId = message.unitId;
        radios.seat = message.seat;

        if (newAircraft) radios.iff = message.iff;

        if (newUnit || radios.control == PlayerRadios.RadioSwitchControls.IN_COCKPIT)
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
        }

        if (SimultaneousIsUpToGame(radios)) radios.simultaneousTransmission = simultaneous;
        return newAircraft;
    }

    private static bool SimultaneousIsUpToGame(PlayerRadios radios)
    {
        return radios.simultaneousTransmissionControl ==
               PlayerRadios.SimultaneousTransmissionControl.EXTERNAL_GAME_CONTROL;
    }

    private static void Disable(Radio radio)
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

        radio.freqMode = Radio.FreqMode.COCKPIT;
        radio.guardFreqMode = Radio.FreqMode.COCKPIT;
        radio.encMode = Radio.EncryptionMode.NO_ENCRYPTION;
        radio.volMode = Radio.VolumeMode.COCKPIT;
        radio.rtMode = Radio.RetransmitMode.DISABLED;
    }

    private void UpdateRadio(Radio radio, Radio update, bool newAircraft, bool newUnit)
    {
        radio.name = update.name;
        radio.model = update.model;
        radio.modulation = update.modulation;
        radio.rxOnly = update.rxOnly;
        if (radio.modulation == Modulation.INTERCOM) radio.IntercomUnitId = update.IntercomUnitId;
        if (SimultaneousIsUpToGame(_player.Live)) radio.simul = update.simul;

        UpdateFrequency(radio, update, newAircraft, newUnit);
        UpdateEncryption(radio, update, newUnit);

        radio.volMode = update.volMode;
        if (update.volMode == Radio.VolumeMode.COCKPIT || newUnit) radio.volume = update.volume;

        radio.rtMode = update.rtMode;
        if (update.rtMode == Radio.RetransmitMode.COCKPIT) radio.retransmit = update.retransmit;
        else if (update.rtMode == Radio.RetransmitMode.DISABLED) radio.retransmit = false;
    }

    private static void UpdateFrequency(Radio radio, Radio update, bool newAircraft, bool newUnit)
    {
        radio.freqMin = update.freqMin;
        radio.freqMax = update.freqMax;
        radio.freqMode = update.freqMode;
        radio.guardFreqMode = update.guardFreqMode;

        var fromGame = update.freqMode == Radio.FreqMode.COCKPIT || newUnit;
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
        if (fromGame && update.guardFreqMode == Radio.FreqMode.COCKPIT) radio.secFreq = update.secFreq;
        else if (fromGame && newAircraft) radio.secFreq = 0;
        else if (radio.secFreq != 0) radio.secFreq = update.secFreq;
    }

    private void UpdateEncryption(Radio radio, Radio update, bool newUnit)
    {
        radio.encMode = _server().RadioEncryptionAllowed ? update.encMode : Radio.EncryptionMode.NO_ENCRYPTION;
        if (newUnit)
        {
            radio.enc = false;
            radio.encKey = 0;
        }

        if (radio.encMode == Radio.EncryptionMode.ENCRYPTION_JUST_OVERLAY)
        {
            if (radio.encKey == 0) radio.encKey = 1;
        }
        else if (radio.encMode == Radio.EncryptionMode.ENCRYPTION_COCKPIT_TOGGLE_OVERLAY_CODE)
        {
            radio.enc = update.enc;
            if (radio.encKey == 0) radio.encKey = 1;
        }
        else if (radio.encMode == Radio.EncryptionMode.ENCRYPTION_FULL)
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

    /// <param name="radio">As it was before the files are read.</param>
    private void LoadPresets(int radioId, Radio radio)
    {
        var presets = _presets[radioId - 1];
        if (radio.freqMode != Radio.FreqMode.OVERLAY)
        {
            presets.Clear();
            return;
        }

        presets.Load(radio.freqMin, radio.freqMax);
        using var _ = _player.Changing();
        radio = _player.Live.radios[radioId];
        var channel = radio.channel;
        radio.channel = -1;

        if (_profile.Current.AutoSelectPresetChannel)
        {
            _controls.RadioChannelUp(radioId);
        }
        else if (_player.ExternalAWACSConnected && channel > 0 && channel <= presets.Channels.Count)
        {
            // the channel from the External AWACS radio file
            var selected = presets.Channels[channel - 1];
            presets.Selected = selected;
            _controls.SelectRadioChannel(selected, radioId);
        }
    }

    private void UpdateTransponder(PlayerRadios radios, Transponder update)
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
