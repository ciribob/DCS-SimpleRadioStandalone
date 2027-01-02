using System;

namespace SRS.Audio.Noise;

/// <summary>The noise no receiver can do without: that of warmth.</summary>
internal static class ReceiverNoise
{
    private const double Boltzmann = 1.380649e-23;
    private const double Temperature = 290.0; // K
    private const double BandwidthHz = 4500;

    // k*T0*B in watts -> dBm. At 290 K this is -174 dBm/Hz + 10*log10(B)
    public static readonly double ThermalPowerDbm = 10.0 * Math.Log10(Boltzmann * Temperature * BandwidthHz * 1_000.0);
}
