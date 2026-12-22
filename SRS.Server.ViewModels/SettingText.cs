using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Ciribob.DCS.SimpleRadio.Standalone.Server.ViewModels;

/// <summary>A setting to type. It counts half a second after the last key, so clients don't get every letter.</summary>
public sealed class SettingText : ObservableObject
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(500);
    private readonly Func<ServerSettings, string, ServerSettings> _set;
    private readonly ISettingsStore<ServerSettings> _settings;
    private long? _due;
    private string _text;

    internal SettingText(ISettingsStore<ServerSettings> settings, Func<ServerSettings, string> get,
        Func<ServerSettings, string, ServerSettings> set)
    {
        _settings = settings;
        _set = set;
        _text = get(settings.Current);
    }

    public string Text
    {
        get => _text;
        set
        {
            SetProperty(ref _text, value.Trim());
            _due = Environment.TickCount64 + (long)Delay.TotalMilliseconds;
        }
    }

    internal void SaveWhenDue()
    {
        if (Environment.TickCount64 >= _due) Save();
    }

    internal void Save()
    {
        if (_due == null) return;
        _due = null;
        _settings.Update(s => _set(s, _text));
    }
}