using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>The radios of a player in External AWACS mode: the server's, the user's own, or the ones that come with SRS.</summary>
public static class ExternalAwacsRadios
{
    public const string DefaultFile = "awacs-radios.json";
    public const string CustomFile = "awacs-radios-custom.json";
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly JsonSerializerOptions Json = new()
    {
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        IncludeFields = true
    };

    /// <param name="folder">Where the user's radio files are.</param>
    /// <param name="serverRadios">The server's, or null not to use them.</param>
    public static Radio[] Load(string folder, IReadOnlyList<CustomRadio> serverRadios)
    {
        var radios = FromServer(serverRadios) ?? FromFile(Path.Combine(folder, CustomFile)) ??
            FromFile(Path.Combine(folder, DefaultFile));
        if (radios == null)
        {
            Logger.Warn("Failed to load AWACS radio file from server, default or custom one");
            return Enumerable.Range(0, Constants.MAX_RADIOS)
                .Select(_ => new Radio { name = "No Radio", secFreq = 0 }).ToArray();
        }

        foreach (var radio in radios.Where(r => r.modulation == Modulation.MIDS))
        {
            radio.freq = 1030100000.0;
            radio.freqMin = 1030000000;
            radio.freqMax = 1060000000;
            radio.encMode = Radio.EncryptionMode.NO_ENCRYPTION;
            radio.guardFreqMode = Radio.FreqMode.COCKPIT;
            radio.volMode = Radio.VolumeMode.OVERLAY;
            radio.freqMode = Radio.FreqMode.OVERLAY;
        }

        return radios;
    }

    private static Radio[] FromFile(string file)
    {
        if (!File.Exists(file)) return null;

        try
        {
            var radios = JsonSerializer.Deserialize<Radio[]>(File.ReadAllText(file), Json);
            if (radios?.All(r => r != null) == true) return radios;

            Logger.Warn($"{file} has no radios, or an empty one");
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, $"Failed to load {file} radio file");
        }

        return null;
    }

    private static Radio[] FromServer(IReadOnlyList<CustomRadio> radios)
    {
        if (radios?.Count != Constants.MAX_RADIOS || radios.Any(r => r == null)) return null;

        return radios.Select(radio => new Radio
        {
            freq = radio.freq, freqMin = radio.freqMin, freqMax = radio.freqMax, secFreq = radio.secFreq,
            modulation = radio.modulation, name = radio.name, model = radio.model, expansion = radio.expansion,
            channel = radio.channel, enc = radio.enc, encKey = radio.encKey, rxOnly = radio.rxOnly, simul = radio.simul,
            volume = 1.0f, freqMode = (Radio.FreqMode)radio.freqMode,
            guardFreqMode = (Radio.FreqMode)radio.guardFreqMode, volMode = (Radio.VolumeMode)radio.volMode,
            encMode = (Radio.EncryptionMode)radio.encMode, rtMode = (Radio.RetransmitMode)radio.rtMode
        }).ToArray();
    }
}
