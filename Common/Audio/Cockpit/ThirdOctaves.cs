using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Cockpit;

/// <summary>
/// The usual bands to describe noise with: three for each doubling of the frequency. These go from 25 Hz to 16 kHz.
/// </summary>
internal static class ThirdOctaves
{
    public const int Count = 29;
    private const int BandAt1000Hz = 16;

    public static float Frequency(int band) => 1000f * MathF.Pow(2f, (band - BandAt1000Hz) / 3f);

    /// <summary>From the lower to the upper edge of a band, in Hz.</summary>
    public static float Width(int band) => Frequency(band) * (MathF.Pow(2f, 1f / 6f) - MathF.Pow(2f, -1f / 6f));

    /// <summary>The band of a frequency, with a fraction: 16.5 is halfway to the next one. Can be out of range.</summary>
    public static float BandOf(float frequency) => BandAt1000Hz + 3f * MathF.Log2(frequency / 1000f);
}
