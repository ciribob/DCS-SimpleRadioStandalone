using System;
using NAudio.Effects;
using NAudio.Wave;
using SRS.Audio.Codecs;

namespace SRS.Audio.Effects;

internal sealed class CVSDProvider : AudioEffect
{
    private CVSD _cvsd = new CVSD();

    protected override void OnConfigure(WaveFormat format)
    {
    }

    protected override void ProcessBlock(Span<float> buffer)
    {
        for (var i = 0; i < buffer.Length; ++i)
        {
            buffer[i] = _cvsd.Transform(buffer[i]);
        }
    }

    public override void Reset()
    {
        base.Reset();
        _cvsd = new();
    }
}