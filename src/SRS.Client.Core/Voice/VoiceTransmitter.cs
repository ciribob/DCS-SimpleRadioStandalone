using System;
using System.Collections.Generic;
using NLog;
using SRS.Audio;
using SRS.Audio.Receiving;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;

namespace SRS.Client.Core.Voice;

/// <summary>Sends the player's voice on the radios they are talking on, if any.</summary>
internal sealed class VoiceTransmitter(
    ClientSession session,
    PushToTalk ptt,
    VoiceConnection connection,
    VoiceSender sender,
    IVoiceOutput output)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private long _lastSpeech;
    private volatile bool _stopped;

    /// <summary>Call this for every frame of the microphone, also while the player isn't talking.</summary>
    /// <param name="opus">The frame, encoded. The packet keeps it.</param>
    /// <param name="speech">Whether somebody speaks. Always true without voice detection.</param>
    /// <returns>What was sent, or null.</returns>
    public ClientAudio? Send(byte[] opus, bool speech)
    {
        // the microphone can still be running
        if (_stopped) return null;

        // without a game or External AWACS mode there are no radios to send on
        if (connection.Ready && session.Player.Radios.IsCurrent())
        {
            var radios = TransmittingRadios(speech, out var sendingOn);
            if (radios.Count > 0)
                try
                {
                    return Send(opus, radios, sendingOn);
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Exception Sending Audio Message " + e.Message);
                    return null;
                }
        }

        End();
        return null;
    }

    /// <summary>The connection ends: no longer sending, without a tone. For good.</summary>
    internal void Stop()
    {
        _stopped = true;
        session.Player.Sending.IsSending = false;
    }

    private ClientAudio Send(byte[] opus, List<Radio> radios, int sendingOn)
    {
        var frequencies = new List<double>(radios.Count);
        var encryptions = new List<byte>(radios.Count);
        var modulations = new List<byte>(radios.Count);
        var unitId = session.Player.Radios.unitId;

        foreach (var radio in radios)
        {
            var encryption = radio.enc ? radio.encKey : (byte)0;

            // differently named radios can be on the same frequency
            var alreadyIncluded = false;
            for (var i = 0; i < frequencies.Count && !alreadyIncluded; i++)
                alreadyIncluded = frequencies[i] == radio.freq && modulations[i] == (byte)radio.modulation &&
                                  encryptions[i] == encryption;
            if (alreadyIncluded) continue;

            // an instructor can be on the intercom of another aircraft
            if (radio.modulation == Modulation.INTERCOM && radio.IntercomUnitId > 0) unitId = radio.IntercomUnitId;

            frequencies.Add(radio.freq);
            encryptions.Add(encryption);
            modulations.Add((byte)radio.modulation);
        }

        sender.Send(connection, opus, frequencies.ToArray(), modulations.ToArray(), encryptions.ToArray(), unitId);

        var main = session.Player.Radios.radios[sendingOn];
        var sending = session.Player.Sending;
        if (main != null && (!sending.IsSending || sending.SendingOn != sendingOn))
            output.TransmissionStarted(sendingOn, main.enc && main.encKey > 0, main.modulation);

        session.Player.Sending = new RadioSendingState
        {
            IsSending = true,
            LastSentAt = MonotonicClock.Ticks,
            SendingOn = sendingOn
        };

        return new ClientAudio
        {
            Frequency = frequencies[0],
            Modulation = modulations[0],
            EncodedAudio = opus,
            Encryption = encryptions[0],
            Volume = 1,
            Decryptable = true,
            LineOfSightLoss = 0,
            RecevingPower = 0,
            ReceivedRadio = sendingOn,
            PacketNumber = sender.NextNumber,
            ReceiveTime = MonotonicClock.Ticks,
            OriginalClientGuid = session.Guid,
            Ambient = session.Player.Radios.ambient
        };
    }

    /// <summary>The player no longer talks, or can't.</summary>
    internal void End()
    {
        var sending = session.Player.Sending;
        if (!sending.IsSending) return;
        sending.IsSending = false;
        if (sending.SendingOn < 0) return;

        var radio = session.Player.Radios.radios[sending.SendingOn];
        output.TransmissionEnded(sending.SendingOn, radio.modulation);
    }

    /// <param name="sendingOn">The radio that shows as sending, or -1.</param>
    private List<Radio> TransmittingRadios(bool speech, out int sendingOn)
    {
        sendingOn = -1;
        if (session.TransmitInhibited) return [];

        var player = session.Player.Radios;
        var radioPTT = ptt.Radio;
        var intercom = player.radios[0];

        // An open intercom microphone, unless the player talks on a radio. The Gazelle has one, but doesn't say whether it
        // is transmitting, so that has to be worked out here.
        var hotMic = player.intercomHotMic && player.selected != 0 && !radioPTT;
        if ((hotMic || ptt.Intercom) && intercom.modulation == Modulation.INTERCOM)
        {
            sendingOn = 0;
            if (!player.intercomHotMic) return [intercom];

            if (speech) _lastSpeech = MonotonicClock.Ticks;
            else if (new TimeSpan(MonotonicClock.Ticks - _lastSpeech).TotalMilliseconds >=
                     session.Settings.Current.VOXMinimumTime) return [];

            return [intercom];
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

    private static bool CanTransmit(Radio radio)
    {
        return radio != null
               && radio.modulation != Modulation.DISABLED
               && (radio.freq > 100 || radio.modulation == Modulation.INTERCOM)
               && !radio.rxOnly;
    }
}
