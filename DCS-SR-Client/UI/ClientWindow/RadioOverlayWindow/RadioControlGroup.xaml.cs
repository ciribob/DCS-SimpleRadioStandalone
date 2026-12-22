using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow;

/// <summary>One radio of the small overlay. Its data context is an <see cref="OverlayRadioViewModel" />.</summary>
public partial class RadioControlGroup : UserControl
{
    public RadioControlGroup()
    {
        InitializeComponent();
    }

    private void Radio_MouseDown(object sender, MouseButtonEventArgs e)
    {
        (DataContext as RadioViewModel)?.SelectCommand.Execute(null);
    }

    private void Frequency_RightClick(object sender, MouseButtonEventArgs e)
    {
        (DataContext as RadioViewModel)?.ToggleGuardCommand.Execute(null);
    }

    /// <summary>A tab that goes away would stay open otherwise.</summary>
    private void Tab_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TabItem { IsSelected: true, Visibility: not Visibility.Visible }) TabControl.SelectedIndex = 0;
    }
}