using System;
using System.Collections.Generic;
using SRS.Settings.Files;

namespace SRS.Settings;

/// <summary>The client's settings, with their defaults, apart from those that belong to a profile
/// (ProfileSettings) or to one user interface or game (ClientSettingsStore.Part).</summary>
public sealed record ClientSettings
{
    private const string Client = "Client Settings";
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
    public bool ExpandControls { get; init; }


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
    /// <summary>Other programs, such as VAICOM, may hold back our transmissions.</summary>
    public bool AllowTransmitInhibit { get; init; }
    public int CommandListenerPort { get; init; } = 9040;
    public int CommandListenerWebSocketPort { get; init; } = 9041;

    /// <summary>Web pages that may work the radios, separated by commas, such as "https://example.com". None: off.</summary>
    public string CommandListenerWebSocketOrigins { get; init; } = "";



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

        m.Bool(Client, "ExpandControls", s => s.ExpandControls, (s, v) => s with { ExpandControls = v });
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
        m.Bool(Client, "VAICOMTXInhibitEnabled", s => s.AllowTransmitInhibit, (s, v) => s with { AllowTransmitInhibit = v });

        Port("CommandListenerUDP", s => s.CommandListenerPort, (s, v) => s with { CommandListenerPort = v });
        Port("CommandListenerWebSocket", s => s.CommandListenerWebSocketPort,
            (s, v) => s with { CommandListenerWebSocketPort = v });
        return m;

        void Port(string key, Func<ClientSettings, int> get, Func<ClientSettings, int, ClientSettings> set)
        {
            m.Int(Network, key, get, set, 0, 65535);
        }
    }
}