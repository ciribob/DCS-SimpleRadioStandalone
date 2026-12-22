using System.Windows.Controls;
using System.Windows.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.AwacsRadioOverlayWindow;

/// <summary>Its data context is an <see cref="IntercomViewModel" />.</summary>
public partial class IntercomControlGroup : UserControl
{
    public IntercomControlGroup()
    {
        InitializeComponent();
    }

    private void Radio_MouseDown(object sender, MouseButtonEventArgs e)
    {
        (DataContext as IntercomViewModel)?.SelectCommand.Execute(null);
    }
}