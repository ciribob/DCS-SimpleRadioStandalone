using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using NAudio.Utils;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;

public class RadioCalculator
{
    public const double MHz = 1e6;
    public const double SpeedOfLight = 299_792_458.0;
    public const double k_Boltzmann = 1.380649e-23;
    public const double T0_K = 290.0;
    public static readonly double HF_FREQUENCY_LOS_IGNORED = 3e+7;

    #region Transceiver defaults
    public static readonly double TransmissonPowerdBm = 10 * Math.Log10(10_000/*mW*/);
    public static readonly int RxAntennaGainDbi = 0;
    public static readonly int TxAntennaGainDbi = 0;

    //From https://tsc-60.cellmail.com/tsc-60/TSC-118/rtn_ncs_products_arc164_pdf.pdf
    // AN/ARC-164 UHF Airborne Radio
    public static readonly double RXSensitivityDbm = -90;
    public const double DefaultReceiverBandwidthHz = 4500;
    #endregion Transceiver defaults

    private const double minimumDistanceMeters = 1;

    // k*T0*B in watts -> dBm.
    // At T0 = 290 K this is -174 dBm/Hz + 10*log10(B_hz).
    public static double ThermalNoisePowerDbm(double bandwidthHz)
        => 10.0 * Math.Log10(k_Boltzmann * T0_K * bandwidthHz * 1_000.0);

    // ITU-R P.525-5 Eq. (5)
    public static double FreeSpaceLossDb(double distanceMeters, double frequencyHz)
        => 20 * Math.Log10(4 * Math.PI * Math.Max(distanceMeters, minimumDistanceMeters) * frequencyHz / SpeedOfLight);

    public static double ReceivedPowerDbm(double distanceMeters, double frequencyHz)
        => TransmissonPowerdBm + TxAntennaGainDbi + RxAntennaGainDbi
        - FreeSpaceLossDb(distanceMeters, frequencyHz);

    // Noise amplitude relative to nominal voice RMS, for a receiver margin above sensitivity.
    // SNR(dB) = marginDb  =>  amplitude ratio = 10^(-marginDb/20)
    public static double StaticAmplitudeRatio(double receivedPowerDbm, double sensitivityDbm)
    {
        var attenuationDbm = -(receivedPowerDbm - sensitivityDbm);
        return double.IsFinite(attenuationDbm) ? Decibels.DecibelsToLinear(attenuationDbm) : 0f;
    }

    public static double FrequencyToWaveLength(double frequencyHz)
        => SpeedOfLight / frequencyHz;

    public static double CalculateDistanceHaversine(LatLngPosition myLatLng, LatLngPosition clientLatLng)
    {
        if (myLatLng.lat == clientLatLng.lat || myLatLng.lng == clientLatLng.lng)
            //the above will cause a divide by 0 error so this is protection against that....
            //should be *almost* impossible...
            return Math.Abs(myLatLng.alt - clientLatLng.alt);

        const double R = 6371e3; // meters
        var φ1 = double.DegreesToRadians(myLatLng.lat);
        var φ2 = double.DegreesToRadians(clientLatLng.lat);
        var Δφ = double.DegreesToRadians(clientLatLng.lat - myLatLng.lat);
        var Δλ = double.DegreesToRadians(clientLatLng.lng - myLatLng.lng);

        var a = Math.Sin(Δφ / 2) * Math.Sin(Δφ / 2) +
                Math.Cos(φ1) * Math.Cos(φ2) *
                Math.Sin(Δλ / 2) * Math.Sin(Δλ / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        var d = R * c;
        return Math.Abs(PythagDistance(d, myLatLng.alt - clientLatLng.alt));
    }

    //we have haversine great circle distance - but as they're aircraft we need to offset for height as that gives the real distance
    private static double PythagDistance(double distance, double height)
    {
        height = Math.Abs(height);
        distance = Math.Abs(distance);
        if (height == 0) return distance;

        //distance^2 and height^2 
        return Math.Sqrt(distance * distance + height * height);
    }
    

    public static class Link16
    {
        public static double BaseFreq => ( 1030.0 * MHz );

        public static double ChannelSeperation => ( 0.1 * MHz ); // 0.1Mhz
        
        public static double MinimalFrequency => BaseFreq;
        public static double MaximalFrequency => (BaseFreq + (127.0 * ChannelSeperation));

        public static double ChannelToFrequency(int channel)
        {
            int clampedChannel = Link16.Validate(channel);
            return (BaseFreq + (ChannelSeperation * clampedChannel));
        }
        
        public static int FrequencyToChannel(double frequency)
        {
            double clampedFrequency = Validate( frequency );
            return (int)((clampedFrequency - BaseFreq) / ChannelSeperation);
        }

        /// <summary>
        /// Ensures that the input is in bounds.
        /// </summary>
        /// <param name="frequency"></param>
        /// <returns></returns>
        public static double Validate(double frequency)
        {
            return Math.Clamp( frequency, MinimalFrequency, MaximalFrequency );
        }

        /// <summary>
        /// Ensures that the input is in bounds.
        /// </summary>
        /// <param name="Channel"></param>
        /// <returns></returns>
        public static int Validate(int Channel)
        {
            return Math.Clamp(Channel, 0, 127);
        }
        
    }
}