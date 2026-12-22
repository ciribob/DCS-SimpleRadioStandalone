using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI;

public sealed class Dialogs : IDialogs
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

    private static MessageBoxResult Show(string title, string text, MessageBoxButton buttons, MessageBoxImage image,
        MessageBoxResult answer)
    {
        return Application.Current.Dispatcher.Invoke(() => MessageBox.Show(text, title, buttons, image, answer));
    }
}