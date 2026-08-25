using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal sealed class TransmissionProvider : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1);
        private Memory<float> Buffer { get; set; }

        public TransmissionProvider(Memory<float> buffer)
        {
            Buffer = buffer;
        }

        public int Read(Span<float> buffer)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            var available = Math.Min(Buffer.Length, buffer.Length);
            Buffer.Span.Slice(0, available).CopyTo(buffer.Slice(0, available));
            if (available < buffer.Length)
            {
                Buffer = Buffer.Slice(available);
            }

            return available;
        }
    }
}
