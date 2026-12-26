using NAudio.Wave;
using SRS.Audio.Codecs;

namespace SRS.Audio.Effects;

internal class CVSDProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly CVSD _cvsd = new CVSD();

    public WaveFormat WaveFormat => _source.WaveFormat;

    public CVSDProvider(ISampleProvider source)
    {
        _source = source;
    }

    public int Read(float[] buffer, int offset, int count)
    {
        var samplesRead = _source.Read(buffer, offset, count);
        for (int i = 0; i < samplesRead; ++i)
        {
            buffer[offset + i] = _cvsd.Transform(buffer[offset + i]);
        }

        return samplesRead;
    }
}
