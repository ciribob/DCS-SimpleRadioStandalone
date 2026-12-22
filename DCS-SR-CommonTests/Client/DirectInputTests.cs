using System;
using System.IO;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Client;

[TestClass]
public class DirectInputTests
{
    [TestMethod]
    public void ProfilesKeepTheirKeys()
    {
        // the numbers are in profiles. The client used to show Convert for the up arrow
        Assert.AreEqual("Space", DirectInputKeys.NameOf(57));
        Assert.AreEqual("F11", DirectInputKeys.NameOf(85));
        Assert.AreEqual("Up", DirectInputKeys.NameOf(121));
        Assert.AreEqual("Insert", DirectInputKeys.NameOf(128));
        Assert.AreEqual("999", DirectInputKeys.NameOf(999));
        Assert.IsTrue(DirectInputKeys.IsKeyboard(new InputDevice
            { DeviceName = "Tastatur", InstanceGuid = new Guid("6f1d2b61-d5a0-11cf-bfc7-444553540000") }));
        Assert.IsFalse(DirectInputKeys.IsKeyboard(new InputDevice { DeviceName = "Stick" }));
    }

    /// <summary>Only opens and reads them.</summary>
    [TestMethod]
    public void TheDevicesOfThisComputerCanBeRead()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("DirectInput is only for Windows");

        var settings = new ClientSettings { AllowXInputController = true };
        using var backend = new DirectInputBackend(0, () => settings, Path.GetTempPath());
        var devices = backend.Open();
        try
        {
            Assert.AreEqual(devices.Count, devices.Select(device => device.Id).Distinct().Count());
            foreach (var device in devices)
            {
                Console.WriteLine($"{device.Name}: {string.Join(" ", device.Read())}");
                Assert.AreNotEqual("", device.Name);
            }

            Assert.IsTrue(devices.Any(device => device.Name == "XInputController"));
        }
        finally
        {
            foreach (var device in devices) device.Dispose();
        }
    }
}