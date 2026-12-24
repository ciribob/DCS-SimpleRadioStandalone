using System;
using Avalonia.Controls;
using SRS.Client.ViewModels;

namespace SRS.Client.Avalonia.Overlays;

/// <summary>Its data context is an <see cref="InstructorModeViewModel" />.</summary>
public partial class InstructorModeView : UserControl
{
    public InstructorModeView()
    {
        InitializeComponent();
    }

    private void Aircraft_DropDownClosed(object? sender, EventArgs e)
    {
        (DataContext as InstructorModeViewModel)?.ApplyCommand.Execute(null);
    }
}
