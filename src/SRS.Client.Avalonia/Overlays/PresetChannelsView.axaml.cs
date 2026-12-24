using System;
using Avalonia.Controls;
using SRS.Client.ViewModels;

namespace SRS.Client.Avalonia.Overlays;

/// <summary>Its data context is a <see cref="PresetChannelsViewModel" />.</summary>
public partial class PresetChannelsView : UserControl
{
    public PresetChannelsView()
    {
        InitializeComponent();
    }

    private void Channels_DropDownClosed(object? sender, EventArgs e)
    {
        (DataContext as PresetChannelsViewModel)?.TuneCommand.Execute(null);
    }
}
