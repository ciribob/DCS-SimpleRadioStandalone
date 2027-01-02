using System;
using System.Diagnostics;
using System.IO;
using Installer;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SRS.Programs.Tests;

/// <summary>Servers that the installer closes for an unattended update start again as they were.</summary>
[TestClass]
public class ClosedServerTests
{
    [TestMethod]
    [DataRow("", "server.cfg")]
    [DataRow("--port=5003 --enableEAM=true", "server.cfg")]
    [DataRow(@"-cfg=C:\srs\two.cfg", @"C:\srs\two.cfg")]
    [DataRow(@"--port=1 --cfg=C:\srs\two.cfg --radioExpansion=true", @"C:\srs\two.cfg")]
    [DataRow(@"--cfg=""C:\my srs\two.cfg"" --port=1", @"C:\my srs\two.cfg")]
    [DataRow(@"""-cfg=C:\my srs\two.cfg"" --port=1", @"C:\my srs\two.cfg")]
    [DataRow(@"""--cfg=C:\my srs\two.cfg""", @"C:\my srs\two.cfg")]
    [DataRow(@"-c C:\srs\two.cfg --port=1", @"C:\srs\two.cfg")]
    [DataRow(@"--port=1 --cfg ""C:\my srs\two.cfg""", @"C:\my srs\two.cfg")]
    [DataRow("--consoleLogs true", "server.cfg")]
    public void TheSettingsFileIsKnown(string arguments, string file)
    {
        Assert.AreEqual(file, ClosedServer.SettingsFile(arguments));
    }

    [TestMethod]
    [DataRow(@"C:\srs\SRS-Server.exe", "")]
    [DataRow(@"C:\srs\SRS-Server.exe -cfg=x", "-cfg=x")]
    [DataRow(@"""C:\my srs\SRS-Server.exe""  -cfg=x --port=1", "-cfg=x --port=1")]
    [DataRow(@"""C:\my srs\SRS-Server.exe""", "")]
    public void TheOptionsAreWhatFollowsTheProgram(string commandLine, string options)
    {
        Assert.AreEqual(options, ClosedServer.WithoutProgram(commandLine));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ItStartsAgainOnlyWithItsSettings(bool settings)
    {
        // a stand-in for a server: writes down how it was started, and waits
        var folder = Directory.CreateTempSubdirectory("srs closed ").FullName;
        var program = Path.Combine(folder, "server.exe");
        var starts = Path.Combine(folder, "starts.txt");
        File.Copy(Environment.GetEnvironmentVariable("ComSpec")!, program);
        if (settings) File.WriteAllText(Path.Combine(folder, "two.cfg"), "");
        try
        {
            using var first = Process.Start(new ProcessStartInfo(program,
                "/d /c \"echo -cfg=two.cfg >>starts.txt & ping -n 3 127.0.0.1 >nul\"") { WorkingDirectory = folder, CreateNoWindow = true })!;
            Assert.IsTrue(Wait(() => Lines() == 1), "started");
            var closed = new ClosedServer(first);
            first.Kill(true);

            closed.Start();
            Assert.AreEqual(settings, Wait(() => Lines() == 2), "started again");
        }
        finally
        {
            Wait(() =>
            {
                try
                {
                    Directory.Delete(folder, true);
                    return true;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return false;
                }
            }, 8000);
        }

        int Lines()
        {
            try
            {
                return File.Exists(starts) ? File.ReadAllLines(starts).Length : 0;
            }
            catch (IOException)
            {
                return -1; // being written
            }
        }
    }

    private static bool Wait(Func<bool> done, int milliseconds = 3000)
    {
        var time = Stopwatch.StartNew();
        while (time.ElapsedMilliseconds < milliseconds)
        {
            if (done()) return true;
            System.Threading.Thread.Sleep(50);
        }

        return false;
    }
}
