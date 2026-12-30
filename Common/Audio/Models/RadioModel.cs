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

        internal sealed class Microphone
        {
            public required IEffect Voice { get; set; }
            public required IEffect Background { get; set; }
        };

        internal class RadioModel
        {
            public required int Version { get; set; }
            public required float NoiseGain { get; set; }
            public required IEffect TxEffect { get; set; }
            public required IEffect RxEffect { get; set; }
            public IEffect EncryptionEffect { get; set; }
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

    public class RxRadioModel
    {
        public RadioEffect RxEffectProvider { get; }

        public float NoiseGain { get; }
        public double RXSensitivityDbm => RadioCalculator.RXSensitivityDbm;

        internal RxRadioModel(Models.Dto.RadioModel dtoPreset)
        {
            RxEffectProvider = new()
            {
                TransmissionEffect = dtoPreset.RxEffect.ToAudioEffect()
            };

            RxEffectProvider.Configure(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1));

            NoiseGain = dtoPreset.NoiseGain;
        }
    }

    public class RadioModelFactory
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private IReadOnlyDictionary<string, RadioModel> RadioModelTemplates { get; set; }
        private string ModelsFolder
        {
            get
            {
                return Path.Combine(Directory.GetCurrentDirectory(), "RadioModels");
            }
        }

        private string ModelsCustomFolder
        {
            get
            {
                return Path.Combine(Directory.GetCurrentDirectory(), "RadioModelsCustom");
            }
        }

        public static RadioModelFactory Instance { get; } = new();

        private RadioModelFactory()
        {
            LoadTemplates();
        }
        private void LoadTemplates()
        {
            var modelsFolders = new List<string> { ModelsFolder, ModelsCustomFolder };
            var loadedTemplates = new Dictionary<string, RadioModel>();

            var deserializerOptions = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase, // "propertyName" (starts lowercase)
                AllowTrailingCommas = true, // 
                ReadCommentHandling = JsonCommentHandling.Skip, // Allow comments but ignore them.
            };


            foreach (var modelsFolder in modelsFolders)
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
                                Logger.Error($"Unable to parse radio preset file {modelFile}", ex);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error($"Unable to parse radio preset files {modelsFolder}", ex);
                }
            }

            RadioModelTemplates = loadedTemplates.ToFrozenDictionary();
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

        public TxRadioModel LoadTxOrDefault(string name, bool intercom)
        {
            if (!intercom)
                return LoadTxOrDefaultRadio(name);

            return LoadTxOrDefaultIntercom(name);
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

            NoiseGain = -60,
        };
    };
}
