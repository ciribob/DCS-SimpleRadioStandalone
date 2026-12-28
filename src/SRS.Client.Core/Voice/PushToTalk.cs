using System;
using System.Collections.Generic;
using System.Threading;
using SRS.Protocol;
using SRS.Radios;
using SRS.Radios.State;
using SRS.Settings.Input;

namespace SRS.Client.Core.Voice;

/// <summary>
///     Whether the player talks. There are two sources, and either is enough:
///     <list type="bullet">
///         <item>
///             the keys of SRS, see <see cref="Update" />: push-to-talk, radio switches that also transmit, and the delays
///             at the start and the end;
///         </item>
///         <item>
///             the button in the cockpit, which the game reports with the radios. <c>RadioUpdater</c> only takes it over if
///             the user allows that (AllowGamePTT). The delays don't apply to it.
///         </item>
///     </list>
/// </summary>
public sealed class PushToTalk(ClientSession session)
{
    private readonly Lock _showing = new();
    private long _firstPress = -1; // to delay the start
    private volatile bool _intercom;
    private long _lastPress; // to bridge gaps of worn out buttons
    private volatile bool _radioKey;

    /// <summary>The player talks on the selected radio, by key or in the cockpit.</summary>
    public bool Radio => _radioKey || session.Player.Radios.ptt;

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
                if (profile.RadioSwitchIsPTT || (valid && profile.RadioSwitchIsPTTOnlyWhenValid)) Press();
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

        if (radio && MillisecondsSince(_firstPress) < profile.PTTStartDelay)
        {
            _radioKey = false;
            _lastPress = -1;
            ShowSending();
            return;
        }

        // hold it for a while after the release, unless the player switched to another radio
        if (!radio
            && profile.PTTReleaseDelay > 0
            && MillisecondsSince(_lastPress) <= profile.PTTReleaseDelay
            && selectedBefore == session.Player.Radios.selected)
            radio = true;

        _intercom = intercom;
        _radioKey = radio;
        ShowSending();

        void Press()
        {
            _lastPress = MonotonicClock.Ticks;
            radio = true;
        }
    }

    /// <summary>For an open microphone on the intercom: somebody speaks.</summary>
    internal bool IsSpeaking { get; set; }

    /// <summary>What the player says now would get to the server.</summary>
    internal Func<bool>? CanSend { get; init; }

    /// <summary>Shows the radio as sending, or not, as soon as the player talks. Its tones follow from that.</summary>
    internal void ShowSending()
    {
        lock (_showing)
        {
            var radios = session.Player.Radios; // the same all along
            var on = -1;
            var sends = CanSend?.Invoke() == true && radios.IsCurrent() && !session.TransmitInhibited &&
                        TransmitDecision.Decide(radios, Radio, Intercom, () => IsSpeaking, out on).Count > 0;

            var shown = session.Player.Sending;
            if (!sends) on = shown.SendingOn;
            if (shown.IsSending != sends || shown.SendingOn != on)
                session.Player.Sending = new RadioSendingState { IsSending = sends, SendingOn = on };
        }
    }

    private static double MillisecondsSince(long ticks)
    {
        return new TimeSpan(MonotonicClock.Ticks - ticks).TotalMilliseconds;
    }
}