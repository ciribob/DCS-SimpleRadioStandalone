using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.Itu;
using SRS.Radios.State;

namespace SRS.Radios;

/// <summary>What the receive decision depends on besides the radios.</summary>
/// <param name="SensitivityOf">The weakest signal a radio receives, in dBm.</param>
public readonly record struct ReceiveSettings(
    IReadOnlyCollection<double> GlobalFrequencies,
    bool StrictEncryption,
    bool LineOfSightEnabled,
    bool DistanceEnabled,
    Func<Radio, double> SensitivityOf);

/// <summary>Where a voice comes from.</summary>
/// <param name="IsVisible">False if a program that can only say yes or no says that they can't be seen.</param>
/// <param name="Terrain">What the game says about the ground in between. Null if it didn't look yet.</param>
public sealed record Transmitter(LatLngPosition? Position, bool IsVisible = true, TerrainLineOfSight? Terrain = null);

/// <summary>
///     Which of our radios hear an incoming voice packet, in playback priority order. Knows nothing of sockets or sound.
/// </summary>
public static class ReceiveDecision
{
    /// <summary>
    ///     Decides which radios receive <paramref name="packet" />. Clears the encryption in the packet for
    ///     every global frequency.
    /// </summary>
    /// <param name="transmitter">Null if we don't know the sending client.</param>
    public static List<RadioReceivingPriority> Decide(UDPVoicePacket packet, PlayerRadios myRadios,
        LatLngPosition myPosition, Transmitter? transmitter, List<int> blockedRadios, ReceiveSettings settings)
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

            var power = globalFrequency ? Constants.DEFAULT_RECEIVED_POWER_DBM : double.PositiveInfinity;

            if (radio != null && state != null)
                if (radio.modulation == Modulation.INTERCOM
                    || radio.modulation == Modulation.MIDS // no LOS or distance: assume a Link16 network. Not blocked while transmitting either (#169)
                    || globalFrequency
                    || (HasLineOfSight(packet.Frequencies[i], (Modulation)packet.Modulations[i], myPosition,
                            transmitter, settings)
                        && InRange(packet.Frequencies[i], (Modulation)packet.Modulations[i], settings.SensitivityOf(radio),
                            myPosition, transmitter, settings, out power)
                        && !blockedRadios.Contains(state.ReceivedOn)))
                    priorities.Add(new RadioReceivingPriority
                    {
                        Decryptable = decryptable,
                        Encryption = packet.Encryptions[i],
                        Frequency = packet.Frequencies[i],
                        Modulation = packet.Modulations[i],
                        ReceivedPowerDbm = power,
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
    /// <param name="talking">By key or in the cockpit.</param>
    public static List<int> BlockedRadios(PlayerRadios myRadios, bool talking, bool irlRadioTx)
    {
        var transmitting = new List<int>();
        if (!irlRadioTx || !talking) return transmitting;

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

    /// <summary>Radios that can't receive while transmitting. SATCOM and the intercom can. (MIDS is heard all the same, see #169.)</summary>
    private static bool BlocksWhileTransmitting(Modulation modulation)
    {
        return modulation is Modulation.AM or Modulation.FM or Modulation.HAVEQUICK or Modulation.MIDS
            or Modulation.SINCGARS;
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

    /// <summary>
    ///     Whether a program that can only say yes or no says that they can be seen. Terrain in a game and the horizon weaken the
    ///     signal, which is up to <see cref="InRange" />.
    /// </summary>
    public static bool HasLineOfSight(double frequency, Modulation modulation, LatLngPosition myPosition,
        Transmitter? transmitter, ReceiveSettings settings)
    {
        if (IgnoresLineOfSight(frequency, modulation, settings)) return true;
        if (transmitter == null) return false;
        if (!ArePlaced(myPosition, transmitter.Position)) return true;

        return transmitter.IsVisible;
    }

    /// <summary>Whether enough of a signal is left to be received.</summary>
    /// <param name="sensitivity">The weakest signal the radio receives, in dBm.</param>
    public static bool InRange(double frequency, Modulation modulation, double sensitivity, LatLngPosition myPosition,
        Transmitter? transmitter, ReceiveSettings settings, out double power)
    {
        power = Constants.DEFAULT_RECEIVED_POWER_DBM;
        var diffraction = !IgnoresLineOfSight(frequency, modulation, settings);
        if (!settings.DistanceEnabled && !diffraction) return true;
        if (transmitter == null) return !settings.DistanceEnabled;

        //No DCS Position - do we have LotATC Position?
        var terrain = transmitter.Terrain;
        // where both were when the game looked: what it says is only right there
        myPosition = terrain?.MyPosition ?? myPosition;
        var position = terrain?.TheirPosition ?? transmitter.Position;
        if (!ArePlaced(myPosition, position)) return true;

        if (settings.DistanceEnabled)
            power = RadioCalculator.ReceivedPowerDbm(
                RadioCalculator.CalculateDistanceHaversine(myPosition, position), frequency);

        if (diffraction)
        {
            var distance = RadioCalculator.CalculateGroundDistance(myPosition, position);
            power -= terrain?.Ground is { } ground
                ? P526TerrainDiffraction.LossDb(distance, frequency, ground)
                : P526TerrainDiffraction.ClearPathLossDb(distance, frequency, position.alt, myPosition.alt, terrain?.SeaShare ?? 0);
        }

        return power > sensitivity;
    }

    /// <summary>
    ///     Whether a radio could receive anything at all from there: a better one than any, on the lowest frequency that terrain
    ///     matters for, over nothing but sea.
    /// </summary>
    public static bool MayBeInRange(LatLngPosition myPosition, LatLngPosition position)
    {
        const double bestSensitivity = -110;
        var distance = RadioCalculator.CalculateDistanceHaversine(myPosition, position);
        const double frequency = RadioCalculator.HF_FREQUENCY_LOS_IGNORED;
        return RadioCalculator.ReceivedPowerDbm(distance, frequency) - P526Diffraction.DiffractionLossDb(distance, frequency,
            position.alt, myPosition.alt, P526TerrainDiffraction.SeaRelativePermittivity,
            P526TerrainDiffraction.SeaConductivity) > bestSensitivity;
    }

    private static bool IgnoresLineOfSight(double frequency, Modulation modulation, ReceiveSettings settings)
    {
        //anything below 30 MHz and AM ignore (AM stand-in for actual HF modulations)
        //assume HF is bouncing off the sky for now
        return !settings.LineOfSightEnabled ||
               (modulation == Modulation.AM && frequency <= RadioCalculator.HF_FREQUENCY_LOS_IGNORED);
    }

    private static bool ArePlaced([NotNullWhen(true)] LatLngPosition? myPosition, [NotNullWhen(true)] LatLngPosition? position)
    {
        return myPosition != null && position != null && myPosition.IsValid() && position.IsValid();
    }
}
