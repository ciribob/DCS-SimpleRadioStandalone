using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using NAudio.Wave;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

public abstract class AudioProvider
{
    protected static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    protected AudioProvider()
    {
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
}