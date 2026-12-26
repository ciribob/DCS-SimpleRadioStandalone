using System;
using System.Collections.Generic;
using NAudio.Wave;
using SRS.Audio.Devices;

namespace SRS.Tests.Support;

/// <summary>Devices that a test can plug in and pull out.</summary>
public sealed class FakeAudioBackend : IAudioBackend
{
    public List<string> Opened { get; } = [];
    public List<FakeStream> Streams { get; } = [];
    public AudioCaptured Captured { get; private set; }
    public ISampleProvider Source { get; private set; }
    public bool Broken { get; set; }
    public HashSet<string> Unplugged { get; } = [];
    public List<string> Unmuted { get; } = [];
    public string Default { get; set; }

    public string DefaultInput()
    {
        return Default;
    }

    public void Unmute(string deviceId)
    {
        Unmuted.Add(deviceId ?? "default");
    }

    public bool IsAvailable(string deviceId)
    {
        return !Unplugged.Contains(deviceId);
    }

    public IReadOnlyList<AudioDevice> Inputs()
    {
        return [];
    }

    public IReadOnlyList<AudioDevice> Outputs()
    {
        return [];
    }

    public IAudioStream OpenInput(string deviceId, int sampleRate, AudioCaptured captured)
    {
        Captured = captured;
        return Open(deviceId, $"in {deviceId ?? "default"} {sampleRate}");
    }

    public IAudioStream OpenOutput(string deviceId, ISampleProvider source, TimeSpan buffer)
    {
        Source = source;
        var format = source.WaveFormat;
        return Open(deviceId,
            $"out {deviceId ?? "default"} {format.SampleRate}/{format.Channels} {buffer.TotalMilliseconds}");
    }

    private FakeStream Open(string deviceId, string what)
    {
        if (Unplugged.Contains(deviceId ?? "default")) throw new InvalidOperationException("unplugged");
        Opened.Add(what);
        var stream = new FakeStream(Broken);
        Streams.Add(stream);
        return stream;
    }
}

public sealed class FakeStream(bool broken) : IAudioStream
{
    public bool Started { get; private set; }
    public bool Closed { get; private set; }
    public event Action<Exception> Failed;

    public void Start()
    {
        if (broken) throw new InvalidOperationException("broken");
        Started = true;
    }

    public void Dispose()
    {
        Closed = true;
    }

    public void Fail(Exception ex = null)
    {
        Failed?.Invoke(ex ?? new InvalidOperationException("unplugged"));
    }
}