using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using NAudio.Wave;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

/// <summary>Reads the stations and their microphones from the Stations folder.</summary>
public sealed class StationProvider
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private readonly Dictionary<string, Station> _stations = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Models.Dto.Microphone> _microphones = new(StringComparer.OrdinalIgnoreCase);

    public StationProvider(string folder)
    {
        var table = Read<Dictionary<string, Station>>(Path.Combine(folder, "stations.json"));
        foreach (var (name, station) in table ?? []) _stations[name] = station;

        var microphones = Path.Combine(folder, "Microphones");
        if (!Directory.Exists(microphones)) return;

        foreach (var path in Directory.EnumerateFiles(microphones, "*.json"))
        {
            var microphone = Read<Models.Dto.Microphone>(path);
            if (microphone != null) _microphones[Path.GetFileNameWithoutExtension(path)] = microphone;
        }
    }

    public static StationProvider Instance { get; } =
        new(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Stations"));

    /// <summary>By the unit, for example "JTAC-Operator", or else by the name of the cockpit sound. Null if unknown.</summary>
    public Station GetStation(string unit, string sound)
    {
        return _stations.GetValueOrDefault(unit ?? "") ?? _stations.GetValueOrDefault(sound ?? "");
    }

    /// <summary>A new one for each person talking, because its filters remember what they heard. Null if unknown.</summary>
    public Microphone CreateMicrophone(Station station, WaveFormat format)
    {
        var settings = _microphones.GetValueOrDefault(station?.Microphone ?? "");
        return settings != null ? new Microphone(settings, format) : null;
    }

    private static T Read<T>(string path) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions) : null;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Unable to read {path}");
            return null;
        }
    }
}
