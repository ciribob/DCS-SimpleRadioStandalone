using System;
using System.Globalization;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>
///     One radio of an overlay. The game, the user and other programs all change radios without saying so, so the view
///     calls <see cref="Refresh" /> all the time.
/// </summary>
public abstract partial class RadioViewModel : ObservableObject
{
    [ObservableProperty] private bool _canChangeVolume;
    [ObservableProperty] private bool _canRetransmit;
    [ObservableProperty] private bool _canToggleEncryption;
    [ObservableProperty] private bool _canTune;

    /// <summary>In steps below 0.1 MHz. A data link has channels, so it can't.</summary>
    [ObservableProperty] private bool _canTuneFinely;

    private int? _encryptionKey = 1;
    [ObservableProperty] private string _frequency = "";
    [ObservableProperty] private bool _hasEncryption;
    [ObservableProperty] private bool _hasRetransmit;
    [ObservableProperty] private bool _isEncrypted;
    [ObservableProperty] private bool _isRetransmitting;
    [ObservableProperty] private string _label = "";
    [ObservableProperty] private RadioLight _light;
    [ObservableProperty] private Reception _reception;
    private double _volume;

    protected RadioViewModel(ClientSession session, int radioId, OverlayWords words)
    {
        Session = session;
        RadioId = radioId;
        Words = words;
        Presets = session.Presets[radioId - 1];
    }

    public int RadioId { get; }
    public IRadioPresets Presets { get; }

    /// <summary>In percent.</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            if (SetProperty(ref _volume, value)) Session.Controls.SetRadioVolume((float)value / 100f, RadioId);
        }
    }

    /// <summary>Null while the user has cleared the number, which changes nothing.</summary>
    public int? EncryptionKey
    {
        get => _encryptionKey;
        set
        {
            if (value is { } key && SetProperty(ref _encryptionKey, value))
                Session.Controls.SetEncryptionKey(RadioId, key);
        }
    }

    protected ClientSession Session { get; }
    protected OverlayWords Words { get; }

    protected Radio Radio => Session.Player.Radios.radios[RadioId];

    /// <summary>Whether there is a player at all.</summary>
    protected virtual bool HasPlayer => Session.Player.Radios.IsCurrent();

    public void Refresh()
    {
        RefreshEncryption();
        RefreshRetransmit();
        if (HasPlayer && Radio.modulation != Modulation.DISABLED) RefreshRadio();
        else ShowNoRadio();
        var receiving = Session.Player.Receiving[RadioId];
        if (receiving is not { IsReceiving: true }) receiving = null;
        Reception = receiving == null ? Reception.None : receiving.IsSecondary ? Reception.Guard : Reception.Main;
        ShowSender(receiving?.SentBy ?? "");
    }

    /// <param name="sender">Who is talking. Empty when nobody is, or when the user may not know.</param>
    protected abstract void ShowSender(string sender);

    protected virtual void ShowNoRadio()
    {
        Light = RadioLight.Off;
        Label = Words.NoRadio;
        Frequency = Words.Unknown;
        CanChangeVolume = CanTune = CanTuneFinely = false;
    }

    protected virtual void RefreshRadio()
    {
        var radio = Radio;
        Label = radio.name;
        CanChangeVolume = radio.volMode == Radio.VolumeMode.OVERLAY;
        CanTune = radio.freqMode == Radio.FreqMode.OVERLAY;
        CanTuneFinely = CanTune && radio.modulation != Modulation.MIDS;
        SetProperty(ref _volume, radio.volume * 100.0, nameof(Volume));
    }

    /// <summary>With a decimal point everywhere.</summary>
    protected static string InMHz(Radio radio)
    {
        return (radio.freq / RadioCalculator.MHz).ToString("0.000", CultureInfo.InvariantCulture);
    }

    protected static string Band(Radio radio)
    {
        return radio.modulation switch
        {
            Modulation.AM => "AM",
            Modulation.FM => "FM",
            Modulation.SINCGARS => "SG",
            Modulation.HAVEQUICK => "HQ",
            _ => ""
        };
    }

    /// <summary>Guard, channel and encryption key, each only when it is in use.</summary>
    protected static string Extras(Radio radio)
    {
        return (radio.secFreq > 100 ? " G" : "") +
               (radio.channel >= 0 ? " C" + radio.channel : "") +
               (radio.enc && radio.encKey > 0 ? " E" + radio.encKey : "");
    }

    private void RefreshEncryption()
    {
        var radio = Session.Player.Radios.IsCurrent() ? Radio : null;
        var canSetKey = radio?.encMode is Radio.EncryptionMode.ENCRYPTION_JUST_OVERLAY
            or Radio.EncryptionMode.ENCRYPTION_COCKPIT_TOGGLE_OVERLAY_CODE;

        // the overlay has no key 0, so a radio that is shown gets the first one
        if (canSetKey && radio.encKey == 0) Session.Controls.SetEncryptionKey(RadioId, 1);
        if (radio != null) SetProperty(ref _encryptionKey, radio.encKey, nameof(EncryptionKey));

        HasEncryption = canSetKey && radio.modulation != Modulation.INTERCOM;
        CanToggleEncryption = HasEncryption && radio.encMode == Radio.EncryptionMode.ENCRYPTION_JUST_OVERLAY;
        IsEncrypted = CanToggleEncryption && radio.enc;
    }

    private void RefreshRetransmit()
    {
        var radio = Session.Player.Radios.IsCurrent() && Session.Server.Current.RetransmissionNodeLimit > 0
            ? Radio
            : null;
        HasRetransmit = radio != null && radio.rtMode != Radio.RetransmitMode.DISABLED;
        CanRetransmit = radio?.rtMode == Radio.RetransmitMode.OVERLAY;
        IsRetransmitting = radio?.retransmit == true;
    }

    /// <param name="step">In MHz, with a decimal point.</param>
    [RelayCommand]
    private void TuneBy(string step)
    {
        Session.Controls.UpdateRadioFrequency(double.Parse(step, CultureInfo.InvariantCulture), RadioId);
        Refresh();
    }

    [RelayCommand]
    private void Select()
    {
        Session.Controls.SelectRadio(RadioId);
        Refresh();
    }

    [RelayCommand]
    private void ToggleGuard()
    {
        Session.Controls.ToggleGuard(RadioId);
        Refresh();
    }

    [RelayCommand]
    private void ToggleEncryption()
    {
        Session.Controls.ToggleEncryption(RadioId);
        Refresh();
    }

    [RelayCommand]
    private void ToggleRetransmit()
    {
        Session.Controls.ToggleRetransmit(RadioId);
        Refresh();
    }
}