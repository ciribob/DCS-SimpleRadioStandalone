using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>The intercom of an overlay. Refresh it all the time, like a radio.</summary>
public sealed partial class IntercomViewModel : ObservableObject
{
    private const int RadioId = 0;
    private readonly bool _isAwacs;
    private readonly ClientSession _session;
    private readonly OverlayWords _words;

    [ObservableProperty] private bool _canChangeNumber;
    [ObservableProperty] private bool _canChangeVolume;
    [ObservableProperty] private string _label;
    [ObservableProperty] private RadioLight _light;
    private int? _number = 1;
    private double _volume;

    /// <param name="isAwacs">In the AWACS overlay someone without an aircraft can choose between intercoms.</param>
    public IntercomViewModel(ClientSession session, OverlayWords words, bool isAwacs)
    {
        _session = session;
        _words = words;
        _isAwacs = isAwacs;
        _label = words.Intercom;
        Refresh();
    }

    /// <summary>In percent.</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            if (SetProperty(ref _volume, value)) _session.Controls.SetRadioVolume((float)value / 100f, RadioId);
        }
    }

    /// <summary>Everyone without an aircraft who has the same number shares an intercom.</summary>
    public int? Number
    {
        get => _number;
        set
        {
            if (value is { } number && SetProperty(ref _number, value)) _session.Controls.SetIntercom(number);
        }
    }

    public void Refresh()
    {
        var player = _session.Player;
        var radios = player.Radios;
        if (!radios.IsCurrent() || (_isAwacs && !player.IsConnected))
        {
            Light = RadioLight.Off;
            CanChangeVolume = CanChangeNumber = false;
            return;
        }

        var radio = radios.radios[RadioId];
        var exists = radio.modulation == Modulation.INTERCOM;
        Label = exists ? _words.Intercom : _words.NoIntercom;
        Light = exists ? LightOf(radio) : RadioLight.Off;
        CanChangeVolume = exists && radio.volMode == Radio.VolumeMode.OVERLAY;
        SetProperty(ref _volume, radio.volume * 100.0, nameof(Volume));

        if (!_isAwacs) return;

        CanChangeNumber = exists && radios.unitId >= PlayerRadioInfo.UnitIdOffset;
        if (!CanChangeNumber) player.IntercomOffset = 1; // for the next time without an aircraft
        SetProperty(ref _number, player.IntercomOffset, nameof(Number));
    }

    private RadioLight LightOf(Radio radio)
    {
        var player = _session.Player;
        if (player.Receiving[RadioId] is { IsReceiving: true } ||
            (player.Sending.IsSending && player.Sending.SendingOn == RadioId)) return RadioLight.Active;
        if (player.Radios.selected == RadioId) return RadioLight.Selected;
        return radio.simul && player.Radios.simultaneousTransmission ? RadioLight.Simultaneous : RadioLight.Idle;
    }

    [RelayCommand]
    private void Select()
    {
        _session.Controls.SelectRadio(RadioId);
        Refresh();
    }
}