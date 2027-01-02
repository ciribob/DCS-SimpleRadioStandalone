using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NLog;
using SRS.Audio.RadioModels.Dto;

namespace SRS.Audio.RadioModels;

/// <summary>The stations in the folder StationModels. Aircraft without a file get that of a modern jet.</summary>
internal sealed class StationModelFactory
{
    // the names come from other players
    private const int MaxStations = 1000;

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly JsonSerializerOptions DeserializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    private readonly object _lock = new();
    private readonly Dictionary<(string Type, int? Seat), StationModel> _resolved = new();
    private readonly Dictionary<string, Dto.StationModel> _templates = new();

    public StationModelFactory() : this(ModelFolders.Of("StationModels"))
    {
    }

    /// <param name="folders">Later ones win.</param>
    public StationModelFactory(IEnumerable<string> folders)
    {
        foreach (var folder in folders.Where(Directory.Exists).Distinct())
        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
            Load(file);
    }

    /// <summary>Always the same object for the same place.</summary>
    public StationModel Get(string type, int seat = 0)
    {
        var name = Normalize(type);
        lock (_lock)
        {
            _templates.TryGetValue(name, out var template);
            // only where it matters, or every number somebody makes up would get a station of its own
            int? ownSeat = template?.Seats?.GetValueOrDefault(seat.ToString()) == null ? null : seat;
            if (_resolved.TryGetValue((name, ownSeat), out var known)) return known;

            if (template == null && _resolved.Count >= MaxStations)
            {
                name = "";
                if (_resolved.TryGetValue((name, null), out known)) return known;
            }

            return _resolved[(name, ownSeat)] = Resolve(name, template ?? DefaultStationModels.BuildModernJet(name), ownSeat);
        }
    }

    private static StationModel Resolve(string name, Dto.StationModel template, int? seat)
    {
        var own = seat == null ? null : template.Seats[seat.Value.ToString()];
        var ambient = string.IsNullOrEmpty(own?.Ambient) ? template.Ambient : own.Ambient;
        return new StationModel(
            string.IsNullOrEmpty(ambient) ? name : ambient,
            own?.VoicePreMic ?? template.VoicePreMic,
            own?.AmbientPreMic ?? template.AmbientPreMic,
            own?.AmbientReferenceDb ?? template.AmbientReferenceDb ?? StationModel.DefaultAmbientReferenceDb);
    }

    private void Load(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            var model = JsonSerializer.Deserialize<Dto.StationModel>(stream, DeserializerOptions);
            if (model == null) return;

            // better now than while somebody talks
            foreach (var profile in (model.Seats?.Values ?? Enumerable.Empty<StationProfile>()).Append(model))
            {
                StationModel.CreateEffect(profile?.VoicePreMic);
                StationModel.CreateEffect(profile?.AmbientPreMic);
            }

            var name = Normalize(Path.GetFileNameWithoutExtension(file));
            if (name != "") _templates[name] = model;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Unable to parse or validate station preset file {file}");
        }
    }

    private static string Normalize(string name)
    {
        return string.Concat((name ?? "").Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')).ToLowerInvariant();
    }
}

internal static class DefaultStationModels
{
    public static Dto.StationModel BuildModernJet(string ambientTrack = "") => new()
    {
        Version = 1,
        Ambient = ambientTrack ?? "",
        AmbientReferenceDb = StationModel.DefaultAmbientReferenceDb,
        VoicePreMic = new ChainEffect
        {
            Effects =
            [
                new FiltersEffect
                {
                    Filters =
                    [
                        new BiQuadHighPassFilter { Frequency = 1700, Q = 0.53f },
                        new BiQuadPeakingEQFilter { Frequency = 2801, Q = 0.5f, Gain = 5f },
                        // DCS preLowpassRes = 0 maps to a non-resonant second-order Butterworth low-pass.
                        new BiQuadLowPassFilter { Frequency = 5538, Q = 0.707f }
                    ]
                }
            ]
        },
        AmbientPreMic = new ChainEffect
        {
            Effects =
            [
                new EqualizerEffect
                {
                    Bands =
                    [
                        new EqualizerBand { Type = "highpass", Frequency = 40f, Q = 0.707f },
                        new EqualizerBand { Type = "peaking", Frequency = 1200f, Q = 0.7f, GainDb = -9f },
                        new EqualizerBand { Type = "lowpass", Frequency = 2500f, Q = 0.707f }
                    ]
                },
                new GainEffect { Gain = -6f }
            ]
        }
    };
}
