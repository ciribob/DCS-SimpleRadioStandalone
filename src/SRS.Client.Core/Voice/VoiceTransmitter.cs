using System;
using System.Collections.Generic;
using NLog;
using SRS.Audio;
using SRS.Audio.Receiving;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios;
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
        var player = session.Player.Radios; // the same for the whole frame
        if (connection.Ready && player.IsCurrent())
        {
            var radios = TransmittingRadios(player, speech, out var sendingOn);
            if (radios.Count > 0)
                try
                {
                    return Send(opus, player, radios, sendingOn);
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

    private ClientAudio Send(byte[] opus, PlayerRadios player, List<Radio> radios, int sendingOn)
    {
        var frequencies = new List<double>(radios.Count);
        var encryptions = new List<byte>(radios.Count);
        var modulations = new List<byte>(radios.Count);
        var unitId = player.unitId;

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

        var main = player.radios[sendingOn];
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
            Modulation = (Modulation)modulations[0],
            EncodedAudio = opus,
            Encryption = encryptions[0],
            Volume = 1,
            Decryptable = true,
            ReceivedRadio = sendingOn,
            PacketNumber = sender.NextNumber,
            OriginalClientGuid = session.Guid,
            Ambient = player.ambient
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

    private List<Radio> TransmittingRadios(PlayerRadios player, bool speech, out int sendingOn)
    {
        sendingOn = -1;
        if (session.TransmitInhibited) return [];

        return TransmitDecision.Decide(player, ptt.Radio, ptt.Intercom, () => IsSpeaking(speech), out sendingOn);
    }

    /// <summary>Also for a while after the last word.</summary>
    private bool IsSpeaking(bool speech)
    {
        if (speech) _lastSpeech = MonotonicClock.Ticks;
        return speech || new TimeSpan(MonotonicClock.Ticks - _lastSpeech).TotalMilliseconds <
            session.Settings.Current.VOXMinimumTime;
    }
}
