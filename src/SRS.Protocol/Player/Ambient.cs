using System;
using System.Text.Json.Serialization;

namespace SRS.Protocol.Player;

/// <summary>The cockpit that others hear behind a voice.</summary>
[JsonConverter(typeof(AmbientJsonConverter))]
public class Ambient
{
    /// <summary>What was usual when senders gave a volume: it means no offset.</summary>
    public const float LegacyBaselineVolume = 0.15f;

    public const float MinGainOffsetDb = -60f;
    public const float MaxGainOffsetDb = 40f;
    public const float MinUserGainDb = -60f;
    public const float MaxUserGainDb = 20f;

    // the same conversion as in the sound library, so that a volume stays what it was
    private const double DecibelsPerLn = 8.6858896380650365530225783783321;
    private const double LnPerDecibel = 0.11512925464970228420089957273422;

    private float? _gainOffsetDb;

    /// <summary>The name of its sound.</summary>
    public string abType = "";

    /// <summary>In dB, compared with what is usual in this cockpit. Null means that there is nothing to hear.</summary>
    public float? GainOffsetDB
    {
        get => _gainOffsetDb;
        set => _gainOffsetDb = value is { } gain && float.IsFinite(gain)
            ? Math.Clamp(gain, MinGainOffsetDb, MaxGainOffsetDb)
            : null;
    }

    /// <summary>How loud it is compared with the voice, in dB. Never louder than that.</summary>
    /// <param name="ambientReferenceDb">What is usual in this cockpit.</param>
    /// <param name="userGainDb">What the listener adds.</param>
    /// <returns>False if there is nothing to hear.</returns>
    public bool TryGetTargetGainDb(float ambientReferenceDb, float userGainDb, out float targetGainDb)
    {
        targetGainDb = 0f;
        if (!float.IsFinite(ambientReferenceDb) || !float.IsFinite(userGainDb) || GainOffsetDB is not { } offset) return false;

        targetGainDb = (float)Math.Min(0d, (double)ambientReferenceDb + offset + userGainDb);
        return true;
    }

    /// <summary>For senders that give a volume, such as 0.15.</summary>
    public static float? FromLegacyVolume(float volume)
    {
        if (!float.IsFinite(volume) || volume <= 0f) return null;

        return Math.Clamp((float)(Math.Log(volume / LegacyBaselineVolume) * DecibelsPerLn), MinGainOffsetDb, MaxGainOffsetDb);
    }

    /// <summary>For clients that only know a volume.</summary>
    internal static float ToLegacyVolume(float gainOffsetDb)
    {
        var volume = LegacyBaselineVolume * Math.Exp(Math.Clamp(gainOffsetDb, MinGainOffsetDb, MaxGainOffsetDb) * LnPerDecibel);
        return (float)Math.Clamp(volume, 0.001d, 1d);
    }

    public override bool Equals(object? obj)
    {
        return obj is Ambient other && GetType() == other.GetType() && abType == other.abType && GainOffsetDB == other.GainOffsetDB;
    }

    // https://stackoverflow.com/a/61730200
    public override int GetHashCode() => HashCode.Combine(abType, GainOffsetDB);

    public Ambient Copy()
    {
        return new Ambient { abType = abType, GainOffsetDB = GainOffsetDB };
    }
}
