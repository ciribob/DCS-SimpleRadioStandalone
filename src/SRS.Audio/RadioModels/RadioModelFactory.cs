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
        NoiseGain = preset.NoiseGain;
    }

    public RadioEffect Effect { get; }

    /// <summary>In dB. The noise of the radio itself, when the signal is strong.</summary>
    public float NoiseGain { get; }
}

internal class RadioModelFactory
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private IReadOnlyDictionary<string, RadioModel> RadioModelTemplates { get; set; }

    // what comes with SRS is beside the program; the user's own may also be where their settings are. Later ones win
    private static IEnumerable<string> Folders =>
    [
        Path.Combine(AppContext.BaseDirectory, "RadioModels"),
        Path.Combine(AppContext.BaseDirectory, "RadioModelsCustom"),
        Path.Combine(Directory.GetCurrentDirectory(), "RadioModelsCustom")
    ];

    public RadioModelFactory()
    {
        LoadTemplates();
    }
    private void LoadTemplates()
    {
        var loadedTemplates = new Dictionary<string, RadioModel>();

        var deserializerOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, // "propertyName" (starts lowercase)
            AllowTrailingCommas = true, // 
            ReadCommentHandling = JsonCommentHandling.Skip, // Allow comments but ignore them.
        };


        foreach (var modelsFolder in Folders.Where(Directory.Exists).Distinct())
        {
            try
            {
                var models = Directory.EnumerateFiles(modelsFolder, "*.json");
                foreach (var modelFile in models)
                {
                    var modelName = Path.GetFileNameWithoutExtension(modelFile).ToLowerInvariant();
                    using (var jsonFile = File.OpenRead(modelFile))
                    {
                        try
                        {
                            loadedTemplates[modelName] = JsonSerializer.Deserialize<RadioModel>(jsonFile, deserializerOptions);
                        }
                        catch (Exception ex)
                        {
                            Logger.Error(ex, $"Unable to parse radio preset file {modelFile}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Unable to parse radio preset files {modelsFolder}");
            }
        }

        RadioModelTemplates = loadedTemplates.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    public TxRadioModel LoadTxRadio(string name)
    {
        if (RadioModelTemplates.TryGetValue(name, out var template))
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
        if (RadioModelTemplates.TryGetValue(name, out var template))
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
}

internal class DefaultRadioModels
{
    // ARC-210 as default radio FX.
    public static RadioModel BuildArc210() => new()
    {
        Version = 1,
        TxEffect = new ChainEffect()
        {
            Effects = new IEffect[]
            {
                new FiltersEffect()
                {
                    Filters = new IFilter[]
                    {
                        new BiQuadHighPassFilter
                        {
                            Frequency = 1700,
                            Q = 0.53f
                        },
                        new BiQuadPeakingEQFilter
                        {
                            Frequency = 2801,
                            Q = 0.5f,
                            Gain = 5f
                        },
                        new FirstOrderLowPassFilter
                        {
                            Frequency = 5538
                        }
                    }
                },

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
                    Ratio = 1f / 0.85f, // DCS compressorSlope 0.85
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
                new BiQuadNOrderLowPassFilter
                {
                    Frequency = 4500,
                    Order = 12
                }
            },
        },

        EncryptionEffect = new CVSDEffect(),

        NoiseGain = -33,
    };

    public static RadioModel BuildIntercom() => new()
    {
        Version = 1,
        TxEffect = new ChainEffect()
        {
            Effects = new IEffect[]
            {
                new FiltersEffect()
                {
                    Filters = new IFilter[]
                    {
                        new BiQuadHighPassFilter
                        {
                            Frequency = 207,
                            Q = 0.5f
                        },
                        new BiQuadPeakingEQFilter
                        {
                            Frequency = 3112,
                            Q = 0.4f,
                            Gain = 16f
                        },
                        new BiQuadLowPassFilter
                        {
                            Frequency = 6036,
                            Q = 0.4f
                        }
                    },
                },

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
                    Ratio = 1f / 0.85f, // DCS compressorSlope 0.85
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

        NoiseGain = -60,
    };
}