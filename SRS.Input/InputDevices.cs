using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Input;

/// <summary>All devices that are in use. Can be read from several threads.</summary>
public sealed class InputDevices : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(40);
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IInputBackend _backend;
    private readonly Lock _lock = new();
    private List<IInputDevice> _devices;
    private bool _disposed;

    public InputDevices(IInputBackend backend)
    {
        _backend = backend;
        _devices = backend.Open().ToList();
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _devices.ForEach(Close);
            _devices.Clear();
        }
    }

    /// <summary>A device doesn't answer any more. It isn't used again until <see cref="Rescan" />.</summary>
    public event Action<IInputDevice> Failed;

    /// <summary>Looks for devices again. The old ones can be used until that is done.</summary>
    public void Rescan()
    {
        var found = _backend.Open().ToList();
        List<IInputDevice> old;
        lock (_lock)
        {
            old = _disposed ? found : _devices;
            if (!_disposed) _devices = found;
        }

        old.ForEach(Close);
    }

    public InputState Read()
    {
        var presses = new Dictionary<Guid, IReadOnlyList<Press>>();
        foreach (var (device, down) in ReadAll()) presses[device.Id] = down;
        return new InputState(presses);
    }

    /// <summary>Waits until something is pressed that wasn't down before, to bind something to it.</summary>
    /// <returns>Without <see cref="InputDevice.InputBind" />.</returns>
    public async Task<InputDevice> WaitForPressAsync(CancellationToken cancellationToken = default)
    {
        var before = Down();
        while (true)
        {
            await Task.Delay(Interval, cancellationToken).ConfigureAwait(false);

            var now = Down();
            foreach (var (device, down) in now)
            {
                // it was only found now. What is down on it could have been for long
                if (!before.TryGetValue(device, out var already)) continue;

                foreach (var press in down)
                    if (!already.Contains(press) && device.MayBind(press.Button))
                        return new InputDevice
                        {
                            DeviceName = device.Name, InstanceGuid = device.Id, Button = press.Button,
                            ButtonValue = press.Position ?? 1
                        };
            }

            before = now;
        }

        Dictionary<IInputDevice, IReadOnlyList<Press>> Down()
        {
            return ReadAll().ToDictionary(read => read.Device, read => read.Down);
        }
    }

    private List<(IInputDevice Device, IReadOnlyList<Press> Down)> ReadAll()
    {
        var all = new List<(IInputDevice, IReadOnlyList<Press>)>();
        List<IInputDevice> failed = null;
        lock (_lock)
        {
            foreach (var device in _devices)
                try
                {
                    all.Add((device, device.Read()));
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"{device.Name} ({device.Id}) doesn't answer. Ignored until the next scan");
                    (failed ??= []).Add(device);
                }

            if (failed != null) _devices = _devices.Except(failed).ToList();
        }

        failed?.ForEach(device =>
        {
            Close(device);
            Failed?.Invoke(device);
        });
        return all;
    }

    private static void Close(IInputDevice device)
    {
        try
        {
            device.Dispose();
        }
        catch (Exception ex)
        {
            Logger.Debug(ex, $"Could not close {device.Name}");
        }
    }
}