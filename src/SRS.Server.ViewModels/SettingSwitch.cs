using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SRS.Settings;

namespace SRS.Server.ViewModels;

/// <summary>A setting that is on or off. Changes count right away.</summary>
public sealed partial class SettingSwitch(
    ISettingsStore<ServerSettings> settings,
    Func<ServerSettings, bool> get,
    Func<ServerSettings, bool, ServerSettings> set) : ObservableObject
{
    public bool IsOn
    {
        get => get(settings.Current);
        set
        {
            if (value == IsOn) return;
            settings.Update(s => set(s, value));
            OnPropertyChanged();
        }
    }

    [RelayCommand]
    private void Toggle()
    {
        IsOn = !IsOn;
    }
}