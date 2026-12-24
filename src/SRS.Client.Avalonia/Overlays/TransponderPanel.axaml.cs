using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SRS.Client.ViewModels.Overlays;

namespace SRS.Client.Avalonia.Overlays;

/// <summary>Its data context is a <see cref="TransponderViewModel" />.</summary>
public partial class TransponderPanel : UserControl
{
    public TransponderPanel()
    {
        InitializeComponent();
    }

    private void Power_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        (DataContext as TransponderViewModel)?.TogglePowerCommand.Execute(null);
    }

    private void Mode_GotFocus(object? sender, GotFocusEventArgs e)
    {
        if (CodeOf(sender)?.BeginEdit() != true) LeaveCode();
    }

    private void Mode_LostFocus(object? sender, RoutedEventArgs e)
    {
        CodeOf(sender)?.EndEdit();
    }

    private void Mode_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Tab)) return;

        LeaveCode();
        CodeOf(sender)?.EndEdit();
        e.Handled = true;
    }

    private TransponderCode? CodeOf(object? textBox)
    {
        var transponder = DataContext as TransponderViewModel;
        return textBox == Mode1 ? transponder?.Mode1 : transponder?.Mode3;
    }

    private void LeaveCode()
    {
        TopLevel.GetTopLevel(this)?.FocusManager?.ClearFocus();
    }
}
