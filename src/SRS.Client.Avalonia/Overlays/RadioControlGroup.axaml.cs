using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SRS.Client.ViewModels.Overlays;

namespace SRS.Client.Avalonia.Overlays;

/// <summary>One radio of the small overlay. Its data context is an <see cref="OverlayRadioViewModel" />.</summary>
public partial class RadioControlGroup : UserControl
{
    public RadioControlGroup()
    {
        InitializeComponent();
        EncryptionTab.PropertyChanged += Tab_PropertyChanged;
        ChannelTab.PropertyChanged += Tab_PropertyChanged;
    }

    /// <summary>Any button selects the radio, and the right one on the frequency also switches guard.</summary>
    private void Radio_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not RadioViewModel radio) return;

        radio.SelectCommand.Execute(null);
        if (sender == RadioFrequency && e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
            radio.ToggleGuardCommand.Execute(null);
    }

    /// <summary>A tab that goes away would stay open otherwise.</summary>
    private void Tab_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && sender is TabItem { IsSelected: true, IsVisible: false })
            TabControl.SelectedIndex = 0;
    }
}
