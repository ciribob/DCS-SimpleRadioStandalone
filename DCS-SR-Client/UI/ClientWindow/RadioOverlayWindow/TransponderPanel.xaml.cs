using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow;

/// <summary>Its data context is a <see cref="TransponderViewModel" />.</summary>
public partial class TransponderPanel : UserControl
{
    public TransponderPanel()
    {
        InitializeComponent();
    }

    private void Power_MouseDown(object sender, MouseButtonEventArgs e)
    {
        (DataContext as TransponderViewModel)?.TogglePowerCommand.Execute(null);
    }

    private void Mode_GotFocus(object sender, RoutedEventArgs e)
    {
        if (CodeOf(sender)?.BeginEdit() != true) LeaveCode();
    }

    private void Mode_LostFocus(object sender, RoutedEventArgs e)
    {
        CodeOf(sender)?.EndEdit();
    }

    private void Mode_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Tab)) return;

        LeaveCode();
        CodeOf(sender)?.EndEdit();
    }

    private TransponderCode CodeOf(object textBox)
    {
        var transponder = DataContext as TransponderViewModel;
        return textBox == Mode1 ? transponder?.Mode1 : transponder?.Mode3;
    }

    private void LeaveCode()
    {
        FocusManager.SetFocusedElement(FocusManager.GetFocusScope(TransponderActive), null);
        Keyboard.ClearFocus();
    }
}