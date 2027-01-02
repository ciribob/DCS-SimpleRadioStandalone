using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Updates;

namespace SRS.Client.Tests.Updates;

[TestClass]
public class UpdaterCheckerTests
{
    [TestMethod]
    public void OnlyAReleaseForWindowsCanInstallUpdates()
    {
        Assert.IsNull(UpdaterChecker.FindUpdater());

        var updater = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SRS-AutoUpdater.exe");
        File.WriteAllText(updater, "");
        try
        {
            Assert.AreEqual(OperatingSystem.IsWindows() ? updater : null, UpdaterChecker.FindUpdater());
        }
        finally
        {
            File.Delete(updater);
        }
    }
}
