using System;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Adapters.DCS;
using SRS.Audio;
using SRS.Audio.Devices;
using SRS.Audio.Devices.MiniAudio;
using SRS.Audio.Devices.Wasapi;
using SRS.Client.Core;
using SRS.Client.Desktop;
using SRS.Client.Net;
using SRS.Client.ViewModels;
using SRS.Input;
using SRS.Input.DirectInput;
using SRS.Input.Linux;
using SRS.Protocol;
using SRS.Radios.State;
using SRS.Server.Core;
using SRS.Server.ViewModels;
using SRS.Settings;
using SRS.Tests.Support;
using SRS.Updates;

namespace SRS.Client.Tests.Architecture;

/// <summary>Keeps the libraries as independent as docs/architecture/modernisation-plan.md wants them.</summary>
[TestClass]
public class DependencyTests
{
    private static readonly Type[] Libraries =
    [
        typeof(UDPVoicePacket), typeof(ClientSettingsStore), typeof(IClientAudioContext), typeof(IAudioBackend),
        typeof(WasapiBackend), typeof(MiniAudioBackend), typeof(IInputDevice), typeof(DirectInputBackend),
        typeof(LinuxInputBackend),
        typeof(PlayerState),
        typeof(ServerConnection), typeof(ClientSession), typeof(ClientListViewModel), typeof(SRSServer),
        typeof(ServerViewModel),
        typeof(GitHubUpdates)
    ];

    [TestMethod]
    public void TheProtocolDependsOnNothing()
    {
        AssertDependsOnlyOn(typeof(NetworkMessage), "SRS.Protocol");
    }

    [TestMethod]
    public void SettingsDependOnlyOnTheProtocol()
    {
        AssertDependsOnlyOn(typeof(ServerSettings), "SRS.Settings", "SRS.Protocol", "NLog");
    }

    [TestMethod]
    public void AudioDoesNotDependOnNetworkingOrDevices()
    {
        AssertDependsOnlyOn(typeof(IClientAudioContext), "SRS.Audio", "SRS.Protocol", "NLog",
            "NAudio.Core",
            "Concentus", "Concentus.Oggfile", "OggVorbisEncoder");
    }

    [TestMethod]
    public void OnlyTheWindowsDevicesKnowWindows()
    {
        AssertDependsOnlyOn(typeof(IAudioBackend), "SRS.Audio.Devices", "NAudio.Core", "NLog");
        AssertDependsOnlyOn(typeof(WasapiBackend), "SRS.Audio.Devices.Wasapi", "SRS.Audio.Devices",
            "NAudio.Core", "NAudio.Wasapi", "NLog");
        AssertDependsOnlyOn(typeof(MiniAudioBackend), "SRS.Audio.Devices.MiniAudio", "SRS.Audio.Devices", "NAudio.Core",
            "NLog");
    }

    [TestMethod]
    public void OnlyTheDevicesKnowRealKeys()
    {
        AssertDependsOnlyOn(typeof(IInputDevice), "SRS.Input", "SRS.Settings", "NLog");
        AssertDependsOnlyOn(typeof(DirectInputBackend), "SRS.Input.DirectInput", "SRS.Input", "SRS.Settings", "SharpDX",
            "SharpDX.DirectInput", "SharpDX.XInput", "NLog");
        AssertDependsOnlyOn(typeof(LinuxInputBackend), "SRS.Input.Linux", "SRS.Input", "SRS.Input.DirectInput",
            "SRS.Settings", "SharpDX.DirectInput", "NLog");
    }

    [TestMethod]
    public void UpdatesDependOnlyOnTheProtocol()
    {
        AssertDependsOnlyOn(typeof(ReleaseChooser), "SRS.Updates", "SRS.Protocol", "NLog", "Octokit");
    }

    [TestMethod]
    public void TheServerDoesNotDependOnAudioOrTheClient()
    {
        AssertDependsOnlyOn(typeof(SRSServer), "SRS.Server.Core", "SRS.Protocol", "SRS.Settings", "NLog",
            "SharpOpenNat",
            "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Hosting.Abstractions");
    }

    [TestMethod]
    public void RadiosDependOnlyOnTheProtocolAndSettings()
    {
        AssertDependsOnlyOn(typeof(PlayerState), "SRS.Radios", "SRS.Protocol", "SRS.Settings", "NLog");
    }

    [TestMethod]
    public void TheConnectionDependsOnlyOnTheProtocolAndSettings()
    {
        AssertDependsOnlyOn(typeof(ServerConnection), "SRS.Client.Net", "SRS.Protocol", "SRS.Settings", "NLog");
    }

    [TestMethod]
    public void AClientSessionKnowsNoGameOrWindow()
    {
        AssertDependsOnlyOn(typeof(ClientSession), "SRS.Client.Core", "SRS.Audio", "SRS.Client.Net", "SRS.Protocol",
            "SRS.Radios", "SRS.Settings",
            "SRS.Audio.Devices", "SRS.Input", "NAudio.Core", "NLog");
    }

    [TestMethod]
    public void ViewModelsKnowNoUserInterface()
    {
        AssertDependsOnlyOn(typeof(ClientListViewModel), "SRS.Client.ViewModels", "SRS.Client.Core", "SRS.Client.Net",
            "SRS.Protocol", "SRS.Radios", "SRS.Settings", "SRS.Audio", "SRS.Updates", "CommunityToolkit.Mvvm", "NLog");
        AssertDependsOnlyOn(typeof(ServerViewModel), "SRS.Server.ViewModels", "SRS.Server.Core", "SRS.Protocol",
            "SRS.Settings", "SRS.Updates", "CommunityToolkit.Mvvm", "NLog");
    }

    [TestMethod]
    public void WhatDesktopClientsShareKnowsNoUserInterface()
    {
        AssertDependsOnlyOn(typeof(ClientFactory), "SRS.Client.Desktop", "SRS.Client.ViewModels", "SRS.Client.Core",
            "SRS.Adapters.DCS", "SRS.Audio", "SRS.Audio.Devices", "SRS.Input", "SRS.Input.DirectInput", "SRS.Protocol", "SRS.Radios",
            "SRS.Settings", "SRS.Texts", "SRS.Updates", "NAudio.Core", "NLog", "WebRtcVadSharp");
    }

    [TestMethod]
    public void AdaptersDependOnlyOnTheSession()
    {
        string[] allowed = ["SRS.Client.Core", "SRS.Client.Net", "SRS.Protocol", "SRS.Radios", "SRS.Settings", "NLog"];
        AssertDependsOnlyOn(typeof(DCSAdapter), "SRS.Adapters.DCS", allowed);
    }

    [TestMethod]
    public void OnlyAdaptersAreNamedAfterAGame()
    {
        var names = Libraries.SelectMany(type => type.Assembly.GetTypes())
            .Where(type => type.FullName.Contains("DCS"))
            .Select(type => type.FullName).ToList();
        Assert.AreEqual(0, names.Count, string.Join(", ", names));
    }

    /// <summary>
    ///     An adapter for another game should not have to pretend to be DCS. The names in files and messages stay, and
    ///     so do the server's settings for its LotATC file.
    /// </summary>
    [TestMethod]
    public void TheCoreHasNoStateOfOneGame()
    {
        string[] games = ["DCS", "LotATC", "VAICOM"];
        Type[] core =
        [
            typeof(NetworkMessage), typeof(ProfileSettings), typeof(IClientAudioContext), typeof(IInputDevice),
            typeof(PlayerState), typeof(ServerConnection), typeof(ClientSession)
        ];
        var names = core.SelectMany(type => type.Assembly.GetTypes()).Where(type => type != typeof(ServerRules))
            .SelectMany(type => type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static |
                                                BindingFlags.DeclaredOnly))
            .Where(member => games.Any(game => member.Name.Contains(game, StringComparison.OrdinalIgnoreCase)))
            .Select(member => $"{member.DeclaringType}.{member.Name}").ToList();
        Assert.IsEmpty(names, string.Join(", ", names));
    }

    /// <summary>
    ///     What is public is a promise to everyone who builds on the packages. Record a wanted change with
    ///     SRS_UPDATE_GOLDEN=1.
    /// </summary>
    [TestMethod]
    public void PublicTypesAreThoseThatWerePromised()
    {
        var types = Libraries.Append(typeof(DCSAdapter)).SelectMany(type => type.Assembly.GetExportedTypes())
            .Select(type => type.FullName).Order(StringComparer.Ordinal);
        Golden.AssertText("public_types.txt", string.Join("\n", types) + "\n");
    }

    [TestMethod]
    public void NamespacesAreNamedAfterTheirLibrary()
    {
        var others = Libraries.Append(typeof(DCSAdapter)).SelectMany(type => type.Assembly.GetTypes())
            .Where(type => type.Namespace?.StartsWith("SRS.") == true || type.IsPublic)
            .Where(type => !$"{type.Namespace}.".StartsWith(type.Assembly.GetName().Name + "."))
            .Select(type => type.FullName).ToList();
        Assert.IsEmpty(others, string.Join(", ", others));
    }

    private static void AssertDependsOnlyOn(Type type, string library, params string[] allowed)
    {
        Assert.AreEqual(library, type.Assembly.GetName().Name);

        var others = type.Assembly.GetReferencedAssemblies().Select(reference => reference.Name)
            .Where(name => !name.StartsWith("System") && !name.StartsWith("Microsoft.Win32") && !allowed.Contains(name))
            .ToList();
        Assert.AreEqual(0, others.Count, $"{library} references {string.Join(", ", others)}");
    }
}