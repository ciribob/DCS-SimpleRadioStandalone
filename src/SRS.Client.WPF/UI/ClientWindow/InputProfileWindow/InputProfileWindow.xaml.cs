using System;
using System.Windows;
using MahApps.Metro.Controls;
using SRS.Settings;
using SRS.Texts;

namespace SRS.Client.WPF.UI.ClientWindow.InputProfileWindow;

/// <summary>Asks for the name of a profile. ShowDialog is true when there is one.</summary>
public partial class InputProfileWindow : MetroWindow
{
    private readonly Func<string, bool> _isTaken;

    /// <param name="renaming">The name now, or null for a new profile.</param>
    public InputProfileWindow(string renaming, Func<string, bool> isTaken)
    {
        InitializeComponent();
        _isTaken = isTaken;
        if (renaming == null) return;

        ProfileName.Text = renaming;
        CreateRename.Content = ClientTexts.ProfileNameRename;
    }

    public string ChosenName { get; private set; }

    private void CreateOrRename_Click(object sender, RoutedEventArgs e)
    {
        var name = ProfileStore.CleanName(ProfileName.Text);
        if (_isTaken(name))
        {
            MessageBox.Show(this, string.Format(ClientTexts.ProfileNameTaken, name),
                ClientTexts.MsgBoxError, MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        ChosenName = name;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}