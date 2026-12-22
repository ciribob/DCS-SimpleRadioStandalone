using System;
using System.Runtime.Versioning;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;

[SupportedOSPlatform("windows")]
internal sealed class WasapiOutput : IAudioStream
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly SRSWasapiOut _output;
    private volatile bool _disposed;

    public WasapiOutput(MMDevice device, ISampleProvider source, TimeSpan buffer, bool managedResampler)
    {
        int channels;
        using (var client = device.AudioClient)
        {
            channels = client.MixFormat.Channels;
        }

        _output = new SRSWasapiOut(device, AudioClientShareMode.Shared, true, (int)buffer.TotalMilliseconds,
            managedResampler);
        try
        {
            _output.PlaybackStopped += OnStopped;
            _output.Init(channels == 1 ? source.ToMono() : source.ToStereo());
        }
        catch
        {
            _output.Dispose();
            throw;
        }
    }

    public event Action<Exception> Failed;

    public void Start()
    {
        _output.Play();
    }

    public void Dispose()
    {
        _disposed = true;
        _output.Dispose();
    }

    private void OnStopped(object sender, StoppedEventArgs e)
    {
        if (_disposed) return;
        Logger.Error(e.Exception, "Playback stopped");
        Failed?.Invoke(e.Exception);
    }
}