using System;
using System.Collections.Generic;
using System.Text;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings
{
    public enum GlobalSettingsKeys
    {
        Version,
        MinimiseToTray,
        StartMinimised,

        RefocusDCS,
        ExpandControls,
        AutoConnectPrompt, //message about auto connect
        RadioOverlayTaskbarHide,

        AudioInputDeviceId,
        AudioOutputDeviceId,
        LastServer,
        MicBoost,
        SpeakerBoost,
        RadioX,
        RadioY,
        RadioSize,
        RadioOpacity,
        RadioWidth,
        RadioHeight,
        ClientX,
        ClientY,
        AwacsX,
        AwacsY,
        MicAudioOutputDeviceId,

        CliendIdShort, // not used anymore
        ClientIdLong,
        DCSLOSOutgoingUDP, //9086
        DCSIncomingUDP, //9084
        CommandListenerUDP, //=9040,
        CommandListenerWebSocket, //9041
        CommandListenerWebSocketOrigins,
        OutgoingDCSUDPInfo, //7080
        OutgoingDCSUDPOther, //7082
        DCSIncomingGameGUIUDP, // 5068
        DCSLOSIncomingUDP, //9085

        Denoise,
        DenoiseAttenuation,

        // Legacy names kept for config compatibility; these control the
        // transmission/radio-chain output AGC, not a receiver-side AGC.
        IncomingAudioAGC,
        IncomingAudioAGCTarget,
        IncomingAudioAGCLevelMax,
        IncomingAudioAGCAttack,
        IncomingAudioAGCRelease,

        LastSeenName,

        CheckForBetaUpdates,

        AllowMultipleInstances, // Allow for more than one SRS instance to be ran simultaneously. Config-file only!

        AutoConnectMismatchPrompt, //message about auto connect mismatch

        DisableWindowVisibilityCheck,
        PlayConnectionSounds,

        RequireAdmin,

        //LotATC
        LotATCIncomingUDP, //10710
        LotATCOutgoingUDP, //10711

        SettingsProfiles,
        AutoSelectSettingsProfile,

        VAICOMIncomingUDP, //33501 
        VAICOMTXInhibitEnabled,

        LotATCHeightOffset,

        DCSAutoConnectUDP, // 5069
        ShowTransmitterName,

        IdleTimeOut,
        AutoConnect,

        AllowRecording,
        RecordAudio,
        SingleFileMixdown,
        RecordingFormat,
        DisallowedAudioTone,
        VOX,
        VOXMinimumTime,
        VOXMinimumDB,

        AllowXInputController,

        LastPresetsFolder,
        DISEntityID,
        DarkMode,

        DCSControlPanelUDP // 9042, only from this computer
    }
}
