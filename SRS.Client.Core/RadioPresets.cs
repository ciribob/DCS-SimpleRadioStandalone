using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>The presets of one radio, for programs without windows.</summary>
public sealed class RadioPresets : IRadioPresets
{
    private readonly FilePresetChannelsStore _files;
    private readonly int _radio;
    private readonly ClientSession _session;

    public RadioPresets(ClientSession session, int radio)
    {
        _session = session;
        _radio = radio;
        _files = new FilePresetChannelsStore(session.Settings);
    }

    public IReadOnlyList<PresetChannel> Channels { get; private set; } = [];
    public PresetChannel SelectedPresetChannel { get; set; }

    public void Load(double min, double max)
    {
        var radio = _session.Player.Radios.radios[_radio];
        Channels = PresetList.Build(radio.name, radio.modulation, min, max,
            _session.Settings.Profiles.Current.ServerPresets,
            _files, _session.Server.GetPresetChannels(PresetFile.RadioKey(radio.name)));
    }

    public void Clear()
    {
        Channels = [];
    }
}