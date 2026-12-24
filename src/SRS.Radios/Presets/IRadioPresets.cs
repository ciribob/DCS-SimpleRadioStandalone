using System.Collections.Generic;

namespace SRS.Radios.Presets;

/// <summary>The preset channels of one radio, as the user sees them.</summary>
public interface IRadioPresets
{
    IReadOnlyList<PresetChannel> Channels { get; }
    PresetChannel? SelectedPresetChannel { get; set; }

    /// <summary>Loads the presets for the radio's current name, within its limits.</summary>
    void Load(double min, double max);

    void Clear();
}