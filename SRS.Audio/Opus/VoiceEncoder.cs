using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus;

/// <summary>Encodes a voice the way SRS sends it: 16 kHz mono in frames of 40 ms. Not thread-safe.</summary>
public sealed class VoiceEncoder : IDisposable
{
    private readonly OpusEncoder _encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);
    private readonly short[] _frame = new short[Constants.MIC_SEGMENT_FRAMES];
    private readonly byte[] _pcm = new byte[Constants.MIC_SEGMENT_FRAMES * 2];
    private int _filled;

    public VoiceEncoder()
    {
        _encoder.ForwardErrorCorrection = false;
    }

    public void Dispose()
    {
        _encoder.Dispose();
    }

    /// <summary>Takes any amount of sound, and adds the frames that are complete to a list.</summary>
    public void Add(ReadOnlySpan<short> samples, ICollection<byte[]> frames)
    {
        while (samples.Length > 0)
        {
            var count = Math.Min(samples.Length, _frame.Length - _filled);
            samples[..count].CopyTo(_frame.AsSpan(_filled));
            samples = samples[count..];
            _filled += count;
            if (_filled < _frame.Length) return;

            _filled = 0;
            if (Encode(_frame) is { } opus) frames.Add(opus);
        }
    }

    /// <summary>The end of the sound: fills up the last frame with silence.</summary>
    public void Finish(ICollection<byte[]> frames)
    {
        if (_filled == 0) return;
        Array.Clear(_frame, _filled, _frame.Length - _filled);
        _filled = 0;
        if (Encode(_frame) is { } opus) frames.Add(opus);
    }

    /// <summary>Forgets a frame that isn't complete.</summary>
    public void Discard()
    {
        _filled = 0;
    }

    /// <param name="frame">Exactly 40 ms.</param>
    /// <returns>Null if there is nothing to send.</returns>
    public byte[] Encode(ReadOnlySpan<short> frame)
    {
        MemoryMarshal.AsBytes(frame).CopyTo(_pcm);
        var encoded = _encoder.Encode(_pcm, _pcm.Length, out var length);
        return encoded == null || length <= 0 ? null : encoded.AsSpan(0, length).ToArray();
    }
}