using System.Windows.Controls;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ClientSettingsControl;

/// <summary>
///     Interaction logic for ClientSettings.xaml
/// </summary>
public partial class ClientSettings : UserControl
{
    public ClientSettings()
    {
        InitializeComponent();
        DataContext = new ClientSettingsViewModel(ClientSettingsStore.Instance);
    }
}