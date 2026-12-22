using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using NAudio.Wave;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;

/// <summary>
///     No devices at all, for tests and computers without sound. The default microphone records silence and the default
///     speakers take sound at the speed of real ones.
/// </summary>
public sealed class NullAudioBackend : IAudioBackend
{
    private static readonly TimeSpan Period = TimeSpan.FromMilliseconds(10);

    public IReadOnlyList<AudioDevice> Inputs()
    {
        return [];
    }

    public IReadOnlyList<AudioDevice> Outputs()
    {
        return [];
    }

    public bool IsAvailable(string deviceId)
    {
        return false;
    }

    public IAudioStream OpenInput(string deviceId, int sampleRate, AudioCaptured captured)
    {
        var silence = new short[(int)(sampleRate * Period.TotalSeconds)];
        return new Clocked(() => captured(silence));
    }

    public IAudioStream OpenOutput(string deviceId, ISampleProvider source, TimeSpan buffer)
    {
        var samples = new float[(int)(source.WaveFormat.SampleRate * Period.TotalSeconds) * source.WaveFormat.Channels];
        return new Clocked(() => source.Read(samples, 0, samples.Length));
    }

    private sealed class Clocked(Action tick) : IAudioStream
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private readonly ManualResetEventSlim _stop = new();
        private Thread _thread;

        public event Action<Exception> Failed;

        public void Start()
        {
            if (_thread != null) return;
            _thread = new Thread(Run) { IsBackground = true, Name = "No audio device" };
            _thread.Start();
        }

        public void Dispose()
        {
            _stop.Set();
            if (_thread != Thread.CurrentThread) _thread?.Join();
        }

        private void Run()
        {
            try
            {
                // by the clock, so that late wake-ups don't add up
                var clock = Stopwatch.StartNew();
                for (var next = Period; !_stop.IsSet; next += Period)
                {
                    tick();
                    var wait = next - clock.Elapsed;
                    if (wait > TimeSpan.Zero) _stop.Wait(wait);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Audio without a device stopped");
                if (!_stop.IsSet) Failed?.Invoke(ex);
            }
        }
    }
}