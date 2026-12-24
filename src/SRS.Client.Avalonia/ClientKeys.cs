using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using SRS.Client.Core;
using SRS.Client.Core.Voice;
using SRS.Client.ViewModels;
using SRS.Client.WPF.UI;
using SRS.Input;
using SRS.Input.DirectInput;
using SRS.Input.Linux;
using SRS.Settings.Input;

namespace SRS.Client.Avalonia;

/// <summary>
///     The keyboard, mouse and joysticks, and what their keys do. The devices are only opened when they are needed for the first time.
/// </summary>
public sealed class ClientKeys : IKeys
{
    private readonly Lazy<(InputDevices Devices, KeyListener Listener)> _input;

    /// <param name="window">The devices belong to it.</param>
    public ClientKeys(Window window, ClientSession session, IDialogs dialogs)
    {
        _input = new Lazy<(InputDevices, KeyListener)>(() =>
        {
            var devices = new InputDevices(OperatingSystem.IsWindows()
                ? new DirectInputBackend(window.TryGetPlatformHandle()?.Handle ?? 0,
                    () => session.Settings.Current, Environment.CurrentDirectory)
                : OperatingSystem.IsLinux() ? new LinuxInputBackend() : new WindowKeys());
            devices.Failed += device =>
            {
                // without keys on it there is nothing to miss
                if (session.Settings.Profiles.Bindings.Values.Any(key => key.InstanceGuid == device.Id))
                    Dispatcher.UIThread.Post(() => _ = dialogs.ShowErrorAsync("Input device error",
                        $"An error occurred while querying your {device.Name} input device.\nThis could for example be caused " +
                        "by unplugging your joystick or disabling it in the settings of the system.\n\nAll controls bound to this " +
                        "input device will not work anymore until you press 'Rescan Controller Input' in the controls section or restart SRS"));
            };

            var listener = new KeyListener(session, devices);
            listener.Controls.Pressed += binding => Pressed?.Invoke(binding);
            return (devices, listener);
        }, LazyThreadSafetyMode.PublicationOnly); // tries again after an error
    }

    public IReadOnlyList<KeyAction> Actions { get; } = TranslatedKeys.Get();

    public string NameOf(InputDevice bound)
    {
        if (DirectInputKeys.IsKeyboard(bound)) return DirectInputKeys.NameOf(bound.Button);

        return bound.Button < 128 ? (bound.Button + 1).ToString() : "POV " + (bound.Button - 127);
    }

    public Task<InputDevice> WaitForPressAsync(CancellationToken cancellationToken)
    {
        return _input.Value.Devices.WaitForPressAsync(cancellationToken);
    }

    public void Rescan()
    {
        _input.Value.Devices.Rescan();
    }

    /// <summary>A key went down while connected. Raised on the thread that reads the devices.</summary>
    public event Action<InputBinding>? Pressed;

    public void Start(VoiceClient voice)
    {
        _input.Value.Listener.Start(voice);
    }

    public void Stop()
    {
        if (_input.IsValueCreated) _input.Value.Listener.Stop();
    }
}
