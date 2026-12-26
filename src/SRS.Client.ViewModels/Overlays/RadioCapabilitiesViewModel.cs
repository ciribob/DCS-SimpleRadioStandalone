using CommunityToolkit.Mvvm.ComponentModel;
using SRS.Client.Core;

namespace SRS.Client.ViewModels.Overlays;

/// <summary>What works from the cockpit of the player's aircraft.</summary>
public sealed partial class RadioCapabilitiesViewModel : ObservableObject
{
    private readonly ClientSession _session;
    private readonly OverlayWords _words;
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string? _hotMic;
    [ObservableProperty] private string? _pushToTalk;
    [ObservableProperty] private string? _radioSwitch;
    [ObservableProperty] private string? _transponder;

    public RadioCapabilitiesViewModel(ClientSession session, OverlayWords words)
    {
        _session = session;
        _words = words;
        Refresh();
    }

    public void Refresh()
    {
        var radios = _session.Player.Radios;
        if (!radios.IsCurrent())
        {
            Description = "";
            PushToTalk = RadioSwitch = Transponder = HotMic = _words.Unknown;
            return;
        }

        var can = radios.capabilities;
        var profile = _session.Settings.Profiles.Current;
        Description = can.desc;
        PushToTalk = Describe(can.pushToTalk, !profile.AllowGamePTT, _words.OverlayOnly);
        RadioSwitch = Describe(can.radioSwitch, profile.AlwaysAllowHotasControls, _words.OverlayOnly);
        Transponder = Describe(can.transponder, profile.AlwaysAllowTransponderOverlay, _words.OverlayOnly);
        // no setting turns it off, so that players can keep it with the same SRS keys for every aircraft
        HotMic = can.intercomHotMic ? _words.AvailableInCockpit : _words.NotAvailable;
    }

    private string Describe(bool inCockpit, bool isDisabled, string otherwise)
    {
        if (!inCockpit) return otherwise;
        return isDisabled ? $"{_words.AvailableInCockpit} {_words.DisabledInSRS}" : _words.AvailableInCockpit;
    }
}