using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio;
using SRS.Client.Avalonia;
using SRS.Client.Net;
using SRS.Client.ViewModels;
using SRS.Settings;
using SRS.Programs.Tests.State;
using SRS.Tests.Support;
using SRS.Texts;
using Path = System.IO.Path;

namespace SRS.Programs.Tests.UI;

/// <summary>The pages of the Avalonia client. What they save is tested with their view models.</summary>
[TestClass]
[DoNotParallelize]
public class AvaloniaPagesTests
{
    private readonly FakeDesktop _desktop = new() { Answer = true };
    private DirectoryInfo _folder;
    private ClientSettingsStore _settings;

    [TestInitialize]
    public void Init()
    {
        _folder = Directory.CreateTempSubdirectory("srs-pages-");
        _settings = new ClientSettingsStore(_folder.FullName + Path.DirectorySeparatorChar);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _settings.Dispose();
        _folder.Delete(true);
    }

    [TestMethod]
    public void OpeningTheSettingsPageChangesNothing()
    {
        // beyond the ends of the sliders, between their steps, and not in the lists
        _settings.Update(s => s with
        {
            VOXMinimumTime = 5000, VOXMode = 7, VOXMinimumDb = -33.3, IncomingAudioAGCTarget = 12345, RecordingFormat = "flac"
        });
        _settings.Profiles.Add("other");
        _settings.Profiles.Update(s => s.WithBalance(3, 0.123f) with
        {
            PTTReleaseDelay = 33, PTTStartDelay = 1500, NoiseGainDb = 90, HaveQuickToneVolume = 5, RadioStartSound = "missing.wav"
        });
        var before = Saved();
        ShowSettings((window, page) =>
        {
            Assert.AreEqual(before, Saved(), "it changed settings");
            _settings.Profiles.Select("other");
            AvaloniaThread.Pump();
            _settings.Profiles.Select(ProfileStore.DefaultName);
            AvaloniaThread.Pump();
            Assert.AreEqual("default", page.SelectedProfile);
            Assert.AreEqual(5000, Of<SettingSlider>(window).Single(s => s.Maximum == 2000).Value);
        });
        Assert.AreEqual(before, Saved(), "closing it changed settings");
    }

    [TestMethod]
    public void EveryControlSavesOnlyItsOwnSetting()
    {
        _settings.Profiles.Add("other");
        ShowSettings((window, page) =>
        {
            var settings = typeof(SettingsViewModel).GetProperties()
                .Where(p => p.CanWrite && p.Name != nameof(SettingsViewModel.AvailableProfiles)).ToList();
            var changed = new List<string>();
            foreach (var control in Of<Control>(window).Where(c => c is ToggleSwitch or SettingSlider or ComboBox))
            {
                var before = settings.ToDictionary(p => p, p => p.GetValue(page));
                switch (control)
                {
                    case ToggleSwitch toggle:
                        toggle.IsChecked = !toggle.IsChecked;
                        break;
                    case SettingSlider slider:
                        var inside = slider.GetVisualDescendants().OfType<Slider>().Single();
                        inside.Value = inside.Value == slider.Minimum ? slider.Maximum : slider.Minimum;
                        break;
                    case ComboBox { ItemCount: > 1 } list:
                        list.SelectedIndex = list.SelectedIndex == 0 ? 1 : 0;
                        break;
                    case ComboBox list:
                        Assert.Fail($"{list.Name} has nothing to choose from");
                        break;
                }

                AvaloniaThread.Pump();
                var now = settings.Where(p => !Equals(before[p], p.GetValue(page))).Select(p => p.Name).ToList();
                if (now.Contains(nameof(SettingsViewModel.SelectedProfile)))
                {
                    changed.Add(nameof(SettingsViewModel.SelectedProfile)); // everything in the profile is another
                    continue;
                }

                Assert.HasCount(1, now, $"{control} {control.Name} changed {string.Join(", ", now)}, after {changed.LastOrDefault()}");
                changed.Add(now[0]);
            }

            CollectionAssert.AreEquivalent(settings.Select(p => p.Name).ToList(), changed);
        });
    }

    [TestMethod]
    public void ANewProfileIsSelectedInTheList()
    {
        _desktop.Names.Enqueue("Hornet");
        ShowSettings((window, page) =>
        {
            page.CreateProfileCommand.Execute(null);
            AvaloniaThread.Pump();
            var list = Of<ComboBox>(window).Single(c => c.Name == "Profiles");
            CollectionAssert.AreEqual(page.AvailableProfiles.ToList(), list.Items.ToList());
            Assert.AreEqual(page.SelectedProfile, list.SelectedItem);
        });
    }

    [TestMethod]
    public void AProfileNameThatIsTakenIsNotAccepted()
    {
        AvaloniaThread.Run(() =>
        {
            var window = new ProfileNameWindow("Hornet", name => name == "Viper") { ShowActivated = false };
            window.Show();
            AvaloniaThread.Pump();
            var name = Of<TextBox>(window).Single();
            var ok = Of<Button>(window).Single(b => b.Name == "Ok");
            Assert.AreEqual("Hornet", name.Text);

            name.Text = "Viper";
            ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AvaloniaThread.Pump();
            Assert.IsTrue(window.IsVisible);
            Assert.IsTrue(Of<TextBlock>(window).Single(t => t.Name == "Problem").IsVisible);
            Assert.IsNull(window.ChosenName);

            name.Text = " Tom/cat ";
            ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AvaloniaThread.Pump();
            Assert.IsFalse(window.IsVisible);
            Assert.AreEqual("Tomcat", window.ChosenName);
        });
    }

    [TestMethod]
    public void FavouritesCanBeChangedInTheList()
    {
        var store = new CsvFavouriteServerStore(_folder.FullName);
        store.SaveToStore([new ServerAddress("One", "1.1.1.1:5002", null, true), new ServerAddress("Two", "2.2.2.2:5002", "blue", false)]);
        var servers = new FavouriteServersViewModel(store, _settings, _desktop);
        Show(() => new FavouritesPage { DataContext = servers }, window =>
        {
            var rows = Of<ListBoxItem>(window, true).ToList();
            Assert.HasCount(2, rows);
            Assert.IsNull(store.LoadFromStore().First().EAMCoalitionPassword);

            var name = rows[1].GetVisualDescendants().OfType<TextBox>().First();
            name.Focus();
            AvaloniaThread.Pump();
            Assert.AreEqual(servers.Addresses[1], servers.Selected, "the row of the box that is used isn't selected");
            name.Text = "Second";
            Assert.AreEqual("Two", servers.Addresses[1].Name, "saved while typing");
            rows[0].GetVisualDescendants().OfType<TextBox>().First().Focus();
            AvaloniaThread.Pump();
            Assert.AreEqual("Second", store.LoadFromStore().ElementAt(1).Name);

            var flag = rows[1].GetVisualDescendants().OfType<Button>().Single();
            flag.Command.Execute(flag.CommandParameter);
            Assert.IsTrue(store.LoadFromStore().ElementAt(1).IsDefault);
        });
        Assert.IsNull(store.LoadFromStore().First().EAMCoalitionPassword);
    }

    [TestMethod]
    public void EveryLinkOfTheHelpPageIsAnAddress()
    {
        Show(() => new HelpPage(), window =>
        {
            var links = Of<Button>(window, true).Where(b => b.Classes.Contains("link")).Select(b => b.Tag as string).ToList();
            Assert.IsGreaterThan(4, links.Count);
            foreach (var link in links) Assert.AreEqual("https", new Uri(link).Scheme);
        });
    }

    private void ShowSettings(Action<Window, SettingsViewModel> test)
    {
        SettingsViewModel page = null;
        Show(() => new SettingsPage { DataContext = page = new SettingsViewModel(_settings, new RadioSounds(), _desktop, _desktop) },
            window => test(window, page));
    }

    private static void Show(Func<Control> page, Action<Window> test)
    {
        AvaloniaThread.Run(() =>
        {
            var window = new Window { Classes = { "main" }, Width = 600, Height = 700, ShowActivated = false, Content = page() };
            window.Show();
            AvaloniaThread.Pump();
            try
            {
                test(window);
            }
            finally
            {
                window.Close();
                AvaloniaThread.Pump();
            }
        });
    }

    private static IEnumerable<T> Of<T>(Control window, bool visual = false)
    {
        return visual ? window.GetVisualDescendants().OfType<T>() : window.GetLogicalDescendants().OfType<T>();
    }

    private string Saved()
    {
        return JsonSerializer.Serialize(_settings.Current) + JsonSerializer.Serialize(AppSettings.In(_settings).Current) +
               JsonSerializer.Serialize(_settings.Profiles.Current) + _settings.Profiles.Current.Balance(3);
    }

    [TestMethod]
    public void TheClientListShowsAndMutes()
    {
        var session = TestClient.Session;
        try
        {
            session.Clients["a"] = new RemoteClient { ClientGuid = "a", Name = "Anna", Coalition = 2, AllowRecord = true };
            session.Clients["b"] = new RemoteClient { ClientGuid = "b", Name = "Ben", Coalition = 1 };
            AvaloniaThread.Run(() =>
            {
                var window = new ClientListWindow(session) { ShowActivated = false };
                window.Show();
                AvaloniaThread.Pump();
                Assert.AreEqual("Anna,R,,Ben,-,", string.Join(",", Of<ListBoxItem>(window)
                    .SelectMany(row => Of<TextBlock>(row).Where(t => t.FindAncestorOfType<Button>() == null)).Select(t => t.Text)));
                CollectionAssert.AreEqual(new[] { Brushes.Blue, Brushes.Red },
                    Of<Ellipse>(window).Select(side => side.Fill).ToList());

                Of<Button>(Of<ListBoxItem>(window).First()).Single().Command!.Execute(null);
                AvaloniaThread.Pump();
                Assert.IsTrue(session.Clients["a"].Muted);
                Assert.IsTrue(Of<TextBlock>(window).Any(t => t.Text == "Muted"));
                window.Close();
            });
        }
        finally
        {
            session.Clients.Clear();
        }
    }

    [TestMethod]
    public void TheServerSettingsAreShown()
    {
        AvaloniaThread.Run(() =>
        {
            var window = new ServerSettingsWindow(TestClient.Session) { ShowActivated = false };
            window.Show();
            AvaloniaThread.Pump();
            var values = Of<HeaderedContentControl>(window).Where(row => row.Classes.Contains("value")).ToList();
            Assert.HasCount(17, values);
            foreach (var row in values.Where(row => row.Header as string != ClientTexts.SrvServerVersion))
                Assert.AreNotEqual("", $"{row.Content}", $"{row.Header}");
            window.Close();
        });
    }
}
