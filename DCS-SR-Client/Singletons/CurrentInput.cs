using System;
using System.Windows;
using System.Windows.Interop;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

/// <summary>The keyboard, mouse and joysticks of this program, and what their keys do. Needs the main window.</summary>
public static class CurrentInput
{
    static CurrentInput()
    {
        Devices = new InputDevices(new DirectInputBackend(
            new WindowInteropHelper(Application.Current.MainWindow).Handle,
            () => ClientSettingsStore.Instance.Current, Environment.CurrentDirectory));
        Devices.Failed += device => Application.Current?.Dispatcher.BeginInvoke(() => ShowError(device));

        Keys = new KeyListener(CurrentClient.Session, Devices);
        Keys.Controls.Pressed += binding =>
        {
            if (binding == InputBinding.OverlayToggle)
                EventBus.Instance.PublishOnUIThreadAsync(new ToggleSingleStackRadioOverlayMessage());
            else if (binding == InputBinding.AwacsOverlayToggle)
                EventBus.Instance.PublishOnUIThreadAsync(new ToogleAwacsRadioOverlayMessage());
        };
    }

    public static InputDevices Devices { get; }
    public static KeyListener Keys { get; }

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