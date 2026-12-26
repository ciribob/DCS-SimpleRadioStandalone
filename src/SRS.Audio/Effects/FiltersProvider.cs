using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NAudio.Wave;
using SRS.Audio.Dsp;
using SRS.Audio.RadioModels.Dto;

namespace SRS.Audio.Effects;

internal class FiltersProvider : ISampleProvider
{
    public Dsp.IFilter[] Filters { get; set; }
    private readonly ISampleProvider _source;

    public FiltersProvider(ISampleProvider source)
    {
        _source = source;
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        var samplesRead = _source.Read(buffer, offset, count);
        foreach (var filter in Filters)
        {
            for (int i = 0; i < samplesRead; ++i)
            {
                // ignore perfect silence.
                if (buffer[offset + i] != 0)
                {
                    buffer[offset + i] = filter.Transform(buffer[offset + i]);
                }
                
            }
        }

        return samplesRead;
    }
}
