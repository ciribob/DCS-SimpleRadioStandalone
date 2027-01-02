using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Installer;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SRS.Programs.Tests;

/// <summary>What the installer does to files, with a small release in a temporary folder.</summary>
[TestClass]
public class InstallationTests
{
    private static readonly string[] Programs =
        ["Server", "ServerCommandLine-Windows", "ServerCommandLine-Linux", "Client", "ExternalAudio", "Scripts", "Licenses"];

    private readonly List<string> _reported = [];
    private string _folder;
    private Installation _installation;
    private string _release;
    private string _srs;

    [TestInitialize]
    public void Init()
    {
        _folder = Directory.CreateTempSubdirectory("srs-installation-").FullName;
        _release = Path.Combine(_folder, "release");
        _srs = Path.Combine(_folder, "SRS");
        foreach (var program in Programs) Write(Path.Combine(_release, program, "file.txt"), "new");
        foreach (var file in new[] { "Installer.exe", "SRS-AutoUpdater.exe", "Examples.txt", "Readme.txt" })
            Write(Path.Combine(_release, file), "new");
        Write(Path.Combine(_release, "Server", "SRS-Server.exe"), "new");
        Write(Path.Combine(_release, "Scripts", "DCS-SRS", "entry.lua"), "new");
        Write(Path.Combine(_release, "Scripts", "Hooks", "DCS-SRS-hook.lua"), "new");
        _installation = new Installation(_release, _reported.Add);
    }

    [TestCleanup]
    public void Cleanup()
    {
        Directory.Delete(_folder, true);
    }

    [TestMethod]
    public void AnUpdateReplacesTheProgramsAndKeepsWhatIsTheUsers()
    {
        string[] kept = ["Server/server.cfg", "Server/banned.txt", "Client/global.cfg", "Client/F14.cfg", "Client/FavouriteServers.csv",
            "Client/AN-ARC164.txt", "Client/RadioModelsCustom/mine.json", "Client/StationModelsCustom/mine.json"];
        string[] replaced = ["Server/SRS-Server.exe", "Server/file.txt", "SRS-AutoUpdater.exe", "Client/file.txt"];
        string[] gone = ["Client/RadioModels/old.json", "Client/StationModels/old.json", "Client/AudioEffects/Ambient/old.wav", "ExternalAudio/old.dll"];
        foreach (var file in kept.Concat(replaced).Concat(gone)) Write(Path.Combine(_srs, file), "old");

        _installation.InstallProgram(_srs);

        foreach (var file in kept) Assert.AreEqual("old", Read(file), file);
        foreach (var file in replaced) Assert.AreEqual("new", Read(file), file);
        foreach (var file in gone) Assert.IsFalse(File.Exists(Path.Combine(_srs, file)), file);
        Assert.IsNotEmpty(_reported);
    }

    [TestMethod]
    public void SettingsOfVeryOldVersionsMoveToTheirProgram()
    {
        foreach (var file in new[] { "server.cfg", "global.cfg", "awacs-radios-custom.json", "FavouriteServers.csv", "uhf.txt" })
            Write(Path.Combine(_srs, file), "old");

        _installation.InstallProgram(_srs);

        Assert.AreEqual("old", Read("Server/server.cfg"));
        foreach (var file in new[] { "global.cfg", "awacs-radios-custom.json", "FavouriteServers.csv", "uhf.txt" })
            Assert.AreEqual("old", Read("Client/" + file), file);
    }

    [TestMethod]
    public void AnUpdaterThatStillRunsIsReplaced() // was known bug #256
    {
        var updater = Path.Combine(_srs, "SRS-AutoUpdater.exe");
        Write(updater, "old");
        // as Windows does with a running program: it can be renamed, but not written to
        using (new FileStream(updater, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            _installation.InstallProgram(_srs);
            Assert.AreEqual("new", Read("SRS-AutoUpdater.exe"));
            Assert.AreEqual("new", Read("Server/SRS-Server.exe"), "The rest is installed too");
        }
    }

    [TestMethod]
    public void TheScriptsReplaceThoseOfEveryVersion()
    {
        var dcs = Path.Combine(_folder, "Saved Games", "DCS");
        var server = Path.Combine(_folder, "Saved Games", "DCS.server");
        foreach (var profile in new[] { dcs, server }) Write(Path.Combine(profile, "config", "options.lua"), "");
        Directory.CreateDirectory(Path.Combine(_folder, "Saved Games", "DCS.unused"));
        CollectionAssert.AreEqual(new[] { dcs }, Installation.FindValidDCSFolders(Path.Combine(_folder, "Saved Games")));

        Write(Path.Combine(dcs, "Scripts", "Export.lua"),
            "pcall(function() dofile('other.lua') end)\npcall(function() dofile('DCS-SimpleRadioStandalone.lua') end)\n");
        Write(Path.Combine(dcs, "Mods", "Services", "DCS-SRS", "old.lua"), "old");
        _installation.RemoveScripts(Path.Combine(_folder, "Saved Games"));
        _installation.InstallScripts(dcs);

        Assert.AreEqual("pcall(function() dofile('other.lua') end)\n", File.ReadAllText(Path.Combine(dcs, "Scripts", "Export.lua")));
        Assert.IsFalse(File.Exists(Path.Combine(dcs, "Mods", "Services", "DCS-SRS", "old.lua")));
        Assert.AreEqual("new", File.ReadAllText(Path.Combine(dcs, "Mods", "Services", "DCS-SRS", "entry.lua")));
        Assert.AreEqual("new", File.ReadAllText(Path.Combine(dcs, "Scripts", "Hooks", "DCS-SRS-hook.lua")));
    }

    [TestMethod]
    [DataRow(@"-server -restart -path=C:\srs", @"-autoupdate -server -path=C:\srs -restart")]
    [DataRow(@"-server -path=C:\my srs\", @"-autoupdate -server -path=C:\my srs\")]
    [DataRow("-server -path=C:\\my srs\" -restart", @"-autoupdate -server -path=C:\my srs", DisplayName = "A quoted path that ends in \\")]
    [DataRow("-beta", "-autoupdate")]
    public void TheUpdaterPassesItsOptionsOn(string given, string passed)
    {
        // as Windows splits them: a path with spaces is one
        var arguments = given.Split(" -").Select((part, i) => i == 0 ? part : "-" + part);
        if (given.Contains('"')) arguments = ["-server", given["-server ".Length..]];
        Assert.AreEqual(passed, string.Join(" ", UpdateOptions.Parse(arguments).ToArguments()));
    }

    private string Read(string file)
    {
        return File.ReadAllText(Path.Combine(_srs, file));
    }

    private static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}
