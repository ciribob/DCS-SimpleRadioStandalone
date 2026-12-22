using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Server.Properties;
using Ciribob.DCS.SimpleRadio.Standalone.Server.ViewModels;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Server.UI;

public sealed class ServerDialogs : IServerDialogs
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public Task ShowStartFailedAsync(string reason, int port)
    {
        MessageBox.Show($"{reason} ({port})", Resources.TitleServer, MessageBoxButton.OK, MessageBoxImage.Error);
        return Task.CompletedTask;
    }

    public Task<bool> AskToKickAsync(string player)
    {
        return Ask("Kick Confirmation", $"Are you sure you want to Kick {player}?");
    }

    public Task<bool> AskToBanAsync(string player)
    {
        return Ask("Ban Confirmation", $"Are you sure you want to Ban {player}?");
    }

    public Task<UpdateAnswer> AskToUpdateAsync(Update update)
    {
        var answer = MessageBox.Show(
            $"{Resources.MsgBoxUpdate1} {update.Branch} {Resources.MsgBoxUpdate2} {update.Branch} {Resources.MsgBoxUpdate3}\n\n{Resources.MsgBoxUpdate4}",
            Resources.MsgBoxUpdateTitle, MessageBoxButton.YesNoCancel, MessageBoxImage.Information);
        return Task.FromResult(answer switch
        {
            MessageBoxResult.Yes => UpdateAnswer.Install,
            MessageBoxResult.No => UpdateAnswer.ShowPage,
            _ => UpdateAnswer.Later
        });
    }

    public Task ShowUpdateFailedAsync()
    {
        MessageBox.Show(Resources.MsgBoxUpdateFailed, Resources.MsgBoxUpdateFailedTitle, MessageBoxButton.OK,
            MessageBoxImage.Information);
        return Task.CompletedTask;
    }

    public void Open(string page)
    {
        try
        {
            Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, $"Could not open {page}");
        }
    }

    private static Task<bool> Ask(string title, string text)
    {
        return Task.FromResult(MessageBox.Show(text, title, MessageBoxButton.YesNo) == MessageBoxResult.Yes);
    }
}