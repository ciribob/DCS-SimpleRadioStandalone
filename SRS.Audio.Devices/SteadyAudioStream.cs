using System;
using System.Threading;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;

/// <summary>
///     A microphone or speakers that keep working when a device is unplugged. The default device of the system takes over,
///     until the chosen one is back.
/// </summary>
public sealed class SteadyAudioStream : IAudioStream
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IAudioBackend _backend;
    private readonly string _chosen;
    private readonly bool _defaultMayTakeOver;
    private readonly Func<string, IAudioStream> _open;
    private readonly TimeSpan _retry;
    private readonly AutoResetEvent _wake = new(false);

    private IAudioStream _current;
    private volatile IAudioStream _failed;
    private volatile bool _stop;
    private long _lastSwitch = Environment.TickCount64;
    private bool _onDefault;
    private bool _reported;
    private Thread _thread;

    /// <param name="chosen">Null for the default device.</param>
    /// <param name="open">Opens a device, without starting it. The first time an error gets to the caller.</param>
    /// <param name="defaultMayTakeOver">Otherwise there is no sound until the chosen device is back.</param>
    /// <param name="retry">How often to look for a device, 2 seconds if it isn't given.</param>
    public SteadyAudioStream(IAudioBackend backend, string chosen, Func<string, IAudioStream> open,
        bool defaultMayTakeOver = true, TimeSpan? retry = null)
    {
        _backend = backend;
        _chosen = chosen;
        _open = open;
        _defaultMayTakeOver = defaultMayTakeOver;
        _retry = retry ?? TimeSpan.FromSeconds(2);
        _current = Open(chosen);
    }

    public void Start()
    {
        _current.Start();
        _thread = new Thread(Watch) { IsBackground = true, Name = "Audio device watch" };
        _thread.Start();
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        if (_thread != Thread.CurrentThread) _thread?.Join();
        Close();
    }

    /// <summary>A device stopped by itself. Another one follows as soon as there is one.</summary>
    public event Action<Exception> Failed;

    private IAudioStream Open(string device)
    {
        var stream = _open(device);
        stream.Failed += ex =>
        {
            _failed = stream;
            _wake.Set();
            Failed?.Invoke(ex);
        };
        return stream;
    }

    private void Watch()
    {
        while (true)
        {
            // only somebody without their own device has to look for it
            _wake.WaitOne(_current == null || _onDefault ? _retry : Timeout.InfiniteTimeSpan);
            if (_stop) return;

            // not a late report about one that is closed already
            if (_failed != null && _failed == _current)
            {
                Close();
                // devices need a moment, and one that fails all the time must not keep the computer busy
                var again = Environment.TickCount64 - _lastSwitch < 5 * _retry.TotalMilliseconds;
                if (Wait(again ? _retry : _retry / 10)) return;
            }

            if (_current == null)
            {
                if (IsChosenAvailable() && Switch(_chosen)) continue;
                if (_chosen != null && _defaultMayTakeOver) Switch(null);
            }
            else if (_onDefault && IsChosenAvailable())
            {
                Switch(_chosen);
            }
        }
    }

    private bool IsChosenAvailable()
    {
        return _chosen == null || _backend.IsAvailable(_chosen);
    }

    private bool Wait(TimeSpan time)
    {
        var until = Environment.TickCount64 + (long)time.TotalMilliseconds;
        while (!_stop && Environment.TickCount64 < until) Thread.Sleep(10);
        return _stop;
    }

    private bool Switch(string device)
    {
        IAudioStream opened = null;
        try
        {
            // what works goes on until there is something better, but never both at once
            opened = Open(device);
            Close();
            opened.Start();
            _current = opened;
            _onDefault = device == null && _chosen != null;
            _lastSwitch = Environment.TickCount64;
            _reported = false;
            Logger.Info(_onDefault ? "The default sound device takes over" : "The chosen sound device is back");
            return true;
        }
        catch (Exception ex)
        {
            if (!_reported) Logger.Warn($"No sound device yet, trying again: {ex.Message}");
            _reported = true;
            Close(opened);
            return false;
        }
    }

    private void Close()
    {
        var closing = _current;
        _current = null;
        Close(closing);
    }

    private static void Close(IAudioStream stream)
    {
        try
        {
            stream?.Dispose();
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Error closing a sound device");
        }
    }
}