using System;
using System.Runtime.InteropServices;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;

/// <summary>Turns what a microphone records into another format, as it comes in. Use it on one thread, because of COM.</summary>
internal sealed class EventDrivenResampler : IDisposable
{
    private readonly BufferedWaveProvider _input;
    private readonly int _bufferMultiplier;
    private readonly IWaveProvider _output;
    private byte[] _converted = [];

    /// <param name="managed">Without the resampler of Windows, which Windows N and Wine don't have.</param>
    public EventDrivenResampler(bool managed, WaveFormat input, WaveFormat output)
    {
        _input = new BufferedWaveProvider(input) { ReadFully = false };
        _bufferMultiplier = output.BitsPerSample > input.BitsPerSample ? 2 : 1;
        _output = managed
            ? new WdlResamplingSampleProvider(_input.ToSampleProvider(), output.SampleRate).ToMono().ToWaveProvider16()
            : new ResamplerDmoStream(_input, output);
    }

    public void Dispose()
    {
        _input.ClearBuffer();
        (_output as IDisposable)?.Dispose();
    }

    /// <summary>The result is valid until the next call.</summary>
    public ReadOnlySpan<short> Resample(byte[] recorded, int length)
    {
        _input.AddSamples(recorded, 0, length);

        var size = length * _bufferMultiplier;
        if (_converted.Length < size) _converted = new byte[size];
        var read = _output.Read(_converted, 0, size);
        return MemoryMarshal.Cast<byte, short>(_converted.AsSpan(0, read));
    }
}