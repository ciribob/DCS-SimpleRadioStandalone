using System;
using System.Text.Json.Serialization;
using NAudio.Utils;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

[JsonConverter(typeof(AmbientJsonConverter))]
public class Ambient
{
    public const float LegacyBaselineVolume = 0.15f;
    public const float MinGainOffsetDb = -60f;
    public const float MaxGainOffsetDb = 40f;
    public const float MinUserGainDb = -60f;
    public const float MaxUserGainDb = 20f;

    //  public float pitch = 1.0f;
    public string abType = "";

    private float? _gainOffsetDb;

    // Optional dB offset relative to the station profile's calibrated ambient reference.
    // Null means the ambient track is absent.
    public float? GainOffsetDB
    {
        get => _gainOffsetDb;
        set => _gainOffsetDb = value.HasValue && float.IsFinite(value.Value)
            ? Math.Clamp(value.Value, MinGainOffsetDb, MaxGainOffsetDb)
            : null;
    }

    public bool TryGetTargetGainDb(float ambientReferenceDb, float userGainDb, out float targetGainDb)
    {
        targetGainDb = 0f;
        if (!float.IsFinite(ambientReferenceDb) || !float.IsFinite(userGainDb))
            return false;
        if (!GainOffsetDB.HasValue)
            return false;

        var totalGainDb = (double)ambientReferenceDb + GainOffsetDB.Value + userGainDb;
        if (double.IsNaN(totalGainDb))
            return false;

        // Background is never allowed to be louder than the voice reference.
        targetGainDb = (float)Math.Min(0d, totalGainDb);
        return true;
    }

    public static float? FromLegacyVolume(float volume)
    {
        if (!float.IsFinite(volume) || volume <= 0f)
            return null;

        return Math.Clamp(
            (float)Decibels.LinearToDecibels(volume / LegacyBaselineVolume),
            MinGainOffsetDb,
            MaxGainOffsetDb);
    }

    internal static float ToLegacyVolume(float gainOffsetDb)
    {
        var clampedOffsetDb = Math.Clamp(gainOffsetDb, MinGainOffsetDb, MaxGainOffsetDb);
        var volume = LegacyBaselineVolume * Decibels.DecibelsToLinear(clampedOffsetDb);
        return (float)Math.Clamp(volume, 0.001d, 1d);
    }

    public override bool Equals(object obj)
    {
        if (obj == null || GetType() != obj.GetType())
            return false;

        var compare = (Ambient)obj;

        if (abType != compare.abType) return false;

        if (GainOffsetDB != compare.GainOffsetDB) return false;

        return true;
    }

    // https://stackoverflow.com/a/61730200
    public override int GetHashCode() => HashCode.Combine(abType, GainOffsetDB);

    public Ambient Copy()
    {
        return new Ambient
        {
            abType = abType,
            GainOffsetDB = GainOffsetDB
        };
    }
}
