using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using SRS.Protocol.Player;
using SRS.Settings.Files;

namespace SRS.Settings;

public enum ServerPresetConfiguration
{
    USE_SERVER_ONLY_IF_SET,
    USE_CLIENT_ONLY,
    USE_CLIENT_AND_SERVER_IF_SET
}

/// <summary>What a profile holds besides its key bindings: PTT behaviour, radio effects and balance.</summary>
public sealed record ProfileSettings
{
    private const string Section = "Client Settings";
    private const int Radios = 11; // the intercom and 10 radios
    private const string AmbientGainKey = "AmbientCockpitNoiseEffectGainDb";
    private const string AmbientVolumeKey = "AmbientCockpitNoiseEffectVolume";

    /// <summary>The names in the profile files.</summary>
    public static readonly SettingsMap<ProfileSettings> Map = CreateMap();

    // --- controls
    public bool AllowGamePTT { get; init; } = true;
    public bool RadioSwitchIsPTT { get; init; }
    public bool RadioSwitchIsPTTOnlyWhenValid { get; init; }

    /// <summary>In milliseconds.</summary>
    public float PTTStartDelay { get; init; }

    /// <summary>In milliseconds.</summary>
    public float PTTReleaseDelay { get; init; }

    public bool AlwaysAllowHotasControls { get; init; }
    public bool AlwaysAllowTransponderOverlay { get; init; }
    public bool RotaryStyleIncrement { get; init; }

    // --- radios
    public bool AutoSelectPresetChannel { get; init; } = true;

    public ServerPresetConfiguration ServerPresets { get; init; } =
        ServerPresetConfiguration.USE_CLIENT_AND_SERVER_IF_SET;

    public bool AllowServerEAMRadioPreset { get; init; } = true;
    public bool DisableExpansionRadios { get; init; }

    /// <summary>Allows tuning to intercoms, to listen only.</summary>
    public bool InstructorMode { get; init; }

    // --- effects
    public bool RadioRxStartEffect { get; init; } = true;
    public bool RadioRxEndEffect { get; init; } = true;
    public bool RadioTxStartEffect { get; init; } = true;
    public bool RadioTxEndEffect { get; init; } = true;
    public string RadioStartSound { get; init; } = "RADIO_TRANS_START.wav";
    public string RadioEndSound { get; init; } = "RADIO_TRANS_END.wav";
    public string IntercomStartSound { get; init; } = "";
    public string IntercomEndSound { get; init; } = "";

    /// <summary>0 is clean audio, 1 the full radio effect.</summary>
    public float RadioEffectsRatio { get; init; } = 1;

    /// <summary>The ratio, whatever is in the file.</summary>
    public float EffectsRatio => Math.Clamp(RadioEffectsRatio, 0f, 1f);

    public bool RadioEffectsClipping { get; init; }
    public bool PerRadioModelEffects { get; init; } = true;
    public bool RadioEncryptionEffects { get; init; } = true;
    public bool MidsRadioEffect { get; init; } = true;
    public bool NatoTone { get; init; } = true;
    public float NatoToneVolume { get; init; } = 1.2f;
    public bool HaveQuickTone { get; init; } = true;
    public float HaveQuickToneVolume { get; init; } = 0.3f;
    public bool RadioBackgroundNoise { get; init; } = true;
    public float NoiseGainDb { get; init; }
    public float AmCollisionVolume { get; init; } = 1;
    public bool AmbientCockpitNoise { get; init; } = true;

    /// <summary>In dB, on top of how loud the sender says it is.</summary>
    public float AmbientCockpitNoiseGainDb { get; init; }

    public bool AmbientCockpitIntercomNoise { get; init; }

    private ImmutableArray<float> Balances { get; init; } = ImmutableArray.Create(new float[Radios]);

    /// <summary>From -1 (left) to 1 (right). Radio 0 is the intercom; one that doesn't exist is in the middle.</summary>
    public float Balance(int radio)
    {
        return radio >= 0 && radio < Balances.Length ? Balances[radio] : 0;
    }

    public ProfileSettings WithBalance(int radio, float balance)
    {
        return Balance(radio) == balance ? this : this with { Balances = Balances.SetItem(radio, balance) };
    }

    /// <summary>
    ///     Up to 2.5 the volume of the cockpit was a factor. Older versions add it again, so it only counts while the new value
    ///     isn't there.
    /// </summary>
    internal static void TakeOverAmbientVolume(ConfigFile file)
    {
        if (file.Get(Section, AmbientVolumeKey) is not { } saved || file.Get(Section, AmbientGainKey) != null) return;

        var gain = float.TryParse(saved, NumberStyles.Float, CultureInfo.InvariantCulture, out var volume) && float.IsFinite(volume)
            ? GainOf(volume)
            : 0f;
        file.Set(Section, AmbientGainKey, gain.ToString(CultureInfo.InvariantCulture));
        file.Remove(Section, AmbientVolumeKey);
    }

    private static float GainOf(float volume)
    {
        return volume <= 0f
            ? Ambient.MinUserGainDb
            : Math.Clamp((float)(20d * Math.Log10(volume)), Ambient.MinUserGainDb, Ambient.MaxUserGainDb);
    }

    private static SettingsMap<ProfileSettings> CreateMap()
    {
        var m = new SettingsMap<ProfileSettings>();

        m.Bool(Section, "AllowDCSPTT", s => s.AllowGamePTT, (s, v) => s with { AllowGamePTT = v });
        m.Bool(Section, "RadioSwitchIsPTT", s => s.RadioSwitchIsPTT, (s, v) => s with { RadioSwitchIsPTT = v });
        m.Bool(Section, "RadioSwitchIsPTTOnlyWhenValid", s => s.RadioSwitchIsPTTOnlyWhenValid,
            (s, v) => s with { RadioSwitchIsPTTOnlyWhenValid = v });
        m.Float(Section, "PTTStartDelay", s => s.PTTStartDelay, (s, v) => s with { PTTStartDelay = v });
        m.Float(Section, "PTTReleaseDelay", s => s.PTTReleaseDelay, (s, v) => s with { PTTReleaseDelay = v });
        m.Bool(Section, "AlwaysAllowHotasControls", s => s.AlwaysAllowHotasControls,
            (s, v) => s with { AlwaysAllowHotasControls = v });
        m.Bool(Section, "AlwaysAllowTransponderOverlay", s => s.AlwaysAllowTransponderOverlay,
            (s, v) => s with { AlwaysAllowTransponderOverlay = v });
        m.Bool(Section, "RotaryStyleIncrement", s => s.RotaryStyleIncrement,
            (s, v) => s with { RotaryStyleIncrement = v });

        m.Bool(Section, "AutoSelectPresetChannel", s => s.AutoSelectPresetChannel,
            (s, v) => s with { AutoSelectPresetChannel = v });
        m.Choice(Section, "ServerPresetSelection", s => s.ServerPresets, (s, v) => s with { ServerPresets = v });
        m.Bool(Section, "AllowServerEAMRadioPreset", s => s.AllowServerEAMRadioPreset,
            (s, v) => s with { AllowServerEAMRadioPreset = v });
        m.Bool(Section, "DisableExpansionRadios", s => s.DisableExpansionRadios,
            (s, v) => s with { DisableExpansionRadios = v });
        m.Bool(Section, "InstructorMode", s => s.InstructorMode, (s, v) => s with { InstructorMode = v });

        m.Bool(Section, "RadioRxEffects_Start", s => s.RadioRxStartEffect, (s, v) => s with { RadioRxStartEffect = v });
        m.Bool(Section, "RadioRxEffects_End", s => s.RadioRxEndEffect, (s, v) => s with { RadioRxEndEffect = v });
        m.Bool(Section, "RadioTxEffects_Start", s => s.RadioTxStartEffect, (s, v) => s with { RadioTxStartEffect = v });
        m.Bool(Section, "RadioTxEffects_End", s => s.RadioTxEndEffect, (s, v) => s with { RadioTxEndEffect = v });
        m.Text(Section, "RadioTransmissionStartSelection", s => s.RadioStartSound,
            (s, v) => s with { RadioStartSound = v });
        m.Text(Section, "RadioTransmissionEndSelection", s => s.RadioEndSound, (s, v) => s with { RadioEndSound = v });
        m.Text(Section, "IntercomTransmissionStartSelection", s => s.IntercomStartSound,
            (s, v) => s with { IntercomStartSound = v });
        m.Text(Section, "IntercomTransmissionEndSelection", s => s.IntercomEndSound,
            (s, v) => s with { IntercomEndSound = v });
        m.Float(Section, "RadioEffectsRatio", s => s.RadioEffectsRatio, (s, v) => s with { RadioEffectsRatio = v });
        m.Bool(Section, "RadioEffectsClipping", s => s.RadioEffectsClipping,
            (s, v) => s with { RadioEffectsClipping = v });
        m.Bool(Section, "PerRadioModelEffects", s => s.PerRadioModelEffects,
            (s, v) => s with { PerRadioModelEffects = v });
        m.Bool(Section, "RadioEncryptionEffects", s => s.RadioEncryptionEffects,
            (s, v) => s with { RadioEncryptionEffects = v });
        m.Bool(Section, "MIDSRadioEffect", s => s.MidsRadioEffect, (s, v) => s with { MidsRadioEffect = v });
        m.Bool(Section, "NATOTone", s => s.NatoTone, (s, v) => s with { NatoTone = v });
        m.Float(Section, "NATOToneVolume", s => s.NatoToneVolume, (s, v) => s with { NatoToneVolume = v });
        m.Bool(Section, "HAVEQUICKTone", s => s.HaveQuickTone, (s, v) => s with { HaveQuickTone = v });
        m.Float(Section, "HQToneVolume", s => s.HaveQuickToneVolume, (s, v) => s with { HaveQuickToneVolume = v });
        m.Bool(Section, "RadioBackgroundNoiseEffect", s => s.RadioBackgroundNoise,
            (s, v) => s with { RadioBackgroundNoise = v });
        m.Float(Section, "NoiseGainDB", s => s.NoiseGainDb, (s, v) => s with { NoiseGainDb = v });
        m.Float(Section, "AMCollisionVolume", s => s.AmCollisionVolume, (s, v) => s with { AmCollisionVolume = v });
        m.Bool(Section, "AmbientCockpitNoiseEffect", s => s.AmbientCockpitNoise,
            (s, v) => s with { AmbientCockpitNoise = v });
        m.Float(Section, AmbientGainKey, s => s.AmbientCockpitNoiseGainDb,
            (s, v) => s with { AmbientCockpitNoiseGainDb = v });
        m.Bool(Section, "AmbientCockpitIntercomNoiseEffect", s => s.AmbientCockpitIntercomNoise,
            (s, v) => s with { AmbientCockpitIntercomNoise = v });

        for (var i = 0; i < Radios; i++)
        {
            var radio = i;
            m.Float(Section, radio == 0 ? "IntercomChannel" : $"Radio{radio}Channel", s => s.Balance(radio),
                (s, v) => s.WithBalance(radio, v));
        }

        return m;
    }
}