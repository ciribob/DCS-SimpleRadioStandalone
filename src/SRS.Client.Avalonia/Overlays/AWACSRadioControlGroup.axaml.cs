using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SRS.Client.ViewModels.Overlays;

namespace SRS.Client.Avalonia.Overlays;

/// <summary>One radio of the AWACS overlay. Its data context is an <see cref="AWACSRadioViewModel" />.</summary>
public partial class AWACSRadioControlGroup : UserControl
{
    public AWACSRadioControlGroup()
    {
        InitializeComponent();
        foreach (var tab in new[] { EncryptionTab, ChannelTab, InstructorTab }) tab.PropertyChanged += Tab_PropertyChanged;

        // before the text box itself: only the left button is for typing
        RadioFrequency.AddHandler(PointerPressedEvent, Frequency_PointerPressed, RoutingStrategies.Tunnel);
    }

    private AWACSRadioViewModel? Radio => DataContext as AWACSRadioViewModel;

    private void Frequency_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsRightButtonPressed) return;

        Radio_PointerPressed(sender, e);
        e.Handled = true;
    }

    /// <summary>Any button selects the radio, and the right one also switches guard.</summary>
    private void Radio_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Radio?.SelectCommand.Execute(null);
        if (sender != RadioActive && e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
            Radio?.ToggleGuardCommand.Execute(null);
    }

    private void Frequency_GotFocus(object? sender, GotFocusEventArgs e)
    {
        if (Radio?.BeginEdit() != true) LeaveFrequency();
    }

    private void Frequency_LostFocus(object? sender, RoutedEventArgs e)
    {
        Radio?.EndEdit();
    }

    private void Frequency_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) LeaveFrequency();
    }

    private void LeaveFrequency()
    {
        TopLevel.GetTopLevel(this)?.FocusManager?.ClearFocus();
    }

    /// <summary>A tab that goes away would stay open otherwise.</summary>
    private void Tab_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && sender is TabItem { IsSelected: true, IsVisible: false })
            TabControl.SelectedIndex = 0;
    }
}
