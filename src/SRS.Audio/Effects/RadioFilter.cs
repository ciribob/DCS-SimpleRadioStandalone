using NAudio.Wave;
using SRS.Audio.RadioModels;
using SRS.Audio.RadioModels.Dto;

namespace SRS.Audio.Effects;

internal class RadioFilter : ISampleProvider
{
    public static readonly float CLIPPING_MAX = 4000 / 32768f;
    public static readonly float CLIPPING_MIN = -CLIPPING_MAX;

    private class RadioModel
    {
        public DeferredSourceProvider TxSource { get; } = new DeferredSourceProvider();

        public ISampleProvider TxEffectProvider { get; set; }

        public RadioModel(RadioModels.Dto.RadioModel dtoPreset)
        {
            TxEffectProvider = dtoPreset.TxEffect.ToSampleProvider(TxSource);
        }
    }

    private RadioModel Arc210 { get; } = new RadioModel(DefaultRadioModels.BuildArc210());

    public RadioFilter(ISampleProvider sampleProvider)
    {
        Arc210.TxSource.Source = sampleProvider;
    }

    public WaveFormat WaveFormat => Arc210.TxEffectProvider.WaveFormat;

    public int Read(float[] buffer, int offset, int sampleCount)
    {
        return Arc210.TxEffectProvider.Read(buffer, offset, sampleCount);
    }
}