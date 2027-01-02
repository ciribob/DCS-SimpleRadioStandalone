using System;
using SRS.Protocol.Player;

namespace SRS.Radios.Itu;

/// <summary>Delta-Bullington diffraction, ITU-R P.526-16 section 4.5.</summary>
internal static class P526TerrainDiffraction
{
    // ITU's allowance for ground that isn't one sharp ridge. Lower lets more through.
    private const double RoughGroundDb = 10;

    // Sea water, ITU-R P.527
    public const double SeaRelativePermittivity = 70;
    public const double SeaConductivity = 5;

    private const double EarthRadius = P526Diffraction.EffectiveEarthRadiusKm * 1000;
    private const int SmoothGroundPoints = 32;

    /// <summary>In dB, with hills in between.</summary>
    /// <param name="distance">Along the ground, in m.</param>
    public static double LossDb(double distance, double frequencyHz, GroundPath path)
    {
        if (!double.IsFinite(distance) || distance <= 0 ||
            !double.IsFinite(frequencyHz) || frequencyHz <= 0)
            return 0;

        var wavelength = RadioCalculator.FrequencyToWaveLength(frequencyHz);
        var myHeight = Math.Max(path.MyHeight, P526Diffraction.MinimumAntennaHeightMeters);
        var otherHeight = Math.Max(path.OtherHeight, P526Diffraction.MinimumAntennaHeightMeters);

        // The real ground, with its hills
        var hills = EdgeLossDb(distance, wavelength, path.Edge);

        // What smooth ground alone would cost, less the part of it the edge formula already covers
        var ground = P526Diffraction.DiffractionLossDb(distance, frequencyHz, otherHeight, myHeight);
        var covered = EdgeLossDb(distance, wavelength, SmoothEdge(distance, myHeight, otherHeight));

        var loss = hills + Math.Max(0, ground - covered);
        return Math.Max(0, loss - SeaGain(distance, frequencyHz, otherHeight, myHeight, path.SeaShare));
    }

    /// <summary>In dB, if nothing but the horizon is in between.</summary>
    public static double ClearPathLossDb(double distance, double frequencyHz, double otherHeight, double myHeight,
        double seaShare)
    {
        var loss = P526Diffraction.DiffractionLossDb(distance, frequencyHz, otherHeight, myHeight);
        return Math.Max(0, loss - SeaGain(distance, frequencyHz, otherHeight, myHeight, seaShare));
    }

    // For the part of the way that is sea
    private static double SeaGain(double distance, double frequencyHz, double otherHeight, double myHeight, double seaShare)
    {
        var share = double.IsFinite(seaShare) ? Math.Clamp(seaShare, 0, 1) : 0;
        return share > 0 ? share * SeaGainDb(distance, frequencyHz, otherHeight, myHeight) : 0;
    }

    /// <summary>How much less smooth sea costs than smooth land. Practically nothing above 100 MHz or 100 m.</summary>
    public static double SeaGainDb(double distance, double frequencyHz, double otherHeight, double myHeight)
    {
        var gain = P526Diffraction.DiffractionLossDb(distance, frequencyHz, otherHeight, myHeight)
                   - P526Diffraction.DiffractionLossDb(distance, frequencyHz, otherHeight, myHeight,
                       SeaRelativePermittivity, SeaConductivity);
        return Math.Max(0, gain);
    }

    // Loss over one sharp edge, plus ITU's allowance
    private static double EdgeLossDb(double distance, double wavelength, double edge)
    {
        var loss = P526Diffraction.KnifeEdgeLossDb(edge / Math.Sqrt(wavelength));
        if (loss <= 0) return 0;

        return loss + (1 - Math.Exp(-loss / 6)) * (RoughGroundDb + 0.02 * distance / 1000);
    }

    // The same as Edge, for smooth ground
    private static double SmoothEdge(double distance, double myHeight, double otherHeight)
    {
        var mine = HeightNeeded(distance, myHeight, otherHeight);
        var theirs = HeightNeeded(distance, otherHeight, myHeight);
        if (mine > 0 && theirs > 0) return Math.Sqrt(2 * mine * theirs / distance);

        // In sight of each other: the point where the ground comes closest to the line
        var edge = double.NegativeInfinity;
        for (var i = 1; i < SmoothGroundPoints; i++)
        {
            var f = (double)i / SmoothGroundPoints;
            var u = f * (1 - f);
            var line = myHeight + f * (otherHeight - myHeight);
            var bulge = u * distance * distance / (2 * EarthRadius);
            edge = Math.Max(edge, (bulge - line) * Math.Sqrt(2 / (u * distance)));
        }

        return edge;
    }

    // How far an antenna has to go up to see the other one over smooth ground
    private static double HeightNeeded(double distance, double height, double otherHeight)
    {
        var pastHorizon = distance - Math.Sqrt(2 * EarthRadius * otherHeight);
        return pastHorizon <= 0 ? 0 : pastHorizon * pastHorizon / (2 * EarthRadius) - height;
    }
}
