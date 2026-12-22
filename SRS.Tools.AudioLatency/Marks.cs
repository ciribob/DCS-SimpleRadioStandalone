using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Tools;

/// <summary>A quiet tone with a short loud mark in it about twice a second, and when each mark was handed over.</summary>
internal sealed class MarkedTone(int sampleRate) : ISampleProvider
{
    public const float ToneLevel = 0.05f;
    private const float MarkLevel = 0.6f;
    private readonly int _markLength = sampleRate / 50;
    private readonly Random _random = new(1);
    private long _nextMark = sampleRate * 2;
    private long _position;

    /// <summary>In <see cref="Stopwatch" /> ticks.</summary>
    public List<long> Marks { get; } = [];

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);

    public int Read(float[] buffer, int offset, int count)
    {
        var now = Stopwatch.GetTimestamp();
        for (var i = 0; i < count; i++, _position++)
        {
            if (_position == _nextMark)
                lock (Marks)
                {
                    Marks.Add(now);
                }

            // never the same distance, or every mark would fall on the same part of a frame
            if (_position >= _nextMark + _markLength) _nextMark += sampleRate / 2 + _random.Next(sampleRate / 10);
            var level = _position >= _nextMark ? MarkLevel : ToneLevel;
            buffer[offset + i] = (float)(level * Math.Sin(_position * 2 * Math.PI * 1000 / sampleRate));
        }

        return count;
    }
}

/// <summary>Finds the marks again in what arrives, and holes in the tone between them.</summary>
internal sealed class MarkFinder(int sampleRate)
{
    private readonly List<long> _found = [];
    private readonly int _window = sampleRate / 500;
    private float _level;
    private float _peak;
    private long _position;
    private long _quietSince;

    public List<double> Gaps { get; } = [];
    public long Samples => _position;

    public void Add(float sample, long now)
    {
        _position++;
        var level = Math.Abs(sample);
        // what the tone is like after everything on the way has settled
        if (_position <= sampleRate * 3L / 2)
        {
            if (_position > sampleRate) _level = Math.Max(_level, level);
            return;
        }

        if (level > _level * 4)
        {
            if (_position - _quietSince > sampleRate / 10) _found.Add(now);
            _quietSince = _position;
        }

        _peak = Math.Max(_peak, level);
        if (_position % _window != 0) return;
        // the end of a mark may ring in codecs and filters
        if (_peak < _level * 0.3 && _position - _quietSince > sampleRate / 10) Gaps.Add(_position / (double)sampleRate);
        _peak = 0;
    }

    public string Report(MarkedTone tone)
    {
        long[] sent;
        lock (tone.Marks)
        {
            sent = tone.Marks.ToArray();
        }

        var delays = _found
            .Select(found => (found, sent: sent.LastOrDefault(mark => mark <= found)))
            .Where(pair => pair.sent != 0)
            .Select(pair => Stopwatch.GetElapsedTime(pair.sent, pair.found).TotalMilliseconds)
            .Order().ToArray();
        return delays.Length == 0
            ? $"no marks came through (tone level {_level:0.000})"
            : $"median {delays[delays.Length / 2],6:0.0} ms   min {delays[0],6:0.0}   max {delays[^1],6:0.0}   " +
              $"marks {delays.Length}/{sent.Length}   gaps {Gaps.Count} {string.Join(" ", Gaps.Take(5).Select(at => $"at {at:0.00}s"))}";
    }
}