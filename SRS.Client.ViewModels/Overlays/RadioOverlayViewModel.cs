using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>The small overlay: the radios of an aircraft, its intercom and its transponder.</summary>
public sealed partial class RadioOverlayViewModel : ObservableObject
{
    private const int LeastRadios = 3;
    private const int MostRadios = 5;
    private readonly ClientSession _session;
    private readonly OverlayWords _words;

    /// <summary>Who switches radios: the user's keys or the cockpit. Empty with nothing to switch between.</summary>
    [ObservableProperty] private string _controls = "";

    /// <summary>How many radios to show. Three are always there.</summary>
    [ObservableProperty] private int _radioCount = LeastRadios;

    public RadioOverlayViewModel(ClientSession session, OverlayWords words)
    {
        _session = session;
        _words = words;
        Radios = Enumerable.Range(1, MostRadios).Select(id => new OverlayRadioViewModel(session, id, words)).ToList();
        Intercom = new IntercomViewModel(session, words, false);
        Transponder = new TransponderViewModel(session);
        Refresh();
    }

    /// <summary>All five, starting with radio 1.</summary>
    public IReadOnlyList<OverlayRadioViewModel> Radios { get; }

    public IntercomViewModel Intercom { get; }
    public TransponderViewModel Transponder { get; }

    public void Refresh()
    {
        foreach (var radio in Radios) radio.Refresh();
        Intercom.Refresh();
        Transponder.Refresh();

        var player = _session.Player.Radios;
        if (!player.IsCurrent())
        {
            RadioCount = LeastRadios;
            Controls = "";
            return;
        }

        var available = player.radios.Count(radio => radio.modulation != Modulation.DISABLED); // with the intercom
        RadioCount = available == 6 || Exists(5) ? 5 : available == 5 || Exists(4) ? 4 : LeastRadios;
        Controls = available <= 1 ? "" :
            player.control == PlayerRadioInfo.RadioSwitchControls.HOTAS ? _words.HotasControls : _words.CockpitControls;

        bool Exists(int radio)
        {
            return player.radios[radio].modulation != Modulation.DISABLED;
        }
    }
}