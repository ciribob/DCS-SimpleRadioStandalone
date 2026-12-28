using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NLog;

namespace SRS.Audio.Devices.Wasapi;

/// <summary>A microphone, in the mode for conversations. Windows converts to the format that is wanted.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WasapiInput : IAudioStream
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly AudioCaptured _captured;
    private readonly WasapiRecorder _recorder;
    private volatile bool _disposed;
    private float[] _silence = [];

    public WasapiInput(MMDevice device, int sampleRate, AudioCaptured captured)
    {
        _captured = captured;
        _recorder = new WasapiRecorderBuilder()
            .WithDevice(device)
            .WithLowLatency()
            .WithCommunicationsMode()
            .WithSharedMode()
            .WithEventSync()
            .WithFormat(WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1))
            .Build();
        _recorder.DataAvailable += OnDataAvailable;
        _recorder.RecordingStopped += OnStopped;
    }

    public event Action<Exception>? Failed;

    public void Start()
    {
        _recorder.StartRecording();
        Logger.Info($"Recording {_recorder.DeviceFriendlyName}, {_recorder.LatencyMilliseconds} ms");
    }

    public void Dispose()
    {
        _disposed = true;
        _recorder.StopRecording();
        _recorder.Dispose();
    }

    private void OnDataAvailable(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition,
        long qpcPosition)
    {
        var samples = MemoryMarshal.Cast<byte, float>(buffer);
        if ((flags & AudioClientBufferFlags.Silent) != 0)
        {
            // what is in the buffer means nothing then
            if (_silence.Length < samples.Length) _silence = new float[samples.Length];
            samples = _silence.AsSpan(0, samples.Length);
        }

        if (!samples.IsEmpty) _captured(samples);
    }

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        if (_disposed) return;
        Logger.Error(e.Exception, "Recording Stopped");
        Failed?.Invoke(e.Exception ?? new InvalidOperationException("The microphone stopped"));
    }
}
