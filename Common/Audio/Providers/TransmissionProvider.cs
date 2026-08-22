using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal class TransmissionProvider : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1);
        private Memory<float> Buffer { get; set; }
        public TransmissionProvider(float[] buffer, int offset, int count)
        {
           Buffer = new Memory<float>(buffer, offset, count - offset);
        }

        public int Read(Span<float> buffer)
        {
            var available = Math.Min(Buffer.Length, buffer.Length);
            Buffer.Span.Slice(0, available).CopyTo(buffer.Slice(0, available));
            if (available < buffer.Length)
            {
                buffer.Slice(available).Clear();
            }
            return buffer.Length;
        }
    }
}
