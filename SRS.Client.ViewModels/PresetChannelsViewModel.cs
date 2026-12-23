using System.Collections.Generic;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>
///     The preset channels of one radio. They are loaded on the thread that hears from the game, so they are replaced
///     all at once instead of one by one: bindings can follow that from any thread.
/// </summary>
public sealed partial class PresetChannelsViewModel : ObservableObject, IRadioPresets
{
    private readonly IDialogs _dialogs;
    private readonly FilePresetChannelsStore _files;
    private readonly int _radioId;
    private readonly ClientSession _session;

    /// <summary>There are none, so offer to make a file for them.</summary>
    [ObservableProperty] private bool _canCreate = true;

    [ObservableProperty] private IReadOnlyList<PresetChannel> _channels = [];
    private double _max;
    private double _min;
    private PresetChannel _selected;

    public PresetChannelsViewModel(ClientSession session, int radioId, FilePresetChannelsStore files, IDialogs dialogs)
    {
        _session = session;
        _radioId = radioId;
        _files = files;
        _dialogs = dialogs;
        session.Settings.Profiles.Changed += (old, now) =>
        {
            if (old.ServerPresets != now.ServerPresets) Reload();
        };
    }

    /// <summary>
    ///     Null after loading. Setting it to null does nothing: that is only a list whose channels were replaced, and it
    ///     may say so after a new one was chosen.
    /// </summary>
    public PresetChannel SelectedPresetChannel
    {
        get => _selected;
        set
        {
            if (value != null) SetProperty(ref _selected, value);
        }
    }

    public void Load(double min, double max)
    {
        _min = min;
        _max = max;
        Reload();
    }

    public void Clear()
    {
        Replace([]);
    }

    [RelayCommand]
    private void Reload()
    {
        var radio = _session.Player.Radios.radios[_radioId];
        var channels = PresetList.Build(radio.name, radio.modulation, _min, _max,
            _session.Settings.Profiles.Current.ServerPresets, _files,
            _session.Server.GetPresetChannels(PresetFile.RadioKey(radio.name)));
        Replace(channels);
        CanCreate = channels.Count == 0;
    }

    /// <summary>The user is done with the list, and may have chosen another channel.</summary>
    [RelayCommand]
    private void Tune()
    {
        if (SelectedPresetChannel is { Value: double and > 0 } channel)
            _session.Controls.SelectRadioChannel(channel, _radioId);
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        var radio = _session.Player.Radios.radios[_radioId];
        if (radio.modulation is Modulation.DISABLED or Modulation.INTERCOM) return;

        var path = _files.CreatePresetFile(radio.name);
        if (path != null && await _dialogs.AskAsync("Created Preset File",
                $"Created presets file at path:\n {path} \n\nOpen the file?"))
            _dialogs.Open(path);
    }

    private void Replace(IReadOnlyList<PresetChannel> channels)
    {
        SetProperty(ref _selected, null, nameof(SelectedPresetChannel));
        Channels = channels;
    }
}