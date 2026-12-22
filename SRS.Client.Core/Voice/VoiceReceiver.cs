using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;

/// <summary>
///     Plays received voice on the radios that hear it, and passes it on for radios that retransmit. Which radios those are
///     is up to <see cref="ReceiveDecision" />.
/// </summary>
public sealed class VoiceReceiver(
    ClientSession session,
    PushToTalk ptt,
    UDPVoiceHandler connection,
    IVoiceOutput output)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly int MinimumLength = UDPVoicePacket.PacketHeaderLength + UDPVoicePacket.FixedPacketLength +
                                                UDPVoicePacket.FrequencySegmentLength;

    private readonly byte[] _guid = Encoding.ASCII.GetBytes(session.Guid);
    private readonly CancellationTokenSource _stop = new();

    public void Start()
    {
        new Thread(Run) { IsBackground = true, Name = "SRS voice receiver" }.Start();
    }

    /// <summary>For good: it can't be started again.</summary>
    public void Stop()
    {
        _stop.Cancel();
    }

    private void Run()
    {
        while (true)
            try
            {
                var bytes = connection.EncodedAudio.Take(_stop.Token);
                if (bytes != null && bytes.Length >= MinimumLength) Receive(bytes);
            }
            catch (OperationCanceledException)
            {
                Logger.Info("UDP Audio Decode - Stopping.");
                return;
            }
            catch (Exception ex)
            {
                if (!_stop.IsCancellationRequested) Logger.Error(ex, "Failed to decode audio from Packet");
            }
    }

    private void Receive(byte[] bytes)
    {
        // not until the server has told us about ourselves
        if (!session.Clients.TryGetValue(session.Guid, out var self) || self == null) return;
        var radios = session.Player.Radios;
        if (!radios.IsCurrent()) return;

        var packet = UDPVoicePacket.DecodeVoicePacket(bytes);
        if (packet == null) return;

        // the same settings for the whole packet
        var server = session.Server.Current;
        var globalFrequencies = session.Server.GlobalFrequencies;
        session.Clients.TryGetValue(packet.Guid, out var transmitter);

        var receiving = ReceiveDecision.Decide(packet, radios, session.Player.Side.LngLngPosition, transmitter,
            ReceiveDecision.BlockedRadios(radios, ptt.Radio, server.RealisticRadioTx),
            new ReceiveSettings(globalFrequencies, server.StrictRadioEncryption, server.LineOfSightEnabled,
                server.DistanceLimitEnabled, server.RealisticRadioTx));
        if (receiving.Count == 0) return;

        if (transmitter is not { Muted: true })
            for (var i = 0; i < receiving.Count; i++)
            {
                var state = receiving[i].ReceivingState;
                session.Player.Receiving[state.ReceivedOn] = new RadioReceivingState
                {
                    IsSecondary = state.IsSecondary,
                    IsSimultaneous = i > 0,
                    LastReceivedAt = MonotonicClock.Ticks,
                    ReceivedOn = state.ReceivedOn,
                    SentBy = server.ShowTransmitterName && session.Settings.Current.ShowTransmitterName
                        ? transmitter?.Name ?? ""
                        : ""
                };

                // one radio is enough, unless transmissions on the same frequency should disturb each other
                if (i > 0 && !server.RealisticRadioRxInterference) continue;

                var audio = Describe(packet, receiving[i], transmitter);
                audio.NoAudioEffects = server.RadioEffectOverride && globalFrequencies.Contains(audio.Frequency);
                output.Play(audio);
            }

        Retransmit(packet, receiving, server.RetransmissionNodeLimit, globalFrequencies);
    }

    private static ClientAudio Describe(UDPVoicePacket packet, RadioReceivingPriority on, SRClientBase transmitter)
    {
        return new ClientAudio
        {
            ClientGuid = packet.Guid,
            OriginalClientGuid = packet.OriginalClientGuid,
            EncodedAudio = packet.AudioPart1Bytes,
            PacketNumber = packet.PacketNumber,
            UnitId = packet.UnitId,
            ReceiveTime = MonotonicClock.Ticks,
            Frequency = on.Frequency,
            Modulation = on.Modulation,
            Volume = VolumeConversionHelper.ConvertRadioVolumeSlider(on.ReceivingRadio.volume),
            ReceivedRadio = on.ReceivingState.ReceivedOn,
            Encryption = on.Encryption,
            Decryptable = on.Decryptable,
            RadioReceivingState = on.ReceivingState,
            IsSecondary = on.ReceivingState.IsSecondary,
            // 1.0 or more is total loss
            RecevingPower = on.ReceivingPowerLossPercent,
            LineOfSightLoss = on.LineOfSightLoss,
            // someone the server hasn't told us about has none
            Ambient = transmitter == null ? null : transmitter.RadioInfo?.ambient ?? new Ambient()
        };
    }

    private void Retransmit(UDPVoicePacket packet, List<RadioReceivingPriority> receiving, int nodeLimit,
        IReadOnlyCollection<double> globalFrequencies)
    {
        // our own transmission comes back on test frequencies
        if (packet.Guid == session.Guid) return;
        if (nodeLimit < packet.RetransmissionCount) return;

        // what we understand, and didn't hear on guard or on a global frequency
        var receivedOn = receiving.Where(on =>
            (on.Decryptable || on.Encryption == 0)
            && on.ReceivingRadio.retransmit
            && !on.ReceivingState.IsSecondary
            && !globalFrequencies.Any(frequency =>
                DCSPlayerRadioInfo.FreqCloseEnough(on.ReceivingRadio.freq, frequency))
        ).ToList();
        if (receivedOn.Count == 0) return;

        // not on the frequencies it came from, or it would go round in circles
        var sendOn = session.Player.Radios.radios.Where(radio =>
            radio.retransmit
            && !receivedOn.Any(on => DCSPlayerRadioInfo.FreqCloseEnough(radio.freq, on.Frequency))
        ).ToList();
        if (sendOn.Count == 0) return;

        connection.Send(new UDPVoicePacket
        {
            GuidBytes = _guid,
            AudioPart1Bytes = packet.AudioPart1Bytes,
            AudioPart1Length = packet.AudioPart1Length,
            Frequencies = sendOn.Select(radio => radio.freq).ToArray(),
            UnitId = session.Player.Radios.unitId,
            Encryptions = sendOn.Select(radio => radio.enc ? radio.encKey : (byte)0).ToArray(),
            Modulations = sendOn.Select(radio => (byte)radio.modulation).ToArray(),
            PacketNumber = packet.PacketNumber,
            OriginalClientGuidBytes = packet.OriginalClientGuidBytes,
            RetransmissionCount = (byte)(packet.RetransmissionCount + 1u)
        });
    }
}