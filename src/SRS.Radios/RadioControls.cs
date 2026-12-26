using System;
using System.Collections.Generic;
using SRS.Protocol.Player;
using SRS.Radios.Presets;
using SRS.Radios.State;
using SRS.Settings;

namespace SRS.Radios;

/// <summary>What the user can do to a player's radios, from any window, button or program.</summary>
public sealed class RadioControls
{
    private readonly PlayerState _player;
    private readonly IReadOnlyList<RadioPresets> _presets;
    private readonly ISettingsStore<ProfileSettings> _profile;

    /// <param name="presets">One for each radio, starting with radio 1.</param>
    public RadioControls(PlayerState player, ISettingsStore<ProfileSettings> profile,
        IReadOnlyList<RadioPresets> presets)
    {
        _player = player;
        _profile = profile;
        _presets = presets;
    }

    public void ToggleGuard(int radioId)
    {
        using var _ = _player.Changing();
        if (GetRadio(radioId) is { } radio) SetGuard(radioId, radio.secFreq <= 0);
    }

    public void SetGuard(int radioId, bool enabled)
    {
        using var _ = _player.Changing();
        if (radioId <= 0 || GetRadio(radioId) is not { } radio || radio.modulation == Modulation.MIDS ||
            (radio.freqMode != Radio.FreqMode.OVERLAY && radio.guardFreqMode != Radio.FreqMode.OVERLAY)) return;

        radio.secFreq = enabled ? 1 : 0; // anything but 0 stands for the frequency the radio's guard receiver has
        _player.SendSoon();
    }

    public bool UpdateRadioFrequency(double requestedValue, int radioId, bool delta = true, bool inMHz = true)
    {
        using var _ = _player.Changing();
        var inLimit = true;

        var frequency = requestedValue;
        if (inMHz) frequency *= RadioCalculator.MHz;

        var radio = GetRadio(radioId);

        if (radio != null && radioId > 0)
            if (radio.modulation != Modulation.DISABLED
                && radio.modulation != Modulation.INTERCOM
                && radio.freqMode == Radio.FreqMode.OVERLAY)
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

    /// <summary>Only for radios that are switched from the overlay or with keys.</summary>
    public bool SelectRadio(int radioId)
    {
        using var _ = _player.Changing();
        if (GetRadio(radioId) is not { } radio || radio.modulation == Modulation.DISABLED || !HasHotas) return false;

        _player.Live.selected = (short)radioId;
        return true;
    }

    /// <summary>Null if there is no such radio, or nothing has updated the radios for a while. Only while changing.</summary>
    private Radio? GetRadio(int radio)
    {
        var radios = _player.Live;
        return radios.IsCurrent() && radio >= 0 && radio < radios.radios.Length ? radios.radios[radio] : null;
    }

    public void SelectNextRadio()
    {
        using var _ = _player.Changing();
        var radios = _player.Live;
        if (!radios.IsCurrent() || !HasHotas) return;

        var count = radios.radios.Length;
        int current = radios.selected;
        if (current < 0 || current >= count)
        {
            SelectRadio(1);
            return;
        }

        // the ones after it, then from the first
        for (var i = current + 1; i < count; i++)
            if (SelectRadio(i))
                return;
        for (var i = 1; i < current; i++)
            if (SelectRadio(i))
                return;
    }

    public void SelectPreviousRadio()
    {
        using var _ = _player.Changing();
        var radios = _player.Live;
        if (!radios.IsCurrent() || !HasHotas) return;

        var count = radios.radios.Length;
        int current = radios.selected;
        if (current < 0 || current > count)
        {
            radios.selected = 1;
            return;
        }

        // the ones before it, then from the last
        for (var i = current - 1; i > 0; i--)
            if (SelectRadio(i))
                return;
        for (var i = count - 1; i > current; i--)
            if (SelectRadio(i))
                return;
    }

    public void ToggleEncryption(int radioId)
    {
        using var _ = _player.Changing();
        if (radioId <= 0 || GetRadio(radioId) is not { encMode: Radio.EncryptionMode.ENCRYPTION_JUST_OVERLAY } radio ||
            radio.modulation is Modulation.DISABLED or Modulation.MIDS) return;

        radio.enc = !radio.enc;
        _player.SendSoon();
    }

    public void SetEncryptionKey(int radioId, int key)
    {
        using var _ = _player.Changing();
        if (GetRadio(radioId) is not { } radio || radio.modulation is Modulation.DISABLED or Modulation.MIDS ||
            radio.encMode is not (Radio.EncryptionMode.ENCRYPTION_COCKPIT_TOGGLE_OVERLAY_CODE
                or Radio.EncryptionMode.ENCRYPTION_JUST_OVERLAY)) return;

        radio.encKey = (byte)Math.Clamp(key, 1, 252);
        _player.SendSoon();
    }

    public void IncreaseEncryptionKey(int radioId)
    {
        using var _ = _player.Changing();
        if (GetRadio(radioId) is { } radio) SetEncryptionKey(radioId, radio.encKey + 1);
    }

    public void DecreaseEncryptionKey(int radioId)
    {
        using var _ = _player.Changing();
        if (GetRadio(radioId) is { } radio) SetEncryptionKey(radioId, radio.encKey - 1);
    }

    public void SelectRadioChannel(PresetChannel channel, int radioId)
    {
        using var _ = _player.Changing();
        if (radioId <= 0 || GetRadio(radioId) is not { freqMode: Radio.FreqMode.OVERLAY } radio ||
            radio.modulation is Modulation.DISABLED or Modulation.INTERCOM) return;

        radio.freq = channel.Value;
        radio.channel = channel.Channel;
        _player.SendSoon();
    }

    /// <summary>After the last comes the first, which is also where it starts when no channel is selected.</summary>
    public void RadioChannelUp(int radioId)
    {
        StepChannel(radioId, (channel, count) => channel < 1 || channel >= count ? 1 : channel + 1);
    }

    /// <summary>Before the first comes the last, which is also where it starts when no channel is selected.</summary>
    public void RadioChannelDown(int radioId)
    {
        StepChannel(radioId, (channel, count) => channel <= 1 || channel > count + 1 ? count : channel - 1);
    }

    private void StepChannel(int radioId, Func<int, int, int> next)
    {
        using var _ = _player.Changing();
        if (radioId <= 0 || GetRadio(radioId) is not { } radio || radio.modulation == Modulation.DISABLED || !HasHotas)
            return;

        if (_presets[radioId - 1] is not { Channels: { Count: > 0 } channels } presets) return;

        var channel = channels[next(radio.channel, channels.Count) - 1];
        SelectRadioChannel(channel, radioId);
        presets.Selected = channel;
    }

    /// <param name="volume">From 0 to 1.</param>
    public void SetRadioVolume(float volume, int radioId)
    {
        using var _ = _player.Changing();
        if (GetRadio(radioId) is { volMode: Radio.VolumeMode.OVERLAY } radio && radio.modulation != Modulation.DISABLED)
            radio.volume = Math.Clamp(volume, 0f, 1f);
    }

    public void RadioVolumeUp(int radioId)
    {
        using var _ = _player.Changing();
        if (GetRadio(radioId) is { } radio) SetRadioVolume(radio.volume + 0.1f, radioId);
    }

    public void RadioVolumeDown(int radioId)
    {
        using var _ = _player.Changing();
        if (GetRadio(radioId) is { } radio) SetRadioVolume(radio.volume - 0.1f, radioId);
    }

    public void ToggleRetransmit(int radioId)
    {
        using var _ = _player.Changing();
        if (GetRadio(radioId) is { } radio) SetRetransmit(radioId, !radio.retransmit);
    }

    public void SetRetransmit(int radioId, bool enabled)
    {
        using var _ = _player.Changing();
        if (radioId <= 0 || GetRadio(radioId) is not { rtMode: Radio.RetransmitMode.OVERLAY } radio) return;

        radio.retransmit = enabled;
        _player.SendSoon();
    }

    public void ToggleGlobalSimultaneousTransmission()
    {
        using var _ = _player.Changing();
        SetGlobalSimultaneousTransmission(!_player.Live.simultaneousTransmission);
    }

    public void SetGlobalSimultaneousTransmission(bool enabled)
    {
        using var _ = _player.Changing();
        var radios = _player.Live;
        radios.simultaneousTransmission = enabled;
        if (enabled) return;

        foreach (var radio in radios.radios) radio.simul = false;
    }

    public void ToggleSimultaneous(int radioId)
    {
        using var _ = _player.Changing();
        if (GetRadio(radioId) is { } radio) SetSimultaneous(radioId, !radio.simul);
    }

    public void SetSimultaneous(int radioId, bool enabled)
    {
        using var _ = _player.Changing();
        if (radioId <= 0 || !_player.Live.simultaneousTransmission || GetRadio(radioId) is not { } radio) return;

        radio.simul = enabled;
        _player.SendSoon();
    }

    public void SetIntercom(int chan)
    {
        using var _ = _player.Changing();
        var radios = _player.Live;

        if (radios.IsCurrent() &&
            radios.unitId >= PlayerRadios.UnitIdOffset)
        {
            _player.IntercomOffset = chan;
            radios.unitId = (uint)(PlayerRadios.UnitIdOffset + chan);
            _player.SendSoon();
        }
    }

    /// <summary>The radio is selected here, and not with a switch in the cockpit.</summary>
    private bool HasHotas => _player.Live.control == PlayerRadios.RadioSwitchControls.HOTAS;
}
