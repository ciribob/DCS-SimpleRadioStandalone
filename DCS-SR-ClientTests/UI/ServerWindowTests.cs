using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Ciribob.DCS.SimpleRadio.Standalone.Server.UI;
using Ciribob.DCS.SimpleRadio.Standalone.Server.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.UI;

/// <summary>The real window of the server.</summary>
[TestClass]
[DoNotParallelize]
public class ServerWindowTests
{
    /// <summary>Every row of the window: its label, what it shows, and which setting it changes. Recorded before the move to
    ///     view models without WPF.</summary>
    [TestMethod]
    public void EveryRowShowsAndSavesAsRecorded()
    {
        var folder = Directory.CreateTempSubdirectory("srs-server-window-");
        var log = new StringBuilder();
        using (var settings = new ServerSettingsStore(Path.Combine(folder.FullName, "server.cfg")))
        using (var server = new SRSServer(settings, folder.FullName))
        {
            WPFThread.Run(() =>
            {
                var window = Open(settings, server).Main;

                var grid = Descendants<Grid>(window).First();
                var cells = grid.Children.Cast<FrameworkElement>().ToLookup(Grid.GetRow);
                foreach (var row in cells.Where(row => row.Key > 0).OrderBy(row => row.Key))
                {
                    var label = row.OfType<Label>().Single().Content;
                    var control = row.Single(cell => cell is not Label);
                    if (control is Button button)
                        for (var i = 0; i < 2; i++)
                        {
                            var before = button.Content;
                            var changed = Changed(settings, () => Click(button));
                            log.AppendLine($"{label}: {before} -> {button.Content}, {changed}");
                        }
                    else if (control is TextBox text)
                        log.AppendLine($"{label}: '{text.Text}', enabled {text.IsEnabled}, " + Changed(settings, () =>
                            {
                                text.Text = " 1.5, x ";
                                Wait(700);
                            }) + $", then '{text.Text}'");
                    else
                        foreach (var slider in Descendants<Slider>(control))
                            log.AppendLine($"{label}: {slider.Value} of {slider.Minimum} to {slider.Maximum}, " +
                                           Changed(settings, () => slider.Value = 3));
                }

                window.Close();
            });
        }

        folder.Delete(true);
        Golden.AssertText("server-window.txt", log.ToString().ReplaceLineEndings("\n"));
    }

    [TestMethod]
    public void TheListOfClientsOpensOnlyOnce()
    {
        var folder = Directory.CreateTempSubdirectory("srs-server-window-");
        using (var settings = new ServerSettingsStore(Path.Combine(folder.FullName, "server.cfg")))
        using (var server = new SRSServer(settings, folder.FullName))
        {
            WPFThread.Run(() =>
            {
                var windows = Open(settings, server);
                var button = Descendants<Button>(windows.Main)
                    .Single(b => Grid.GetRow(b) == 0 && Grid.GetColumn(b) == 2);
                Click(button);
                var list = windows.Clients;
                Assert.IsTrue(list.IsVisible);
                Click(button);
                Assert.AreSame(list, windows.Clients);
                Assert.AreEqual(1, windows.Main.OwnedWindows.Count);

                list.Close();
                Assert.IsNull(windows.Clients);
                Click(button);
                Assert.IsTrue(windows.Clients.IsVisible);
                windows.Main.Close();
                Assert.IsNull(windows.Clients, "It closes with the main window");
            });
        }

        folder.Delete(true);
    }

    private static string Changed(ServerSettingsStore settings, Action action)
    {
        var before = settings.Current;
        action();
        WPFThread.Pump();
        var now = settings.Current;
        return string.Join("; ", typeof(ServerSettings).GetProperties().Where(p => p.GetMethod is { IsStatic: false })
            .Where(p => !Equals(p.GetValue(before), p.GetValue(now)))
            .Select(p => $"{p.Name} {p.GetValue(before)} -> {p.GetValue(now)}"));
    }

    private static void Click(Button button)
    {
        ((IInvokeProvider)new ButtonAutomationPeer(button)).Invoke();
        WPFThread.Pump();
    }

    private static void Wait(int milliseconds)
    {
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < milliseconds; Thread.Sleep(20))
            WPFThread.Pump();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T found) yield return found;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }

    private static ServerWindows Open(ServerSettingsStore settings, SRSServer server)
    {
        var windows =
            new ServerWindows(new ServerViewModel(server, settings, new ServerDialogs(), new GitHubUpdates()));
        ShowAside(windows.Main);
        return windows;
    }

    private static void ShowAside(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -5000;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Show();
        WPFThread.Pump();
    }
}