using System.Windows;
using System.Windows.Controls;
using MahApps.Metro.Controls;

namespace SRS.Client.WPF.UI.ClientWindow.ClientSettingsControl;

/// <summary>
///     Interaction logic for SettingsToggleControl.xaml
/// </summary>
public partial class SettingsToggleControl : UserControl
{
    public static readonly DependencyProperty ToggleDependencyProperty =
        DependencyProperty.Register("ToggleValue", typeof(bool), typeof(SettingsToggleControl),
            new FrameworkPropertyMetadata(false)
        );

    public SettingsToggleControl()
    {
        InitializeComponent();

        Toggle.Toggled += (sender, args) =>
        {

            var toggle = (ToggleSwitch)sender;

            if (toggle.IsOn)
                Toggle.Content = "ON";
            else
                Toggle.Content = "Off";
        };
       
    }


    public bool ToggleValue
    {
        set => SetValue(ToggleDependencyProperty, value);
        get
        {
            var val = (bool)GetValue(ToggleDependencyProperty);
            return val;
        }
    }
}