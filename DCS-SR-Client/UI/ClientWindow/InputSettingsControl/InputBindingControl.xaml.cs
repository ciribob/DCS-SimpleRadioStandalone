using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.InputSettingsControl;

/// <summary>
///     Interaction logic for InputBindingControl.xaml
/// </summary>
public partial class InputBindingControl : UserControl, IHandle<ProfileChangedMessage>
{
    public static readonly DependencyProperty ControlInputDependencyPropertyProperty =
        DependencyProperty.Register(nameof(ControlInputBinding), typeof(InputBinding), typeof(InputBindingControl),
            new PropertyMetadata(null)
        );

    public static readonly DependencyProperty ControlInputNameDependencyPropertyProperty =
        DependencyProperty.Register(nameof(InputName), typeof(string), typeof(InputBindingControl),
            new PropertyMetadata("None")
        );


    private static CancellationTokenSource _waiting;

    public InputBindingControl()
    {
        InitializeComponent();

        Loaded += (sender, args) => LoadInputSettings();

        EventBus.Instance.SubscribeOnUIThread(this);
    }


    public InputBinding ControlInputBinding
    {
        set => SetValue(ControlInputDependencyPropertyProperty, value);
        get
        {
            var val = (InputBinding)GetValue(ControlInputDependencyPropertyProperty);
            return val;
        }
    }

    public InputBinding ModifierBinding { get; set; }

    public string InputName
    {
        set => SetValue(ControlInputNameDependencyPropertyProperty, value);
        get
        {
            var val = (string)GetValue(ControlInputNameDependencyPropertyProperty);
            return val;
        }
    }

    public Task HandleAsync(ProfileChangedMessage message, CancellationToken cancellationToken)
    {
        LoadInputSettings();

        return Task.CompletedTask;
    }

    public void LoadInputSettings()
    {
        DeviceLabel.Content = InputName;
        ModifierLabel.Content = InputName + " " + Properties.Resources.InputModifier;
        ModifierBinding = (InputBinding)(int)ControlInputBinding + 100; //add 100 gets the enum of the modifier

        var currentInputProfile = ClientSettingsStore.Instance.Profiles.Bindings;

        if (currentInputProfile != null)
        {
            var devices = currentInputProfile;
            if (currentInputProfile.ContainsKey(ControlInputBinding))
            {
                DeviceText.Text = GetDeviceText(devices[ControlInputBinding]);
                Device.Text = devices[ControlInputBinding].DeviceName;
            }
            else
            {
                DeviceText.Text = Properties.Resources.InputTextNone;
                Device.Text = Properties.Resources.InputTextNone;
            }

            if (currentInputProfile.ContainsKey(ModifierBinding))
            {
                ModifierText.Text = GetDeviceText(devices[ModifierBinding]);
                ModifierDevice.Text = devices[ModifierBinding].DeviceName;
            }
            else
            {
                ModifierText.Text = Properties.Resources.InputTextNone;
                ModifierDevice.Text = Properties.Resources.InputTextNone;
            }
        }
    }

    private static string GetDeviceText(InputDevice device)
    {
        if (DirectInputKeys.IsKeyboard(device)) return DirectInputKeys.NameOf(device.Button);

        return device.Button < 128 ? (device.Button + 1).ToString() : "POV " + (device.Button - 127);
    }

    private async void Device_Click(object sender, RoutedEventArgs e)
    {
        DeviceClear.IsEnabled = false;
        DeviceButton.IsEnabled = false;

        var device = await WaitForPressAsync();
        DeviceClear.IsEnabled = true;
        DeviceButton.IsEnabled = true;
        if (device == null) return;

        Device.Text = device.DeviceName;
        DeviceText.Text = GetDeviceText(device);

        device.InputBind = ControlInputBinding;

        ClientSettingsStore.Instance.Profiles.SetBinding(device);
    }


    /// <returns>Null if another button is being assigned instead.</returns>
    private static async Task<InputDevice> WaitForPressAsync()
    {
        _waiting?.Cancel();
        var waiting = _waiting = new CancellationTokenSource();
        try
        {
            return await CurrentInput.Devices.WaitForPressAsync(waiting.Token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private void DeviceClear_Click(object sender, RoutedEventArgs e)
    {
        ClientSettingsStore.Instance.Profiles.RemoveBinding(ControlInputBinding);

        Device.Text = Properties.Resources.InputTextNone;
        DeviceText.Text = Properties.Resources.InputTextNone;
    }

    private async void Modifier_Click(object sender, RoutedEventArgs e)
    {
        ModifierButtonClear.IsEnabled = false;
        ModifierButton.IsEnabled = false;

        var device = await WaitForPressAsync();
        ModifierButtonClear.IsEnabled = true;
        ModifierButton.IsEnabled = true;
        if (device == null) return;

        ModifierDevice.Text = device.DeviceName;
        ModifierText.Text = GetDeviceText(device);
        device.InputBind = ModifierBinding;

        ClientSettingsStore.Instance.Profiles.SetBinding(device);
    }


    private void ModifierClear_Click(object sender, RoutedEventArgs e)
    {
        ClientSettingsStore.Instance.Profiles.RemoveBinding(ModifierBinding);
        ModifierDevice.Text = Properties.Resources.InputTextNone;
        ModifierText.Text = Properties.Resources.InputTextNone;
    }
}