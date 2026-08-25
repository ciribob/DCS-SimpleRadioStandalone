using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using NAudio.Effects;
using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Effects
{
    internal sealed class RadioEffect : AudioEffect
    {
        public IAudioEffect TransmissionEffect { private get; init; }
        public IAudioEffect EncryptionEffect { private get; init; }
        public bool Encryption { private get; set; }
        protected override void OnConfigure(WaveFormat format)
        {
            TransmissionEffect.Configure(format);
            EncryptionEffect?.Configure(format);
        }

        protected override void ProcessBlock(Span<float> buffer)
        {
            TransmissionEffect.Process(buffer);
            if (EncryptionEffect != null)
            {
                if (Encryption)
                {
                    EncryptionEffect.Process(buffer);
                }
                else
                {
                    // For continuity.
                    using var discarded = new PooledArray<float>(buffer.Length);
                    buffer.CopyTo(discarded.Span);
                    EncryptionEffect.Process(discarded.Span);
                }
            }
        }

        public override void Reset()
        {
            TransmissionEffect.Reset();
            EncryptionEffect?.Reset();
            Encryption = false;
            base.Reset();
        }
    }
}
