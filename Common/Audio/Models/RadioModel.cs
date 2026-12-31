using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Dsp;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Effects;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models.Dto;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using NAudio.Wave;
using NLog;
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models
{
    namespace Dto
    {
        [JsonConverter(typeof(JsonIFilterConverter))]

        internal abstract class IFilter
        {
            public required int Frequency { get; set; }
            public abstract Dsp.IFilter ToFilter();
        };

        internal sealed class FirstOrderLowPassFilter : IFilter
        {
            public override Dsp.IFilter ToFilter()
            {
                return FirstOrderFilter.LowPass(Constants.OUTPUT_SAMPLE_RATE, Frequency);
            }
        }

        internal sealed class FirstOrderHighPassFilter : IFilter
        {
            public override Dsp.IFilter ToFilter()
            {
                return FirstOrderFilter.HighPass(Constants.OUTPUT_SAMPLE_RATE, Frequency);
            }
        }

        internal abstract class IBiQuadFilter : IFilter
        {
            public required float Q { get; set; }
        }

        internal sealed class BiQuadHighPassFilter : IBiQuadFilter
        {
            public override Dsp.IFilter ToFilter()
            {
                return new Dsp.BiQuadFilter
                {
                    Filter = NAudio.Dsp.BiQuadFilter.HighPassFilter(Constants.OUTPUT_SAMPLE_RATE, Frequency, Q)
                };
            }
        };

        

        internal sealed class BiQuadLowPassFilter : IBiQuadFilter
        {
            public override Dsp.IFilter ToFilter()
            {
                return new Dsp.BiQuadFilter
                {
                    Filter = NAudio.Dsp.BiQuadFilter.LowPassFilter(Constants.OUTPUT_SAMPLE_RATE, Frequency, Q)
                };
            }
        };

        internal sealed class BiQuadPeakingEQFilter : IBiQuadFilter
        {
            public required float Gain { get; set; }

            public override Dsp.IFilter ToFilter()
            {
                return new Dsp.BiQuadFilter
                {
                    Filter = NAudio.Dsp.BiQuadFilter.PeakingEQ(Constants.OUTPUT_SAMPLE_RATE, Frequency, Q, Gain)
                };
            }
        };

        internal abstract class BiQuadNOrderFilter : IFilter
        {
            public required int Order { get; set; }
        }

        internal sealed class BiQuadNOrderLowPassFilter : BiQuadNOrderFilter
        {
            public override Dsp.IFilter ToFilter()
            {
                return Dsp.BiQuadNOrderFilter.LowPass(Constants.OUTPUT_SAMPLE_RATE, Order, Frequency);
            }
        }

        internal sealed class BiQuadNOrderHighPassFilter : BiQuadNOrderFilter
        {
            public override Dsp.IFilter ToFilter()
            {
                return Dsp.BiQuadNOrderFilter.HighPass(Constants.OUTPUT_SAMPLE_RATE, Order, Frequency);
            }
        }

        [JsonDerivedType(typeof(ChainEffect), typeDiscriminator: "chain")]
        [JsonDerivedType(typeof(FiltersEffect), typeDiscriminator: "filters")]

        [JsonDerivedType(typeof(SaturationEffect), typeDiscriminator: "saturation")]
        [JsonDerivedType(typeof(CompressorEffect), typeDiscriminator: "compressor")]
        [JsonDerivedType(typeof(SidechainCompressorEffect), typeDiscriminator: "sidechainCompressor")]
        [JsonDerivedType(typeof(GainEffect), typeDiscriminator: "gain")]
        [JsonDerivedType(typeof(EqualizerEffect), typeDiscriminator: "equalizer")]

        [JsonDerivedType(typeof(CVSDEffect), typeDiscriminator: "cvsd")]
        internal abstract class IEffect
        {
            public abstract NAudio.Effects.IAudioEffect ToAudioEffect();
        };

        internal sealed class CVSDEffect : IEffect
        {
            public override NAudio.Effects.IAudioEffect ToAudioEffect()
            {
                return new CVSDProvider();
            }
        };

        internal sealed class ChainEffect : IEffect
        {
            public required IEffect[] Effects { get; set; }
            public override NAudio.Effects.IAudioEffect ToAudioEffect()
            {
                NAudio.Effects.IAudioEffect[] effects = new NAudio.Effects.IAudioEffect[Effects.Length];
                for (var i = 0; i < Effects.Length; ++i)
                {
                    effects[i] = Effects[i].ToAudioEffect();
                }

                return new EffectChain()
                {
                    Effects = effects
                };
            }
        };

        internal sealed class FiltersEffect : IEffect
        {
            public required IFilter[] Filters { get; set; }
            public override NAudio.Effects.IAudioEffect ToAudioEffect()
            {
                var filters = new Dsp.IFilter[Filters.Length];
                for (var i = 0; i < Filters.Length; ++i)
                {
                    filters[i] = Filters[i].ToFilter();
                }
                return new FiltersProvider()
                {
                    Filters = filters
                };
            }
        };

        internal sealed class SaturationEffect : IEffect
        {
            public required float Gain { get; set; }
            public required float Threshold { get; set; }
            public float? OutputGain { get; set; }

            public override NAudio.Effects.IAudioEffect ToAudioEffect()
            {
                // Fold the threshold into the drive: tanh(x * 10^((Gain - Threshold)/20)).
                // Threshold is negative dBFS, so subtracting it raises drive as the
                // saturation knee moves down.
                var driveDb = Gain - Threshold;
                return new NAudio.Effects.SaturationEffect()
                {
                    DriveDb = driveDb,
                    OutputGainDb = OutputGain ?? -driveDb
                };
            }
        };

        internal static class CompressorRatioHelper
        {
            public static float Normalize(float value)
            {
                // DCS exposes a compressor slope (output dB per input dB above threshold).
                // A slope in (0, 1] is equivalent to a ratio of 1 / slope.
                if (value <= 0f) return 1f;
                if (value <= 1f) return 1f / value;
                return value;
            }
        }

        internal sealed class CompressorEffect : IEffect
        {
            public required float Attack { get; set; }
            public required float MakeUp { get; set; }
            public required float Release { get; set; }
            public required float Threshold { get; set; }
            public required float Ratio { get; set; }

            public override NAudio.Effects.IAudioEffect ToAudioEffect()
            {
                return new NAudio.Effects.CompressorEffect()
                {
                    AttackMs = (float)TimeSpan.FromSeconds(Attack).TotalMilliseconds,
                    MakeUpGainDb = MakeUp,
                    ReleaseMs = (float)TimeSpan.FromSeconds(Release).TotalMilliseconds,
                    ThresholdDb = Threshold,
                    Ratio = CompressorRatioHelper.Normalize(Ratio),
                };
            }
        };

        internal sealed class SidechainCompressorEffect : IEffect
        {
            public required float Attack { get; set; }
            public required float MakeUp { get; set; }
            public required float Release { get; set; }
            public required float Threshold { get; set; }
            public required float Ratio { get; set; }
            public required IEffect SidechainEffect {  get; set; }

            public override NAudio.Effects.IAudioEffect ToAudioEffect()
            {
                return new Effects.SidechainCompressorEffect
                {
                    Compressor = new NAudio.Effects.CompressorEffect
                    {
                        AttackMs = (float)TimeSpan.FromSeconds(Attack).TotalMilliseconds,
                        MakeUpGainDb = MakeUp,
                        ReleaseMs = (float)TimeSpan.FromSeconds(Release).TotalMilliseconds,
                        ThresholdDb = Threshold,
                        Ratio = CompressorRatioHelper.Normalize(Ratio),
                    },
                    Sidechain = SidechainEffect.ToAudioEffect()
                };
            }
        }

        internal sealed class GainEffect : IEffect
        {
            public required float Gain {  get; set; }

            public override NAudio.Effects.IAudioEffect ToAudioEffect()
            {
                return new NAudio.Effects.GainEffect()
                {
                    GainDb = Gain,
                };
            }
        };

        internal sealed class EqualizerBandDto
        {
            public string Type { get; set; } = "peaking";
            public float Frequency { get; set; }
            public float Q { get; set; } = 0.707f;
            public float GainDb { get; set; }
            public float ShelfSlope { get; set; } = 1f;
        }

        internal sealed class EqualizerEffect : IEffect
        {
            public required EqualizerBandDto[] Bands { get; set; }

            public override NAudio.Effects.IAudioEffect ToAudioEffect()
            {
                var bands = new NAudio.Effects.EqualizerBand[Bands.Length];
                for (var i = 0; i < Bands.Length; i++)
                {
                    var band = Bands[i];
                    if (!Enum.TryParse<NAudio.Effects.EqualizerBandType>(band.Type, true, out var type))
                        throw new JsonException($"Unsupported equalizer band type \"{band.Type}\".");

                    bands[i] = new NAudio.Effects.EqualizerBand
                    {
                        Type = type,
                        Frequency = band.Frequency,
                        Q = band.Q > 0f ? band.Q : 0.707f,
                        GainDb = band.GainDb,
                        ShelfSlope = band.ShelfSlope,
                    };
                }

                return new NAudio.Effects.Equalizer(bands);
            }
        };

        internal class RadioModel
        {
            public required int Version { get; set; }
            public float NoiseGain { get; set; }
            public required IEffect TxEffect { get; set; }
            public required IEffect RxEffect { get; set; }
            public IEffect EncryptionEffect { get; set; }

            [JsonPropertyName("rxSensitivityDbm")]
            public double? RxSensitivityDbm { get; set; }

            [JsonPropertyName("rxNoiseFloorDbm")]
            public double? RxNoiseFloorDbm { get; set; }
        };
    }


    public class TxRadioModel
    {
        public RadioEffect TxEffectProvider { get; }

        internal TxRadioModel(Models.Dto.RadioModel dtoPreset)
        {
            TxEffectProvider = new()
            {
                TransmissionEffect = dtoPreset.TxEffect.ToAudioEffect(),
                EncryptionEffect = dtoPreset.EncryptionEffect != null ? dtoPreset.EncryptionEffect.ToAudioEffect() : null
            };

            TxEffectProvider.Configure(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1));

        }
    }

    public sealed record RxRadioSpec(double SensitivityDbm, double NoiseFloorDbm)
    {
        public double DetectionMarginDb => SensitivityDbm - NoiseFloorDbm;
    }

    public class RxRadioModel
    {
        public RadioEffect RxEffectProvider { get; }

        internal RxRadioModel(Models.Dto.RadioModel dtoPreset)
        {
            RxEffectProvider = new()
            {
                TransmissionEffect = dtoPreset.RxEffect.ToAudioEffect()
            };

            RxEffectProvider.Configure(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1));
        }
    }

    public class RadioModelFactory
    {
        public const int CurrentVersion = 2;

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly RxRadioSpec DefaultRxSpec = new(
            DefaultRadioModels.DefaultSensitivityDbm,
            DefaultRadioModels.DefaultNoiseFloorDbm);
        private static readonly RxRadioSpec DefaultIntercomRxSpec = new(
            DefaultRadioModels.DefaultIntercomSensitivityDbm,
            DefaultRadioModels.DefaultIntercomNoiseFloorDbm);
        private readonly string _modelsFolder;
        private readonly string _customFolder;
        private IReadOnlyDictionary<string, RadioModel> RadioModelTemplates { get; set; }
        private IReadOnlyDictionary<string, RxRadioSpec> RxSpecs { get; set; }

        public static RadioModelFactory Instance { get; } = new(
            Path.Combine(Directory.GetCurrentDirectory(), "RadioModels"),
            Path.Combine(Directory.GetCurrentDirectory(), "RadioModelsCustom"));

        internal RadioModelFactory(string modelsFolder, string customFolder = null)
        {
            _modelsFolder = modelsFolder;
            _customFolder = customFolder;
            LoadTemplates();
        }

        private static string NormalizeName(string name)
        {
            return (name ?? string.Empty).Trim().ToLowerInvariant();
        }

        private static bool TryGetExplicitRxSpec(RadioModel dto, out RxRadioSpec spec)
        {
            if (dto.RxSensitivityDbm is double sensitivity &&
                dto.RxNoiseFloorDbm is double noiseFloor &&
                double.IsFinite(sensitivity) &&
                double.IsFinite(noiseFloor) &&
                noiseFloor < sensitivity)
            {
                spec = new RxRadioSpec(sensitivity, noiseFloor);
                return true;
            }

            spec = null;
            return false;
        }

        private static RxRadioSpec BuildRxSpec(string modelName, RadioModel dto)
        {
            if (TryGetExplicitRxSpec(dto, out var spec))
                return spec;

            if (dto.RxSensitivityDbm is double sensitivity &&
                dto.RxNoiseFloorDbm is double noiseFloor &&
                double.IsFinite(sensitivity) &&
                double.IsFinite(noiseFloor))
            {
                Logger.Warn(
                    $"Radio model \"{modelName}\" has rxNoiseFloorDbm ({noiseFloor}) >= rxSensitivityDbm ({sensitivity}); using default receiver specification.");
            }
            else
            {
                Logger.Warn(
                    $"Radio model \"{modelName}\" is missing valid rxSensitivityDbm/rxNoiseFloorDbm; using default receiver specification.");
            }

            return DefaultRxSpec;
        }

        private static class V1
        {
            public const int Version = 1;
            private const double NoiseFloorOffsetDb = -72.7;
            private const double SensitivityMarginDb = 10;

            public static void Migrate(RadioModel model, RadioModel sameNameCurrentTemplate)
            {
                var rxSpec = ResolveRxSpec(model, sameNameCurrentTemplate);
                model.TxEffect = MigrateTxEffect(model.TxEffect);
                model.RxSensitivityDbm = rxSpec.SensitivityDbm;
                model.RxNoiseFloorDbm = rxSpec.NoiseFloorDbm;
                model.Version = CurrentVersion;
            }

            private static RxRadioSpec ResolveRxSpec(RadioModel legacy, RadioModel sameNameCurrentTemplate)
            {
                if (TryGetExplicitRxSpec(legacy, out var explicitSpec))
                    return explicitSpec;

                if (sameNameCurrentTemplate != null &&
                    TryGetExplicitRxSpec(sameNameCurrentTemplate, out var bundledSpec))
                    return bundledSpec;

                if (float.IsFinite(legacy.NoiseGain) && legacy.NoiseGain < 0f)
                {
                    var noiseFloorDbm = legacy.NoiseGain + NoiseFloorOffsetDb;
                    return new RxRadioSpec(noiseFloorDbm + SensitivityMarginDb, noiseFloorDbm);
                }

                return DefaultRxSpec;
            }

            private static IEffect MigrateTxEffect(IEffect effect)
            {
                if (effect is ChainEffect chain &&
                    chain.Effects.Length > 0 &&
                    chain.Effects[0] is FiltersEffect firstStage &&
                    IsLegacyMicrophoneFilterStage(firstStage))
                {
                    chain.Effects = chain.Effects.Length == 1
                        ? Array.Empty<IEffect>()
                        : chain.Effects[1..];
                    return chain;
                }

                if (effect is FiltersEffect filters && IsLegacyMicrophoneFilterStage(filters))
                    return new ChainEffect { Effects = Array.Empty<IEffect>() };

                return effect;
            }

            private static bool IsLegacyMicrophoneFilterStage(FiltersEffect stage)
            {
                return stage.Filters is
                [
                    BiQuadHighPassFilter or FirstOrderHighPassFilter,
                    BiQuadPeakingEQFilter,
                    BiQuadLowPassFilter or FirstOrderLowPassFilter
                ];
            }
        }

        private void LoadTemplates()
        {
            var modelsFolders = new[] { _modelsFolder, _customFolder };
            var loadedTemplates = new Dictionary<string, RadioModel>();

            var deserializerOptions = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase, // "propertyName" (starts lowercase)
                AllowTrailingCommas = true, // 
                ReadCommentHandling = JsonCommentHandling.Skip, // Allow comments but ignore them.
            };


            foreach (var modelsFolder in modelsFolders)
            {
                if (string.IsNullOrEmpty(modelsFolder) || !Directory.Exists(modelsFolder))
                    continue;

                try
                {
                    var models = Directory.EnumerateFiles(modelsFolder, "*.json");
                    foreach (var modelFile in models)
                    {
                        var modelName = NormalizeName(Path.GetFileNameWithoutExtension(modelFile));
                        using var jsonFile = File.OpenRead(modelFile);
                        try
                        {
                            var model = JsonSerializer.Deserialize<RadioModel>(jsonFile, deserializerOptions);
                            if (model == null)
                                continue;

                            if (model.Version > CurrentVersion)
                            {
                                Logger.Error(
                                    $"Radio preset file {modelFile} uses unsupported version {model.Version} (supported: {CurrentVersion}); skipping it.");
                                continue;
                            }

                            if (model.Version == V1.Version)
                            {
                                loadedTemplates.TryGetValue(modelName, out var sameNameTemplate);
                                V1.Migrate(model, sameNameTemplate);
                                Logger.Warn(
                                    $"Migrated legacy radio preset file {modelFile} from version 1 to {CurrentVersion} in memory.");
                            }
                            else if (model.Version != CurrentVersion)
                            {
                                Logger.Error(
                                    $"Radio preset file {modelFile} has unsupported version {model.Version} (supported: {CurrentVersion}); skipping it.");
                                continue;
                            }

                            loadedTemplates[modelName] = model;
                        }
                        catch (Exception ex)
                        {
                            Logger.Error($"Unable to parse radio preset file {modelFile}", ex);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error($"Unable to parse radio preset files {modelsFolder}", ex);
                }
            }

            RadioModelTemplates = loadedTemplates.ToFrozenDictionary();

            var loadedSpecs = new Dictionary<string, RxRadioSpec>(loadedTemplates.Count);
            foreach (var template in loadedTemplates)
                loadedSpecs[template.Key] = BuildRxSpec(template.Key, template.Value);
            RxSpecs = loadedSpecs.ToFrozenDictionary();
        }

        public RxRadioSpec GetRxSpec(string name)
        {
            var key = NormalizeName(name);
            if (RxSpecs.TryGetValue(key, out var spec))
                return spec;

            return key == "intercom" ? DefaultIntercomRxSpec : DefaultRxSpec;
        }

        public TxRadioModel LoadTxRadio(string name)
        {
            if (RadioModelTemplates.TryGetValue(NormalizeName(name), out var template))
            {
                return new(template);
            }

            return null;
        }

        public TxRadioModel LoadTxOrDefaultRadio(string name)
        {
            var model = LoadTxRadio(name);
            if (model == null)
            {
                model = new(DefaultRadioModels.BuildArc210());
            }

            return model;
        }

        public TxRadioModel LoadTxOrDefaultIntercom(string name)
        {
            var model = LoadTxRadio(name);
            if (model == null)
            {
                model = new(DefaultRadioModels.BuildIntercom());
            }

            return model;
        }

        public TxRadioModel LoadTxOrDefault(string name, bool intercom)
        {
            if (!intercom)
                return LoadTxOrDefaultRadio(name);

            return LoadTxOrDefaultIntercom(name);
        }

        public RxRadioModel LoadRxRadio(string name)
        {
            if (RadioModelTemplates.TryGetValue(NormalizeName(name), out var template))
            {
                return new(template);
            }

            return null;
        }

        public RxRadioModel LoadRxOrDefaultIntercom(string name)
        {
            var model = LoadRxRadio(name);
            if (model == null)
            {
                model = new(DefaultRadioModels.BuildIntercom());
            }

            return model;
        }

        public RxRadioModel LoadRxOrDefaultRadio(string name)
        {
            var model = LoadRxRadio(name);
            if (model == null)
            {
                model = new(DefaultRadioModels.BuildArc210());
            }

            return model;
        }
    }

    internal class DefaultRadioModels
    {
        // DCS ARC_210.lua InnerNoise = 1.1561e-6 into 50 ohms => -105.7 dBm.
        public const double DefaultNoiseFloorDbm = -105.7;
        public const double DefaultSensitivityDbm = -95.7;
        // Legacy intercom defaults preserved for blank/synthetic intercom models.
        public const double DefaultIntercomNoiseFloorDbm = -101.2;
        public const double DefaultIntercomSensitivityDbm = -91.2;

        // ARC-210 as default radio FX.
        public static Dto.RadioModel BuildArc210() => new()
        {
            Version = RadioModelFactory.CurrentVersion,
            NoiseGain = -33,
            RxSensitivityDbm = DefaultSensitivityDbm,
            RxNoiseFloorDbm = DefaultNoiseFloorDbm,
            TxEffect = new ChainEffect()
            {
                Effects = new IEffect[]
                {
                    new SaturationEffect()
                    {
                        Gain = 9,
                        Threshold = -23,
                    },

                    new Dto.SidechainCompressorEffect()
                    {
                        Attack = 0.01f,
                        MakeUp = 6,
                        Release = 0.2f,
                        Threshold = -33,
                        Ratio = 1.18f, // DCS compressorSlope 0.85 -> 1 / 0.85
                        SidechainEffect = new FiltersEffect
                        {
                            Filters = new[]
                            {
                                new FirstOrderHighPassFilter
                                {
                                    Frequency = 709
                                }
                            }
                        }
                    },
                    new FiltersEffect()
                    {
                        Filters = new Dto.IFilter[]
                        {
                            new BiQuadHighPassFilter
                            {
                                Frequency = 456,
                                Q = 0.36f
                            },
                            new BiQuadLowPassFilter
                            {
                                Frequency = 5435,
                                Q = 0.39f
                            }
                        }
                    },
                    new GainEffect()
                    {
                        Gain = 12,
                    }

                }

            },

            RxEffect = new FiltersEffect()
            {
                Filters = new Dto.IFilter[]
                {
                    new BiQuadHighPassFilter
                    {
                        Frequency = 270,
                        Q = 0.707f
                    },
                    new BiQuadLowPassFilter
                    {
                        Frequency = 4500,
                        Q = 0.707f
                    }
                },
            },

            EncryptionEffect = new CVSDEffect(),
        };

        public static Dto.RadioModel BuildIntercom() => new()
        {
            Version = RadioModelFactory.CurrentVersion,
            NoiseGain = -60,
            RxSensitivityDbm = DefaultIntercomSensitivityDbm,
            RxNoiseFloorDbm = DefaultIntercomNoiseFloorDbm,
            TxEffect = new ChainEffect()
            {
                Effects = new IEffect[]
                {
                    new SaturationEffect
                    {
                        Gain = 2,
                        Threshold = -33,
                    },

                    new Dto.SidechainCompressorEffect
                    {
                        Attack = 0.01f,
                        MakeUp = -1,
                        Release = 0.2f,
                        Threshold = -17,
                        Ratio = 0.85f, // DCS compressorSlope 0.85
                        SidechainEffect = new FiltersEffect
                        {
                            Filters = new Dto.IFilter[]
                            {
                                new FirstOrderHighPassFilter
                                {
                                    Frequency = 709
                                }
                            }
                        }
                    },

                    new FiltersEffect
                    {
                        Filters = new Dto.IFilter[]
                        {
                            new BiQuadHighPassFilter
                            {
                                Frequency = 393,
                                Q =  0.43f
                            },
                            new BiQuadLowPassFilter
                            {
                                Frequency = 4875,
                                Q = 0.3f
                            }
                        },
                    },
                    new GainEffect
                    {
                        Gain = 8,
                    }
                }
            },

            RxEffect = new FiltersEffect()
            {
                Filters = [],
            },

            EncryptionEffect = null,
        };
    };
}
