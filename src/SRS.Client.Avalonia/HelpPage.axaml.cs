using System;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SRS.Client.Avalonia;

public partial class HelpPage : UserControl
{
    public HelpPage()
    {
        InitializeComponent();
    }

    private void Link_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string address })
            _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(address));
    }
}
