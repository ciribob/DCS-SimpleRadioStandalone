using System.Diagnostics;
using System.Windows.Forms;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio;

internal static class AudioErrorDialogs
{
    private const string PrivacySettings = "ms-settings:privacy-microphone";
    private const string Discord = "https://discord.gg/baw7g3t";

    public static void ShowInput()
    {
        Show("Audio Input Error", "Problem initialising Audio Input!",
            "If you are using Windows 10 or above, this could be caused by your privacy settings (make sure to allow apps to access your microphone)." +
            "\nAlternatively, try a different Input device and please post your client log to the support Discord server.",
            new TaskDialogButton { Text = "OPEN PRIVACY SETTINGS", Tag = PrivacySettings },
            new TaskDialogButton { Text = "JOIN DISCORD SERVER", Tag = Discord });
    }

    public static void ShowOutput(string message)
    {
        Show("Audio Output Error", message,
            "Try a different output device and please post your client log to the support Discord server.",
            new TaskDialogButton { Text = "JOIN DISCORD SERVER", Tag = Discord });
    }

    private static void Show(string caption, string heading, string text, params TaskDialogButton[] links)
    {
        var chosen = TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = caption,
            Heading = heading,
            Text = text,
            Icon = TaskDialogIcon.Error,
            Buttons = [.. links, new TaskDialogButton { Text = "CLOSE" }]
        });

        if (chosen.Tag is string link) Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
    }
}