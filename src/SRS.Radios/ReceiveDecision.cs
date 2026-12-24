using System.Collections.Generic;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;

namespace SRS.Radios;

/// <summary>The server settings the receive decision depends on.</summary>
public readonly record struct ReceiveSettings(
    IReadOnlyCollection<double> GlobalFrequencies,
    bool StrictEncryption,
    bool LineOfSightEnabled,
    bool DistanceEnabled,
    bool IrlRadioTx);

/// <summary>Where a voice comes from.</summary>
/// <param name="LineOfSightLoss">0 is a full line of sight, 1 none.</param>
public sealed record Transmitter(LatLngPosition Position, float LineOfSightLoss);

/// <summary>
///     Which of our radios hear an incoming voice packet, in playback priority order. Kept separate from
///     VoiceReceiver so it can be tested without sockets, audio or singletons.
///     Remaining quirks are listed in docs/architecture/known-bugs.md.
/// </summary>
public static class ReceiveDecision
{
    /// <summary>
    ///     Decides which radios receive <paramref name="packet" />. As before, encryption is cleared in the packet
    ///     for any global frequency.
    /// </summary>
    /// <param name="transmitter">Null if we don't know the sending client.</param>
    public static List<RadioReceivingPriority> Decide(UDPVoicePacket packet, PlayerRadios myRadios,
        LatLngPosition myPosition, Transmitter transmitter, List<int> blockedRadios, ReceiveSettings settings)
    {
        var frequencyCount = packet.Frequencies.Length;
        var priorities = new List<RadioReceivingPriority>(frequencyCount);

        for (var i = 0; i < frequencyCount; i++)
        {
            var globalFrequency = Contains(settings.GlobalFrequencies, packet.Frequencies[i]);

            if (globalFrequency)
                //remove encryption for global
                packet.Encryptions[i] = 0;

            var radio = myRadios.CanHearTransmission(
                packet.Frequencies[i],
                (Modulation)packet.Modulations[i],
                packet.Encryptions[i],
                settings.StrictEncryption,
                packet.UnitId,
                blockedRadios,
                out var state,
                out var decryptable);

            var losLoss = 0.0f;
            var receivePowerLossPercent = 0.0;

            if (radio != null && state != null)
                if (radio.modulation == Modulation.INTERCOM
                    || (radio.modulation == Modulation.MIDS // ignore LOS and distance: assume a Link16 network
                        && !blockedRadios.Contains(state.ReceivedOn))
                    || globalFrequency
                    || (HasLineOfSight(packet.Frequencies[i], (Modulation)packet.Modulations[i], myPosition,
                            transmitter, settings, out losLoss)
                        && InRange(packet.Frequencies[i], myPosition, transmitter, settings,
                            out receivePowerLossPercent)
                        && !blockedRadios.Contains(state.ReceivedOn)))
                    priorities.Add(new RadioReceivingPriority
                    {
                        Decryptable = decryptable,
                        Encryption = packet.Encryptions[i],
                        Frequency = packet.Frequencies[i],
                        LineOfSightLoss = losLoss,
                        Modulation = packet.Modulations[i],
                        ReceivingPowerLossPercent = receivePowerLossPercent,
                        ReceivingRadio = radio,
                        ReceivingState = state
                    });
        }

        // Sort receiving radios to play audio on the correct one
        var selected = myRadios.selected;
        priorities.Sort((x, y) => Compare(x, y, selected));
        return priorities;
    }

    private static bool Contains(IReadOnlyCollection<double> frequencies, double frequency)
    {
        foreach (var f in frequencies)
            if (f == frequency)
                return true;
        return false;
    }

    /// <summary>Our radios that can't receive because we're transmitting on them (IRL_RADIO_TX).</summary>
    public static List<int> BlockedRadios(PlayerRadios myRadios, bool pttPressed, bool irlRadioTx)
    {
        var transmitting = new List<int>();
        if (!irlRadioTx) return transmitting;

        if (!pttPressed && !myRadios.ptt) return transmitting;

        //Currently transmitting - PTT must be true - figure out if we can hear on those radios
        // -1: some aircraft report that no radio is selected
        var selected = myRadios.selected;
        if (selected >= 0 && selected < myRadios.radios.Length &&
            BlocksWhileTransmitting(myRadios.radios[selected].modulation))
            transmitting.Add(selected);

        if (myRadios.simultaneousTransmission)
            // Skip intercom
            for (var i = 1; i < 11; i++)
            {
                var radio = myRadios.radios[i];
                if (BlocksWhileTransmitting(radio.modulation) && radio.simul && i != myRadios.selected)
                    transmitting.Add(i);
            }

        return transmitting;
    }

    /// <summary>Half-duplex radios. HAVEQUICK, SATCOM and intercom can receive while transmitting.</summary>
    private static bool BlocksWhileTransmitting(Modulation modulation)
    {
        return modulation is Modulation.AM or Modulation.FM or Modulation.SINCGARS or Modulation.MIDS;
    }

    public static int Compare(RadioReceivingPriority x, RadioReceivingPriority y, int selectedRadio)
    {
        var xScore = 0;
        var yScore = 0;

        if (x.ReceivingRadio == null || x.ReceivingState == null) return 1;

        if (y.ReceivingRadio == null || y.ReceivingState == null) return -1;

        if (x.Decryptable) xScore += 16;

        if (y.Decryptable) yScore += 16;

        if (selectedRadio == x.ReceivingState.ReceivedOn) xScore += 8;

        if (selectedRadio == y.ReceivingState.ReceivedOn) yScore += 8;

        if (x.ReceivingRadio.volume > 0) xScore += 4;

        if (y.ReceivingRadio.volume > 0) yScore += 4;

        return yScore - xScore;
    }

    public static bool HasLineOfSight(double frequency, Modulation modulation, LatLngPosition myPosition,
        Transmitter transmitter,
        ReceiveSettings settings, out float losLoss)
    {
        losLoss = 0; //0 is NO LOSS
        if (!settings.LineOfSightEnabled) return true;

        //anything below 30 MHz and AM ignore (AM stand-in for actual HF modulations)
        if (modulation == Modulation.AM && frequency <= RadioCalculator.HF_FREQUENCY_LOS_IGNORED)
            //assume HF is bouncing off the sky for now
            return true;

        if (transmitter != null)
        {
            var clientLatLng = transmitter.Position;
            if (myPosition == null || clientLatLng == null || !myPosition.IsValid() || !clientLatLng.IsValid())
                return true;

            losLoss = transmitter.LineOfSightLoss;
            return transmitter.LineOfSightLoss < 1.0f; // 1.0 or greater  is TOTAL loss
        }

        losLoss = 0;
        return false;
    }

    public static bool InRange(double frequency, LatLngPosition myPosition, Transmitter transmitter,
        ReceiveSettings settings, out double signalStrength)
    {
        signalStrength = 0;
        if (!settings.DistanceEnabled) return true;

        if (transmitter != null)
        {
            var clientLatLng = transmitter.Position;
            //No DCS Position - do we have LotATC Position?
            if (myPosition == null || clientLatLng == null || !myPosition.IsValid() || !clientLatLng.IsValid())
                return true;

            //Calculate with Haversine (distance over ground) + Pythagoras (crow flies distance)
            var dist = RadioCalculator.CalculateDistanceHaversine(myPosition, clientLatLng);

            var max = RadioCalculator.FriisMaximumTransmissionRange(frequency);
            // % loss of signal
            // 0 is no loss 1.0 is full loss
            signalStrength = dist / max;

            return max > dist;
        }

        return false;
    }
}
