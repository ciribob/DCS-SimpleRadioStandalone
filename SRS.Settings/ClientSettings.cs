using System;
using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Files;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

/// <summary>The client's settings, with their defaults, apart from those that belong to a profile (ProfileSettings).</summary>
public sealed record ClientSettings
{
    private const string Client = "Client Settings";
    private const string Position = "Position Settings";
    private const string Network = "Network Settings";

    /// <summary>The names in global.cfg.</summary>
    public static readonly SettingsMap<ClientSettings> Map = CreateMap();

    // --- connecting
    public string LastServer { get; init; } = "127.0.0.1";
    public string LastSeenName { get; init; } = "";
    public bool AutoConnect { get; init; } = true;
    public bool AutoConnectPrompt { get; init; }
    public bool AutoConnectMismatchPrompt { get; init; } = true;
    public bool PlayConnectionSounds { get; init; } = true;
    public bool ShowTransmitterName { get; init; } = true;

    /// <summary>Disconnects after this long without a game or a transmission.</summary>
    public int IdleTimeoutSeconds { get; init; } = 600;

    public int DisEntityId { get; init; } = -1;

    // --- the application
    public bool MinimiseToTray { get; init; }
    public bool StartMinimised { get; init; }
    public bool RefocusDCS { get; init; }
    public bool ExpandControls { get; init; }
    public bool RadioOverlayTaskbarHide { get; init; }
    public bool DarkMode { get; init; }
    public bool CheckForBetaUpdates { get; init; }
    public bool RequireAdmin { get; init; }

    /// <summary>Can only be turned on in the file.</summary>
    public bool AllowMultipleInstances { get; init; }

    public bool DisableWindowVisibilityCheck { get; init; }
    public bool AllowXInputController { get; init; }
    public string LastPresetsFolder { get; init; } = "";

    /// <summary>The profiles in the order they're shown, each one a file of its own (ProfileStore).</summary>
    public IReadOnlyList<string> ProfileNames { get; init; } = new[] { ProfileStore.DefaultName };

    public bool AutoSelectProfile { get; init; }

    // --- audio devices and processing
    public string AudioInputDeviceId { get; init; } = "";
    public string AudioOutputDeviceId { get; init; } = "";
    public string MicOutputDeviceId { get; init; } = "";
    public double SpeakerBoost { get; init; } = 0.514;
    public bool Denoise { get; init; } = true;
    public int DenoiseAttenuation { get; init; } = -30;
    public bool IncomingAudioAgc { get; init; } = true;
    public int IncomingAudioAgcTarget { get; init; } = 14000;
    public int IncomingAudioAgcDecrement { get; init; } = -60;
    public int IncomingAudioAgcLevelMax { get; init; } = 40;
    public bool IncomingAudioDenoise { get; init; } = true;
    public int IncomingAudioDenoiseAttenuation { get; init; } = -30;
    public bool Vox { get; init; }
    public int VoxMode { get; init; } = 3;
    public int VoxMinimumTime { get; init; } = 300;
    public double VoxMinimumDb { get; init; } = -59.0;

    // --- recording
    public bool AllowRecording { get; init; }
    public bool RecordAudio { get; init; }
    public bool SingleFileMixdown { get; init; }
    public string RecordingQuality { get; init; } = "V3";
    public string RecordingFormat { get; init; } = "mp3";
    public bool DisallowedAudioTone { get; init; }

    // --- other programs
    public bool VaicomTxInhibit { get; init; }
    public double LotATCHeightOffset { get; init; } = 50;
    public int DCSIncomingPort { get; init; } = 9084;
    public int DCSIncomingGameGuiPort { get; init; } = 5068;
    public int DCSAutoConnectPort { get; init; } = 5069;
    public int DCSOutgoingInfoPort { get; init; } = 7080;
    public int DCSOutgoingOtherPort { get; init; } = 7082;
    public int DCSLineOfSightIncomingPort { get; init; } = 9085;
    public int DCSLineOfSightOutgoingPort { get; init; } = 9086;
    public int CommandListenerPort { get; init; } = 9040;
    public int CommandListenerWebSocketPort { get; init; } = 9041;

    /// <summary>Web pages that may work the radios, separated by commas, such as "https://example.com". None: off.</summary>
    public string CommandListenerWebSocketOrigins { get; init; } = "";

    public int LotATCIncomingPort { get; init; } = 10710;
    public int LotATCOutgoingPort { get; init; } = 10711;
    public int VaicomIncomingPort { get; init; } = 33501;

    // --- windows
    public double ClientX { get; init; } = 200;
    public double ClientY { get; init; } = 200;
    public double AwacsX { get; init; } = 300;
    public double AwacsY { get; init; } = 300;
    public double RadioX { get; init; } = 300;
    public double RadioY { get; init; } = 300;
    public double RadioWidth { get; init; } = 122;
    public double RadioHeight { get; init; } = 270;
    public double RadioOpacity { get; init; } = 1;

    private static SettingsMap<ClientSettings> CreateMap()
    {
        var m = new SettingsMap<ClientSettings>();

        m.Text(Client, "LastServer", s => s.LastServer, (s, v) => s with { LastServer = v });
        m.Text(Client, "LastSeenName", s => s.LastSeenName, (s, v) => s with { LastSeenName = v });
        m.Bool(Client, "AutoConnect", s => s.AutoConnect, (s, v) => s with { AutoConnect = v });
        m.Bool(Client, "AutoConnectPrompt", s => s.AutoConnectPrompt, (s, v) => s with { AutoConnectPrompt = v });
        m.Bool(Client, "AutoConnectMismatchPrompt", s => s.AutoConnectMismatchPrompt,
            (s, v) => s with { AutoConnectMismatchPrompt = v });
        m.Bool(Client, "PlayConnectionSounds", s => s.PlayConnectionSounds,
            (s, v) => s with { PlayConnectionSounds = v });
        m.Bool(Client, "ShowTransmitterName", s => s.ShowTransmitterName, (s, v) => s with { ShowTransmitterName = v });
        m.Int(Client, "IdleTimeOut", s => s.IdleTimeoutSeconds, (s, v) => s with { IdleTimeoutSeconds = v });
        m.Int(Client, "DISEntityID", s => s.DisEntityId, (s, v) => s with { DisEntityId = v });

        m.Bool(Client, "MinimiseToTray", s => s.MinimiseToTray, (s, v) => s with { MinimiseToTray = v });
        m.Bool(Client, "StartMinimised", s => s.StartMinimised, (s, v) => s with { StartMinimised = v });
        m.Bool(Client, "RefocusDCS", s => s.RefocusDCS, (s, v) => s with { RefocusDCS = v });
        m.Bool(Client, "ExpandControls", s => s.ExpandControls, (s, v) => s with { ExpandControls = v });
        m.Bool(Client, "RadioOverlayTaskbarHide", s => s.RadioOverlayTaskbarHide,
            (s, v) => s with { RadioOverlayTaskbarHide = v });
        m.Bool(Client, "DarkMode", s => s.DarkMode, (s, v) => s with { DarkMode = v });
        m.Bool(Client, "CheckForBetaUpdates", s => s.CheckForBetaUpdates, (s, v) => s with { CheckForBetaUpdates = v });
        m.Bool(Client, "RequireAdmin", s => s.RequireAdmin, (s, v) => s with { RequireAdmin = v });
        m.Bool(Client, "AllowMultipleInstances", s => s.AllowMultipleInstances,
            (s, v) => s with { AllowMultipleInstances = v });
        m.Bool(Client, "DisableWindowVisibilityCheck", s => s.DisableWindowVisibilityCheck,
            (s, v) => s with { DisableWindowVisibilityCheck = v });
        m.Bool(Client, "AllowXInputController", s => s.AllowXInputController,
            (s, v) => s with { AllowXInputController = v });
        m.Text(Client, "LastPresetsFolder", s => s.LastPresetsFolder, (s, v) => s with { LastPresetsFolder = v });
        m.Text(Client, "CommandListenerWebSocketOrigins", s => s.CommandListenerWebSocketOrigins,
            (s, v) => s with { CommandListenerWebSocketOrigins = v });
        m.List(Client, "SettingsProfiles", s => s.ProfileNames, (s, v) => s with { ProfileNames = v });
        m.Bool(Client, "AutoSelectSettingsProfile", s => s.AutoSelectProfile,
            (s, v) => s with { AutoSelectProfile = v });

        m.Text(Client, "AudioInputDeviceId", s => s.AudioInputDeviceId, (s, v) => s with { AudioInputDeviceId = v });
        m.Text(Client, "AudioOutputDeviceId", s => s.AudioOutputDeviceId, (s, v) => s with { AudioOutputDeviceId = v });
        m.Text(Client, "MicAudioOutputDeviceId", s => s.MicOutputDeviceId, (s, v) => s with { MicOutputDeviceId = v });
        m.Double(Client, "SpeakerBoost", s => s.SpeakerBoost, (s, v) => s with { SpeakerBoost = v });
        m.Bool(Client, "Denoise", s => s.Denoise, (s, v) => s with { Denoise = v });
        m.Int(Client, "DenoiseAttenuation", s => s.DenoiseAttenuation, (s, v) => s with { DenoiseAttenuation = v });
        m.Bool(Client, "IncomingAudioAGC", s => s.IncomingAudioAgc, (s, v) => s with { IncomingAudioAgc = v });
        m.Int(Client, "IncomingAudioAGCTarget", s => s.IncomingAudioAgcTarget,
            (s, v) => s with { IncomingAudioAgcTarget = v });
        m.Int(Client, "IncomingAudioAGCDecrement", s => s.IncomingAudioAgcDecrement,
            (s, v) => s with { IncomingAudioAgcDecrement = v });
        m.Int(Client, "IncomingAudioAGCLevelMax", s => s.IncomingAudioAgcLevelMax,
            (s, v) => s with { IncomingAudioAgcLevelMax = v });
        m.Bool(Client, "IncomingAudioDenoise", s => s.IncomingAudioDenoise,
            (s, v) => s with { IncomingAudioDenoise = v });
        m.Int(Client, "IncomingAudioDenoiseAttenuation", s => s.IncomingAudioDenoiseAttenuation,
            (s, v) => s with { IncomingAudioDenoiseAttenuation = v });
        m.Bool(Client, "VOX", s => s.Vox, (s, v) => s with { Vox = v });
        m.Int(Client, "VOXMode", s => s.VoxMode, (s, v) => s with { VoxMode = v });
        m.Int(Client, "VOXMinimumTime", s => s.VoxMinimumTime, (s, v) => s with { VoxMinimumTime = v });
        m.Double(Client, "VOXMinimumDB", s => s.VoxMinimumDb, (s, v) => s with { VoxMinimumDb = v });

        m.Bool(Client, "AllowRecording", s => s.AllowRecording, (s, v) => s with { AllowRecording = v });
        m.Bool(Client, "RecordAudio", s => s.RecordAudio, (s, v) => s with { RecordAudio = v });
        m.Bool(Client, "SingleFileMixdown", s => s.SingleFileMixdown, (s, v) => s with { SingleFileMixdown = v });
        m.Text(Client, "RecordingQuality", s => s.RecordingQuality, (s, v) => s with { RecordingQuality = v });
        m.Text(Client, "RecordingFormat", s => s.RecordingFormat, (s, v) => s with { RecordingFormat = v });
        m.Bool(Client, "DisallowedAudioTone", s => s.DisallowedAudioTone, (s, v) => s with { DisallowedAudioTone = v });
        m.Bool(Client, "VAICOMTXInhibitEnabled", s => s.VaicomTxInhibit, (s, v) => s with { VaicomTxInhibit = v });
        m.Double(Client, "LotATCHeightOffset", s => s.LotATCHeightOffset, (s, v) => s with { LotATCHeightOffset = v });

        Port("DCSIncomingUDP", s => s.DCSIncomingPort, (s, v) => s with { DCSIncomingPort = v });
        Port("DCSIncomingGameGUIUDP", s => s.DCSIncomingGameGuiPort, (s, v) => s with { DCSIncomingGameGuiPort = v });
        Port("DCSAutoConnectUDP", s => s.DCSAutoConnectPort, (s, v) => s with { DCSAutoConnectPort = v });
        Port("OutgoingDCSUDPInfo", s => s.DCSOutgoingInfoPort, (s, v) => s with { DCSOutgoingInfoPort = v });
        Port("OutgoingDCSUDPOther", s => s.DCSOutgoingOtherPort, (s, v) => s with { DCSOutgoingOtherPort = v });
        Port("DCSLOSIncomingUDP", s => s.DCSLineOfSightIncomingPort,
            (s, v) => s with { DCSLineOfSightIncomingPort = v });
        Port("DCSLOSOutgoingUDP", s => s.DCSLineOfSightOutgoingPort,
            (s, v) => s with { DCSLineOfSightOutgoingPort = v });
        Port("CommandListenerUDP", s => s.CommandListenerPort, (s, v) => s with { CommandListenerPort = v });
        Port("CommandListenerWebSocket", s => s.CommandListenerWebSocketPort,
            (s, v) => s with { CommandListenerWebSocketPort = v });
        Port("LotATCIncomingUDP", s => s.LotATCIncomingPort, (s, v) => s with { LotATCIncomingPort = v });
        Port("LotATCOutgoingUDP", s => s.LotATCOutgoingPort, (s, v) => s with { LotATCOutgoingPort = v });
        Port("VAICOMIncomingUDP", s => s.VaicomIncomingPort, (s, v) => s with { VaicomIncomingPort = v });

        m.Double(Position, "ClientX", s => s.ClientX, (s, v) => s with { ClientX = v });
        m.Double(Position, "ClientY", s => s.ClientY, (s, v) => s with { ClientY = v });
        m.Double(Position, "AwacsX", s => s.AwacsX, (s, v) => s with { AwacsX = v });
        m.Double(Position, "AwacsY", s => s.AwacsY, (s, v) => s with { AwacsY = v });
        m.Double(Position, "RadioX", s => s.RadioX, (s, v) => s with { RadioX = v });
        m.Double(Position, "RadioY", s => s.RadioY, (s, v) => s with { RadioY = v });
        m.Double(Position, "RadioWidth", s => s.RadioWidth, (s, v) => s with { RadioWidth = v });
        m.Double(Position, "RadioHeight", s => s.RadioHeight, (s, v) => s with { RadioHeight = v });
        m.Double(Position, "RadioOpacity", s => s.RadioOpacity, (s, v) => s with { RadioOpacity = v });
        return m;

        void Port(string key, Func<ClientSettings, int> get, Func<ClientSettings, int, ClientSettings> set)
        {
            m.Int(Network, key, get, set, 0, 65535);
        }
    }
}