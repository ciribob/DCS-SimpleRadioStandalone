using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.Favourites;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.AwacsRadioOverlayWindow;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.InputSettingsControl;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.AwacsRadioOverlayWindow.InstructorMode;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ClientList;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.Favourites;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow.PresetChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ServerSettingsWindow;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SettingsPage = Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ClientSettingsControl.ClientSettings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.UI;

/// <summary>The real views with the real view models.</summary>
[TestClass]
[DoNotParallelize]
public class ViewTests
{
    private static ClientSession Session => CurrentClient.Session;

    [TestMethod]
    public void EveryBindingFindsItsProperty()
    {
        var folder = Directory.CreateTempSubdirectory("srs-views-");
        var errors = new StringWriter();
        var listener = new TextWriterTraceListener(errors);
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
        try
        {
            File.WriteAllLines(Path.Combine(folder.FullName, "FavouriteServers.csv"), ["One,1.1.1.1,True,"]);
            Session.Clients["view"] = new SRClientBase { ClientGuid = "view", Name = "Anna", Coalition = 2 };
            RunOnUIThread(() =>
            {
                Show(new Window
                {
                    Content = new FavouriteServersView
                    {
                        DataContext = new FavouriteServersViewModel(new CsvFavouriteServerStore(folder.FullName),
                            ClientSettingsStore.Instance, new Dialogs())
                    }
                });
                Show(new Window { Content = new PresetChannelsView { DataContext = Presets() } });
                Show(new Window
                    { Content = new InstructorModeView { DataContext = new InstructorModeViewModel(Session, 1) } });
                Session.Player.Radios.LastUpdate = MonotonicClock.Ticks;
                Show(new RadioOverlayWindow());
                Show(new AwaRadioOverlayWindow());
                Show(new RadioCapabilities());
                Show(new ClientListWindow());
                Show(new ServerSettingsWindow());
                var desktop = new FakeDesktop();
                Show(new Window
                {
                    Content = new SettingsPage
                        { DataContext = new SettingsViewModel(ClientSettingsStore.Instance, desktop, desktop) }
                });
                Show(new Window
                {
                    Content = new InputSettings
                        { DataContext = new KeysViewModel(ClientSettingsStore.Instance, new FakeKeys(), desktop) }
                });
                Assert.AreEqual("", string.Join(", ", desktop.Log), "Showing the pages changes nothing");
            });
        }
        finally
        {
            PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
            Session.Clients.Clear();
            folder.Delete(true);
        }

        Assert.AreEqual("", errors.ToString());
    }

    /// <summary>The main window looks for updates and needs the whole program, so its bindings are only read.</summary>
    [TestMethod]
    public void EveryBindingOfTheMainWindowHasAProperty()
    {
        var xaml = File.ReadAllText(Path.Combine(ThisFolder(),
            "../../DCS-SR-Client/UI/ClientWindow/MainWindow.xaml"));
        var bindings = Regex.Matches(xaml, """\{Binding (?:Path=)?([\w.]+)([^"]*)"|<Binding Path="([\w.]+)()""")
            .Where(m => !m.Groups[2].Value.Contains("Source="))
            .Select(m => m.Groups[1].Value + m.Groups[3].Value).Distinct().ToList();
        Assert.IsGreaterThan(25, bindings.Count);
        foreach (var binding in bindings)
            Assert.IsNotNull(binding.Split('.').Aggregate(typeof(MainViewModel),
                (type, name) => type?.GetProperty(name)?.PropertyType), binding);
    }

    /// <summary>Presets are loaded and chosen on the thread that hears from the game.</summary>
    [TestMethod]
    public void AChannelChosenWhileLoadingIsShown() // was known bug #103
    {
        var folder = Directory.CreateTempSubdirectory("srs-presets-");
        try
        {
            File.WriteAllLines(Path.Combine(folder.FullName, "arc210.txt"),
                ["Tower|251.0", "Ground|252.0", "Guard|243.0"]);
            ClientSettingsStore.Instance.Update(s => s with { LastPresetsFolder = folder.FullName });
            Session.Player.Radios.radios[1] = new Radio { name = "ARC-210", modulation = Modulation.AM };

            RunOnUIThread(() =>
            {
                var presets = Presets();
                var view = new PresetChannelsView { DataContext = presets };
                var window = new Window { Content = view };
                Show(window, false);
                var list = (ComboBox)view.FindName("FrequencyDropDown");
                for (var i = 0; i < 20; i++)
                {
                    var chosen = i % 3;
                    Task.Run(() =>
                    {
                        presets.Load(1e6, 400e6);
                        presets.SelectedPresetChannel = presets.Channels[chosen];
                    }).Wait();
                    Pump();
                    Assert.AreEqual(3, list.Items.Count);
                    Assert.AreSame(presets.Channels[chosen], list.SelectedItem, $"Load {i}");
                    Assert.AreSame(presets.Channels[chosen], presets.SelectedPresetChannel, $"Load {i}");
                }

                list.SelectedIndex = 0; // the user
                Assert.AreSame(presets.Channels[0], presets.SelectedPresetChannel);

                Task.Run(presets.Clear).Wait();
                Pump();
                Assert.AreEqual(0, list.Items.Count);
                Assert.IsNull(presets.SelectedPresetChannel);
                window.Close();
            });
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [TestMethod]
    public void AKeyOpensTheOverlayAndResettingClosesIt() // was known bug #109 and #116
    {
        ClientSettingsStore.Instance.Update(s => s with { RadioX = -5000, RadioWidth = 400, RadioHeight = 800 });
        WPFThread.Run(() =>
        {
            var windows = new ClientWindows(null);
            Task.Run(() => windows.Press(InputBinding.OverlayToggle)).Wait();
            Pump();
            var overlay = Application.Current.Windows.OfType<RadioOverlayWindow>().Single();
            Assert.IsTrue(overlay.IsVisible);
            windows.ResetRadioOverlay();
            Assert.IsFalse(overlay.IsVisible);
            windows.CloseAll();
        });
        var settings = ClientSettingsStore.Instance.Current;
        Assert.AreEqual((300, 300, 122, 270),
            (settings.RadioX, settings.RadioY, settings.RadioWidth, settings.RadioHeight));
    }

    [TestMethod]
    public void ATabThatGoesAwayIsNotLeftOpen() // was known bug #115
    {
        WPFThread.Run(() =>
        {
            Session.Player.Radios.LastUpdate = MonotonicClock.Ticks;
            Session.Player.Radios.radios[1] = new Radio
                { name = "R1", modulation = Modulation.AM, freqMode = Radio.FreqMode.OVERLAY };
            var radio = new OverlayRadioViewModel(Session, 1, new OverlayWords());
            var view = new Client.UI.ClientWindow.RadioOverlayWindow.RadioControlGroup { DataContext = radio };
            var window = new Window { Content = view };
            Show(window, false);
            var tabs = (TabControl)view.FindName("TabControl");
            tabs.SelectedItem = view.FindName("ChannelTab");
            Pump();
            Assert.AreEqual(2, tabs.SelectedIndex);
            Session.Player.Radios.radios[1].modulation = Modulation.DISABLED;
            radio.Refresh();
            Pump();
            Assert.AreEqual(0, tabs.SelectedIndex);
            window.Close();
        });
    }

    [TestMethod]
    public void EveryActionCanGetAKey()
    {
        WPFThread.Run(() =>
        {
            var actions = new WindowsInput(new Window(), Session).Actions;
            CollectionAssert.AreEquivalent(Enum.GetValues<InputBinding>(),
                actions.Select(a => a.Binding).Concat(actions.Select(a => a.Modifier)).ToList());
            Assert.IsTrue(actions.All(a => a.Name != "" && a.ModifierName.StartsWith(a.Name)));
        });
    }

    [TestMethod]
    public void TheListOfProfilesKeepsTheSelectedOne()
    {
        var folder = Directory.CreateTempSubdirectory("srs-profiles-");
        using (var settings = new ClientSettingsStore(folder.FullName + Path.DirectorySeparatorChar))
        {
            settings.Profiles.Add("Hornet");
            settings.Profiles.Select("Hornet");
            WPFThread.Run(() =>
            {
                var desktop = new FakeDesktop { Answer = true };
                var page = new SettingsViewModel(settings, desktop, desktop);
                var view = new SettingsPage { DataContext = page };
                var window = new Window { Content = view };
                Show(window, false);
                var list = view.FindName("ControlsProfile") as ComboBox;
                Assert.AreEqual("Hornet", list!.SelectedItem);

                desktop.Names.Enqueue("Viper");
                page.CreateProfileCommand.Execute(null);
                Pump();
                Assert.AreEqual("Hornet", list.SelectedItem);
                Assert.AreEqual(3, list.Items.Count);

                page.DeleteProfileCommand.Execute(null);
                Pump();
                Assert.AreEqual("default", list.SelectedItem);

                Task.Run(() => settings.Profiles.Select("Viper")).Wait(); // the game
                Pump();
                Assert.AreEqual("Viper", list.SelectedItem);
                window.Close();
            });
        }

        folder.Delete(true);
    }

    private static string ThisFolder([CallerFilePath] string file = null)
    {
        return Path.GetDirectoryName(file);
    }

    private static PresetChannelsViewModel Presets()
    {
        return new PresetChannelsViewModel(Session, 1, new FilePresetChannelsStore(Session.Settings), new Dialogs());
    }

    private static void Show(Window window, bool close = true)
    {
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -5000;
        window.Show();
        Pump();
        if (close) window.Close();
    }

    private static void Pump()
    {
        WPFThread.Pump();
    }

    private static void RunOnUIThread(Action action)
    {
        WPFThread.Run(action);
    }
}