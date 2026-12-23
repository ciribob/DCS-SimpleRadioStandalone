using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NLog;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;

public class FilePresetChannelsStore
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ISettingsStore<ClientSettings> _settings;

    public FilePresetChannelsStore(ISettingsStore<ClientSettings> settings)
    {
        _settings = settings;
    }

    private string PresetsFolder
    {
        get
        {
            var folder = _settings.Current.LastPresetsFolder;
            if (string.IsNullOrWhiteSpace(folder)) folder = Directory.GetCurrentDirectory();

            return folder;
        }
    }

    /// <summary>None if there is no file, or if it or the folder can't be read: the radio has to work without them.</summary>
    public IEnumerable<PresetChannel> LoadFromStore(string radioName, bool mids = false)
    {
        try
        {
            var file = FindRadioFile(PresetFile.RadioKey(radioName));
            if (file == null) return [];

            return mids
                ? PresetFile.ReadMidsChannels(file).Select(channel => new PresetChannel
                {
                    Text = channel.Name, MidsChannel = (int)channel.Frequency,
                    Value = RadioCalculator.Link16.ChannelToFrequency((int)channel.Frequency)
                }).ToList()
                : PresetFile.ReadFrequencies(file).Select(channel => new PresetChannel
                    { Text = channel.Name, Value = channel.Frequency * RadioCalculator.MHz }).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Logger.Error(ex, $"Unable to read the presets for {radioName} in {PresetsFolder}");
            return [];
        }
    }

    public string CreatePresetFile(string radioName)
    {
        var normalisedName = PresetFile.RadioKey(radioName);
        var path = Path.ChangeExtension(Path.Combine(PresetsFolder, normalisedName), "txt");
        try
        {
            if (FindRadioFile(normalisedName) is { } file) return file;

            File.Create(path).Dispose();
            Logger.Log(LogLevel.Info, $"Created radio file {path} ");
            return path;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Error creating radio file {path} ");
            return null;
        }
    }

    private string FindRadioFile(string radio)
    {
        return PresetFile.In(PresetsFolder).FirstOrDefault(file => radio.StartsWith(file.Radio)).Path;
    }
}
