using System;
using System.Windows;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using MahApps.Metro.Controls;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.InputProfileWindow;

/// <summary>
///     Interaction logic for InputProfileWindow.xaml
/// </summary>
public partial class InputProfileWindow : MetroWindow
{
    public delegate void CreateProfileCallback(string profileName);

    private readonly CreateProfileCallback _callback;
    private readonly string _currentName;


    public InputProfileWindow(CreateProfileCallback callback, bool rename = false, string initialText = "")
    {
        InitializeComponent();
        _callback = callback;
        if (rename)
        {
            _currentName = initialText;
            ProfileName.Text = initialText;
            CreateRename.Content = "Rename";
        }
    }

    private void CreateOrRename_Click(object sender, RoutedEventArgs e)
    {
        var name = ProfileSettingsStore.CleanProfileName(ProfileName.Text);

        // renaming may keep the name or change only its case
        if (!name.Equals(_currentName, StringComparison.OrdinalIgnoreCase)
            && GlobalSettingsStore.Instance.ProfileSettingsStore.ProfileExists(name))
        {
            MessageBox.Show(this, $"There is already a profile called {name}. Please choose another name.",
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        _callback(name);
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}