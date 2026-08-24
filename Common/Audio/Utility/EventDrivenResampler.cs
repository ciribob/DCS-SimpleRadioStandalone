using System;
using System.ComponentModel.DataAnnotations;
using System.Runtime.InteropServices;
using NAudio.Wave;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Shims.Wave.SampleProviders;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;

public sealed class EventDrivenResampler
{
    private readonly BufferedWaveProvider buf;
    private readonly int bufferMultiplier = 1;
    private readonly IWaveProvider waveOut;

    public EventDrivenResampler(WaveFormat input, WaveFormat output)
    {
        buf = new BufferedWaveProvider(input)
        {
            ReadFully = false
        };

        if (output.BitsPerSample > input.BitsPerSample) bufferMultiplier = 2;

        try
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                throw new NotSupportedException();
            }

            waveOut = new MediaFoundationResampler(buf, output);
        }
        catch (Exception)
        {
            // just eat the error, and let it fallback to WDL if that happens.
            var wdlResampler = new WdlResamplingSampleProvider(buf.ToSampleProvider(), output.SampleRate);
            waveOut = wdlResampler.ToMono().ToWaveProvider16();
        }
    }

    public byte[] ResampleBytes(ReadOnlySpan<byte> inputByteArray)
    {
        buf.AddSamples(inputByteArray);

        using var resampled = new PooledArray<byte>(inputByteArray.Length * bufferMultiplier);
        var read = waveOut.Read(resampled.Span);
        if (read == 0) return new byte[0];

        var finalBuf = new byte[read];
        resampled.Span.Slice(0, read).CopyTo(finalBuf);
        return finalBuf;
    }
    public short[] Resample(ReadOnlySpan<byte> inputByteArray)
    {
        var resampled = ResampleBytes(inputByteArray);
        if (resampled.Length == 0) return new short[0];

        //convert byte to short
        var sdata = new short[resampled.Length / 2];
        resampled.CopyTo(MemoryMarshal.AsBytes(sdata.AsSpan()));

        return sdata;
    }
}