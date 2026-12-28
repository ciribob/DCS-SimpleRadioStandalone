using System.Collections.Immutable;

namespace SRS.Audio;

/// <summary>What the player and the server chose about how radios sound. Never changes in place.</summary>
internal sealed record RadioEffectOptions
{
    // --- tones at the start and end of transmissions
    public bool RadioRxStartEffect { get; init; } = true;
    public bool RadioRxEndEffect { get; init; } = true;
    public bool RadioTxStartEffect { get; init; } = true;
    public bool RadioTxEndEffect { get; init; } = true;
    public string RadioStartSound { get; init; } = "RADIO_TRANS_START.wav";
    public string RadioEndSound { get; init; } = "RADIO_TRANS_END.wav";
    public string IntercomStartSound { get; init; } = "";
    public string IntercomEndSound { get; init; } = "";
    public bool MidsRadioEffect { get; init; } = true;

    // --- the voice
    /// <summary>0 is clean audio, 1 the full radio effect.</summary>
    public float EffectsRatio { get; init; } = 1;

    public bool RadioEffectsClipping { get; init; }
    public bool PerRadioModelEffects { get; init; } = true;
    public bool RadioEncryptionEffects { get; init; } = true;
    public bool NatoTone { get; init; } = true;
    public float NatoToneVolume { get; init; } = 1.2f;
    public bool HaveQuickTone { get; init; } = true;
    public float HaveQuickToneVolume { get; init; } = 0.3f;
    public bool RadioBackgroundNoise { get; init; } = true;
    /// <summary>Relative to the voice.</summary>
    public float NoiseGainDb { get; init; }

    /// <summary>The same for HF, which is far noisier.</summary>
    public float HfNoiseGainDb { get; init; }

    // --- the cockpit behind the voice
    public bool AmbientCockpitNoise { get; init; } = true;

    /// <summary>Relative, as the volume it arrives with varies.</summary>
    public float AmbientCockpitNoiseVolume { get; init; } = 1;

    public bool AmbientCockpitIntercomNoise { get; init; }

    /// <summary>Of several FM callers only the strongest is heard. The server decides this.</summary>
    public bool RealisticRadioRxInterference { get; init; }

    /// <summary>For each radio, from -1 (left) to 1 (right).</summary>
    public ImmutableArray<float> Balances { get; init; } = [];

    /// <summary>A radio without one is in the middle.</summary>
    public float Balance(int radio)
    {
        return radio >= 0 && radio < Balances.Length ? Balances[radio] : 0;
    }
}
