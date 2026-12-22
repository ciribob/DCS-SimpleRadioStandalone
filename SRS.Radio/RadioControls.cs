using System;
using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>What the user can do to a player's radios, from any window, button or program.</summary>
public sealed class RadioControls
{
    private readonly PlayerState _player;
    private readonly IReadOnlyList<IRadioPresets> _presets;
    private readonly ISettingsStore<ProfileSettings> _profile;

    /// <param name="presets">One for each radio, starting with radio 1.</param>
    public RadioControls(PlayerState player, ISettingsStore<ProfileSettings> profile,
        IReadOnlyList<IRadioPresets> presets)
    {
        _player = player;
        _profile = profile;
        _presets = presets;
    }

    public void ToggleGuard(int radioId)
    {
        var radio = GetRadio(radioId);

        if (radio != null && radioId > 0)
            if ((radio.freqMode == DCSRadio.FreqMode.OVERLAY
                 || radio.guardFreqMode == DCSRadio.FreqMode.OVERLAY)
                && radio.modulation != Modulation.MIDS)
            {
                if (radio.secFreq > 0)
                    radio.secFreq = 0; // 0 indicates we want it overridden + disabled
                else
                    radio.secFreq = 1; //indicates we want it back

                _player.SendSoon();
            }
    }

    public void SetGuard(int radioId, bool enabled)
    {
        var radio = GetRadio(radioId);

        if (radio != null && radioId > 0)
            if ((radio.freqMode == DCSRadio.FreqMode.OVERLAY
                 || radio.guardFreqMode == DCSRadio.FreqMode.OVERLAY)
                && radio.modulation != Modulation.MIDS)
            {
                if (!enabled)
                    radio.secFreq = 0; // 0 indicates we want it overridden + disabled
                else
                    radio.secFreq = 1; //indicates we want it back

                _player.SendSoon();
            }
    }

    public bool UpdateRadioFrequency(double requestedValue, int radioId, bool delta = true, bool inMHz = true)
    {
        var inLimit = true;

        var frequency = requestedValue;
        if (inMHz) frequency *= RadioCalculator.MHz;

        var radio = GetRadio(radioId);

        if (radio != null && radioId > 0)
            if (radio.modulation != Modulation.DISABLED
                && radio.modulation != Modulation.INTERCOM
                && radio.freqMode == DCSRadio.FreqMode.OVERLAY)
            {
                if (delta)
                {
                    switch (radio.modulation)
                    {
                        case Modulation.MIDS:
                            radio.freq = Math.Round(RadioCalculator.Link16.Validate(radio.freq + frequency));
                            break;

                        default:
                            if (_profile.Current.RotaryStyleIncrement)
                            {
                                // Easier to simply shift the decimal place value to the ones position for finding numeral at specific position
                                double adjustedFrequency = Math.Abs((int)Math.Round(radio.freq / frequency));

                                var deltaPosition =
                                    adjustedFrequency % 10 -
                                    adjustedFrequency % 1 /
                                    1; // calculate the value of the position where the delta will be applied
                                double rollOverValue = frequency < 0 ? 0 : 9;
                                var futureValue = frequency + radio.freq; // used for checking 10Mhz increments 

                                if (Math.Abs(frequency) <= 1000000)
                                    frequency = deltaPosition == rollOverValue ? frequency *= -9 : frequency;
                                else if (frequency < 0 && radio.freqMin > futureValue)
                                    frequency = 0;
                                else if (futureValue > radio.freqMax) frequency = 0;
                            }

                            radio.freq = (int)Math.Round(radio.freq + frequency);

                            break;
                    }
                }
                else
                {
                    switch (radio.modulation)
                    {
                        case Modulation.MIDS:
                            radio.freq = RadioCalculator.Link16.ChannelToFrequency((int)requestedValue);
                            break;

                        default:
                            radio.freq = (int)Math.Round(frequency);
                            break;
                    }
                }

                //make sure we're not over or under a limit
                if (radio.freq > radio.freqMax)
                {
                    inLimit = false;
                    radio.freq = radio.freqMax;
                }
                else if (radio.freq < radio.freqMin)
                {
                    inLimit = false;
                    radio.freq = radio.freqMin;
                }

                //set to no channel
                radio.channel = -1;

                _player.SendSoon();
            }

        return inLimit;
    }


    public bool SelectRadio(int radioId)
    {
        var radio = GetRadio(radioId);

        if (radio != null)
            if (radio.modulation != Modulation.DISABLED
                && _player.Radios.control ==
                DCSPlayerRadioInfo.RadioSwitchControls.HOTAS)
            {
                _player.Radios.selected = (short)radioId;
                return true;
            }

        return false;
    }

    public DCSRadio GetRadio(int radio)
    {
        var dcsPlayerRadioInfo = _player.Radios;

        if (dcsPlayerRadioInfo.IsCurrent() &&
            radio < dcsPlayerRadioInfo.radios.Length && radio >= 0)
            return dcsPlayerRadioInfo.radios[radio];

        return null;
    }

    public void ToggleEncryption(int radioId)
    {
        var radio = GetRadio(radioId);

        if (radio != null && radioId > 0)
            if (radio.modulation != Modulation.DISABLED &&
                radio.modulation != Modulation.MIDS) // disabled or MIDS
                //update stuff
                if (radio.encMode == DCSRadio.EncryptionMode.ENCRYPTION_JUST_OVERLAY)
                {
                    if (radio.enc)
                        radio.enc = false;
                    else
                        radio.enc = true;

                    _player.SendSoon();
                }
    }

    public void SetEncryptionKey(int radioId, int encKey)
    {
        var currentRadio = GetRadio(radioId);

        if (currentRadio != null &&
            currentRadio.modulation != Modulation.DISABLED
            && currentRadio.modulation != Modulation.MIDS) // disabled & mids
            if (currentRadio.modulation != Modulation.DISABLED) // disabled
                //update stuff
                if (currentRadio.encMode ==
                    DCSRadio.EncryptionMode.ENCRYPTION_COCKPIT_TOGGLE_OVERLAY_CODE ||
                    currentRadio.encMode == DCSRadio.EncryptionMode.ENCRYPTION_JUST_OVERLAY)
                {
                    if (encKey > 252)
                        encKey = 252;
                    else if (encKey < 1)
                        encKey = 1;

                    currentRadio.encKey = (byte)encKey;
                    _player.SendSoon();
                }
    }

    public void SelectNextRadio()
    {
        var dcsPlayerRadioInfo = _player.Radios;

        if (dcsPlayerRadioInfo.IsCurrent() &&
            dcsPlayerRadioInfo.control == DCSPlayerRadioInfo.RadioSwitchControls.HOTAS)
        {
            if (dcsPlayerRadioInfo.selected < 0
                || dcsPlayerRadioInfo.selected > dcsPlayerRadioInfo.radios.Length
                || dcsPlayerRadioInfo.selected + 1 > dcsPlayerRadioInfo.radios.Length)
            {
                SelectRadio(1);
            }
            else
            {
                int currentRadio = dcsPlayerRadioInfo.selected;

                //find next radio
                for (var i = currentRadio + 1; i < dcsPlayerRadioInfo.radios.Length; i++)
                    if (SelectRadio(i))
                        return;

                //search up to current radio
                for (var i = 1; i < currentRadio; i++)
                    if (SelectRadio(i))
                        return;
            }
        }
    }

    public void SelectPreviousRadio()
    {
        var dcsPlayerRadioInfo = _player.Radios;

        if (dcsPlayerRadioInfo.IsCurrent() &&
            dcsPlayerRadioInfo.control == DCSPlayerRadioInfo.RadioSwitchControls.HOTAS)
        {
            if (dcsPlayerRadioInfo.selected < 0
                || dcsPlayerRadioInfo.selected > dcsPlayerRadioInfo.radios.Length)
            {
                dcsPlayerRadioInfo.selected = 1;
            }
            else
            {
                int currentRadio = dcsPlayerRadioInfo.selected;

                //find previous radio
                for (var i = currentRadio - 1; i > 0; i--)
                    if (SelectRadio(i))
                        return;

                //search down to current radio
                for (var i = dcsPlayerRadioInfo.radios.Length; i > currentRadio; i--)
                    if (SelectRadio(i))
                        return;
            }
        }
    }

    public void IncreaseEncryptionKey(int radioId)
    {
        var currentRadio = GetRadio(radioId);

        if (currentRadio != null) SetEncryptionKey(radioId, currentRadio.encKey + 1);
    }

    public void DecreaseEncryptionKey(int radioId)
    {
        var currentRadio = GetRadio(radioId);

        if (currentRadio != null) SetEncryptionKey(radioId, currentRadio.encKey - 1);
    }

    public void SelectRadioChannel(PresetChannel selectedPresetChannel, int radioId)
    {
        var radio = GetRadio(radioId);

        if (radio != null && radioId > 0)
            if (radio.modulation != Modulation.DISABLED
                && radio.modulation != Modulation.INTERCOM
                && radio.freqMode == DCSRadio.FreqMode.OVERLAY)
            {
                radio.freq = (double)selectedPresetChannel.Value;
                radio.channel = selectedPresetChannel.Channel;

                _player.SendSoon();
            }
    }

    public void RadioChannelUp(int radioId)
    {
        var currentRadio = GetRadio(radioId);

        if (currentRadio != null && radioId > 0)
            if (currentRadio.modulation != Modulation.DISABLED
                && _player.Radios.control ==
                DCSPlayerRadioInfo.RadioSwitchControls.HOTAS)
            {
                var fixedChannels = _presets;

                //now get model
                if (fixedChannels[radioId - 1] != null)
                {
                    var radioChannels = fixedChannels[radioId - 1];

                    if (radioChannels.Channels.Count > 0)
                    {
                        var next = currentRadio.channel + 1;

                        if (radioChannels.Channels.Count < next || currentRadio.channel < 1)
                        {
                            //set to first radio
                            SelectRadioChannel(radioChannels.Channels[0], radioId);
                            radioChannels.SelectedPresetChannel = radioChannels.Channels[0];
                        }
                        else
                        {
                            var preset = radioChannels.Channels[next - 1];

                            SelectRadioChannel(preset, radioId);
                            radioChannels.SelectedPresetChannel = preset;
                        }
                    }
                }
            }
    }

    public void RadioChannelDown(int radioId)
    {
        var currentRadio = GetRadio(radioId);

        if (currentRadio != null && radioId > 0)
            if (currentRadio.modulation != Modulation.DISABLED
                && _player.Radios.control ==
                DCSPlayerRadioInfo.RadioSwitchControls.HOTAS)
            {
                var fixedChannels = _presets;

                //now get model
                if (fixedChannels[radioId - 1] != null)
                {
                    var radioChannels = fixedChannels[radioId - 1];

                    if (radioChannels.Channels.Count > 0)
                    {
                        var previous = currentRadio.channel - 1;

                        if (previous < 1 || previous > radioChannels.Channels.Count)
                        {
                            //set to last radio
                            SelectRadioChannel(radioChannels.Channels[^1], radioId);
                            radioChannels.SelectedPresetChannel = radioChannels.Channels[^1];
                        }
                        else
                        {
                            var preset = radioChannels.Channels[previous - 1];
                            //set to previous radio
                            SelectRadioChannel(preset, radioId);
                            radioChannels.SelectedPresetChannel = preset;
                        }
                    }
                }
            }
    }

    public void SetRadioVolume(float volume, int radioId)
    {
        if (volume > 1.0)
            volume = 1.0f;
        else if (volume < 0) volume = 0;

        var currentRadio = GetRadio(radioId);

        if (currentRadio != null
            && currentRadio.modulation != Modulation.DISABLED
            && currentRadio.volMode == DCSRadio.VolumeMode.OVERLAY)
            currentRadio.volume = volume;
    }

    public void ToggleRetransmit(int radioId)
    {
        var radio = GetRadio(radioId);

        if (radio != null && radioId > 0)
            if (radio.rtMode == DCSRadio.RetransmitMode.OVERLAY)
            {
                radio.retransmit = !radio.retransmit;

                _player.SendSoon();
            }
    }

    public void SetRetransmit(int radioId, bool enabled)
    {
        var radio = GetRadio(radioId);

        if (radio != null && radioId > 0)
            if (radio.rtMode == DCSRadio.RetransmitMode.OVERLAY)
            {
                radio.retransmit = enabled;

                _player.SendSoon();
            }
    }

    public void ToggleGlobalSimultaneousTransmission()
    {
        var dcsPlayerRadioInfo = _player.Radios;
        if (dcsPlayerRadioInfo != null)
        {
            SetGlobalSimultaneousTransmission(!dcsPlayerRadioInfo.simultaneousTransmission);
        }
    }

    public void SetGlobalSimultaneousTransmission(bool enabled)
    {
        var dcsPlayerRadioInfo = _player.Radios;
        if (dcsPlayerRadioInfo != null)
        {
            dcsPlayerRadioInfo.simultaneousTransmission = enabled;

            if (!dcsPlayerRadioInfo.simultaneousTransmission)
            {
                foreach (var radioBase in dcsPlayerRadioInfo.radios)
                {
                    var radio = radioBase;
                    radio.simul = false;
                }
            }
        }
    }

    public void ToggleSimultaneous(int radioId)
    {
        var dcsPlayerRadioInfo = _player.Radios;
        if (dcsPlayerRadioInfo != null)
        {
            if (dcsPlayerRadioInfo.simultaneousTransmission)
            {
                var radio = GetRadio(radioId);

                if (radio != null && radioId > 0)
                {
                    radio.simul = !radio.simul;

                    _player.SendSoon();
                }
            }
        }
    }

    public void SetSimultaneous(int radioId, bool enabled)
    {
        var dcsPlayerRadioInfo = _player.Radios;
        if (dcsPlayerRadioInfo != null)
        {
            if (dcsPlayerRadioInfo.simultaneousTransmission)
            {
                var radio = GetRadio(radioId);

                if (radio != null && radioId > 0)
                {
                    radio.simul = enabled;

                    _player.SendSoon();
                }
            }
        }
    }

    public void RadioVolumeUp(short radioId)
    {
        var currentRadio = GetRadio(radioId);

        if (currentRadio != null
            && currentRadio.modulation != Modulation.DISABLED
            && currentRadio.volMode == DCSRadio.VolumeMode.OVERLAY)
        {
            var volume = currentRadio.volume;

            volume += 0.1f;

            if (volume > 1.0) volume = 1.0f;

            currentRadio.volume = volume;
        }
    }

    public void RadioVolumeDown(short radioId)
    {
        var currentRadio = GetRadio(radioId);

        if (currentRadio != null
            && currentRadio.modulation != Modulation.DISABLED
            && currentRadio.volMode == DCSRadio.VolumeMode.OVERLAY)
        {
            var volume = currentRadio.volume;

            volume -= 0.1f;

            if (volume < 0) volume = 0f;

            currentRadio.volume = volume;
        }
    }

    public void SetIntercom(int chan)
    {
        var dcsPlayerRadioInfo = _player.Radios;

        if (dcsPlayerRadioInfo.IsCurrent() &&
            dcsPlayerRadioInfo.unitId >= DCSPlayerRadioInfo.UnitIdOffset)
        {
            _player.IntercomOffset = chan;
            dcsPlayerRadioInfo.unitId = (uint)(DCSPlayerRadioInfo.UnitIdOffset + chan);
            _player.SendSoon();
        }
    }
}