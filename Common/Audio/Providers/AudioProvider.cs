using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using NAudio.Wave;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

public abstract class AudioProvider : IDisposable
{
    protected static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    protected OpusDecoder _decoder;
    private bool disposedValue;

    protected AudioProvider()
    {
        _decoder = OpusDecoder.Create(Constants.OUTPUT_SAMPLE_RATE, 1);
    }

    public long LastUpdate { get; set; }

    //is it a new transmission?
    protected bool LikelyNewTransmission()
    {
        //400 ms since last update
        var now = DateTime.Now.Ticks;

        return TimeSpan.FromTicks(now - LastUpdate) > JitterBufferProviderInterface.JITTER_MS;
    }

    public abstract void AddClientAudioSamples(ClientAudio audio);

    protected virtual void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
                _decoder?.Dispose();
            }

            _decoder = null;
            disposedValue = true;
        }
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}