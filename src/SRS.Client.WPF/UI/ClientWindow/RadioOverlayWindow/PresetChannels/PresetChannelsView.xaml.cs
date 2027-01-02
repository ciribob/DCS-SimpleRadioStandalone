using System.Windows.Controls;

namespace SRS.Client.WPF.UI.ClientWindow.RadioOverlayWindow.PresetChannels;

/// <summary>
///     Interaction logic for PresetChannelsView.xaml
/// </summary>
public partial class PresetChannelsView : UserControl
{
    public PresetChannelsView()
    {
        InitializeComponent();

        //set to window width
        FrequencyDropDown.Width = Width;
    }
}