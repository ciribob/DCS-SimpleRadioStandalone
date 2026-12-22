using System;
using System.Collections.Generic;
using System.Text;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;

/// <summary>Sends the player's voice on the radios they are talking on, if any.</summary>
public sealed class VoiceTransmitter(
    ClientSession session,
    PushToTalk ptt,
    UDPVoiceHandler connection,
    IVoiceOutput output)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly byte[] _guid = Encoding.ASCII.GetBytes(session.Guid);
    private long _lastSpeech;
    private ulong _packetNumber = 1;

    /// <summary>Call this for every frame of the microphone, also while the player isn't talking.</summary>
    /// <param name="opus">The frame, encoded. The packet keeps it.</param>
    /// <param name="speech">Whether somebody speaks. Always true without voice detection.</param>
    /// <returns>What was sent, or null.</returns>
    public ClientAudio Send(byte[] opus, bool speech)
    {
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

    /// <summary>The connection ends: no longer sending, without a tone.</summary>
    internal void Stop()
    {
        session.Player.Sending.IsSending = false;
    }

    private ClientAudio Send(byte[] opus, List<DCSRadio> radios, int sendingOn)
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

        connection.Send(new UDPVoicePacket
        {
            GuidBytes = _guid,
            AudioPart1Bytes = opus,
            AudioPart1Length = (ushort)opus.Length,
            Frequencies = frequencies.ToArray(),
            UnitId = unitId,
            Encryptions = encryptions.ToArray(),
            Modulations = modulations.ToArray(),
            PacketNumber = _packetNumber++,
            OriginalClientGuidBytes = _guid
        });

        var main = session.Player.Radios.radios[sendingOn];
        var sending = session.Player.Sending;
        if (main != null && (!sending.IsSending || sending.SendingOn != sendingOn))
            // the volume isn't converted here, unlike at the end: known bug #68
            output.TransmissionStarted(sendingOn, main.enc && main.encKey > 0, main.volume, main.modulation);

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
            PacketNumber = _packetNumber,
            ReceiveTime = MonotonicClock.Ticks,
            OriginalClientGuid = session.Guid,
            Ambient = session.Player.Radios.ambient
        };
    }

    private void End()
    {
        var sending = session.Player.Sending;
        if (!sending.IsSending) return;
        sending.IsSending = false;
        if (sending.SendingOn < 0) return;

        var radio = session.Player.Radios.radios[sending.SendingOn];
        output.TransmissionEnded(sending.SendingOn, VolumeConversionHelper.ConvertRadioVolumeSlider(radio.volume),
            radio.modulation);
    }

    /// <param name="sendingOn">The radio that shows as sending, or -1.</param>
    private List<DCSRadio> TransmittingRadios(bool speech, out int sendingOn)
    {
        sendingOn = -1;
        if (session.TransmitInhibited) return [];

        var player = session.Player.Radios;
        var radioPtt = ptt.Radio || player.ptt;
        var intercom = player.radios[0];

        // An open intercom microphone, unless the player talks on a radio. The Gazelle has one, but doesn't say whether it
        // is transmitting, so that has to be worked out here.
        var hotMic = player.intercomHotMic && player.selected != 0 && !radioPtt;
        if ((hotMic || ptt.Intercom) && intercom.modulation == Modulation.INTERCOM)
        {
            sendingOn = 0;
            if (!player.intercomHotMic) return [intercom];

            if (speech) _lastSpeech = MonotonicClock.Ticks;
            else if (new TimeSpan(MonotonicClock.Ticks - _lastSpeech).TotalMilliseconds >=
                     session.Settings.Current.VoxMinimumTime) return [];

            return [intercom];
        }

        var transmitting = new List<DCSRadio>();
        if (!radioPtt) return transmitting;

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

    private static bool CanTransmit(DCSRadio radio)
    {
        return radio != null
               && radio.modulation != Modulation.DISABLED
               && (radio.freq > 100 || radio.modulation == Modulation.INTERCOM)
               && !radio.rxOnly;
    }
}