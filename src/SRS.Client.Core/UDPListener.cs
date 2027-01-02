using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NLog;

namespace SRS.Client.Core;

/// <summary>
///     Receives the text messages other programs send to a port. Waits for the port if it is taken, and carries on after
///     a message that can't be handled.
/// </summary>
public sealed class UDPListener : IDisposable
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly object _lock = new();
    private readonly string _name;
    private readonly Func<int> _port;
    private readonly Func<string, Task> _receive;
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _reported;
    private UdpClient? _socket;

    /// <param name="name">Who sends the messages, for the log.</param>
    public UDPListener(string name, Func<int> port, Func<string, Task> receive)
    {
        _name = name;
        _port = port;
        _receive = receive;
    }

    /// <summary>Done when it can receive messages. Never, if it is disposed before.</summary>
    public Task Opened => _opened.Task;

    /// <summary>The port is free again when this returns.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _stop.Cancel();
            _socket?.Dispose();
        }
    }

    public void Start()
    {
        Task.Run(RunAsync);
    }

    private async Task RunAsync()
    {
        while (!TryOpen())
            await Task.Delay(TimeSpan.FromMilliseconds(500), _stop.Token)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        while (!_stop.IsCancellationRequested)
            try
            {
                var message = await _socket!.ReceiveAsync(_stop.Token);
                await _receive(Encoding.UTF8.GetString(message.Buffer));
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Could not handle a message from {_name}");
            }
    }

    private bool TryOpen()
    {
        lock (_lock)
        {
            if (_stop.IsCancellationRequested) return true;

            var port = _port();
            try
            {
                _socket = new UdpClient(new IPEndPoint(IPAddress.Any, port));
                _opened.TrySetResult();
                return true;
            }
            catch (Exception ex)
            {
                // this is tried twice a second: once in the log is enough
                if (!_reported) Logger.Warn(ex, $"Could not listen to {_name} on UDP port {port}. Trying until it is free");
                _reported = true;
                return false;
            }
        }
    }
}