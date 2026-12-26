using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SRS.Settings;
using SRS.Texts;

namespace SRS.Client.Avalonia;

/// <summary>Asks for the name of a profile.</summary>
public sealed class ProfileNameWindow : Window
{
    /// <param name="renaming">The name now, or null for a new profile.</param>
    public ProfileNameWindow(string? renaming, Func<string, bool> isTaken)
    {
        Classes.Add("message"); // for the styles
        Title = "";
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        MinWidth = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var name = new TextBox { Text = renaming, Name = "ProfileName" };
        var problem = new TextBlock { IsVisible = false, MaxWidth = 280, Name = "Problem", TextWrapping = TextWrapping.Wrap };
        var ok = new Button { Content = renaming == null ? ClientTexts.ProfileNameCreate : ClientTexts.ProfileNameRename, IsDefault = true, MinWidth = 80, Name = "Ok" };
        var cancel = new Button { Content = ClientTexts.ProfileNameCancel, IsCancel = true, MinWidth = 80 };
        ok.Click += (_, _) =>
        {
            var clean = ProfileStore.CleanName(name.Text ?? "");
            if (isTaken(clean))
            {
                problem.Text = string.Format(ClientTexts.ProfileNameTaken, clean);
                problem.IsVisible = true;
                return;
            }

            ChosenName = clean;
            Close();
        };
        cancel.Click += (_, _) => Close();
        Opened += (_, _) =>
        {
            Activate(); // not every desktop on Linux does that itself
            name.Focus();
        };

        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 12,
            Children =
            {
                new TextBlock { Text = ClientTexts.ProfileNameEnter }, name, problem,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { ok, cancel }
                }
            }
        };
    }

    /// <summary>Null when the user changed their mind.</summary>
    public string? ChosenName { get; private set; }
}
