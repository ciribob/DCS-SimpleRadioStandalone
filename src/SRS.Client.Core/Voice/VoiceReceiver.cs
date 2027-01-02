using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using NLog;
using SRS.Audio;
using SRS.Audio.RadioModels;
using SRS.Audio.Receiving;
using SRS.Audio.ThirdParty.Speex;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios;
using SRS.Radios.State;

namespace SRS.Client.Core.Voice;

/// <summary>
///     Plays received voice on the radios that hear it, and passes it on for radios that retransmit. Which radios those are
///     is up to <see cref="ReceiveDecision" />.
/// </summary>
internal sealed class VoiceReceiver(
    ClientSession session,
    PushToTalk ptt,
    VoiceConnection connection,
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
        if (packet == null || !ShortGuid.TryDecode(packet.Guid, out var sender)
                           || !ShortGuid.TryDecode(packet.OriginalClientGuid, out var originalSender))
            return; // not a valid client, see ServerConnection

        // the same settings for the whole packet
        var server = session.Server.Current;
        var globalFrequencies = session.Server.GlobalFrequencies;
        session.Clients.TryGetValue(packet.Guid, out var transmitter);
        if (transmitter is { Muted: true }) return; // neither played nor retransmitted

        var receiving = ReceiveDecision.Decide(packet, radios, session.Player.Side.LngLngPosition,
            transmitter == null ? null : Place(transmitter),
            ReceiveDecision.BlockedRadios(radios, ptt.Radio, server.RealisticRadioTx),
            new ReceiveSettings(globalFrequencies, server.StrictRadioEncryption, server.LineOfSightEnabled,
                server.DistanceLimitEnabled, SensitivityOf));
        if (receiving.Count == 0) return;

        output.Play(new ClientAudio
        {
            ClientGuid = sender,
            OriginalClientGuid = originalSender,
            EncodedAudio = packet.AudioPart1Bytes,
            PacketNumber = packet.PacketNumber,
            UnitId = packet.UnitId,
            Ambient = transmitter?.RadioInfo?.ambient ?? new Ambient(),
            // one radio is enough, unless transmissions on the same frequency should disturb each other
            Receivers = receiving.Take(server.RealisticRadioRxInterference ? receiving.Count : 1)
                .Select(on => Describe(on,
                    server.RadioEffectOverride && globalFrequencies.Contains(on.Frequency))).ToArray()
        });

        Retransmit(packet, radios, receiving, server.RetransmissionNodeLimit, globalFrequencies);
    }

    /// <summary>Only what belongs to where our own position comes from counts.</summary>
    private Transmitter Place(RemoteClient transmitter)
    {
        return session.Player.UsesPositionSource
            ? new Transmitter(transmitter.LatLngPosition, transmitter.IsVisible != false)
            : new Transmitter(transmitter.LatLngPosition, Terrain: transmitter.Terrain);
    }

    private double SensitivityOf(Radio radio)
    {
        return session.Sounds.Models
            .GetRxSpec(radio.modulation.IsIntercomLike() ? RadioModelFactory.Intercom : radio.model).SensitivityDbm;
    }

    private static ClientAudioReceiver Describe(RadioReceivingPriority on, bool noEffects)
    {
        return new ClientAudioReceiver
        {
            Frequency = on.Frequency,
            Modulation = (Modulation)on.Modulation,
            Volume = Decibels.ConvertRadioVolumeSlider(on.ReceivingRadio.volume),
            ReceivedRadio = on.ReceivingState.ReceivedOn,
            Encryption = on.Encryption,
            Decryptable = on.Decryptable,
            IsSecondary = on.ReceivingState.IsSecondary,
            NoAudioEffects = noEffects,
            ReceivedPowerDbm = on.ReceivedPowerDbm
        };
    }

    private void Retransmit(UDPVoicePacket packet, PlayerRadios radios, List<RadioReceivingPriority> receiving,
        int nodeLimit, IReadOnlyCollection<double> globalFrequencies)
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
                RadioData.FreqCloseEnough(on.ReceivingRadio.freq, frequency))
        ).ToList();
        if (receivedOn.Count == 0) return;

        // not on the frequencies it came from, or it would go round in circles
        var sendOn = radios.radios.Where(radio =>
            radio.retransmit
            && !receivedOn.Any(on => RadioData.FreqCloseEnough(radio.freq, on.Frequency))
        ).ToList();
        if (sendOn.Count == 0) return;

        connection.Send(new UDPVoicePacket
        {
            GuidBytes = _guid,
            AudioPart1Bytes = packet.AudioPart1Bytes,
            AudioPart1Length = packet.AudioPart1Length,
            Frequencies = sendOn.Select(radio => radio.freq).ToArray(),
            UnitId = radios.unitId,
            Encryptions = sendOn.Select(radio => radio.enc ? radio.encKey : (byte)0).ToArray(),
            Modulations = sendOn.Select(radio => (byte)radio.modulation).ToArray(),
            PacketNumber = packet.PacketNumber,
            OriginalClientGuidBytes = packet.OriginalClientGuidBytes,
            RetransmissionCount = (byte)(packet.RetransmissionCount + 1u)
        });
    }
}
