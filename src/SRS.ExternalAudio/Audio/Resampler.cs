using System;
using NAudio.Dmo;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace SRS.ExternalAudio.Audio;

/// <summary>Converts 16 bit mono sound in pieces, with the resampler of Windows if it has one (the N editions don't).</summary>
internal sealed class Resampler : IDisposable
{
    private readonly BufferedWaveProvider _input;
    private readonly IWaveProvider _output;

    public Resampler(WaveFormat input, WaveFormat output)
    {
        _input = new BufferedWaveProvider(input) { ReadFully = false };
        _output = HasWindowsResampler()
            ? new ResamplerDmoStream(_input, output)
            : new WdlResamplingSampleProvider(_input.ToSampleProvider(), output.SampleRate).ToWaveProvider16();
    }

    public void Dispose()
    {
        (_output as IDisposable)?.Dispose();
    }

    public ArraySegment<byte> Resample(byte[] sound, int length)
    {
        _input.AddSamples(sound, 0, length);
        var resampled = new byte[length];
        return new ArraySegment<byte>(resampled, 0, _output.Read(resampled, 0, length));
    }

    private static bool HasWindowsResampler()
    {
        try
        {
            new DmoResampler().Dispose();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
