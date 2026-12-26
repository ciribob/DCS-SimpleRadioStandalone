using System;
using System.Runtime.InteropServices;

namespace SRS.ExternalAudio.Client;

/// <summary>A timer of Windows that is more even than those of .NET. From https://github.com/cabhishek</summary>
internal sealed class MultimediaTimer : IDisposable
{
    private const int Periodic = 1;
    private readonly Callback _callback; // or it would be collected while Windows uses it
    private readonly TimeSpan _interval;
    private uint _id;

    public MultimediaTimer(Action action, TimeSpan interval)
    {
        _callback = (_, _, _, _, _) => action();
        _interval = interval;
    }

    public void Dispose()
    {
        if (_id == 0) return;
        timeKillEvent(_id);
        _id = 0;
    }

    public void Start()
    {
        _id = timeSetEvent((uint)_interval.TotalMilliseconds, 0, _callback, 0, Periodic);
        if (_id == 0) throw new InvalidOperationException("Windows has no timer left");
    }

    [DllImport("winmm.dll")]
    private static extern uint timeSetEvent(uint delay, uint resolution, Callback callback, nuint user, int type);

    [DllImport("winmm.dll")]
    private static extern uint timeKillEvent(uint id);

    private delegate void Callback(uint id, uint message, nuint user, nuint reserved1, nuint reserved2);
}
