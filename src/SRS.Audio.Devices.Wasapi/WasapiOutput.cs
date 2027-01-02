using System;
using System.Runtime.Versioning;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;

namespace SRS.Audio.Devices.Wasapi;

/// <summary>Speakers. With as little delay as the device can do, and without the sound improvements of Windows if possible.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WasapiOutput : IAudioStream
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly WasapiPlayer _player;
    private volatile bool _disposed;

    public WasapiOutput(MMDevice device, ISampleProvider source, TimeSpan buffer)
    {
        try
        {
            _player = Open(device, source, buffer, true);
        }
        catch (CoreAudioException e) when (e.ErrorCode == AudioClientErrorCode.RawModeUnsupported)
        {
            Logger.Warn(e, "Raw mode is not supported with selected device - trying without.");
            _player = Open(device, source, buffer, false);
        }

        _player.PlaybackStopped += OnStopped;
        Logger.Info($"Playing on {_player.DeviceFriendlyName}, {_player.LatencyMilliseconds} ms" +
                    (_player.LowLatencyUnavailableReason is { } reason ? $". No low latency: {reason}" : ""));
    }

    public event Action<Exception>? Failed;

    public void Start()
    {
        _player.Play();
    }

    public void Dispose()
    {
        _disposed = true;
        _player.Dispose();
    }

    private static WasapiPlayer Open(MMDevice device, ISampleProvider source, TimeSpan buffer, bool raw)
    {
        var builder = new WasapiPlayerBuilder()
            .WithDevice(device)
            .WithCategory(AudioStreamCategory.GameChat)
            .WithLatency((int)buffer.TotalMilliseconds) // for devices without low latency; otherwise it would be 200 ms
            .WithLowLatency()
            .WithEventSync()
            .WithSharedMode();
        var player = (raw ? builder.WithRawMode() : builder).Build();
        try
        {
            player.Init(source.ToWaveProvider());
            return player;
        }
        catch
        {
            player.Dispose();
            throw;
        }
    }

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        if (_disposed) return;
        Logger.Error(e.Exception, "Playback stopped");
        Failed?.Invoke(e.Exception ?? new InvalidOperationException("The speakers stopped"));
    }
}
