using System;

using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Itu;

/// <summary>
///     Smooth-earth diffraction loss from ITU-R P.526-16 §3.2 (10 MHz and above).
///     Uses the §3.1.1 numerical calculation for over-horizon paths.
/// </summary>
public static class P526Diffraction
{
    public const double MinimumFrequencyMHz = 10.0;

    public const double EarthRadiusKm = 6.3781e3;

    // Standard atmosphere effective Earth radius (k = 4/3).
    public const double EffectiveEarthRadiusKm = EarthRadiusKm * 4.0 / 3.0;

    // Average ground electrical characteristics used by §3.1.1.
    public const double GroundRelativePermittivity = 15.0;
    public const double GroundConductivity = 0.005; // S/m

    // Avoid singular diffraction values for sea-level/missing altitude positions.
    public const double MinimumAntennaHeightMeters = 1.0;

    /// <summary>Single knife-edge diffraction loss, ITU-R P.526-16 §4.1 equation (31).</summary>
    public static double KnifeEdgeLossDb(double v)
    {
        if (v <= -0.78)
            return 0;

        return 6.9 + 20 * Math.Log10(Math.Sqrt((v - 0.1) * (v - 0.1) + 1) + v - 0.1);
    }

    /// <summary>
    ///     Calculates spherical-earth diffraction loss in dB.
    /// </summary>
    /// <param name="distanceMeters">Great-circle ground distance between antennas.</param>
    /// <param name="frequencyHz">Carrier frequency in Hz.</param>
    /// <param name="transmitterHeightMeters">Transmitting antenna height above the smooth earth surface.</param>
    /// <param name="receiverHeightMeters">Receiving antenna height above the smooth earth surface.</param>
    /// <param name="permittivity">Relative permittivity of the ground or sea surface.</param>
    /// <param name="conductivity">Conductivity of the ground or sea surface, in S/m.</param>
    public static double DiffractionLossDb(
        double distanceMeters,
        double frequencyHz,
        double transmitterHeightMeters,
        double receiverHeightMeters,
        double permittivity = GroundRelativePermittivity,
        double conductivity = GroundConductivity)
    {
        if (!double.IsFinite(distanceMeters) || distanceMeters <= 0 ||
            !double.IsFinite(frequencyHz) || frequencyHz <= 0 ||
            !double.IsFinite(transmitterHeightMeters) || !double.IsFinite(receiverHeightMeters))
            return 0;

        var frequencyMHz = frequencyHz / RadioCalculator.MHz;
        if (frequencyMHz < MinimumFrequencyMHz)
            return 0;

        var distanceKm = distanceMeters / 1000.0;
        var h1Km = Math.Max(transmitterHeightMeters, MinimumAntennaHeightMeters) / 1000.0;
        var h2Km = Math.Max(receiverHeightMeters, MinimumAntennaHeightMeters) / 1000.0;

        var aeKm = EffectiveEarthRadiusKm;

        // Eq. (21): marginal LoS distance.
        var dLosKm = Math.Sqrt(2 * aeKm) * (Math.Sqrt(h1Km) + Math.Sqrt(h2Km));

        if (distanceKm >= dLosKm)
        {
            // Over the horizon: use the §3.1.1 calculation directly.
            var overHorizonLoss = CalculateOverHorizonLossDb(
                distanceKm, frequencyMHz, aeKm, h1Km * 1000.0, h2Km * 1000.0, permittivity, conductivity);
            return Math.Max(0, overHorizonLoss);
        }

        // Eqs. (22)–(22e): smallest clearance between curved earth and the ray.
        var c = (h1Km - h2Km) / (h1Km + h2Km);
        var m = distanceKm * distanceKm / (4 * aeKm * (h1Km + h2Km));
        var sqrtTerm = (3 * c / 2) * Math.Sqrt(3 * m / Math.Pow(m + 1, 3));
        sqrtTerm = Math.Clamp(sqrtTerm, -1.0, 1.0);
        var b = 2 * Math.Sqrt((m + 1) / (3 * m)) *
                Math.Cos(Math.PI / 3 + Math.Acos(sqrtTerm) / 3);
        var d1 = distanceKm / 2 * (1 + b);
        var d2 = distanceKm - d1;

        var hKm = ((h1Km - d1 * d1 / (2 * aeKm)) * d2 +
                   (h2Km - d2 * d2 / (2 * aeKm)) * d1) / distanceKm;

        var wavelengthKm = RadioCalculator.FrequencyToWaveLength(frequencyHz) / 1000.0;

        // Eq. (23): required clearance for zero diffraction loss.
        var hReqKm = 0.552 * Math.Sqrt(d1 * d2 * wavelengthKm / distanceKm);

        if (hKm > hReqKm || hReqKm <= 0)
            return 0;

        // Eq. (24): modified effective earth radius giving marginal LoS at distance d.
        var sumSqrtHeights = Math.Sqrt(h1Km) + Math.Sqrt(h2Km);
        var aemKm = 0.5 * Math.Pow(distanceKm / sumSqrtHeights, 2);

        var ah = CalculateOverHorizonLossDb(
            distanceKm, frequencyMHz, aemKm, h1Km * 1000.0, h2Km * 1000.0, permittivity, conductivity);

        if (ah < 0)
            return 0;

        // Eq. (25): interpolate between the modified-radius loss and zero loss.
        var clearanceRatio = Math.Clamp(hKm / hReqKm, 0.0, 1.0);
        return ah * (1 - clearanceRatio);
    }

    // §3.1.1 numerical calculation. Height inputs are in metres for the practical-unit formulae.
    private static double CalculateOverHorizonLossDb(
        double distanceKm,
        double frequencyMHz,
        double aeKm,
        double h1Meters,
        double h2Meters,
        double epsilon,
        double sigma)
    {
        const bool verticalPolarization = true;

        // Eqs. (11a) and (12a): normalized surface admittance.
        var sigmaTerm = 18000.0 * sigma / frequencyMHz;
        var kH = 0.36 * Math.Pow(aeKm * frequencyMHz, -1.0 / 3.0) *
                 Math.Pow(Math.Pow(epsilon - 1, 2) + sigmaTerm * sigmaTerm, -0.25);
        var kV = kH * Math.Sqrt(epsilon * epsilon + sigmaTerm * sigmaTerm);
        var k = verticalPolarization ? kV : kH;

        // Vertical polarization over land below 20 MHz uses Eq. (16), otherwise beta = 1.
        var beta = 1.0;
        if (verticalPolarization && frequencyMHz <= 20.0)
        {
            var k2 = k * k;
            var k4 = k2 * k2;
            beta = (1 + 1.6 * k2 + 0.67 * k4) / (1 + 4.5 * k2 + 1.53 * k4);
        }

        // Eqs. (14a) and (15a): normalized path length and antenna heights.
        var x = 2.188 * beta * Math.Pow(frequencyMHz, 1.0 / 3.0) *
                Math.Pow(aeKm, -2.0 / 3.0) * distanceKm;
        var y1 = 9.575e-3 * beta * Math.Pow(frequencyMHz, 2.0 / 3.0) *
                 Math.Pow(aeKm, -1.0 / 3.0) * h1Meters;
        var y2 = 9.575e-3 * beta * Math.Pow(frequencyMHz, 2.0 / 3.0) *
                 Math.Pow(aeKm, -1.0 / 3.0) * h2Meters;

        // Eq. (13): 20 log10(E/E0).
        var fieldStrengthDb = DistanceTerm(x) + HeightGainTerm(y1, k, beta) + HeightGainTerm(y2, k, beta);

        // §3.2 defines loss as -20 log10(E/E0).
        return -fieldStrengthDb;
    }

    // Eq. (17a)/(17b).
    private static double DistanceTerm(double x)
    {
        if (x >= 1.6)
            return 11 + 10 * Math.Log10(x) - 17.6 * x;

        return -20 * Math.Log10(x) - 5.6488 * Math.Pow(x, 1.425);
    }

    // Eqs. (18), (18a) and (18b).
    private static double HeightGainTerm(double y, double k, double beta)
    {
        var b = beta * y;
        double gain;

        if (b > 2)
            gain = 17.6 * Math.Sqrt(b - 1.1) - 5 * Math.Log10(b - 1.1) - 8;
        else
            gain = 20 * Math.Log10(b + 0.1 * b * b * b);

        var floor = 2 + 20 * Math.Log10(k);
        return Math.Max(gain, floor);
    }
}
