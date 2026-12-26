using NAudio.Codecs;
using NAudio.Wave;

namespace SRS.Audio.Effects;

internal class ALawProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    public WaveFormat WaveFormat => _source.WaveFormat;

    public ALawProvider(ISampleProvider source)
    {
        _source = source;
    }

    public int Read(float[] buffer, int offset, int count)
    {
        var samplesRead = _source.Read(buffer, offset, count);
        for (int i = 0; i < samplesRead; ++i)
        {
            // A-law works with 13-bit signed integer samples - 2^13 = 8192.
            // This'll introduce some additional 'loss precsion' contributing to the effect..
            buffer[offset + i] = ALawDecoder.ALawToLinearSample(ALawEncoder.LinearToALawSample((short)(buffer[offset + i] * 8192))) / 8192f;
        }

        return samplesRead;
    }
}
