using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SRS.Client.ViewModels.Overlays;

namespace SRS.Client.WPF.UI.ClientWindow.AWACSRadioOverlayWindow;

/// <summary>One radio of the AWACS overlay. Its data context is an <see cref="AWACSRadioViewModel" />.</summary>
public partial class RadioControlGroup : UserControl
{
    public RadioControlGroup()
    {
        InitializeComponent();
    }

    private AWACSRadioViewModel Radio => DataContext as AWACSRadioViewModel;

    private void Radio_MouseDown(object sender, MouseButtonEventArgs e)
    {
        Radio?.SelectCommand.Execute(null);
    }

    private void Frequency_RightClick(object sender, MouseButtonEventArgs e)
    {
        Radio?.ToggleGuardCommand.Execute(null);
    }

    private void Frequency_GotFocus(object sender, RoutedEventArgs e)
    {
        if (Radio?.BeginEdit() != true) LeaveFrequency();
    }

    private void Frequency_LostFocus(object sender, RoutedEventArgs e)
    {
        Radio?.EndEdit();
    }

    private void Frequency_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) LeaveFrequency();
    }

    private void LeaveFrequency()
    {
        // or the text box gets the focus back with the window, or can't get it again
        FocusManager.SetFocusedElement(FocusManager.GetFocusScope(this), null);
        Keyboard.ClearFocus();
    }

    /// <summary>A tab that goes away would stay open otherwise.</summary>
    private void Tab_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TabItem { IsSelected: true, Visibility: not Visibility.Visible }) TabControl.SelectedIndex = 0;
    }
}