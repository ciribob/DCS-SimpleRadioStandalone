using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>The big overlay: ten radios and the intercom.</summary>
public sealed partial class AwacsOverlayViewModel : ObservableObject
{
    private readonly ClientSession _session;
    private readonly OverlayWords _words;
    [ObservableProperty] private bool _canUseSimultaneous;
    [ObservableProperty] private bool _isSimultaneous;
    [ObservableProperty] private string _simultaneous;

    public AwacsOverlayViewModel(ClientSession session, OverlayWords words)
    {
        _session = session;
        _words = words;
        Radios = Enumerable.Range(1, 10).Select(id => new AwacsRadioViewModel(session, id, words)).ToList();
        Intercom = new IntercomViewModel(session, words, true);
        Refresh();
    }

    /// <summary>All ten, starting with radio 1.</summary>
    public IReadOnlyList<AwacsRadioViewModel> Radios { get; }

    public IntercomViewModel Intercom { get; }

    public void Refresh()
    {
        foreach (var radio in Radios) radio.Refresh();
        Intercom.Refresh();

        var player = _session.Player.Radios;
        CanUseSimultaneous = _session.Player.IsConnected && player.IsCurrent() &&
                             player.simultaneousTransmissionControl == PlayerRadioInfo.SimultaneousTransmissionControl
                                 .ENABLED_INTERNAL_SRS_CONTROLS;
        IsSimultaneous = CanUseSimultaneous && player.simultaneousTransmission;
        Simultaneous = IsSimultaneous ? _words.SimultaneousOn : _words.SimultaneousOff;
    }

    /// <summary>The window is gone, so nobody can end instructor mode any more.</summary>
    public void Close()
    {
        foreach (var radio in Radios) radio.Instructor.Stop();
    }

    [RelayCommand]
    private void ToggleSimultaneous()
    {
        _session.Controls.ToggleGlobalSimultaneousTransmission();
        Refresh();
    }
}