using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal class VolumeCachedEffectProvider : ISampleProvider
    {
        private readonly VolumeSampleProvider volumeProvider;
        private readonly CachedEffectProvider effectProvider;

        public WaveFormat WaveFormat => volumeProvider.WaveFormat;

        public int Read(Span<float> buffer)
        {
            return volumeProvider.Read(buffer);
        }

        public VolumeCachedEffectProvider(CachedEffectProvider effectProvider)
        {
            this.effectProvider = effectProvider;
            volumeProvider = new VolumeSampleProvider(effectProvider);
        }

        public float Volume
        {
            get { return volumeProvider.Volume; }
            set
            {
                volumeProvider.Volume = value;
            }
        }

        public bool Enabled
        {
            get { return effectProvider.Enabled; }
            set { effectProvider.Enabled = value; }
        }

        public bool Active => effectProvider.Active;
    }
}
