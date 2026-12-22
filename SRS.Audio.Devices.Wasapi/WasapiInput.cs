using System;
using System.Runtime.Versioning;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;

[SupportedOSPlatform("windows")]
internal sealed class WasapiInput : IAudioStream
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly WasapiCapture _capture;
    private readonly AudioCaptured _captured;
    private readonly bool _managedResampler;
    private readonly WaveFormat _wanted;
    private volatile bool _disposed;
    private EventDrivenResampler _resampler;

    public WasapiInput(MMDevice device, int sampleRate, AudioCaptured captured, bool managedResampler)
    {
        _captured = captured;
        _managedResampler = managedResampler;
        _wanted = new WaveFormat(sampleRate, 16, 1);

        if (!WineDetector.IsRunningUnderWine())
            try
            {
                device.AudioEndpointVolume.Mute = false;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Failed to forcibly unmute: " + ex.Message);
            }

        _capture = new WasapiCapture(device, true) { ShareMode = AudioClientShareMode.Shared };
        _capture.DataAvailable += OnDataAvailable;
        _capture.RecordingStopped += OnStopped;
    }

    public event Action<Exception> Failed;

    public void Start()
    {
        _capture.StartRecording();
    }

    public void Dispose()
    {
        _disposed = true;
        _capture.StopRecording();
        _capture.Dispose();
        _resampler?.Dispose();
    }

    private void OnDataAvailable(object sender, WaveInEventArgs e)
    {
        //create and use in the same thread or COM issues
        _resampler ??= new EventDrivenResampler(_managedResampler, _capture.WaveFormat, _wanted);

        if (e.BytesRecorded > 0) _captured(_resampler.Resample(e.Buffer, e.BytesRecorded));
    }

    private void OnStopped(object sender, StoppedEventArgs e)
    {
        if (_disposed) return;
        Logger.Error(e.Exception, "Recording Stopped");
        Failed?.Invoke(e.Exception);
    }
}