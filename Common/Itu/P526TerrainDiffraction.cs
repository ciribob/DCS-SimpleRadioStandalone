using System;
using System.Numerics.Tensors;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Itu;

/// <summary>What the script worked out from the ground between two players.</summary>
/// <param name="Edge">ITU's v times the square root of the wavelength. Below 0 for a clear path.</param>
/// <param name="MyHeight">My antenna above the average ground, in metres</param>
/// <param name="OtherHeight">Their antenna above the average ground, in metres</param>
/// <param name="SeaShare">How much of the path is sea, 0 to 1</param>
public readonly record struct GroundPath(double Edge, double MyHeight, double OtherHeight, double SeaShare);

/// <summary>Delta-Bullington diffraction, ITU-R P.526-16 section 4.5.</summary>
public static class P526TerrainDiffraction
{
    // ITU's allowance for ground that isn't one sharp ridge. Lower lets more through.
    private const double RoughGroundDb = 10;

    // Sea water, ITU-R P.527
    public const double SeaRelativePermittivity = 70;
    public const double SeaConductivity = 5;

    private const double EarthRadius = P526Diffraction.EffectiveEarthRadiusKm * 1000;

    private const int SmoothGroundPoints = 32;
    private const int SmoothGroundSamples = SmoothGroundPoints - 1;
    private static readonly double[] SmoothGroundFractions = BuildFractions(false);
    private static readonly double[] SmoothGroundComplements = BuildFractions(true);
    private static readonly double[] SmoothGroundTwos = BuildTwos();

    private static double[] BuildFractions(bool complement)
    {
        var values = new double[SmoothGroundSamples];
        for (var i = 1; i < SmoothGroundPoints; i++)
            values[i - 1] = complement ? 1.0 - (double)i / SmoothGroundPoints : (double)i / SmoothGroundPoints;
        return values;
    }

    private static double[] BuildTwos()
    {
        var values = new double[SmoothGroundSamples];
        Array.Fill(values, 2.0);
        return values;
    }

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
        var seaShare = double.IsFinite(path.SeaShare) ? Math.Clamp(path.SeaShare, 0, 1) : 0;
        if (seaShare > 0)
            loss -= seaShare * SeaGainDb(distance, frequencyHz, otherHeight, myHeight);
        return Math.Max(0, loss);
    }

    public static double ClearPathLossDb(double distance, double frequencyHz, double otherHeight, double myHeight,
        double seaShare)
    {
        var loss = P526Diffraction.DiffractionLossDb(distance, frequencyHz, otherHeight, myHeight);
        var share = double.IsFinite(seaShare) ? Math.Clamp(seaShare, 0, 1) : 0;
        if (share > 0)
            loss -= share * SeaGainDb(distance, frequencyHz, otherHeight, myHeight);
        return Math.Max(0, loss);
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

        // In sight of each other: the point where the ground comes closest to the line.
        // The vector operations below evaluate this loop over the 31 interior points:
        // for i = 1..31:
        //   f = i / 32
        //   u = f * (1 - f)
        //   line = myHeight + f * (otherHeight - myHeight)
        //   bulge = u * distance^2 / (2 * EarthRadius)
        //   edge = max(edge, (bulge - line) * sqrt(2 / (u * distance)))
        Span<double> u = stackalloc double[SmoothGroundSamples];
        Span<double> term = stackalloc double[SmoothGroundSamples];
        Span<double> line = stackalloc double[SmoothGroundSamples];
        Span<double> factor = stackalloc double[SmoothGroundSamples];
        Span<double> value = stackalloc double[SmoothGroundSamples];

        TensorPrimitives.Multiply(SmoothGroundFractions, SmoothGroundComplements, u);

        line.Fill(myHeight);
        TensorPrimitives.Multiply(SmoothGroundFractions, otherHeight - myHeight, term);
        TensorPrimitives.Add(line, term, line);

        TensorPrimitives.Multiply(u, distance * distance / (2 * EarthRadius), value);
        TensorPrimitives.Subtract(value, line, value);

        TensorPrimitives.Multiply(u, distance, factor);
        TensorPrimitives.Divide(SmoothGroundTwos, factor, factor);
        TensorPrimitives.Sqrt(factor, factor);
        TensorPrimitives.Multiply(value, factor, value);

        return TensorPrimitives.Max(value);
    }

    // How far an antenna has to go up to see the other one over smooth ground
    private static double HeightNeeded(double distance, double height, double otherHeight)
    {
        var pastHorizon = distance - Math.Sqrt(2 * EarthRadius * otherHeight);
        return pastHorizon <= 0 ? 0 : pastHorizon * pastHorizon / (2 * EarthRadius) - height;
    }
}
