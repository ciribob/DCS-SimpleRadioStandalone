using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using Microsoft.Win32;
using NLog;
using SRS.Client.ViewModels;
using SRS.Texts;
using SRS.Client.WPF.UI.ClientWindow.InputProfileWindow;
using SRS.Client.WPF.UI.ClientWindow.RadioOverlayWindow;
using SRS.Protocol;
using SRS.Updates;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace SRS.Client.WPF.UI;

public sealed class Dialogs : IClientDialogs
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public Task ShowErrorAsync(string title, string text)
    {
        Show(title, text, MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK);
        return Task.CompletedTask;
    }

    public Task<bool> AskAsync(string title, string text)
    {
        return Task.FromResult(Show(title, text, MessageBoxButton.YesNo, MessageBoxImage.Information,
            MessageBoxResult.No) == MessageBoxResult.Yes);
    }

    public void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, $"Could not open {target}");
        }
    }

    public async Task<bool> AskToConnectAsync(string address)
    {
        WindowHelper.BringProcessToFront(Process.GetCurrentProcess());
        var answer = await TaskDialog.ShowDialogAsync(WindowHelper.GetForegroundWindow(), new TaskDialogPage
        {
            Caption = ClientTexts.MsgBoxAutoConnect,
            Heading = ClientTexts.MsgBoxAutoConnect,
            Text = $"{ClientTexts.MsgBoxAutoConnectText} {address}?",
            Icon = TaskDialogIcon.Information,
            Buttons = [TaskDialogButton.Yes, TaskDialogButton.No],
            SizeToContent = true
        });
        return answer == TaskDialogButton.Yes;
    }

    public async Task<bool> AskToSwitchServerAsync(string advertised, string current)
    {
        WindowHelper.BringProcessToFront(Process.GetCurrentProcess());
        var answer = await TaskDialog.ShowDialogAsync(WindowHelper.GetForegroundWindow(), new TaskDialogPage
        {
            Caption = ClientTexts.MsgBoxMismatch,
            Heading = ClientTexts.MsgBoxMismatchText4,
            Text = $"{ClientTexts.MsgBoxMismatchText1} {advertised}\n{ClientTexts.MsgBoxMismatchText2} {current}\n" +
                   ClientTexts.MsgBoxMismatchText3,
            Icon = TaskDialogIcon.Warning,
            Buttons = [TaskDialogButton.Yes, TaskDialogButton.No],
            SizeToContent = true
        });
        return answer == TaskDialogButton.Yes;
    }

    public Task ShowRestartForControlsAsync()
    {
        return ShowRestart(ClientTexts.MsgBoxRestartExpandText);
    }

    public Task ShowRestartForControllersAsync()
    {
        return ShowRestart(ClientTexts.MsgBoxRestartXInputText);
    }

    public Task<bool> AskToRequireAdminAsync()
    {
        return Task.FromResult(Show(ClientTexts.MsgBoxAdmin, ClientTexts.MsgBoxAdminText, MessageBoxButton.YesNo,
            MessageBoxImage.Stop, MessageBoxResult.None) == MessageBoxResult.Yes);
    }

    public Task<bool> AskToDeleteProfileAsync(string name)
    {
        return Task.FromResult(Show("Confirmation", $"Are you sure you want to delete {name} ?", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.None) == MessageBoxResult.Yes);
    }

    public Task<string> AskProfileNameAsync(string renaming, Func<string, bool> isTaken)
    {
        var window = new InputProfileWindow(renaming, isTaken)
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = Application.Current.MainWindow
        };
        return Task.FromResult(window.ShowDialog() == true ? window.ChosenName : null);
    }

    public Task SaveFolderAsync()
    {
        var folder = Directory.GetParent(Directory.GetCurrentDirectory());
        Registry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\DCS-SR-Standalone", "SRPathStandalone", folder?.FullName ?? "");
        Show(ClientTexts.MsgBoxSetSRSPath, ClientTexts.MsgBoxSetSRSPathText + folder, MessageBoxButton.OK,
            MessageBoxImage.Information, MessageBoxResult.OK);
        return Task.CompletedTask;
    }

    public Task ShowRescanAsync()
    {
        Show(ClientTexts.MsgBoxRescan, ClientTexts.MsgBoxRescanText, MessageBoxButton.OK, MessageBoxImage.Information,
            MessageBoxResult.OK);
        return Task.CompletedTask;
    }

    public Task ShowInvalidAddressAsync()
    {
        return ShowAsync("Host Name Error", "Invalid IP or Host Name!",
            "Please check the IP address or host name you entered and try again.", TaskDialogIcon.Error);
    }

    public Task ShowIncompatibleServerAsync(string serverVersion)
    {
        return ShowAsync("SRS Server Incompatible",
            "The SRS server you're connecting to is incompatible with this Client.",
            "Make sure to always run the latest version of the SRS Server & Client\n\n" +
            $"Client Version: {SRSVersion.Current}\nServer Version: {serverVersion ?? "unknown"}",
            TaskDialogIcon.Error);
    }

    public Task ShowSameDeviceWarningAsync()
    {
        return ShowAsync("Mic Output and Speaker Output Matching", "Warning!",
            "Mic Output and Speaker Output should not be set to the same device!\n\n" +
            "Mic Output is just for recording and not for use as a sidetone. You will hear yourself with a small delay!\n\n" +
            "Hit disconnect and change Mic Output / Passthrough", TaskDialogIcon.Warning);
    }

    public async Task ShowAudioProblemAsync(SoundProblem problem)
    {
        var privacy = new TaskDialogButton { Text = "OPEN PRIVACY SETTINGS" };
        var discord = new TaskDialogButton { Text = "JOIN DISCORD SERVER" };
        var close = new TaskDialogButton { Text = "CLOSE" };
        var answer = await TaskDialog.ShowDialogAsync(new TaskDialogPage
        {
            Caption = problem.Title,
            Heading = problem.Heading,
            Text = problem.Text,
            Icon = TaskDialogIcon.Error,
            Buttons = problem.IsMicrophone ? [privacy, discord, close] : [discord, close]
        });
        if (answer == privacy) Open("ms-settings:privacy-microphone");
        else if (answer == discord) Open("https://discord.gg/baw7g3t");
    }

    public Task<string> AskFolderAsync(string start)
    {
        using var dialog = new FolderBrowserDialog { SelectedPath = start };
        return Task.FromResult(dialog.ShowDialog() == DialogResult.OK ? dialog.SelectedPath : null);
    }

    public async Task<UpdateAnswer> AskToUpdateAsync(Update update)
    {
        var answer = await TaskDialog.ShowDialogAsync(new TaskDialogPage
        {
            Caption = SRS.Texts.Properties.Resources.MsgBoxUpdateTitle,
            Heading = $"{SRS.Texts.Properties.Resources.MsgBoxUpdate1} {update.Branch} " +
                      $"{SRS.Texts.Properties.Resources.MsgBoxUpdate2} {update.Branch} {SRS.Texts.Properties.Resources.MsgBoxUpdate3}",
            Text = SRS.Texts.Properties.Resources.MsgBoxUpdate4,
            Icon = TaskDialogIcon.Information,
            Buttons = [TaskDialogButton.Yes, TaskDialogButton.No, TaskDialogButton.Cancel]
        });
        if (answer == TaskDialogButton.Yes) return UpdateAnswer.Install;
        return answer == TaskDialogButton.No ? UpdateAnswer.ShowPage : UpdateAnswer.Later;
    }

    public Task ShowUpdateFailedAsync()
    {
        return ShowAsync(SRS.Texts.Properties.Resources.MsgBoxUpdateFailedTitle,
            SRS.Texts.Properties.Resources.MsgBoxUpdateFailed, null, TaskDialogIcon.Warning);
    }

    private static Task ShowRestart(string text)
    {
        Show(ClientTexts.MsgBoxRestart, text, MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK);
        return Task.CompletedTask;
    }

    private static Task ShowAsync(string caption, string heading, string text, TaskDialogIcon icon)
    {
        return TaskDialog.ShowDialogAsync(new TaskDialogPage
        {
            Caption = caption,
            Heading = heading,
            Text = text,
            Icon = icon,
            Buttons = [TaskDialogButton.OK]
        });
    }

    private static MessageBoxResult Show(string title, string text, MessageBoxButton buttons, MessageBoxImage image,
        MessageBoxResult answer)
    {
        return Application.Current.Dispatcher.Invoke(() => MessageBox.Show(text, title, buttons, image, answer));
    }
}