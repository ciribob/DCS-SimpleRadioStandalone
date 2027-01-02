using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NLog;
using SRS.Audio.Effects;
using SRS.Audio.RadioModels.Dto;

namespace SRS.Audio.RadioModels;

/// <summary>What the sender's radio does to a voice.</summary>
internal sealed class TxRadioModel
{
    public TxRadioModel(RadioModel preset)
    {
        Effect = new RadioEffect
        {
            TransmissionEffect = preset.TxEffect.ToAudioEffect(),
            EncryptionEffect = preset.EncryptionEffect?.ToAudioEffect()
        };
        Effect.Configure(AudioTime.OutputFormat);
    }

    public RadioEffect Effect { get; }
}

/// <summary>What the player's own radio does to everything it receives.</summary>
internal sealed class RxRadioModel
{
    public RxRadioModel(RadioModel preset)
    {
        Effect = new RadioEffect { TransmissionEffect = preset.RxEffect.ToAudioEffect() };
        Effect.Configure(AudioTime.OutputFormat);
    }

    public RadioEffect Effect { get; }
}

/// <summary>What a receiver can do.</summary>
/// <param name="SensitivityDbm">The weakest signal it receives.</param>
/// <param name="NoiseFloorDbm">Its own noise, as if it came from the antenna.</param>
internal sealed record RxRadioSpec(double SensitivityDbm, double NoiseFloorDbm);

internal class RadioModelFactory
{
    public const int CurrentVersion = 2;
    public const string Intercom = "intercom";

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly RxRadioSpec DefaultRxSpec = new(
        DefaultRadioModels.DefaultSensitivityDbm,
        DefaultRadioModels.DefaultNoiseFloorDbm);

    private static readonly RxRadioSpec DefaultIntercomRxSpec = new(
        DefaultRadioModels.DefaultIntercomSensitivityDbm,
        DefaultRadioModels.DefaultIntercomNoiseFloorDbm);

    private IReadOnlyDictionary<string, RadioModel> RadioModelTemplates { get; set; }
    private IReadOnlyDictionary<string, RxRadioSpec> RxSpecs { get; set; }

    public RadioModelFactory() : this(ModelFolders.Of("RadioModels"))
    {
    }

    /// <param name="folders">Later ones win.</param>
    public RadioModelFactory(IEnumerable<string> folders)
    {
        LoadTemplates(folders);
    }

    public static string NormalizeName(string name)
    {
        return (name ?? string.Empty).Trim().ToLowerInvariant();
    }

    private static bool TryGetExplicitRxSpec(RadioModel dto, out RxRadioSpec spec)
    {
        if (dto.RxSensitivityDbm is { } sensitivity && dto.RxNoiseFloorDbm is { } noiseFloor &&
            double.IsFinite(sensitivity) && double.IsFinite(noiseFloor) && noiseFloor < sensitivity)
        {
            spec = new RxRadioSpec(sensitivity, noiseFloor);
            return true;
        }

        spec = null;
        return false;
    }

    private static RxRadioSpec BuildRxSpec(string modelName, RadioModel dto)
    {
        if (TryGetExplicitRxSpec(dto, out var spec)) return spec;

        Logger.Warn($"Radio model \"{modelName}\" has no valid rxSensitivityDbm ({dto.RxSensitivityDbm}) and rxNoiseFloorDbm " +
                    $"({dto.RxNoiseFloorDbm}), which has to be lower; using default receiver specification.");
        return DefaultRxSpec;
    }

    /// <summary>Files for SRS 2.5 and older, where a radio included the microphone.</summary>
    private static class V1
    {
        public const int Version = 1;

        /// <param name="sameNameCurrentTemplate">What comes with SRS under that name, or null.</param>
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
            if (TryGetExplicitRxSpec(legacy, out var explicitSpec)) return explicitSpec;
            return sameNameCurrentTemplate != null && TryGetExplicitRxSpec(sameNameCurrentTemplate, out var bundledSpec)
                ? bundledSpec
                : DefaultRxSpec;
        }

        private static IEffect MigrateTxEffect(IEffect effect)
        {
            if (effect is ChainEffect { Effects: [FiltersEffect firstStage, ..] } chain && IsLegacyMicrophoneFilterStage(firstStage))
            {
                chain.Effects = chain.Effects[1..];
                return chain;
            }

            if (effect is FiltersEffect filters && IsLegacyMicrophoneFilterStage(filters))
                return new ChainEffect { Effects = [] };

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

    private void LoadTemplates(IEnumerable<string> folders)
    {
        var loadedTemplates = new Dictionary<string, RadioModel>();

        var deserializerOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, // "propertyName" (starts lowercase)
            AllowTrailingCommas = true, // 
            ReadCommentHandling = JsonCommentHandling.Skip, // Allow comments but ignore them.
        };


        foreach (var modelsFolder in folders.Where(Directory.Exists).Distinct())
        {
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
                        if (model == null) continue;

                        if (model.Version == V1.Version)
                        {
                            loadedTemplates.TryGetValue(modelName, out var sameNameTemplate);
                            V1.Migrate(model, sameNameTemplate);
                            Logger.Warn($"Migrated legacy radio preset file {modelFile} from version 1 to {CurrentVersion} in memory.");
                        }
                        else if (model.Version != CurrentVersion)
                        {
                            Logger.Error($"Radio preset file {modelFile} has unsupported version {model.Version} " +
                                         $"(supported: {CurrentVersion}); skipping it.");
                            continue;
                        }

                        loadedTemplates[modelName] = model;
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(ex, $"Unable to parse radio preset file {modelFile}");
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Unable to parse radio preset files {modelsFolder}");
            }
        }

        RadioModelTemplates = loadedTemplates.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        RxSpecs = loadedTemplates.ToFrozenDictionary(model => model.Key, model => BuildRxSpec(model.Key, model.Value),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>That of an ARC-210 for a radio nobody knows.</summary>
    public RxRadioSpec GetRxSpec(string name)
    {
        name = (name ?? string.Empty).Trim();
        if (RxSpecs.TryGetValue(name, out var spec)) return spec;

        return name.Equals(Intercom, StringComparison.OrdinalIgnoreCase) ? DefaultIntercomRxSpec : DefaultRxSpec;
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

    public RxRadioModel LoadRxRadio(string name)
    {
        if (RadioModelTemplates.TryGetValue(NormalizeName(name), out var template))
        {
            return new(template);
        }

        return null;
    }

    public RxRadioModel LoadRxOrDefaultRadio(string name)
    {
        return LoadRxRadio(name) ?? new RxRadioModel(DefaultRadioModels.BuildArc210());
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
    public static RadioModel BuildArc210() => new()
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
                    Filters = new IFilter[]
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
                new GainEffect
                {
                    Gain = 12
                }

            }

        },

        RxEffect = new FiltersEffect()
        {
            Filters = new IFilter[]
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

    public static RadioModel BuildIntercom() => new()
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
                        Filters = new IFilter[]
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
                    Filters = new IFilter[]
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
                    Gain = 8
                }
            }
        },

        RxEffect = new FiltersEffect()
        {
            Filters = [],
        },
    };
}