using System;
using System.Collections.Generic;
using System.Text;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings
{
    public enum ProfileSettingsKeys
    {
        Radio1Channel,
        Radio2Channel,
        Radio3Channel,
        Radio4Channel,
        Radio5Channel,
        Radio6Channel,
        Radio7Channel,
        Radio8Channel,
        Radio9Channel,
        Radio10Channel,
        IntercomChannel,

        RadioEffectsRatio,
        RadioEncryptionEffects, //Radio Encryption effects
        RadioEffectsClipping,
        NATOTone,

        RadioRxEffects_Start, // Recieving Radio Effects
        RadioRxEffects_End,
        RadioTxEffects_Start, // Recieving Radio Effects
        RadioTxEffects_End,

        AutoSelectPresetChannel, //auto select preset channel

        AlwaysAllowHotasControls,
        AllowDCSPTT,
        RadioSwitchIsPTT,


        AlwaysAllowTransponderOverlay,
        RadioSwitchIsPTTOnlyWhenValid,

        MIDSRadioEffect, //if on and Radio TX effects are on the MIDS tone is used

        PTTReleaseDelay,

        RadioTransmissionStartSelection,
        RadioTransmissionEndSelection,
        HAVEQUICKTone,
        RadioBackgroundNoiseEffect,
        NATOToneVolume,
        HQToneVolume,
        NoiseGainDB,
        PerRadioModelEffects,

        PTTStartDelay,

        RotaryStyleIncrement,
        IntercomTransmissionStartSelection,
        IntercomTransmissionEndSelection,
        AMCollisionVolume,
        AmbientCockpitNoiseEffect,
        AmbientCockpitNoiseEffectVolume,
        AmbientCockpitIntercomNoiseEffect,
        MicrophoneEffects,
        DisableExpansionRadios,
        ServerPresetSelection,
        AllowServerEAMRadioPreset, //sets if the awacs custom radio config can be used
        InstructorMode // allows tuning to Intercoms, only for receiving - cant send
    }

    public enum ServerPresetConfiguration
    {
        USE_SERVER_ONLY_IF_SET,
        USE_CLIENT_ONLY,
        USE_CLIENT_AND_SERVER_IF_SET
    }
}
