using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Files;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

/// <summary>A server's settings, kept in its server.cfg.</summary>
public sealed class ServerSettingsStore : FileSettingsStore<ServerSettings>, IDisposable
{
    public const string DefaultFileName = "server.cfg";
    private const string AwacsRadiosFile = "awacs-radios-custom.json";
    private const string ServerSection = "Server Settings";

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly JsonSerializerOptions PresetJson = new()
    {
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        IncludeFields = true
    };

    // read once, when first needed
    private readonly Lazy<string> _awacsRadios;
    private readonly Lazy<string> _channels;

    public ServerSettingsStore(string path = DefaultFileName) : base(Open(path), ServerSettings.Map,
        new ServerSettings())
    {
        // with a blank key, sending a blank one would be enough to use the admin API
        if (string.IsNullOrWhiteSpace(Current.HttpServerApiKey))
            Update(s => s with { HttpServerApiKey = new ServerSettings().HttpServerApiKey });

        var folder = Path.GetDirectoryName(File.FullPath)!;
        _channels = new Lazy<string>(() =>
            JsonSerializer.Serialize(ReadPresets(Path.Combine(folder, "Presets")), PresetJson));
        _awacsRadios = new Lazy<string>(() =>
            JsonSerializer.Serialize(ReadAwacsRadios(Path.Combine(folder, "Presets", AwacsRadiosFile)), PresetJson));

        File.Flush();
    }

    public void Dispose()
    {
        File.Dispose();
    }

    private static SettingsFile Open(string path)
    {
        var file = new SettingsFile(path, ServerSection, "CONFIG_VERSION");

        // very old versions called SERVER_PORT "port"
        file.Change(f =>
        {
            var port = f.Get(ServerSection, "port");
            if (!string.IsNullOrWhiteSpace(port)) f.Set(ServerSection, "SERVER_PORT", port);
            f.Remove(ServerSection, "port");
        });
        return file;
    }

    /// <summary>Everything in the file, as "name = value".</summary>
    public IEnumerable<string> Describe()
    {
        return File.Read(f => new[] { "General Settings", ServerSection, "External AWACS Mode Settings" }
            .SelectMany(f.Settings).Select(s => $"{s.Key} = {s.Value}").ToList());
    }

    /// <summary>What clients are told, in the form every client version understands.</summary>
    public Dictionary<string, string> ToClientSettings()
    {
        var current = Current;
        var settings = ServerSettings.Map.ToDictionary(current, ServerSettings.SentToClients);
        settings["SERVER_PRESETS"] = current.PresetsEnabled ? _channels.Value : "{}";
        settings["SERVER_EAM_RADIO_PRESET"] = current.ExternalAwacsRadioPresetEnabled ? _awacsRadios.Value : "[]";
        return settings;
    }

    private static Dictionary<string, List<ServerPresetChannel>> ReadPresets(string folder)
    {
        var presets = new Dictionary<string, List<ServerPresetChannel>>();
        try
        {
            if (!Directory.Exists(folder)) return presets;

            foreach (var (radio, path) in PresetFile.In(folder))
            {
                var mids = radio.Contains("mids");
                var channels = mids ? PresetFile.ReadMidsChannels(path) : PresetFile.ReadFrequencies(path);
                if (mids) channels.ForEach(channel => channel.Name += " | " + channel.Frequency);
                if (channels.Count > 0) presets[radio] = channels;
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error loading Server Presets");
        }

        return presets;
    }

    private static List<CustomRadio> ReadAwacsRadios(string path)
    {
        try
        {
            if (!System.IO.File.Exists(path))
            {
                Logger.Error($"Custom Radios file not found at {path}");
                return new List<CustomRadio>();
            }

            var radios = JsonSerializer.Deserialize<List<CustomRadio>>(System.IO.File.ReadAllText(path), PresetJson);
            if (radios?.Count == Constants.MAX_RADIOS) return radios;

            Logger.Error(
                $"Custom Radios has {radios?.Count ?? 0} custom radios and needs exactly {Constants.MAX_RADIOS}");
        }
        catch (Exception ex)
        {
            Logger.Error($"Unable to parse custom radio file. Error: {ex.Message}");
        }

        return new List<CustomRadio>();
    }
}