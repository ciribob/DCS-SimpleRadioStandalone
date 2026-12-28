using System;
using System.Globalization;
using SRS.Protocol.Player;

namespace SRS.Radios;

public static class RadioCalculator
{
    /// <summary>What a radio receives while the server doesn't care about distance.</summary>
    public const double DefaultReceivedPowerDbm = -60;

    public const double MHz = 1e6;
    public const double HF_FREQUENCY_LOS_IGNORED = 3e+7;

    private const double SpeedOfLight = 299_792_458.0;
    private const double MinimumDistance = 1; // m
    private const double TransmissionPowerDbm = 40; // 10 W

    /// <summary>ITU-R P.525-5 Eq. (5), with antennas that neither add nor lose anything.</summary>
    /// <param name="distance">In m.</param>
    /// <param name="frequency">In Hz.</param>
    public static double ReceivedPowerDbm(double distance, double frequency)
    {
        var loss = 20 * Math.Log10(4 * Math.PI * Math.Max(distance, MinimumDistance) / FrequencyToWaveLength(frequency));
        return TransmissionPowerDbm - loss;
    }

    /// <summary>In m.</summary>
    public static double FrequencyToWaveLength(double frequency)
    {
        return SpeedOfLight / frequency;
    }

    public static double CalculateDistanceHaversine(LatLngPosition myLatLng, LatLngPosition clientLatLng)
    {
        if (myLatLng.lat == clientLatLng.lat && myLatLng.lng == clientLatLng.lng)
            return Math.Abs(myLatLng.alt - clientLatLng.alt);

        return Math.Abs(PythagDistance(CalculateGroundDistance(myLatLng, clientLatLng), myLatLng.alt - clientLatLng.alt));
    }

    /// <summary>Along the surface of the earth, in m.</summary>
    public static double CalculateGroundDistance(LatLngPosition myLatLng, LatLngPosition clientLatLng)
    {
        const double R = ItuP526Diffraction.EarthRadiusKm * 1e3; // meters
        var φ1 = double.DegreesToRadians(myLatLng.lat);
        var φ2 = double.DegreesToRadians(clientLatLng.lat);
        var Δφ = double.DegreesToRadians(clientLatLng.lat - myLatLng.lat);
        var Δλ = double.DegreesToRadians(clientLatLng.lng - myLatLng.lng);

        var a = Math.Sin(Δφ / 2) * Math.Sin(Δφ / 2) +
                Math.Cos(φ1) * Math.Cos(φ2) *
                Math.Sin(Δλ / 2) * Math.Sin(Δλ / 2);
        a = Math.Clamp(a, 0.0, 1.0);
        return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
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
        public static double BaseFreq => (1030.0 * MHz);

        public static double ChannelSeperation => (0.1 * MHz); // 0.1Mhz

        public static double MinimalFrequency => BaseFreq;
        public static double MaximalFrequency => (BaseFreq + (127.0 * ChannelSeperation));

        public static double ChannelToFrequency(int channel)
        {
            int clampedChannel = Link16.Validate(channel);
            return (BaseFreq + (ChannelSeperation * clampedChannel));
        }

        public static int FrequencyToChannel(double frequency)
        {
            double clampedFrequency = Validate(frequency);
            return (int)((clampedFrequency - BaseFreq) / ChannelSeperation);
        }

        /// <summary>
        /// Ensures that the input is in bounds.
        /// </summary>
        /// <param name="frequency"></param>
        /// <returns></returns>
        public static double Validate(double frequency)
        {
            return Math.Clamp(frequency, MinimalFrequency, MaximalFrequency);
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