using Avalonia.Controls;
using Avalonia.Input;
using SRS.Client.ViewModels.Overlays;

namespace SRS.Client.Avalonia.Overlays;

/// <summary>Its data context is an <see cref="IntercomViewModel" />.</summary>
public partial class IntercomControlGroup : UserControl
{
    public IntercomControlGroup()
    {
        InitializeComponent();
    }

    private void Radio_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        (DataContext as IntercomViewModel)?.SelectCommand.Execute(null);
    }
}
