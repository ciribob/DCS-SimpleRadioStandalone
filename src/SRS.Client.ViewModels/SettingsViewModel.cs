using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SRS.Audio;
using SRS.Audio.Effects;
using SRS.Settings;

namespace SRS.Client.ViewModels;

/// <summary>The settings page. Everything is saved at once, in the client's settings or in the selected profile.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private static readonly ProfileSettings DefaultProfile = new();
    private readonly ISettingsStore<AppSettings> _app;
    private readonly ISettingsDialogs _dialogs;
    private readonly ClientSettingsStore _settings;
    private readonly RadioSounds _sounds;
    private readonly UIThread _thread = new();
    private readonly IClientWindows _windows;
    private readonly ClientWords _words;

    [ObservableProperty] private IReadOnlyList<string> _availableProfiles;

    public SettingsViewModel(ClientSettingsStore settings, RadioSounds sounds, ISettingsDialogs dialogs, IClientWindows windows,
        ClientWords? words = null)
    {
        _settings = settings;
        _sounds = sounds;
        _app = AppSettings.In(settings);
        _dialogs = dialogs;
        _windows = windows;
        _words = words ?? new ClientWords();
        _availableProfiles = settings.Profiles.Names;

        // the game can select another profile too, from its own thread
        settings.Profiles.Selected += () => _ = _thread.RunAsync(() =>
        {
            OnPropertyChanged(string.Empty); // everything
            return Task.CompletedTask;
        });
    }

    private AudioEffectLibrary Effects => _sounds.Effects;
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

    public bool HideRadioOverlayTaskbarItem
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

    public bool DarkModeEnabled
    {
        get => App.DarkMode;
        set
        {
            SetApp(s => s with { DarkMode = value });
            _windows.UseDarkTheme(value);
        }
    }

    public bool VOXEnabled
    {
        get => Settings.VOX;
        set => Set(s => s with { VOX = value });
    }

    public int VOXMinimumTXTime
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

    public IReadOnlyList<string> RecordingFormats => RecordingOptions.Formats;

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
        if (await AskForNameAsync() is not { } name) return;

        var added = true;
        ChangeProfiles(profiles => added = profiles.Add(name));
        if (!added) await _dialogs.ShowErrorAsync(_words.Error, _words.ProfileNotOpened);
    }

    [RelayCommand]
    private async Task CopyProfile()
    {
        var current = SelectedProfile;
        if (await AskForNameAsync() is not { } name) return;

        var copied = true;
        ChangeProfiles(profiles => copied = profiles.Copy(current, name));
        if (!copied) await _dialogs.ShowErrorAsync(_words.Error, _words.ProfileNotCopied);
    }

    [RelayCommand]
    private async Task RenameProfile()
    {
        var current = SelectedProfile;
        if (current == ProfileStore.DefaultName)
            await _dialogs.ShowErrorAsync(_words.Error, _words.DefaultProfileNotRenamed);
        else if (await AskForNameAsync(current) is { } name)
            ChangeProfiles(profiles => profiles.Rename(current, name));
    }

    [RelayCommand]
    private async Task DeleteProfile()
    {
        var current = SelectedProfile;
        if (current == ProfileStore.DefaultName)
            await _dialogs.ShowErrorAsync(_words.Error, _words.DefaultProfileNotDeleted);
        else if (await _dialogs.AskToDeleteProfileAsync(current))
            ChangeProfiles(profiles => profiles.Remove(current));
    }

    /// <returns>Null if the user changed their mind or nothing usable is left of the name.</returns>
    private async Task<string?> AskForNameAsync(string? renaming = null)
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

    private void SetApp(Func<AppSettings, AppSettings> change, [CallerMemberName] string? property = null)
    {
        _app.Update(change);
        OnPropertyChanged(property);
    }

    private void Set(Func<ClientSettings, ClientSettings> change, [CallerMemberName] string? property = null)
    {
        _settings.Update(change);
        OnPropertyChanged(property);
    }
}