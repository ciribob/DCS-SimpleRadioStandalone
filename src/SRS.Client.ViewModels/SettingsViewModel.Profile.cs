using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SRS.Audio;
using SRS.Audio.Effects;
using SRS.Audio.Recording;
using SRS.Settings;

namespace SRS.Client.ViewModels;

// the settings of the selected profile
public sealed partial class SettingsViewModel
{
    public bool DisableExpansionRadios
    {
        get => Profile.DisableExpansionRadios;
        set => SetProfile(s => s with { DisableExpansionRadios = value });
    }

    public IReadOnlyList<ServerPresetConfiguration> ServerPresetConfigurations { get; } =
        Enum.GetValues<ServerPresetConfiguration>();

    public ServerPresetConfiguration SelectedServerPresetConfiguration
    {
        get => Profile.ServerPresets;
        set => SetProfile(s => s with { ServerPresets = value });
    }

    public bool ServerEAMRadioPresetEnabled
    {
        get => Profile.AllowServerEAMRadioPreset;
        set => SetProfile(s => s with { AllowServerEAMRadioPreset = value });
    }

    public bool InstructorModeEnabled
    {
        get => Profile.InstructorMode;
        set => SetProfile(s => s with { InstructorMode = value });
    }

    public bool RadioSwitchIsPTT
    {
        get => Profile.RadioSwitchIsPTT;
        set => SetProfile(s => s with { RadioSwitchIsPTT = value });
    }

    public bool AutoSelectChannel
    {
        get => Profile.AutoSelectPresetChannel;
        set => SetProfile(s => s with { AutoSelectPresetChannel = value });
    }

    public float PTTReleaseDelay
    {
        get => Profile.PTTReleaseDelay;
        set => SetProfile(s => s with { PTTReleaseDelay = value });
    }

    public float PTTStartDelay
    {
        get => Profile.PTTStartDelay;
        set => SetProfile(s => s with { PTTStartDelay = value });
    }

    public bool RadioRxStart
    {
        get => Profile.RadioRxStartEffect;
        set => SetProfile(s => s with { RadioRxStartEffect = value });
    }

    public bool RadioRxEnd
    {
        get => Profile.RadioRxEndEffect;
        set => SetProfile(s => s with { RadioRxEndEffect = value });
    }

    public bool RadioTxStart
    {
        get => Profile.RadioTxStartEffect;
        set => SetProfile(s => s with { RadioTxStartEffect = value });
    }

    public bool RadioTxEnd
    {
        get => Profile.RadioTxEndEffect;
        set => SetProfile(s => s with { RadioTxEndEffect = value });
    }

    public bool AlwaysAllowHotasControls
    {
        get => Profile.AlwaysAllowHotasControls;
        set => SetProfile(s => s with { AlwaysAllowHotasControls = value });
    }

    public bool AlwaysAllowTransponderOverlayControls
    {
        get => Profile.AlwaysAllowTransponderOverlay;
        set => SetProfile(s => s with { AlwaysAllowTransponderOverlay = value });
    }

    public bool AllowDCSPTT
    {
        get => Profile.AllowGamePTT;
        set => SetProfile(s => s with { AllowGamePTT = value });
    }

    public bool AllowRotaryIncrement
    {
        get => Profile.RotaryStyleIncrement;
        set => SetProfile(s => s with { RotaryStyleIncrement = value });
    }

    public bool RadioEncryptionEffectsToggle
    {
        get => Profile.RadioEncryptionEffects;
        set => SetProfile(s => s with { RadioEncryptionEffects = value });
    }

    public bool RadioMIDSToggle
    {
        get => Profile.MidsRadioEffect;
        set => SetProfile(s => s with { MidsRadioEffect = value });
    }

    public bool HQEffectToggle
    {
        get => Profile.HaveQuickTone;
        set => SetProfile(s => s with { HaveQuickTone = value });
    }

    /// <summary>In percent of the normal volume.</summary>
    public float HQEffectVolume
    {
        get => Percent(Profile.HaveQuickToneVolume, DefaultProfile.HaveQuickToneVolume);
        set => SetProfile(s => s with { HaveQuickToneVolume = FromPercent(value, DefaultProfile.HaveQuickToneVolume) });
    }

    public bool AmbientEffectToggle
    {
        get => Profile.AmbientCockpitNoise;
        set => SetProfile(s => s with { AmbientCockpitNoise = value });
    }

    public bool AmbientEffectIntercomToggle
    {
        get => Profile.AmbientCockpitIntercomNoise;
        set => SetProfile(s => s with { AmbientCockpitIntercomNoise = value });
    }

    /// <summary>In percent of the normal volume.</summary>
    public float AmbientEffectVolume
    {
        get => Percent(Profile.AmbientCockpitNoiseVolume, DefaultProfile.AmbientCockpitNoiseVolume);
        set => SetProfile(s => s with
        {
            AmbientCockpitNoiseVolume = FromPercent(value, DefaultProfile.AmbientCockpitNoiseVolume)
        });
    }

    public IReadOnlyList<CachedAudioEffect> RadioTransmissionStart => Effects.RadioTransmissionStart;

    public CachedAudioEffect SelectedRadioTransmissionStartEffect
    {
        get => Effects.RadioStart(Profile.RadioStartSound);
        set
        {
            if (value != null) SetProfile(s => s with { RadioStartSound = value.FileName });
        }
    }

    public IReadOnlyList<CachedAudioEffect> RadioTransmissionEnd => Effects.RadioTransmissionEnd;

    public CachedAudioEffect SelectedRadioTransmissionEndEffect
    {
        get => Effects.RadioEnd(Profile.RadioEndSound);
        set
        {
            if (value != null) SetProfile(s => s with { RadioEndSound = value.FileName });
        }
    }

    public IReadOnlyList<CachedAudioEffect> IntercomTransmissionStart => Effects.IntercomTransmissionStart;

    public CachedAudioEffect SelectedIntercomStartTransmitEffect
    {
        get => Effects.IntercomStart(Profile.IntercomStartSound);
        set
        {
            if (value != null) SetProfile(s => s with { IntercomStartSound = value.FileName });
        }
    }

    public IReadOnlyList<CachedAudioEffect> IntercomTransmissionEnd => Effects.IntercomTransmissionEnd;

    public CachedAudioEffect SelectedIntercomEndTransmitEffect
    {
        get => Effects.IntercomEnd(Profile.IntercomEndSound);
        set
        {
            if (value != null) SetProfile(s => s with { IntercomEndSound = value.FileName });
        }
    }

    /// <summary>In percent.</summary>
    public float RadioSoundEffectsRatio
    {
        get => Math.Clamp(Profile.RadioEffectsRatio, 0f, 1f) * 100f;
        set => SetProfile(s => s with { RadioEffectsRatio = Math.Clamp(value, 0f, 100f) / 100f });
    }

    public bool RadioSoundEffectsClipping
    {
        get => Profile.RadioEffectsClipping;
        set => SetProfile(s => s with { RadioEffectsClipping = value });
    }

    public bool NATORadioToneToggle
    {
        get => Profile.NatoTone;
        set => SetProfile(s => s with { NatoTone = value });
    }

    /// <summary>In percent of the normal volume.</summary>
    public double NATORadioToneVolume
    {
        get => Percent(Profile.NatoToneVolume, DefaultProfile.NatoToneVolume);
        set => SetProfile(s => s with { NatoToneVolume = FromPercent(value, DefaultProfile.NatoToneVolume) });
    }

    public bool BackgroundRadioNoiseToggle
    {
        get => Profile.RadioBackgroundNoise;
        set => SetProfile(s => s with { RadioBackgroundNoise = value });
    }

    public bool PerRadioModelEffects
    {
        get => Profile.PerRadioModelEffects;
        set => SetProfile(s => s with { PerRadioModelEffects = value });
    }

    public float NoiseGainDB
    {
        get => Profile.NoiseGainDb;
        set => SetProfile(s => s with { NoiseGainDb = value });
    }

    public float HFNoiseGainDB
    {
        get => Profile.HfNoiseGainDb;
        set => SetProfile(s => s with { HfNoiseGainDb = value });
    }

    public float RadioChannel1
    {
        get => Profile.Balance(1);
        set => SetProfile(s => s.WithBalance(1, value));
    }

    public float RadioChannel2
    {
        get => Profile.Balance(2);
        set => SetProfile(s => s.WithBalance(2, value));
    }

    public float RadioChannel3
    {
        get => Profile.Balance(3);
        set => SetProfile(s => s.WithBalance(3, value));
    }

    public float RadioChannel4
    {
        get => Profile.Balance(4);
        set => SetProfile(s => s.WithBalance(4, value));
    }

    public float RadioChannel5
    {
        get => Profile.Balance(5);
        set => SetProfile(s => s.WithBalance(5, value));
    }

    public float RadioChannel6
    {
        get => Profile.Balance(6);
        set => SetProfile(s => s.WithBalance(6, value));
    }

    public float RadioChannel7
    {
        get => Profile.Balance(7);
        set => SetProfile(s => s.WithBalance(7, value));
    }

    public float RadioChannel8
    {
        get => Profile.Balance(8);
        set => SetProfile(s => s.WithBalance(8, value));
    }

    public float RadioChannel9
    {
        get => Profile.Balance(9);
        set => SetProfile(s => s.WithBalance(9, value));
    }

    public float RadioChannel10
    {
        get => Profile.Balance(10);
        set => SetProfile(s => s.WithBalance(10, value));
    }

    public float Intercom
    {
        get => Profile.Balance(0);
        set => SetProfile(s => s.WithBalance(0, value));
    }

    private void SetProfile(Func<ProfileSettings, ProfileSettings> change, [CallerMemberName] string? property = null)
    {
        _settings.Profiles.Update(change);
        OnPropertyChanged(property);
    }

    private static float Percent(float volume, float normal)
    {
        return (float)(volume / normal * 100.0f);
    }

    private static float FromPercent(double percent, float normal)
    {
        return (float)(normal * (percent / 100.0f));
    }
}
