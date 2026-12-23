using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SRS.Audio.Models;
using SRS.Audio.Providers;
using SRS.Audio.Recording;
using SRS.Settings;

namespace SRS.Client.ViewModels;

/// <summary>The settings page. Everything is saved at once, in the client's settings or in the selected profile.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private static readonly ProfileSettings DefaultProfile = new();
    private readonly ISettingsStore<AppSettings> _app;
    private readonly ISettingsDialogs _dialogs;
    private readonly ClientSettingsStore _settings;
    private readonly UIThread _thread = new();
    private readonly IClientWindows _windows;

    [ObservableProperty] private IReadOnlyList<string> _availableProfiles;

    public SettingsViewModel(ClientSettingsStore settings, ISettingsDialogs dialogs, IClientWindows windows)
    {
        _settings = settings;
        _app = AppSettings.In(settings);
        _dialogs = dialogs;
        _windows = windows;
        _availableProfiles = settings.Profiles.Names;

        // the game can select another profile too, from its own thread
        settings.Profiles.Selected += () => _ = _thread.RunAsync(() =>
        {
            OnPropertyChanged(string.Empty); // everything
            return Task.CompletedTask;
        });
    }

    private static CachedAudioEffectProvider Effects => CachedAudioEffectProvider.Instance;
    private ClientSettings Settings => _settings.Current;
    private AppSettings App => _app.Current;
    private ProfileSettings Profile => _settings.Profiles.Current;

    public string SelectedProfile
    {
        get => _settings.Profiles.SelectedName;
        set
        {
            // lists clear their selection when they get new entries
            if (value != null) _settings.Profiles.Select(value);
        }
    }

    public bool ExpandInputDevices
    {
        get => Settings.ExpandControls;
        set
        {
            Set(s => s with { ExpandControls = value });
            _ = _dialogs.ShowRestartForControlsAsync();
        }
    }

    public bool AutoConnectEnabled
    {
        get => Settings.AutoConnect;
        set => Set(s => s with { AutoConnect = value });
    }

    public bool AutoConnectPrompt
    {
        get => Settings.AutoConnectPrompt;
        set => Set(s => s with { AutoConnectPrompt = value });
    }

    public bool AutoConnectMismatchPrompt
    {
        get => Settings.AutoConnectMismatchPrompt;
        set => Set(s => s with { AutoConnectMismatchPrompt = value });
    }

    public bool RadioOverlayTaskbarItem
    {
        get => App.RadioOverlayTaskbarHide;
        set => SetApp(s => s with { RadioOverlayTaskbarHide = value });
    }

    public bool RefocusDCS
    {
        get => App.RefocusDCS;
        set => SetApp(s => s with { RefocusDCS = value });
    }

    public bool ShowTransmitterName
    {
        get => Settings.ShowTransmitterName;
        set => Set(s => s with { ShowTransmitterName = value });
    }

    public bool DisallowedAudioTone
    {
        get => Settings.DisallowedAudioTone;
        set => Set(s => s with { DisallowedAudioTone = value });
    }

    public bool DisableExpansionRadios
    {
        get => Profile.DisableExpansionRadios;
        set => SetProfile(s => s with { DisableExpansionRadios = value });
    }

    public bool DarkModeEnabled
    {
        get => App.DarkMode;
        set
        {
            SetApp(s => s with { DarkMode = value });
            _windows.UseDarkTheme(value);
        }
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

    public bool VOXEnabled
    {
        get => Settings.VOX;
        set => Set(s => s with { VOX = value });
    }

    public int VOXMinimimumTXTime
    {
        get => Settings.VOXMinimumTime;
        set => Set(s => s with { VOXMinimumTime = value });
    }

    public int VOXMode
    {
        get => Settings.VOXMode;
        set => Set(s => s with { VOXMode = value });
    }

    public double VOXMinimumRMS
    {
        get => Settings.VOXMinimumDb;
        set => Set(s => s with { VOXMinimumDb = value });
    }

    public bool AllowTransmissionsRecording
    {
        get => Settings.AllowRecording;
        set => Set(s => s with { AllowRecording = value });
    }

    public bool RecordTransmissions
    {
        get => Settings.RecordAudio;
        set => Set(s => s with { RecordAudio = value });
    }

    /// <summary>0 is the best.</summary>
    public int RecordingQuality
    {
        get => int.TryParse(Settings.RecordingQuality.TrimStart('V'), out var quality) ? quality : 3;
        set => Set(s => s with { RecordingQuality = $"V{value}" });
    }

    public bool SingleFileMixdown
    {
        get => Settings.SingleFileMixdown;
        set => Set(s => s with { SingleFileMixdown = value });
    }

    public IReadOnlyList<string> RecordingFormats => AudioRecordingManager.AvailableFormats;

    public string SelectedRecordingFormat
    {
        get => Settings.RecordingFormat;
        set => Set(s => s with { RecordingFormat = value });
    }

    public bool AutoSelectInputProfile
    {
        get => Settings.AutoSelectProfile;
        set => Set(s => s with { AutoSelectProfile = value });
    }

    public bool CheckForBetaUpdates
    {
        get => App.CheckForBetaUpdates;
        set => SetApp(s => s with { CheckForBetaUpdates = value });
    }

    /// <summary>Asks first before it is turned on.</summary>
    public bool RequireAdminToggle
    {
        get => App.RequireAdmin;
        set => _ = SetRequireAdminAsync(value);
    }

    public bool VAICOMTXInhibitEnabled
    {
        get => Settings.AllowTransmitInhibit;
        set => Set(s => s with { AllowTransmitInhibit = value });
    }

    public bool AllowXInputController
    {
        get => Settings.AllowXInputController;
        set
        {
            Set(s => s with { AllowXInputController = value });
            _ = _dialogs.ShowRestartForControllersAsync();
        }
    }

    public bool MinimiseToTray
    {
        get => App.MinimiseToTray;
        set => SetApp(s => s with { MinimiseToTray = value });
    }

    public bool StartMinimised
    {
        get => App.StartMinimised;
        set => SetApp(s => s with { StartMinimised = value });
    }

    public bool MicDenoise
    {
        get => Settings.Denoise;
        set => Set(s => s with { Denoise = value });
    }

    public bool IncomingAudioAGC
    {
        get => Settings.IncomingAudioAGC;
        set => Set(s => s with { IncomingAudioAGC = value });
    }

    public int IncomingAudioAGCMaxDB
    {
        get => Settings.IncomingAudioAGCLevelMax;
        set => Set(s => s with { IncomingAudioAGCLevelMax = value });
    }

    public int IncomingAudioAGCTarget
    {
        get => Settings.IncomingAudioAGCTarget;
        set => Set(s => s with { IncomingAudioAGCTarget = value });
    }

    public bool IncomingAudioDenoise
    {
        get => Settings.IncomingAudioDenoise;
        set => Set(s => s with { IncomingAudioDenoise = value });
    }

    public bool PlayConnectionSounds
    {
        get => Settings.PlayConnectionSounds;
        set => Set(s => s with { PlayConnectionSounds = value });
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
        get => Profile.AllowDCSPTT;
        set => SetProfile(s => s with { AllowDCSPTT = value });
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
        get => Effects.RadioStart(Profile);
        set
        {
            if (value != null) SetProfile(s => s with { RadioStartSound = value.FileName });
        }
    }

    public IReadOnlyList<CachedAudioEffect> RadioTransmissionEnd => Effects.RadioTransmissionEnd;

    public CachedAudioEffect SelectedRadioTransmissionEndEffect
    {
        get => Effects.RadioEnd(Profile);
        set
        {
            if (value != null) SetProfile(s => s with { RadioEndSound = value.FileName });
        }
    }

    public IReadOnlyList<CachedAudioEffect> IntercomTransmissionStart => Effects.IntercomTransmissionStart;

    public CachedAudioEffect SelectedIntercomStartTransmitEffect
    {
        get => Effects.IntercomStart(Profile);
        set
        {
            if (value != null) SetProfile(s => s with { IntercomStartSound = value.FileName });
        }
    }

    public IReadOnlyList<CachedAudioEffect> IntercomTransmissionEnd => Effects.IntercomTransmissionEnd;

    public CachedAudioEffect SelectedIntercomEndTransmitEffect
    {
        get => Effects.IntercomEnd(Profile);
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

    /// <summary>The scripts of the game find this program through the folder saved here.</summary>
    [RelayCommand]
    private Task SetSRSPath()
    {
        return _dialogs.SaveFolderAsync();
    }

    [RelayCommand]
    private void ResetOverlay()
    {
        _windows.ResetRadioOverlay();
    }

    [RelayCommand]
    private async Task CreateProfile()
    {
        if (await AskForNameAsync() is { } name) ChangeProfiles(profiles => profiles.Add(name));
    }

    [RelayCommand]
    private async Task CopyProfile()
    {
        var current = SelectedProfile;
        if (await AskForNameAsync() is { } name) ChangeProfiles(profiles => profiles.Copy(current, name));
    }

    [RelayCommand]
    private async Task RenameProfile()
    {
        var current = SelectedProfile;
        if (current == ProfileStore.DefaultName)
            await _dialogs.ShowErrorAsync("Error", "Cannot rename the default input!");
        else if (await AskForNameAsync(current) is { } name)
            ChangeProfiles(profiles => profiles.Rename(current, name));
    }

    [RelayCommand]
    private async Task DeleteProfile()
    {
        var current = SelectedProfile;
        if (current == ProfileStore.DefaultName)
            await _dialogs.ShowErrorAsync("Error", "Cannot delete the default input!");
        else if (await _dialogs.AskToDeleteProfileAsync(current))
            ChangeProfiles(profiles => profiles.Remove(current));
    }

    /// <returns>Null if the user changed their mind or nothing usable is left of the name.</returns>
    private async Task<string> AskForNameAsync(string renaming = null)
    {
        // renaming may keep the name or change only its case
        var name = await _dialogs.AskProfileNameAsync(renaming, taken =>
            !taken.Equals(renaming, StringComparison.OrdinalIgnoreCase) && _settings.Profiles.Exists(taken));
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    private void ChangeProfiles(Action<ProfileStore> change)
    {
        change(_settings.Profiles);
        AvailableProfiles = _settings.Profiles.Names;
        OnPropertyChanged(nameof(SelectedProfile)); // a list with new entries has lost it
    }

    private async Task SetRequireAdminAsync(bool value)
    {
        if (value) value = await _dialogs.AskToRequireAdminAsync();
        SetApp(s => s with { RequireAdmin = value }, nameof(RequireAdminToggle));
    }

    private void SetApp(Func<AppSettings, AppSettings> change, [CallerMemberName] string property = null)
    {
        _app.Update(change);
        OnPropertyChanged(property);
    }

    private void Set(Func<ClientSettings, ClientSettings> change, [CallerMemberName] string property = null)
    {
        _settings.Update(change);
        OnPropertyChanged(property);
    }

    private void SetProfile(Func<ProfileSettings, ProfileSettings> change, [CallerMemberName] string property = null)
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