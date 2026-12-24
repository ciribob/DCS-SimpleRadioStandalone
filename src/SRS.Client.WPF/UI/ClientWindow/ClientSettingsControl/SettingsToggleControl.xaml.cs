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
        /*
         *
         * <!-- <ToggleButton.Style> -->
           <!--     <Style TargetType="{x:Type ToggleButton}"> -->
           <!--         <Setter Property="Content" Value="ON" /> -->
           <!--         <Style.Triggers> -->
           <!--             <Trigger Property="IsChecked" Value="True"> -->
           <!--                 <Setter Property="Content" Value="ON" /> -->
           <!--             </Trigger> -->
           <!--             <Trigger Property="IsChecked" Value="False"> -->
           <!--                 <Setter Property="Content" Value="OFF" /> -->
           <!--             </Trigger> -->
           <!--         </Style.Triggers> -->
           <!--     </Style> -->
           <!-- </ToggleButton.Style> -->
         *
         */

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