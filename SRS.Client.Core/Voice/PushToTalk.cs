using System;
using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;

/// <summary>
///     Turns the keys that are down into push-to-talk: radio switches that also transmit, and the delays at the start and
///     the end.
/// </summary>
public sealed class PushToTalk(ClientSession session)
{
    private long _firstPress = -1; // to delay the start
    private volatile bool _intercom;
    private long _lastPress; // to bridge gaps of worn out buttons
    private volatile bool _radio;

    /// <summary>The player talks on the selected radio.</summary>
    public bool Radio => _radio;

    /// <summary>The player talks on the intercom, whatever is selected.</summary>
    public bool Intercom => _intercom;

    /// <summary>Call this regularly, also while nothing changes: the delays depend on it.</summary>
    /// <param name="pressed">The bindings whose keys are down.</param>
    public void Update(IEnumerable<InputBinding> pressed)
    {
        var radios = session.Player.Radios;
        var profile = session.Settings.Profiles.Current;
        var selectedBefore = radios.selected;

        var radio = false;
        var intercom = false;
        foreach (var binding in pressed)
            if (binding is >= InputBinding.Intercom and <= InputBinding.Switch10)
            {
                var id = binding - InputBinding.Intercom;
                if (id >= radios.radios.Length) continue;

                var valid = session.Controls.SelectRadio(id);
                if (profile.RadioSwitchIsPtt || (valid && profile.RadioSwitchIsPttOnlyWhenValid)) Press();
            }
            else if (binding == InputBinding.Ptt)
            {
                Press();
            }
            else if (binding == InputBinding.IntercomPTT)
            {
                intercom = true;
            }

        if (!radio) _firstPress = -1;
        else if (_firstPress == -1) _firstPress = MonotonicClock.Ticks;

        if (radio && MillisecondsSince(_firstPress) < profile.PttStartDelay)
        {
            _radio = false;
            _lastPress = -1;
            return;
        }

        // hold it for a while after the release, unless the player switched to another radio
        if (!radio
            && profile.PttReleaseDelay > 0
            && MillisecondsSince(_lastPress) <= profile.PttReleaseDelay
            && selectedBefore == radios.selected)
            radio = true;

        _intercom = intercom;
        _radio = radio;

        void Press()
        {
            _lastPress = MonotonicClock.Ticks;
            radio = true;
        }
    }

    private static double MillisecondsSince(long ticks)
    {
        return new TimeSpan(MonotonicClock.Ticks - ticks).TotalMilliseconds;
    }
}