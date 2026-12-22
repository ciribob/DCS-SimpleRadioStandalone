using System.Globalization;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>A radio of the AWACS overlay. Its frequency can be typed in, and it can be another aircraft's intercom.</summary>
public sealed partial class AwacsRadioViewModel : RadioViewModel
{
    private const int MaxSimultaneousTransmissions = 3;

    [ObservableProperty] private bool _canUseSimultaneous;

    /// <summary>The band and everything else that isn't the frequency.</summary>
    [ObservableProperty] private string _details = "";

    [ObservableProperty] private bool _hasInstructorMode;
    private bool _isEditing;
    [ObservableProperty] private bool _isSimultaneous;

    /// <summary>Who is talking. While it isn't empty it takes the place of the frequency and the details.</summary>
    [ObservableProperty] private string _sender = "";

    private string _shownFrequency;

    public AwacsRadioViewModel(ClientSession session, int radioId, OverlayWords words) : base(session, radioId, words)
    {
        Instructor = new InstructorModeViewModel(session, radioId);
        Refresh();
    }

    public InstructorModeViewModel Instructor { get; }

    protected override bool HasPlayer => Session.Player.IsConnected && base.HasPlayer;

    /// <summary>The user starts typing a frequency, which is left alone until <see cref="EndEdit" />.</summary>
    /// <returns>Whether there is anything to type it into.</returns>
    public bool BeginEdit()
    {
        if (!Session.Player.Radios.IsCurrent()) return false;

        _isEditing = true;
        _shownFrequency = Frequency;
        return true;
    }

    /// <summary>Tunes to what was typed. Looking at the frequency without changing it does nothing.</summary>
    public void EndEdit()
    {
        if (!_isEditing) return;

        _isEditing = false;
        // some languages have a decimal comma, and some people type one anyway
        if (Frequency != _shownFrequency && double.TryParse(Frequency.Replace(',', '.').Trim(),
                NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var typed))
            Session.Controls.UpdateRadioFrequency(typed, RadioId, false);
        Refresh();
    }

    protected override void ShowNoRadio()
    {
        base.ShowNoRadio();
        Details = "";
        CanUseSimultaneous = IsSimultaneous = false;
        RefreshInstructorMode();
    }

    protected override void RefreshRadio()
    {
        base.RefreshRadio();
        var radio = Radio;
        Light = LightOf(radio);
        RefreshInstructorMode();

        if (radio.modulation == Modulation.INTERCOM)
        {
            Label = "INSTR. INT. " + RadioId;
            Frequency = "INT. " + RadioId;
            Details = "";
            CanTune = CanTuneFinely = false;
        }
        else
        {
            if (!_isEditing || radio.freqMode == Radio.FreqMode.COCKPIT) Frequency = Describe(radio);
            var listeners = Session.CountListeners(radio.freq, radio.modulation);
            Details = DescribeDetails(radio) + (listeners > 0 ? " 👤" + listeners : "");
        }

        var radios = Session.Player.Radios;
        CanUseSimultaneous = CanTune && !radio.rxOnly && radios.simultaneousTransmission &&
                             radios.simultaneousTransmissionControl == PlayerRadioInfo.SimultaneousTransmissionControl
                                 .ENABLED_INTERNAL_SRS_CONTROLS &&
                             radios.radios.Where((other, id) => id != RadioId && other.simul).Count() <
                             MaxSimultaneousTransmissions;
        IsSimultaneous = CanUseSimultaneous && radio.simul;
    }

    protected override void ShowSender(string sender)
    {
        Sender = sender;
    }

    private void RefreshInstructorMode()
    {
        HasInstructorMode = Session.Player.Radios.IsCurrent() && Session.Server.Current.InstructorModeAllowed &&
                            Session.Settings.Profiles.Current.InstructorMode &&
                            Session.Player.ExternalAwacsConnected && Radio.modulation != Modulation.DISABLED;
    }

    private RadioLight LightOf(Radio radio)
    {
        var sending = Session.Player.Sending;
        if (sending.IsSending)
        {
            if (sending.SendingOn == RadioId) return RadioLight.Active;
            if (radio.simul) return RadioLight.ActiveSimultaneous;
        }

        if (RadioId == Session.Player.Radios.selected) return RadioLight.Selected;
        return radio.simul ? RadioLight.Simultaneous : RadioLight.Idle;
    }

    private static string Describe(Radio radio)
    {
        if (radio.modulation != Modulation.MIDS) return InMHz(radio) + (radio.rxOnly ? " RX" : "");

        var channel = RadioCalculator.Link16.FrequencyToChannel(radio.freq);
        return channel > 0 ? channel.ToString() : "";
    }

    private string DescribeDetails(Radio radio)
    {
        if (radio.modulation != Modulation.MIDS) return Band(radio) + Extras(radio);
        return RadioCalculator.Link16.FrequencyToChannel(radio.freq) > 0 ? Words.DataLink : Words.Off;
    }

    [RelayCommand]
    private void ToggleSimultaneous()
    {
        Session.Controls.ToggleSimultaneous(RadioId);
        Refresh();
    }
}