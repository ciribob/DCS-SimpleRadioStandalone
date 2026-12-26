using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace SRS.Audio.Effects;

internal class VolumeCachedEffectProvider : ISampleProvider
{
    private readonly VolumeSampleProvider _volumeProvider;
    private readonly CachedEffectProvider _effectProvider;

    public WaveFormat WaveFormat => _volumeProvider.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        return _volumeProvider.Read(buffer, offset, count);
    }

    public VolumeCachedEffectProvider(CachedEffectProvider effectProvider)
    {
        _effectProvider = effectProvider;
        _volumeProvider = new VolumeSampleProvider(effectProvider);
    }

    public float Volume
    {
        get { return _volumeProvider.Volume; }
        set
        {
            _volumeProvider.Volume = value;
        }
    }

    public bool Enabled
    {
        get { return _effectProvider.Enabled; }
        set { _effectProvider.Enabled = value; }
    }

    public bool Active => _effectProvider.Active;
}
