using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Microsoft.Win32;
using NLog;
using SRS.Client.ViewModels;
using SRS.Protocol;
using SRS.Texts;
using SRS.Updates;
using Shared = SRS.Texts.Properties.Resources;

namespace SRS.Client.Avalonia;

public sealed class Dialogs : IClientDialogs
{
    private const string Yes = "Yes";
    private const string No = "No";
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    /// <summary>The main window, once it is there.</summary>
    public Window? Owner { get; set; }

    public Task ShowErrorAsync(string title, string text)
    {
        return ShowAsync(title, null, text, "OK");
    }

    public async Task<bool> AskAsync(string title, string text)
    {
        return await ShowAsync(title, null, text, Yes, No) == Yes;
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
        Owner?.Activate();
        return await ShowAsync(ClientTexts.MsgBoxAutoConnect, ClientTexts.MsgBoxAutoConnect,
            $"{ClientTexts.MsgBoxAutoConnectText} {address}?", Yes, No) == Yes;
    }

    public async Task<bool> AskToSwitchServerAsync(string advertised, string current)
    {
        Owner?.Activate();
        return await ShowAsync(ClientTexts.MsgBoxMismatch, ClientTexts.MsgBoxMismatchText4,
            $"{ClientTexts.MsgBoxMismatchText1} {advertised}\n{ClientTexts.MsgBoxMismatchText2} {current}\n" +
            ClientTexts.MsgBoxMismatchText3, Yes, No) == Yes;
    }

    public Task ShowInvalidAddressAsync()
    {
        return ShowAsync("Host Name Error", "Invalid IP or Host Name!",
            "Please check the IP address or host name you entered and try again.", "OK");
    }

    public Task ShowIncompatibleServerAsync(string? serverVersion)
    {
        return ShowAsync("SRS Server Incompatible",
            "The SRS server you're connecting to is incompatible with this Client.",
            "Make sure to always run the latest version of the SRS Server & Client\n\n" +
            $"Client Version: {SRSVersion.Current}\nServer Version: {serverVersion ?? "unknown"}", "OK");
    }

    public Task ShowSameDeviceWarningAsync()
    {
        return ShowAsync("Mic Output and Speaker Output Matching", "Warning!",
            "Mic Output and Speaker Output should not be set to the same device!\n\n" +
            "Mic Output is just for recording and not for use as a sidetone. You will hear yourself with a small delay!\n\n" +
            "Hit disconnect and change Mic Output / Passthrough", "OK");
    }

    public async Task ShowAudioProblemAsync(SoundProblem problem)
    {
        const string privacy = "Privacy settings", discord = "Discord server", close = "Close";
        string[] answers = problem.IsMicrophone && OperatingSystem.IsWindows()
            ? [privacy, discord, close]
            : [discord, close];
        var answer = await ShowAsync(problem.Title, problem.Heading, problem.Text, answers);
        if (answer == privacy) Open("ms-settings:privacy-microphone");
        else if (answer == discord) Open("https://discord.gg/baw7g3t");
    }

    public async Task<string?> AskFolderAsync(string start)
    {
        if (Owner is not { } owner) return null;

        var storage = owner.StorageProvider;
        var chosen = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
            { SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(start) });
        return chosen.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<UpdateAnswer> AskToUpdateAsync(Update update)
    {
        var heading = $"{Shared.MsgBoxUpdate1} {update.Branch} {Shared.MsgBoxUpdate2} {update.Branch} {Shared.MsgBoxUpdate3}";
        if (!update.CanInstall)
            return await ShowAsync(Shared.MsgBoxUpdateTitle, heading, "Open the page to download it?", Yes, No) == Yes
                ? UpdateAnswer.ShowPage
                : UpdateAnswer.Later;

        return await ShowAsync(Shared.MsgBoxUpdateTitle, heading, Shared.MsgBoxUpdate4, Yes, No, "Cancel") switch
        {
            Yes => UpdateAnswer.Install,
            No => UpdateAnswer.ShowPage,
            _ => UpdateAnswer.Later
        };
    }

    public Task ShowUpdateFailedAsync()
    {
        return ShowAsync(Shared.MsgBoxUpdateFailedTitle, Shared.MsgBoxUpdateFailed, null, "OK");
    }

    /// <summary>The user or Windows refused it. This one goes on without.</summary>
    public Task ShowNotAdministratorAsync()
    {
        return ShowAsync("UAC Error", "SRS could not restart with elevated privileges.",
            "Unless you have a very specific need you should disable the Require Admin option in the settings.", "OK");
    }

    public Task ShowRescanAsync()
    {
        return ShowAsync(ClientTexts.MsgBoxRescan, null, ClientTexts.MsgBoxRescanText, "OK");
    }

    public Task ShowRestartForControlsAsync()
    {
        return ShowAsync(ClientTexts.MsgBoxRestart, null, ClientTexts.MsgBoxRestartExpandText, "OK");
    }

    public Task ShowRestartForControllersAsync()
    {
        return ShowAsync(ClientTexts.MsgBoxRestart, null, ClientTexts.MsgBoxRestartXInputText, "OK");
    }

    public Task<bool> AskToRequireAdminAsync()
    {
        return AskAsync(ClientTexts.MsgBoxAdmin, ClientTexts.MsgBoxAdminText);
    }

    public Task<bool> AskToDeleteProfileAsync(string name)
    {
        return AskAsync("Confirmation", $"Are you sure you want to delete {name} ?");
    }

    public async Task<string?> AskProfileNameAsync(string? renaming, Func<string, bool> isTaken)
    {
        if (Owner is not { } owner) return null;

        var window = new ProfileNameWindow(renaming, isTaken);
        await window.ShowDialog(owner);
        return window.ChosenName;
    }

    /// <summary>Only on Windows: the scripts look in its registry.</summary>
    public Task SaveFolderAsync()
    {
        if (!OperatingSystem.IsWindows()) return Task.CompletedTask;

        var folder = Directory.GetParent(Directory.GetCurrentDirectory())?.FullName ?? "";
        Registry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\DCS-SR-Standalone", "SRPathStandalone", folder);
        return ShowAsync(ClientTexts.MsgBoxSetSRSPath, null, ClientTexts.MsgBoxSetSRSPathText + folder, "OK");
    }

    /// <returns>The answer, or null when the user closed the window.</returns>
    private async Task<string?> ShowAsync(string title, string? heading, string? text, params string[] answers)
    {
        var window = new MessageWindow(title, heading, text, answers);
        if (Owner is { IsVisible: true } owner)
        {
            await window.ShowDialog(owner);
            return window.Answer;
        }

        var closed = new TaskCompletionSource();
        window.Closed += (_, _) => closed.SetResult();
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.Show();
        await closed.Task;
        return window.Answer;
    }
}
