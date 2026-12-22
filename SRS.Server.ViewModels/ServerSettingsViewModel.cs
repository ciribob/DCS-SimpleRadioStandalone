using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Ciribob.DCS.SimpleRadio.Standalone.Server.ViewModels;

/// <summary>The settings that can be changed while the server runs.</summary>
public sealed class ServerSettingsViewModel : ObservableObject
{
    private readonly ISettingsStore<ServerSettings> _settings;
    private readonly SettingText[] _texts;

    public ServerSettingsViewModel(ISettingsStore<ServerSettings> settings)
    {
        _settings = settings;

        CoalitionAudioSecurity =
            Switch(s => s.CoalitionAudioSecurity, (s, on) => s with { CoalitionAudioSecurity = on });
        SpectatorsAudioDisabled =
            Switch(s => s.SpectatorsAudioDisabled, (s, on) => s with { SpectatorsAudioDisabled = on });
        LineOfSight = Switch(s => s.LineOfSightEnabled, (s, on) => s with { LineOfSightEnabled = on });
        DistanceLimit = Switch(s => s.DistanceLimitEnabled, (s, on) => s with { DistanceLimitEnabled = on });
        RealisticTx = Switch(s => s.RealisticRadioTx, (s, on) => s with { RealisticRadioTx = on });
        RealisticRxInterference = Switch(s => s.RealisticRadioRxInterference,
            (s, on) => s with { RealisticRadioRxInterference = on });
        RadioExpansion = Switch(s => s.RadioExpansion, (s, on) => s with { RadioExpansion = on });
        RadioEncryption = Switch(s => s.RadioEncryptionAllowed, (s, on) => s with { RadioEncryptionAllowed = on });
        StrictRadioEncryption = Switch(s => s.StrictRadioEncryption, (s, on) => s with { StrictRadioEncryption = on });
        RadioEffectOverride = Switch(s => s.RadioEffectOverride, (s, on) => s with { RadioEffectOverride = on });
        TunedCount = Switch(s => s.ShowTunedCount, (s, on) => s with { ShowTunedCount = on });
        TransmitterName = Switch(s => s.ShowTransmitterName, (s, on) => s with { ShowTransmitterName = on });
        InstructorMode = Switch(s => s.InstructorModeAllowed, (s, on) => s with { InstructorModeAllowed = on });
        Presets = Switch(s => s.PresetsEnabled, (s, on) => s with { PresetsEnabled = on });
        ExternalAwacsRadioPreset = Switch(s => s.ExternalAwacsRadioPresetEnabled,
            (s, on) => s with { ExternalAwacsRadioPresetEnabled = on });
        ExternalAwacsMode = Switch(s => s.ExternalAwacsMode, (s, on) => s with { ExternalAwacsMode = on });
        ClientExport = Switch(s => s.ClientExportEnabled, (s, on) => s with { ClientExportEnabled = on });
        LotATCExport = Switch(s => s.LotATCExportEnabled, (s, on) => s with { LotATCExportEnabled = on });
        TransmissionLog = Switch(s => s.TransmissionLogEnabled, (s, on) => s with { TransmissionLogEnabled = on });
        BetaUpdates = Switch(s => s.CheckForBetaUpdates, (s, on) => s with { CheckForBetaUpdates = on });

        ExternalAwacsBluePassword = new SettingText(settings, s => s.ExternalAwacsBluePassword,
            (s, text) => s with { ExternalAwacsBluePassword = text });
        ExternalAwacsRedPassword = new SettingText(settings, s => s.ExternalAwacsRedPassword,
            (s, text) => s with { ExternalAwacsRedPassword = text });
        TestFrequencies =
            new SettingText(settings, s => s.TestFrequencies, (s, text) => s with { TestFrequencies = text });
        GlobalLobbyFrequencies = new SettingText(settings, s => s.GlobalLobbyFrequencies,
            (s, text) => s with { GlobalLobbyFrequencies = text });
        _texts = [ExternalAwacsBluePassword, ExternalAwacsRedPassword, TestFrequencies, GlobalLobbyFrequencies];
    }

    public SettingSwitch CoalitionAudioSecurity { get; }
    public SettingSwitch SpectatorsAudioDisabled { get; }
    public SettingSwitch LineOfSight { get; }
    public SettingSwitch DistanceLimit { get; }
    public SettingSwitch RealisticTx { get; }
    public SettingSwitch RealisticRxInterference { get; }
    public SettingSwitch RadioExpansion { get; }
    public SettingSwitch RadioEncryption { get; }
    public SettingSwitch StrictRadioEncryption { get; }
    public SettingSwitch RadioEffectOverride { get; }
    public SettingSwitch TunedCount { get; }
    public SettingSwitch TransmitterName { get; }
    public SettingSwitch InstructorMode { get; }
    public SettingSwitch Presets { get; }
    public SettingSwitch ExternalAwacsRadioPreset { get; }
    public SettingSwitch ExternalAwacsMode { get; }
    public SettingSwitch ClientExport { get; }
    public SettingSwitch LotATCExport { get; }
    public SettingSwitch TransmissionLog { get; }
    public SettingSwitch BetaUpdates { get; }

    public SettingText ExternalAwacsBluePassword { get; }
    public SettingText ExternalAwacsRedPassword { get; }

    /// <summary>In MHz, separated by commas.</summary>
    public SettingText TestFrequencies { get; }

    /// <summary>In MHz, separated by commas.</summary>
    public SettingText GlobalLobbyFrequencies { get; }

    public int RetransmissionNodeLimit
    {
        get => _settings.Current.RetransmissionNodeLimit;
        set
        {
            _settings.Update(s => s with { RetransmissionNodeLimit = value });
            OnPropertyChanged();
        }
    }

    /// <summary>Log files to keep; there's one a day.</summary>
    public int TransmissionLogRetention
    {
        get => _settings.Current.TransmissionLogRetention;
        set
        {
            _settings.Update(s => s with { TransmissionLogRetention = value });
            OnPropertyChanged();
        }
    }

    internal void Refresh()
    {
        foreach (var text in _texts) text.SaveWhenDue();
    }

    internal void Save()
    {
        foreach (var text in _texts) text.Save();
    }

    private SettingSwitch Switch(Func<ServerSettings, bool> get, Func<ServerSettings, bool, ServerSettings> set)
    {
        return new SettingSwitch(_settings, get, set);
    }
}