using System;
using System.Collections.Generic;
using SRS.Protocol.Player;
using SRS.Radios.State;

namespace SRS.Radios;

/// <summary>Which of our radios send the voice. Knows nothing of sockets or sound.</summary>
public static class TransmitDecision
{
    /// <param name="radioPTT">The player wants to talk on the selected radio.</param>
    /// <param name="intercomPTT">The player wants to talk on the intercom.</param>
    /// <param name="isSpeaking">For an open microphone: whether somebody speaks, or has a moment ago. Only asked then.</param>
    /// <param name="sendingOn">The radio that shows as sending, or -1.</param>
    /// <returns>None if the player isn't talking, or can't.</returns>
    public static List<Radio> Decide(PlayerRadios player, bool radioPTT, bool intercomPTT, Func<bool> isSpeaking,
        out int sendingOn)
    {
        sendingOn = -1;
        var intercom = player.radios[0];

        // An open intercom microphone, unless the player talks on a radio. The Gazelle has one, but doesn't say whether it
        // is transmitting, so that has to be worked out here.
        var hotMic = player.intercomHotMic && player.selected != 0 && !radioPTT;
        if ((hotMic || intercomPTT) && intercom.modulation == Modulation.INTERCOM)
        {
            sendingOn = 0;
            return !player.intercomHotMic || isSpeaking() ? [intercom] : [];
        }

        var transmitting = new List<Radio>();
        if (!radioPTT) return transmitting;

        var selected = player.selected;
        if (selected >= 0 && selected < player.radios.Length && CanTransmit(player.radios[selected]))
        {
            sendingOn = selected;
            transmitting.Add(player.radios[selected]);
        }

        if (!player.simultaneousTransmission) return transmitting;

        // outside an aircraft (AWACS), a selected intercom means only the intercom
        if (selected == 0 && intercom.modulation == Modulation.INTERCOM && !player.inAircraft)
        {
            sendingOn = 0;
            return [intercom];
        }

        for (var i = 0; i < player.radios.Length; i++)
        {
            var radio = player.radios[i];
            if (radio is not { simul: true } || !CanTransmit(radio) || transmitting.Contains(radio)) continue;

            if (sendingOn == -1) sendingOn = i;
            transmitting.Add(radio);
        }

        return transmitting;
    }

    private static bool CanTransmit(Radio? radio)
    {
        return radio != null
               && radio.modulation != Modulation.DISABLED
               && (radio.freq > 100 || radio.modulation == Modulation.INTERCOM)
               && !radio.rxOnly;
    }
}
