using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Core;
using SRS.Client.Desktop;
using SRS.Client.Tests.ViewModels;
using SRS.Client.ViewModels;
using SRS.Settings;
using SRS.Settings.Input;
using SRS.Tests.Support;

namespace SRS.Client.Tests.Desktop;

/// <summary>What both desktop clients do without their windows.</summary>
[TestClass]
public class DesktopTests
{
    [TestMethod]
    public void TheArgumentsAreUnderstoodAsBefore()
    {
        var none = StartArguments.Parse([]);
        Assert.AreEqual(new StartArguments("", null, false, null), none);

        var all = StartArguments.Parse(["-cfg=first", "-host=1.2.3.4:5002", " -cfg=C:\\My SRS\\ ", "-allowMultiple", "-lang:zh"]);
        Assert.AreEqual(new StartArguments("C:\\My SRS\\", "1.2.3.4:5002", true, "zh"), all);
        Assert.AreEqual("D:" + Path.DirectorySeparatorChar, StartArguments.Parse(["-cfg=D:"]).SettingsFolder, "not the current folder of D");
    }

    [TestMethod]
    public void ItSaysWhichSoundDeviceCannotBeUsed() // was known bug #205
    {
        var folder = Directory.CreateTempSubdirectory("srs-desktop-");
        using (var settings = new ClientSettingsStore(folder.FullName + Path.DirectorySeparatorChar))
        {
            var devices = new FakeAudioBackend();
            devices.Unplugged.Add("headset");
            var keys = new DesktopKeys(() => throw new InvalidOperationException(), new ClientSession(settings), new FakeDesktop());
            var audio = new DesktopAudio(devices, keys, settings);

            var error = Assert.ThrowsExactly<SoundDeviceException>(() =>
                audio.StartPreview(new ChosenDevices("headset", null, null)));
            Assert.AreEqual((SoundDeviceKind.Microphone, "headset"), (error.Kind, error.Device));
            audio.StopPreview();
            Assert.IsTrue(devices.Streams.TrueForAll(stream => stream.Closed), "the speakers were open already");

            audio.StartPreview(new ChosenDevices(null, null, null));
            Assert.IsTrue(audio.IsPreviewing);
            audio.StopPreview();
        }

        folder.Delete(true);
    }

    [TestMethod]
    public void AClientOpensItsWindowsAndClosesThem()
    {
        var folder = Directory.CreateTempSubdirectory("srs-desktop-");
        using (var settings = new ClientSettingsStore(folder.FullName + Path.DirectorySeparatorChar))
        {
            var windows = new Windows();
            using (var client = new DesktopClient(ClientFactory.Create(settings), new FakeAudioBackend(),
                       () => throw new InvalidOperationException(), windows, windows, windows))
            {
                client.Start(null);
                client.Main.ToggleRadioOverlayCommand.Execute(null);
                CollectionAssert.AreEqual(new[] { "beta False", "radio overlay" }, windows.Log);
            }

            Assert.IsTrue(windows.AreClosed);
        }

        folder.Delete(true);
    }

    [TestMethod]
    public void WindowsFromAScreenThatIsGoneComeBack()
    {
        var settings = new MemorySettings<AppSettings>(new AppSettings
            { ClientX = 10, ClientY = 20, RadioX = 5000, RadioY = 20, AWACSX = 30, AWACSY = -5000 });
        bool OnScreen(double x, double y) => x is >= -100 and < 2000 && y is >= 0 and < 1000;

        Assert.AreEqual("radio overlay, AWACS overlay", string.Join(", ", SavedPlaces.Check(settings, OnScreen, -100, 0)));
        var now = settings.Current;
        Assert.AreEqual((10.0, 20.0, 0.0, 100.0, 0.0, 100.0),
            (now.ClientX, now.ClientY, now.RadioX, now.RadioY, now.AWACSX, now.AWACSY));

        settings.Update(s => s with { ClientX = 9999, DisableWindowVisibilityCheck = true });
        Assert.IsEmpty(SavedPlaces.Check(settings, OnScreen, 0, 0));
        Assert.AreEqual(9999, settings.Current.ClientX, "the user doesn't want that");
    }

    private sealed class Windows : MainViewModelTests.MainDesktop, IDesktopWindows
    {
        public bool AreClosed { get; private set; }

        public void Press(InputBinding key)
        {
        }

        public void CloseAll()
        {
            AreClosed = true;
        }
    }
}
