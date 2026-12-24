using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using SRS.Client.Core;
using SRS.Client.Core.Voice;
using SRS.Client.ViewModels;
using SRS.Texts;
using SRS.Input;
using SRS.Input.DirectInput;
using SRS.Settings.Input;

namespace SRS.Client.WPF;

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
        Action(InputBinding.Switch1, ClientTexts.InputRadio1),
        Action(InputBinding.Switch2, ClientTexts.InputRadio2),
        Action(InputBinding.Switch3, ClientTexts.InputRadio3),
        Action(InputBinding.Ptt, ClientTexts.InputPTT),
        Action(InputBinding.Intercom, ClientTexts.InputIntercom),
        Action(InputBinding.IntercomPTT, ClientTexts.InputIntercomPTT),
        Action(InputBinding.OverlayToggle, ClientTexts.InputRadioOverlay),
        Action(InputBinding.Switch4, ClientTexts.InputRadio4),
        Action(InputBinding.Switch5, ClientTexts.InputRadio5),
        Action(InputBinding.Switch6, ClientTexts.InputRadio6),
        Action(InputBinding.Switch7, ClientTexts.InputRadio7),
        Action(InputBinding.Switch8, ClientTexts.InputRadio8),
        Action(InputBinding.Switch9, ClientTexts.InputRadio9),
        Action(InputBinding.Switch10, ClientTexts.InputRadio10),
        Action(InputBinding.Up100, ClientTexts.InputUp100),
        Action(InputBinding.Up10, ClientTexts.InputUp10),
        Action(InputBinding.Up1, ClientTexts.InputUp1),
        Action(InputBinding.Up01, ClientTexts.InputUp01),
        Action(InputBinding.Up001, ClientTexts.InputUp001),
        Action(InputBinding.Up0001, ClientTexts.InputUp0001),
        Action(InputBinding.Down100, ClientTexts.InputDown100),
        Action(InputBinding.Down10, ClientTexts.InputDown10),
        Action(InputBinding.Down1, ClientTexts.InputDown1),
        Action(InputBinding.Down01, ClientTexts.InputDown01),
        Action(InputBinding.Down001, ClientTexts.InputDown001),
        Action(InputBinding.Down0001, ClientTexts.InputDown0001),
        Action(InputBinding.ToggleGuard, ClientTexts.InputToggleGuard),
        Action(InputBinding.NextRadio, ClientTexts.InputNextRadio),
        Action(InputBinding.PreviousRadio, ClientTexts.InputPreviousRadio),
        Action(InputBinding.ToggleEncryption, ClientTexts.InputToggleEncryption),
        Action(InputBinding.EncryptionKeyIncrease, ClientTexts.InputEncryptionIncrease),
        Action(InputBinding.EncryptionKeyDecrease, ClientTexts.InputEncryptionDecrease),
        Action(InputBinding.RadioChannelUp, ClientTexts.InputRadioChannelUp),
        Action(InputBinding.RadioChannelDown, ClientTexts.InputRadioChannelDown),
        Action(InputBinding.TransponderIDENT, ClientTexts.InputTransponderIDENT),
        Action(InputBinding.TransponderPowerToggle, ClientTexts.InputTransponderPower),
        Action(InputBinding.RadioVolumeUp, ClientTexts.InputRadioVolumeUp),
        Action(InputBinding.RadioVolumeDown, ClientTexts.InputRadioVolumeDown),
        Action(InputBinding.AwacsOverlayToggle, ClientTexts.InputAwacsOverlay)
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
        return new KeyAction(binding, name, $"{name} {ClientTexts.InputModifier}");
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