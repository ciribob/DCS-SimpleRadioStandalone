using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Codecs;
using NAudio.Effects;
using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal sealed class CVSDProvider : AudioEffect
    {
        private CVSD cvsd = new CVSD();

        protected override void OnConfigure(WaveFormat format)
        {
        }

        protected override void ProcessBlock(Span<float> buffer)
        {
            for (var i = 0; i < buffer.Length; ++i)
            {
                buffer[i] = cvsd.Transform(buffer[i]);
            }
        }

        public override void Reset()
        {
            base.Reset();
            cvsd = new();
        }
    }
}
