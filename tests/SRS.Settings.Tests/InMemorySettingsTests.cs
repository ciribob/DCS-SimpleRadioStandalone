using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Settings;
using SRS.Settings.Input;

namespace SRS.Settings.Tests;

/// <summary>For programs that keep their settings themselves: everything works, and nothing is written.</summary>
[TestClass]
[DoNotParallelize]
public class InMemorySettingsTests
{
    [TestMethod]
    public void NothingIsWritten()
    {
        var folder = Directory.CreateTempSubdirectory("srs-memory-");
        var before = Environment.CurrentDirectory;
        Environment.CurrentDirectory = folder.FullName;
        try
        {
            using (var client = ClientSettingsStore.InMemory())
            using (var server = ServerSettingsStore.InMemory())
            {
                client.Update(s => s with { LastServer = "10.0.0.1" });
                server.Update(s => s with { Port = 6000 });
                client.Profiles.Add("F14");
                client.Profiles.Update(s => s with { RadioSwitchIsPTT = true });
                client.Flush();
                Assert.AreEqual(("10.0.0.1", 6000), (client.Current.LastServer, server.Current.Port));
                Assert.IsNull(server.Folder);
            }

            Assert.IsEmpty(folder.GetFileSystemInfos());
        }
        finally
        {
            Environment.CurrentDirectory = before;
            folder.Delete(true);
        }
    }

    [TestMethod]
    public void ProfilesKeepTheirContent()
    {
        using var store = ClientSettingsStore.InMemory();
        var profiles = store.Profiles;
        profiles.Add("one");
        profiles.Select("one");
        profiles.Update(s => s with { RadioSwitchIsPTT = true });
        profiles.SetBinding(new InputDevice { InputBind = InputBinding.Ptt, DeviceName = "Stick", Button = 3 });

        Assert.IsTrue(profiles.Copy("one", "two"));
        profiles.Rename("two", "three");
        profiles.Remove("one");
        profiles.Select("three");

        CollectionAssert.AreEqual(new[] { "default", "three" }, (System.Collections.ICollection)profiles.Names);
        Assert.IsTrue(profiles.Current.RadioSwitchIsPTT);
        Assert.AreEqual(3, profiles.Bindings[InputBinding.Ptt].Button);
    }
}
