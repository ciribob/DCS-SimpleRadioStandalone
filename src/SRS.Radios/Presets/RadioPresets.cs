using System;
using System.Collections.Generic;
using SRS.Protocol.Player;
using SRS.Radios.State;
using SRS.Settings;

namespace SRS.Radios.Presets;

/// <summary>The preset channels of one radio: those of the user, of the server, or both.</summary>
public sealed class RadioPresets
{
    private readonly FilePresetChannelsStore _files;
    private readonly PlayerState _player;
    private readonly ProfileStore _profiles;
    private readonly int _radio;
    private readonly Func<string, IEnumerable<ServerPresetChannel>> _server;
    private double _max;
    private double _min;

    /// <param name="radio">1 is the first.</param>
    /// <param name="server">The server's presets for a radio with this key.</param>
    public RadioPresets(PlayerState player, int radio, ProfileStore profiles, FilePresetChannelsStore files,
        Func<string, IEnumerable<ServerPresetChannel>> server)
    {
        _player = player;
        _radio = radio;
        _profiles = profiles;
        _files = files;
        _server = server;
        profiles.Changed += (old, now) =>
        {
            if (old.ServerPresets != now.ServerPresets) Reload();
        };
    }

    /// <summary>Never changed, only replaced.</summary>
    public IReadOnlyList<PresetChannel> Channels { get; private set; } = [];

    /// <summary>The one chosen last. Null after loading.</summary>
    public PresetChannel? Selected { get; set; }

    /// <summary>Loads the presets for the radio's current name, within these limits.</summary>
    public void Load(double min, double max)
    {
        _min = min;
        _max = max;
        Reload();
    }

    public void Reload()
    {
        var radio = _player.Radios.radios[_radio];
        Replace(PresetList.Build(radio.name, radio.modulation, _min, _max, _profiles.Current.ServerPresets, _files,
            _server(PresetFile.RadioKey(radio.name))));
    }

    public void Clear()
    {
        Replace([]);
    }

    /// <summary>Makes a file for the user's presets, if there is none.</summary>
    /// <returns>Its path, or null if that isn't possible.</returns>
    public string? CreateFile()
    {
        var radio = _player.Radios.radios[_radio];
        return radio.modulation is Modulation.DISABLED or Modulation.INTERCOM
            ? null
            : _files.CreatePresetFile(radio.name);
    }

    private void Replace(IReadOnlyList<PresetChannel> channels)
    {
        Selected = null;
        Channels = channels;
    }
}
