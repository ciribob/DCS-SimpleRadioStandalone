using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>A radio of the small overlay, with everything about it on one line.</summary>
public sealed partial class OverlayRadioViewModel : RadioViewModel
{
    /// <summary>How many others would hear the user. 0 when the server doesn't say.</summary>
    [ObservableProperty] private int _listeners;

    public OverlayRadioViewModel(ClientSession session, int radioId, OverlayWords words) : base(session, radioId, words)
    {
        Refresh();
    }

    protected override void ShowNoRadio()
    {
        base.ShowNoRadio();
        Listeners = 0;
    }

    protected override void RefreshRadio()
    {
        base.RefreshRadio();
        var radio = Radio;
        Light = LightOf(radio);
        Frequency = Describe(radio);
        Listeners = Session.CountListeners(radio.freq, radio.modulation);
    }

    protected override void ShowSender(string sender)
    {
        if (sender != "") Frequency = sender;
    }

    private RadioLight LightOf(Radio radio)
    {
        var radios = Session.Player.Radios;
        if (RadioId != radios.selected)
            return radio.simul && radios.simultaneousTransmission ? RadioLight.Simultaneous : RadioLight.Idle;

        var sending = Session.Player.Sending;
        return sending.IsSending && sending.SendingOn == RadioId ? RadioLight.Active : RadioLight.Selected;
    }

    private string Describe(Radio radio)
    {
        switch (radio.modulation)
        {
            case Modulation.INTERCOM:
                return Words.Intercom;
            case Modulation.MIDS:
                var channel = RadioCalculator.Link16.FrequencyToChannel(radio.freq);
                return channel > 0 ? channel + Words.DataLink : Words.Off;
            default:
                return InMHz(radio) + Band(radio) + Extras(radio) + (radio.rxOnly ? " RX" : "");
        }
    }
}