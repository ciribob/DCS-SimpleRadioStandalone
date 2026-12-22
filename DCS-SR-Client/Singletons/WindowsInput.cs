using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Properties;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

/// <summary>
///     The keyboard, mouse and joysticks of this program, and what their keys do. The devices are only opened when they
///     are needed for the first time.
/// </summary>
public sealed class WindowsInput : IKeys
{
    private readonly Lazy<(InputDevices Devices, KeyListener Listener)> _input;

    /// <param name="window">The devices belong to it.</param>
    public WindowsInput(Window window, ClientSession session)
    {
        _input = new Lazy<(InputDevices, KeyListener)>(() =>
        {
            var devices = new InputDevices(new DirectInputBackend(new WindowInteropHelper(window).Handle,
                () => session.Settings.Current, Environment.CurrentDirectory));
            devices.Failed += device =>
            {
                // without keys on it there is nothing to miss
                if (session.Settings.Profiles.Bindings.Values.Any(key => key.InstanceGuid == device.Id))
                    window.Dispatcher.BeginInvoke(() => ShowError(device));
            };

            var listener = new KeyListener(session, devices);
            listener.Controls.Pressed += binding => Pressed?.Invoke(binding);
            return (devices, listener);
        }, LazyThreadSafetyMode.PublicationOnly); // tries again after an error
    }

    public IReadOnlyList<KeyAction> Actions { get; } =
    [
        Action(InputBinding.Switch1, Resources.InputRadio1),
        Action(InputBinding.Switch2, Resources.InputRadio2),
        Action(InputBinding.Switch3, Resources.InputRadio3),
        Action(InputBinding.Ptt, Resources.InputPTT),
        Action(InputBinding.Intercom, Resources.InputIntercom),
        Action(InputBinding.IntercomPTT, Resources.InputIntercomPTT),
        Action(InputBinding.OverlayToggle, Resources.InputRadioOverlay),
        Action(InputBinding.Switch4, Resources.InputRadio4),
        Action(InputBinding.Switch5, Resources.InputRadio5),
        Action(InputBinding.Switch6, Resources.InputRadio6),
        Action(InputBinding.Switch7, Resources.InputRadio7),
        Action(InputBinding.Switch8, Resources.InputRadio8),
        Action(InputBinding.Switch9, Resources.InputRadio9),
        Action(InputBinding.Switch10, Resources.InputRadio10),
        Action(InputBinding.Up100, Resources.InputUp100),
        Action(InputBinding.Up10, Resources.InputUp10),
        Action(InputBinding.Up1, Resources.InputUp1),
        Action(InputBinding.Up01, Resources.InputUp01),
        Action(InputBinding.Up001, Resources.InputUp001),
        Action(InputBinding.Up0001, Resources.InputUp0001),
        Action(InputBinding.Down100, Resources.InputDown100),
        Action(InputBinding.Down10, Resources.InputDown10),
        Action(InputBinding.Down1, Resources.InputDown1),
        Action(InputBinding.Down01, Resources.InputDown01),
        Action(InputBinding.Down001, Resources.InputDown001),
        Action(InputBinding.Down0001, Resources.InputDown0001),
        Action(InputBinding.ToggleGuard, Resources.InputToggleGuard),
        Action(InputBinding.NextRadio, Resources.InputNextRadio),
        Action(InputBinding.PreviousRadio, Resources.InputPreviousRadio),
        Action(InputBinding.ToggleEncryption, Resources.InputToggleEncryption),
        Action(InputBinding.EncryptionKeyIncrease, Resources.InputEncryptionIncrease),
        Action(InputBinding.EncryptionKeyDecrease, Resources.InputEncryptionDecrease),
        Action(InputBinding.RadioChannelUp, Resources.InputRadioChannelUp),
        Action(InputBinding.RadioChannelDown, Resources.InputRadioChannelDown),
        Action(InputBinding.TransponderIDENT, Resources.InputTransponderIDENT),
        Action(InputBinding.TransponderPowerToggle, Resources.InputTransponderPower),
        Action(InputBinding.RadioVolumeUp, Resources.InputRadioVolumeUp),
        Action(InputBinding.RadioVolumeDown, Resources.InputRadioVolumeDown),
        Action(InputBinding.AwacsOverlayToggle, Resources.InputAwacsOverlay)
    ];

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
    public event Action<InputBinding> Pressed;

    public void Start(VoiceClient voice)
    {
        _input.Value.Listener.Start(voice);
    }

    public void Stop()
    {
        if (_input.IsValueCreated) _input.Value.Listener.Stop();
    }

    private static KeyAction Action(InputBinding binding, string name)
    {
        return new KeyAction(binding, name, $"{name} {Resources.InputModifier}");
    }

    private static void ShowError(IInputDevice device)
    {
        MessageBox.Show(
            $"An error occurred while querying your {device.Name} input device.\nThis could for example be caused by unplugging " +
            "your joystick or disabling it in the Windows settings.\n\nAll controls bound to this input device will not work anymore until your press 'Rescan Controller Input' in the SRS controls section or restart SRS",
            "Input device error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}