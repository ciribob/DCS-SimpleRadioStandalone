using System;
using System.Windows;
using System.Windows.Controls;

namespace Ciribob.DCS.SimpleRadio.Standalone.Server.UI.MainWindow;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
    }

    /// <summary>The user wants to see the list of clients.</summary>
    public event Action ClientsWanted;

    private void ShowClients(object sender, RoutedEventArgs e)
    {
        ClientsWanted?.Invoke();
    }
}