using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using NAudio.Utils;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;
using SRS.Audio.Dsp;
using SRS.Audio.Effects;
using SRS.Audio.RadioModels.Dto;

namespace SRS.Audio.RadioModels;

internal class TxRadioModel
{
    public DeferredSourceProvider TxSource { get; } = new DeferredSourceProvider();

    public ISampleProvider TxEffectProvider { get; init; }

    public ISampleProvider EncryptionProvider { get; init; }

    public float NoiseGain { get; init; }

    public TxRadioModel(RadioModels.Dto.RadioModel dtoPreset)
    {
        TxEffectProvider = dtoPreset.TxEffect.ToSampleProvider(TxSource);

        if (dtoPreset.EncryptionEffect != null)
        {
            EncryptionProvider = dtoPreset.EncryptionEffect.ToSampleProvider(TxEffectProvider);
        }

        NoiseGain = dtoPreset.NoiseGain;
    }
}

internal class RxRadioModel
{
    public DeferredSourceProvider RxSource { get; } = new DeferredSourceProvider();

    public ISampleProvider RxEffectProvider { get; init; }

    public RxRadioModel(RadioModels.Dto.RadioModel dtoPreset)
    {
        RxEffectProvider = dtoPreset.RxEffect.ToSampleProvider(RxSource);
    }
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
    public static Dto.RadioModel BuildArc210() => new()
    {
        Version = 1,
        TxEffect = new ChainEffect()
        {
            Effects = new IEffect[]
            {
                new FiltersEffect()
                {
                    Filters = new Dto.IFilter[]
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

                new SidechainCompressorEffect()
                {
                    Attack = 0.01f,
                    MakeUp = 6,
                    Release = 0.2f,
                    Threshold = -33,
                    Ratio = 1.18f,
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
                new FirstOrderHighPassFilter
                {
                    Frequency = 270,
                },
                new FirstOrderLowPassFilter
                {
                    Frequency = 4500
                }
            },
        },

        EncryptionEffect = new CVSDEffect(),

        NoiseGain = -33,
    };

    public static Dto.RadioModel BuildIntercom() => new()
    {
        Version = 1,
        TxEffect = new ChainEffect()
        {
            Effects = new IEffect[]
            {
                new FiltersEffect()
                {
                    Filters = new Dto.IFilter[]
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
                        },
                        new FirstOrderLowPassFilter
                        {
                            Frequency = 5538
                        }
                    },
                },

                new SaturationEffect
                {
                    Gain = 2,
                    Threshold = -33,
                },

                new SidechainCompressorEffect
                {
                    Attack = 0.01f,
                    MakeUp = -1,
                    Release = 0.2f,
                    Threshold = -17,
                    Ratio = 1.18f,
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
            Filters = new Dto.IFilter[]
            {
                new FirstOrderHighPassFilter
                {
                    Frequency = 270,
                },
                new FirstOrderLowPassFilter
                {
                    Frequency = 4500
                }
            },
        },

        NoiseGain = -60,
    };
}
