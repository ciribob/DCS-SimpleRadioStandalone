using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SRS.Client.ViewModels;

namespace SRS.Client.Avalonia;

/// <summary>The favourites page. Shows a <see cref="FavouriteServersViewModel" />.</summary>
public partial class FavouritesPage : UserControl
{
    public FavouritesPage()
    {
        InitializeComponent();
    }

    /// <summary>The boxes keep the click from the list.</summary>
    private void Cell_GotFocus(object? sender, GotFocusEventArgs e)
    {
        if (sender is Control { DataContext: ServerAddress address }) Servers.SelectedItem = address;
    }

    private void Handle_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || DataContext is not FavouriteServersViewModel servers ||
            sender is not Control { DataContext: ServerAddress moving }) return;

        var over = Servers.GetVisualDescendants().OfType<ListBoxItem>()
            .FirstOrDefault(row => new Rect(row.Bounds.Size).Contains(e.GetPosition(row)));
        if (over?.DataContext is ServerAddress other && other != moving) servers.Move(moving, other);
    }
}
