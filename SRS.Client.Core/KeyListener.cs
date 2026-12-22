using System;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Input;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>Lets the keys of the current profile control the radios and push-to-talk.</summary>
public sealed class KeyListener(ClientSession session, InputDevices devices) : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(40);
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly object _lock = new();
    private CancellationTokenSource _running;

    public ControlKeys Controls { get; } = new(session);

    public void Dispose()
    {
        Stop();
    }

    /// <summary>Listens until <see cref="Stop" />, or until it is started for another voice.</summary>
    public void Start(VoiceClient voice)
    {
        lock (_lock)
        {
            Stop();
            _running = new CancellationTokenSource();
            var stop = _running.Token;
            new Thread(() => Listen(voice, stop)) { IsBackground = true, Name = "SRS keys" }.Start();
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            _running?.Cancel();
            _running = null;
        }
    }

    private void Listen(VoiceClient voice, CancellationToken stop)
    {
        var failed = false;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var pressed = devices.Read().Pressed(session.Settings.Profiles.Bindings);
                if (stop.IsCancellationRequested) return;

                voice.PushToTalk.Update(pressed);
                Controls.Update(pressed);
                failed = false;
            }
            catch (Exception ex)
            {
                if (!failed) Logger.Error(ex, "Error while handling keys");
                failed = true;
            }

            stop.WaitHandle.WaitOne(Interval);
        }
    }
}