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
    VoiceSender sender)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan MicrophoneTimeout = TimeSpan.FromMilliseconds(500);
    private long _lastFrame;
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
        _lastFrame = MonotonicClock.Ticks;

        // without a game or External AWACS mode there are no radios to send on
        var player = session.Player.Radios; // the same for the whole frame
        var sendingOn = -1;
        List<Radio> radios = player.IsCurrent() ? TransmittingRadios(player, speech, out sendingOn) : [];
        ptt.ShowSending();
        if (radios.Count == 0 || !connection.Ready) return null;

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

    /// <summary>The microphone works, and the server hears us.</summary>
    internal bool CanSend()
    {
        return !_stopped && connection.Ready && _lastFrame != 0 &&
               MonotonicClock.Ticks - _lastFrame < MicrophoneTimeout.Ticks;
    }

    /// <summary>The connection ends. For good.</summary>
    internal void Stop()
    {
        _stopped = true;
        ptt.ShowSending();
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

        return new ClientAudio
        {
            EncodedAudio = opus,
            Receivers =
            [
                new ClientAudioReceiver
                {
                    Frequency = frequencies[0],
                    Modulation = (Modulation)modulations[0],
                    Encryption = encryptions[0],
                    Volume = 1,
                    Decryptable = true,
                    ReceivedPowerDbm = 0,
                    ReceivedRadio = sendingOn
                }
            ],
            PacketNumber = sender.NextNumber,
            ClientGuid = session.Id,
            OriginalClientGuid = session.Id,
            Ambient = player.ambient
        };
    }

    /// <summary>Nothing comes from the microphone any more.</summary>
    internal void MicrophoneLost()
    {
        _lastFrame = 0;
        ptt.ShowSending();
    }

    private List<Radio> TransmittingRadios(PlayerRadios player, bool speech, out int sendingOn)
    {
        sendingOn = -1;
        if (session.TransmitInhibited) return [];

        return TransmitDecision.Decide(player, ptt.Radio, ptt.Intercom, () => ptt.IsSpeaking = IsSpeaking(speech), out sendingOn);
    }

    /// <summary>Also for a while after the last word.</summary>
    private bool IsSpeaking(bool speech)
    {
        if (speech) _lastSpeech = MonotonicClock.Ticks;
        return speech || new TimeSpan(MonotonicClock.Ticks - _lastSpeech).TotalMilliseconds <
            session.Settings.Current.VOXMinimumTime;
    }
}
