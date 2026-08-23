using NAudio.Effects;
using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Text;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Effects
{
    internal sealed class EffectChain : AudioEffect
    {
        public IAudioEffect[] Effects { private get; init; }
        protected override void OnConfigure(WaveFormat format)
        {
           foreach (var effect in Effects)
           {
               effect.Configure(format);
           }
        }

        protected override void ProcessBlock(Span<float> buffer)
        {
            foreach (var effect in Effects)
            {
                effect.Process(buffer);
            }
        }

        public override void Reset()
        {
            foreach (var effect in Effects)
            {
                effect.Reset();
            }

            base.Reset();
        }
    }
}
