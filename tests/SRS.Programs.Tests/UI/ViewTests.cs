using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio;
using SRS.Client.Core;
using SRS.Client.Desktop;
using SRS.Client.Net;
using SRS.Client.ViewModels;
using SRS.Client.ViewModels.Overlays;
using SRS.Client.WPF;
using SRS.Client.WPF.UI;
using SRS.Client.WPF.UI.ClientWindow;
using SRS.Client.WPF.UI.ClientWindow.AWACSRadioOverlayWindow;
using SRS.Client.WPF.UI.ClientWindow.AWACSRadioOverlayWindow.InstructorMode;
using SRS.Client.WPF.UI.ClientWindow.ClientList;
using SRS.Client.WPF.UI.ClientWindow.Favourites;
using SRS.Client.WPF.UI.ClientWindow.InputSettingsControl;
using SRS.Client.WPF.UI.ClientWindow.RadioOverlayWindow;
using SRS.Client.WPF.UI.ClientWindow.RadioOverlayWindow.PresetChannels;
using SRS.Client.WPF.UI.ClientWindow.ServerSettingsWindow;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.Presets;
using SRS.Radios.State;
using SRS.Settings;
using SRS.Settings.Input;
using SRS.Tests.Support;
using SettingsPage = SRS.Client.WPF.UI.ClientWindow.ClientSettingsControl.ClientSettings;

namespace SRS.Programs.Tests.UI;

/// <summary>The real views with the real view models.</summary>
[TestClass]
[DoNotParallelize]
public class ViewTests
{
    private static ClientSession Session => TestClient.Session;

    [TestMethod]
    public void EveryBindingFindsItsProperty()
    {
        const string Other = "view------------------";
        var folder = Directory.CreateTempSubdirectory("srs-views-");
        var errors = new StringWriter();
        var listener = new TextWriterTraceListener(errors);
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
        try
        {
            File.WriteAllLines(Path.Combine(folder.FullName, "FavouriteServers.csv"), ["One,1.1.1.1,True,"]);
            Session.Clients[Other] = new RemoteClient { ClientGuid = Other, Name = "Anna", Coalition = 2 };
            RunOnUIThread(() =>
            {
                Show(new Window
                {
                    Content = new FavouriteServersView
                    {
                        DataContext = new FavouriteServersViewModel(new CsvFavouriteServerStore(folder.FullName),
                            TestClient.Settings, new Dialogs())
                    }
                });
                Show(new Window { Content = new PresetChannelsView { DataContext = Presets() } });
                Show(new Window
                    { Content = new InstructorModeView { DataContext = new InstructorModeViewModel(Session, 1) } });
                Session.Player.Change(r => r.LastUpdate = MonotonicClock.Ticks);
                Show(new RadioOverlayWindow(Session, new FakeDesktop()));
                Show(new AWACSOverlayWindow(Session, new FakeDesktop()));
                Show(new RadioCapabilities(Session));
                Show(new ClientListWindow(Session));
                Show(new ServerSettingsWindow(Session));
                var desktop = new FakeDesktop();
                Show(new Window
                {
                    Content = new SettingsPage
                        { DataContext = new SettingsViewModel(TestClient.Settings, new RadioSounds(), desktop, desktop) }
                });
                Show(new Window
                {
                    Content = new InputSettings
                        { DataContext = new KeysViewModel(TestClient.Settings, new FakeKeys(), desktop) }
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
            "../../../src/SRS.Client.WPF/UI/ClientWindow/MainWindow.xaml"));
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
            TestClient.Settings.Update(s => s with { LastPresetsFolder = folder.FullName });
            Session.Player.Change(r => r.radios[1] = new Radio { name = "ARC-210", modulation = Modulation.AM });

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
                        Session.Presets[0].Load(1e6, 400e6);
                        Session.Presets[0].Selected = Session.Presets[0].Channels[chosen];
                    }).Wait();
                    presets.Refresh();
                    Pump();
                    Assert.AreEqual(3, list.Items.Count);
                    Assert.AreSame(presets.Channels[chosen], list.SelectedItem, $"Load {i}");
                    Assert.AreSame(presets.Channels[chosen], presets.SelectedPresetChannel, $"Load {i}");
                }

                list.SelectedIndex = 0; // the user
                Assert.AreSame(presets.Channels[0], presets.SelectedPresetChannel);

                Task.Run(Session.Presets[0].Clear).Wait();
                presets.Refresh();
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
    public void AFrequencyClickedTooEarlyCanBeTypedInLater() // was known bug #191
    {
        WPFThread.Run(() =>
        {
            Session.Player.Change(r => r.Reset());
            var overlay = new AWACSOverlayWindow(Session, new FakeDesktop()) { ShowActivated = false, ShowInTaskbar = false, Left = -5000 };
            overlay.Show();
            var group = (FrameworkElement)overlay.FindName("radio1");
            var box = (TextBox)group.FindName("RadioFrequency");
            System.Windows.Input.FocusManager.SetFocusedElement(overlay, box);
            Assert.IsFalse(box.IsFocused, "there is nothing to type into");

            Session.Player.IsConnected = true;
            Session.Player.Change(r => r.radios[1] = new Radio
                { name = "UHF", modulation = Modulation.AM, freq = 251e6, freqMode = Radio.FreqMode.OVERLAY });
            Session.Player.Change(r => r.LastUpdate = MonotonicClock.Ticks);
            overlay.Refresh();
            System.Windows.Input.FocusManager.SetFocusedElement(overlay, box);
            box.Text = "26";
            overlay.Refresh();
            Assert.AreEqual("26", box.Text);
            overlay.Close();
            Session.Player.IsConnected = false;
        });
    }

    [TestMethod]
    public void AKeyOpensTheOverlayAndResettingClosesIt() // was known bug #109 and #116
    {
        TestClient.App.Update(s => s with { RadioX = -5000, RadioWidth = 400, RadioHeight = 800 });
        WPFThread.Run(() =>
        {
            var windows = new ClientWindows(null, TestClient.Session, new FakeDesktop());
            Task.Run(() => windows.Press(InputBinding.OverlayToggle)).Wait();
            Pump();
            var overlay = Application.Current.Windows.OfType<RadioOverlayWindow>().Single();
            Assert.IsTrue(overlay.IsVisible);
            windows.ResetRadioOverlay();
            Assert.IsFalse(overlay.IsVisible);
            windows.CloseAll();
        });
        var settings = TestClient.App.Current;
        Assert.AreEqual((300, 300, 122, 270),
            (settings.RadioX, settings.RadioY, settings.RadioWidth, settings.RadioHeight));
    }

    [TestMethod]
    public void TheOverlayIsAsWideWithAnyNumberOfRadios() // was known bug #183 and #211
    {
        TestClient.App.Update(s => s with { RadioX = -5000, RadioWidth = 204, RadioHeight = 426 }); // small enough for the screen of the build server
        WPFThread.Run(() =>
        {
            var high = 0.0;
            foreach (var radios in new[] { 3, 5, 5, 3, 5, 3 })
            {
                SetRadios(radios);
                var overlay = new RadioOverlayWindow(Session, new FakeDesktop());
                Show(overlay, false);
                Check(overlay, radios);

                // and while it is open
                SetRadios(8 - radios);
                overlay.Refresh();
                Pump();
                Check(overlay, 8 - radios);
                overlay.Close();
            }

            void Check(Window overlay, int radios)
            {
                Assert.AreEqual(204, overlay.ActualWidth, 0.01, $"{radios} radios");
                if (radios == 3) Assert.AreEqual(426, overlay.ActualHeight, 0.01);
                else if (high == 0) high = overlay.ActualHeight;
                else Assert.AreEqual(high, overlay.ActualHeight, 0.01);
            }
        });
        Assert.AreEqual((204.0, 426.0), (TestClient.App.Current.RadioWidth, TestClient.App.Current.RadioHeight));
        TestClient.App.Update(s => s with { RadioWidth = 122, RadioHeight = 270 });

        void SetRadios(int count)
        {
            Session.Player.Change(r => r.Reset());
            Session.Player.Change(r => r.LastUpdate = MonotonicClock.Ticks);
            for (var i = 1; i <= count; i++)
                Session.Player.Change(r => r.radios[i] = new Radio { name = $"R{i}", modulation = Modulation.AM, freq = 251e6 });
        }
    }

    [TestMethod]
    public void ATabThatGoesAwayIsNotLeftOpen() // was known bug #115
    {
        WPFThread.Run(() =>
        {
            Session.Player.Change(r => r.LastUpdate = MonotonicClock.Ticks);
            Session.Player.Change(r => r.radios[1] = new Radio
                { name = "R1", modulation = Modulation.AM, freqMode = Radio.FreqMode.OVERLAY });
            var radio = new OverlayRadioViewModel(Session, 1, new ClientWords(), new FakeDesktop());
            var view = new Client.WPF.UI.ClientWindow.RadioOverlayWindow.RadioControlGroup { DataContext = radio };
            var window = new Window { Content = view };
            Show(window, false);
            var tabs = (TabControl)view.FindName("TabControl");
            tabs.SelectedItem = view.FindName("ChannelTab");
            Pump();
            Assert.AreEqual(2, tabs.SelectedIndex);
            Session.Player.Change(r => r.radios[1].modulation = Modulation.DISABLED);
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
            var actions = new DesktopKeys(() => throw new InvalidOperationException(), Session, new FakeDesktop()).Actions;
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
                var page = new SettingsViewModel(settings, new RadioSounds(), desktop, desktop);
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
        return new PresetChannelsViewModel(Session, 1, new Dialogs());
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