using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace SRS.Client.Avalonia;

/// <summary>Tells or asks something. Avalonia has no message box of its own.</summary>
public sealed class MessageWindow : Window
{
    public MessageWindow(string title, string? heading, string? text, params string[] answers)
    {
        Classes.Add("message"); // for the styles
        Title = title;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        MinWidth = 300;
        MaxWidth = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Opened += (_, _) => Activate(); // not every desktop on Linux does that itself

        var content = new StackPanel { Margin = new Thickness(16), Spacing = 12 };
        if (heading != null) content.Children.Add(Text(heading, 15));
        if (text != null) content.Children.Add(Text(text, 12));

        var buttons = new StackPanel
            { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var answer in answers)
        {
            // Enter and Esc close what is only told
            var only = answers.Length == 1;
            var button = new Button { Content = answer, IsCancel = only, IsDefault = only, MinWidth = 80 };
            button.Click += (_, _) =>
            {
                Answer = answer;
                Close();
            };
            buttons.Children.Add(button);
        }

        content.Children.Add(buttons);
        Content = content;
    }

    /// <summary>Null when the user closed the window.</summary>
    public string? Answer { get; private set; }

    private static TextBlock Text(string text, double size)
    {
        return new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
    }
}
