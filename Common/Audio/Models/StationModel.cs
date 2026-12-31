using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Effects;
using NAudio.Effects;
using NLog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models
{
    namespace Dto
    {
        internal sealed class StationProfileDto
        {
            public string Ambient { get; set; } = "";
            public float? AmbientReferenceDb { get; set; }
            public IEffect VoicePreMic { get; set; }
            public IEffect AmbientPreMic { get; set; }
        }

        internal sealed class StationModelDto
        {
            public int Version { get; set; } = 1;
            public string Ambient { get; set; } = "";
            public float? AmbientReferenceDb { get; set; }
            public IEffect VoicePreMic { get; set; }
            public IEffect AmbientPreMic { get; set; }
            public Dictionary<string, StationProfileDto> Seats { get; set; } = new();
        }
    }

    public sealed class StationModel
    {
        public const float DefaultAmbientReferenceDb = -16.5f;

        private readonly Dto.IEffect _voicePreMic;
        private readonly Dto.IEffect _ambientPreMic;

        internal StationModel(string ambientTrack, Dto.IEffect voicePreMic, Dto.IEffect ambientPreMic,
            float ambientReferenceDb)
        {
            AmbientTrack = ambientTrack;
            _voicePreMic = voicePreMic;
            _ambientPreMic = ambientPreMic;
            AmbientReferenceDb = float.IsFinite(ambientReferenceDb)
                ? ambientReferenceDb
                : DefaultAmbientReferenceDb;
        }

        public string AmbientTrack { get; }
        public float AmbientReferenceDb { get; }

        public IAudioEffect CreateVoicePreMicEffect()
        {
            return CreateEffect(_voicePreMic);
        }

        public IAudioEffect CreateAmbientPreMicEffect()
        {
            return CreateEffect(_ambientPreMic);
        }

        internal static void ValidateEffect(Dto.IEffect effect)
        {
            _ = CreateEffect(effect);
        }

        private static IAudioEffect CreateEffect(Dto.IEffect effect)
        {
            var audioEffect = effect?.ToAudioEffect() ?? new Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Effects.EffectChain
            {
                Effects = Array.Empty<IAudioEffect>()
            };
            audioEffect.Configure(Constants.OutputWaveFormat);
            return audioEffect;
        }
    }

    public sealed class StationModelFactory
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly JsonSerializerOptions DeserializerOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
        };

        private readonly string _modelsFolder;
        private readonly string _customFolder;
        private readonly Dictionary<string, Dto.StationModelDto> _templates = new();
        private readonly Dictionary<(string Type, int Seat), StationModel> _resolved = new();
        private readonly object _lock = new();

        public static StationModelFactory Instance { get; } = new(
            Path.Combine(Directory.GetCurrentDirectory(), "StationModels"),
            Path.Combine(Directory.GetCurrentDirectory(), "StationModelsCustom"));

        public StationModelFactory(string modelsFolder, string customFolder = null)
        {
            _modelsFolder = modelsFolder;
            _customFolder = customFolder;
            LoadTemplates();
        }

        public StationModel Get(string abType, int seat = 0)
        {
            var normalized = Normalize(abType);
            var key = (normalized, seat);
            lock (_lock)
            {
                if (_resolved.TryGetValue(key, out var cached))
                    return cached;

                var model = Resolve(normalized, seat);
                _resolved[key] = model;
                return model;
            }
        }

        private StationModel Resolve(string normalizedType, int seat)
        {
            Dto.StationModelDto template = null;
            if (!string.IsNullOrEmpty(normalizedType))
                _templates.TryGetValue(normalizedType, out template);

            if (template == null)
            {
                var fallback = DefaultStationModels.BuildModernJet(normalizedType);
                return new StationModel(fallback.Ambient, fallback.VoicePreMic, fallback.AmbientPreMic,
                    fallback.AmbientReferenceDb ?? StationModel.DefaultAmbientReferenceDb);
            }

            var ambient = template.Ambient;
            var ambientReferenceDb = template.AmbientReferenceDb ?? StationModel.DefaultAmbientReferenceDb;
            var voicePreMic = template.VoicePreMic;
            var ambientPreMic = template.AmbientPreMic;

            if (template.Seats != null &&
                template.Seats.TryGetValue(seat.ToString(), out var seatProfile) &&
                seatProfile != null)
            {
                if (!string.IsNullOrEmpty(seatProfile.Ambient))
                    ambient = seatProfile.Ambient;
                if (seatProfile.AmbientReferenceDb.HasValue)
                    ambientReferenceDb = seatProfile.AmbientReferenceDb.Value;
                if (seatProfile.VoicePreMic != null)
                    voicePreMic = seatProfile.VoicePreMic;
                if (seatProfile.AmbientPreMic != null)
                    ambientPreMic = seatProfile.AmbientPreMic;
            }

            if (string.IsNullOrEmpty(ambient))
                ambient = normalizedType;

            return new StationModel(ambient, voicePreMic, ambientPreMic, ambientReferenceDb);
        }

        private void LoadTemplates()
        {
            var folders = new[] { _modelsFolder, _customFolder };
            foreach (var folder in folders)
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                    continue;

                foreach (var modelFile in Directory.EnumerateFiles(folder, "*.json"))
                {
                    try
                    {
                        using var stream = File.OpenRead(modelFile);
                        var model = JsonSerializer.Deserialize<Dto.StationModelDto>(stream, DeserializerOptions);
                        if (model == null)
                            continue;

                        ValidateTemplate(model);

                        var name = Normalize(Path.GetFileNameWithoutExtension(modelFile));
                        if (!string.IsNullOrEmpty(name))
                            _templates[name] = model;
                    }
                    catch (Exception ex)
                    {
                        Logger.Error($"Unable to parse or validate station preset file {modelFile}", ex);
                    }
                }
            }
        }

        private static void ValidateTemplate(Dto.StationModelDto model)
        {
            StationModel.ValidateEffect(model.VoicePreMic);
            StationModel.ValidateEffect(model.AmbientPreMic);

            if (model.Seats == null)
                return;

            foreach (var seatProfile in model.Seats.Values)
            {
                if (seatProfile == null)
                    continue;

                StationModel.ValidateEffect(seatProfile.VoicePreMic);
                StationModel.ValidateEffect(seatProfile.AmbientPreMic);
            }
        }

        private static string Normalize(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            return new string(value
                .Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
                .ToArray())
                .ToLowerInvariant();
        }
    }

    internal static class DefaultStationModels
    {
        public static Dto.StationModelDto BuildModernJet(string ambientTrack = "") => new()
        {
            Version = 1,
            Ambient = ambientTrack ?? "",
            AmbientReferenceDb = StationModel.DefaultAmbientReferenceDb,
            VoicePreMic = new Dto.ChainEffect
            {
                Effects = new Dto.IEffect[]
                {
                    new Dto.FiltersEffect
                    {
                        Filters = new Dto.IFilter[]
                        {
                            new Dto.BiQuadHighPassFilter
                            {
                                Frequency = 1700,
                                Q = 0.53f
                            },
                            new Dto.BiQuadPeakingEQFilter
                            {
                                Frequency = 2801,
                                Q = 0.5f,
                                Gain = 5f
                            },
                            // DCS preLowpassRes = 0 maps to a non-resonant
                            // second-order Butterworth low-pass.
                            new Dto.BiQuadLowPassFilter
                            {
                                Frequency = 5538,
                                Q = 0.707f
                            }
                        }
                    }
                }
            },
            AmbientPreMic = new Dto.ChainEffect
            {
                Effects = new Dto.IEffect[]
                {
                    new Dto.EqualizerEffect
                    {
                        Bands = new[]
                        {
                            new Dto.EqualizerBandDto { Type = "highpass", Frequency = 40f, Q = 0.707f },
                            new Dto.EqualizerBandDto { Type = "peaking", Frequency = 1200f, Q = 0.7f, GainDb = -9f },
                            new Dto.EqualizerBandDto { Type = "lowpass", Frequency = 2500f, Q = 0.707f }
                        }
                    },
                    new Dto.GainEffect
                    {
                        Gain = -6f
                    }
                }
            }
        };
    }
}
