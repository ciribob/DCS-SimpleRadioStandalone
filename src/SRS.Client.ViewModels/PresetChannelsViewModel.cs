using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SRS.Client.Core;
using SRS.Radios.Presets;

namespace SRS.Client.ViewModels;

/// <summary>
///     The preset channels of one radio, to choose from. They change on the thread that hears from the game, so like
///     everything in an overlay they are looked at again all the time.
/// </summary>
public sealed partial class PresetChannelsViewModel : ObservableObject
{
    private readonly IDialogs _dialogs;
    private readonly RadioPresets _presets;
    private readonly int _radioId;
    private readonly ClientSession _session;
    private readonly ClientWords _words;

    /// <summary>There are none, so offer to make a file for them.</summary>
    [ObservableProperty] private bool _canCreate = true;

    private PresetChannel? _selected;

    public PresetChannelsViewModel(ClientSession session, int radioId, IDialogs dialogs, ClientWords? words = null)
    {
        _words = words ?? new ClientWords();
        _session = session;
        _radioId = radioId;
        _dialogs = dialogs;
        _presets = session.Presets[radioId - 1];
        Refresh();
    }

    public IReadOnlyList<PresetChannel> Channels { get; private set; } = [];

    /// <summary>
    ///     Setting it to null does nothing: that is only a list whose channels were replaced, and it may say so after a new
    ///     one was chosen.
    /// </summary>
    public PresetChannel? SelectedPresetChannel
    {
        get => _selected;
        set
        {
            if (value != null && SetProperty(ref _selected, value)) _presets.Selected = value;
        }
    }

    public void Refresh()
    {
        var channels = _presets.Channels;
        if (channels == Channels)
        {
            SetProperty(ref _selected, _presets.Selected, nameof(SelectedPresetChannel));
            return;
        }

        Channels = channels;
        CanCreate = channels.Count == 0;
        OnPropertyChanged(nameof(Channels));
        // after that: the list on the screen has just lost what was selected
        _selected = _presets.Selected;
        OnPropertyChanged(nameof(SelectedPresetChannel));
    }

    [RelayCommand]
    private void Reload()
    {
        _presets.Reload();
        Refresh();
    }

    /// <summary>The user is done with the list, and may have chosen another channel.</summary>
    [RelayCommand]
    private void Tune()
    {
        if (SelectedPresetChannel is { Value: > 0 } channel) _session.Controls.SelectRadioChannel(channel, _radioId);
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        var path = _presets.CreateFile();
        if (path != null && await _dialogs.AskAsync(_words.PresetFileCreated, string.Format(_words.OpenPresetFile, path)))
            _dialogs.Open(path);
    }
}
