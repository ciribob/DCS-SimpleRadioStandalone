using Concentus;
using Concentus.Oggfile;
using NAudio.Wave;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    public class OpusWaveProvider : IWaveProvider, IDisposable
    {
        private readonly IOpusDecoder _decoder = OpusCodecFactory.CreateDecoder(Constants.MIC_SAMPLE_RATE, 1);
        private readonly OpusOggReadStream _reader;
        private readonly FileStream _stream;

        private float[] _samples = new float[Constants.MIC_SEGMENT_FRAMES];
        private int _available = 0;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Constants.MIC_SAMPLE_RATE, 1);

        public void Dispose() => _stream?.Dispose();

        public int Read(Span<byte> buffer)
        {
            // First drain from cache.
            var floatBuffer = MemoryMarshal.Cast<byte, float>(buffer);
            var totalRead = 0;
            {
                var drained = DrainFromCache(floatBuffer);
                floatBuffer = floatBuffer.Slice(drained);
                totalRead += drained;
            }
            
            
            while (!floatBuffer.IsEmpty && _reader.HasNextPacket)
            {
                Debug.Assert(_available == 0);
                var packet = _reader.ReadNextRawPacket();
                var sampleCount = Opus.Core.OpusPacket.GetSamplesCount(packet, _decoder.SampleRate);
                if (sampleCount == 0) continue; // The last one of a file can be empty.

                // Direct to target as much as we can.
                if (sampleCount <= floatBuffer.Length)
                {
                    _decoder.Decode(packet, floatBuffer.Slice(0, sampleCount), sampleCount);
                    floatBuffer = floatBuffer.Slice(sampleCount);
                    totalRead += sampleCount;
                }
                else
                {
                    // Not enough space in the target, need to cache.
                    if (sampleCount > _samples.Length)
                    {
                        Array.Resize(ref _samples, sampleCount);
                    }

                    _decoder.Decode(packet, _samples.AsSpan(0, sampleCount), sampleCount);
                    _available = sampleCount;

                    var drained = DrainFromCache(floatBuffer);
                    floatBuffer = floatBuffer.Slice(drained);
                    totalRead += drained;
                    Debug.Assert(floatBuffer.IsEmpty);
                }
            }

            return totalRead * sizeof(float);
        }

        public TimeSpan TotalTime => _reader.TotalTime;

        public OpusWaveProvider(string name)
        {
            _stream = new(name, FileMode.Open);
            _reader = new(_decoder, _stream);
            if (!string.IsNullOrEmpty(_reader.LastError))
                throw new ArgumentException($"Failed to initialize stream: {_reader.LastError}");
        }

        private int DrainFromCache(Span<float> buffer)
        {
            var fromCache = Math.Min(_available, buffer.Length);
            if (fromCache > 0)
            {
                _samples.AsSpan(0, fromCache).CopyTo(buffer);
                // Move available samples at the head.
                _samples.AsSpan(fromCache).CopyTo(_samples);
                _available -= fromCache;
            }

            return fromCache;
        }
    }
}
