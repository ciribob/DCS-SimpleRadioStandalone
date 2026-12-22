using System;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Server.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.LotATC;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.VAICOM;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Input;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Architecture;

/// <summary>Keeps the libraries as independent as docs/architecture/modernisation-plan.md wants them.</summary>
[TestClass]
public class DependencyTests
{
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
        AssertDependsOnlyOn(typeof(IClientAudioContext), "SRS.Audio", "SRS.Protocol", "SRS.Settings", "NLog",
            "NAudio.Core",
            "Concentus", "Concentus.Oggfile", "OggVorbisEncoder");
    }

    [TestMethod]
    public void OnlyTheWindowsDevicesKnowWindows()
    {
        AssertDependsOnlyOn(typeof(IAudioBackend), "SRS.Audio.Devices", "NAudio.Core", "NLog");
        AssertDependsOnlyOn(typeof(WasapiBackend), "SRS.Audio.Devices.Wasapi", "SRS.Audio.Devices", "SRS.Audio",
            "NAudio.Core", "NAudio.Wasapi", "NLog");
        AssertDependsOnlyOn(typeof(MiniAudioBackend), "SRS.Audio.Devices.MiniAudio", "SRS.Audio.Devices", "NAudio.Core",
            "NLog");
    }

    [TestMethod]
    public void OnlyDirectInputKnowsRealKeys()
    {
        AssertDependsOnlyOn(typeof(IInputDevice), "SRS.Input", "SRS.Settings", "NLog");
        AssertDependsOnlyOn(typeof(DirectInputBackend), "SRS.Input.DirectInput", "SRS.Input", "SRS.Settings", "SharpDX",
            "SharpDX.DirectInput", "SharpDX.XInput", "NLog");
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
        AssertDependsOnlyOn(typeof(PlayerState), "SRS.Radio", "SRS.Protocol", "SRS.Settings", "NLog");
    }

    [TestMethod]
    public void TheConnectionDependsOnlyOnTheProtocolAndSettings()
    {
        AssertDependsOnlyOn(typeof(TCPClientHandler), "SRS.Client.Net", "SRS.Protocol", "SRS.Settings", "NLog");
    }

    [TestMethod]
    public void AClientSessionKnowsNoGameOrWindow()
    {
        AssertDependsOnlyOn(typeof(ClientSession), "SRS.Client.Core", "SRS.Audio", "SRS.Client.Net", "SRS.Protocol",
            "SRS.Radio", "SRS.Settings",
            "SRS.Audio.Devices", "SRS.Input", "NAudio.Core", "NLog",
            "Microsoft.Extensions.DependencyInjection.Abstractions");
    }

    [TestMethod]
    public void ViewModelsKnowNoUserInterface()
    {
        AssertDependsOnlyOn(typeof(ClientListViewModel), "SRS.Client.ViewModels", "SRS.Client.Core", "SRS.Client.Net",
            "SRS.Protocol", "SRS.Radio", "SRS.Settings", "SRS.Audio", "SRS.Updates", "CommunityToolkit.Mvvm", "NLog");
        AssertDependsOnlyOn(typeof(ServerViewModel), "SRS.Server.ViewModels", "SRS.Server.Core", "SRS.Protocol",
            "SRS.Settings", "SRS.Updates", "CommunityToolkit.Mvvm", "NLog");
    }

    [TestMethod]
    public void AdaptersDependOnlyOnTheSession()
    {
        string[] allowed = ["SRS.Client.Core", "SRS.Client.Net", "SRS.Protocol", "SRS.Radio", "SRS.Settings", "NLog"];
        AssertDependsOnlyOn(typeof(DCSAdapter), "SRS.Adapters.DCS", allowed);
        AssertDependsOnlyOn(typeof(LotATCAdapter), "SRS.Adapters.LotATC", allowed);
        AssertDependsOnlyOn(typeof(VAICOMAdapter), "SRS.Adapters.VAICOM", allowed);
    }

    [TestMethod]
    public void OnlyAdaptersAreNamedAfterAGame()
    {
        Type[] libraries =
        [
            typeof(UDPVoicePacket), typeof(ClientSettingsStore), typeof(IClientAudioContext), typeof(IAudioBackend),
            typeof(WasapiBackend), typeof(MiniAudioBackend), typeof(IInputDevice), typeof(DirectInputBackend),
            typeof(PlayerState),
            typeof(TCPClientHandler), typeof(ClientSession), typeof(ClientListViewModel), typeof(SRSServer),
            typeof(ServerViewModel)
        ];
        const string root = "Ciribob.DCS.SimpleRadio.Standalone.";
        var names = libraries.SelectMany(type => type.Assembly.GetTypes())
            .Where(type => type.FullName.Replace(root, "").Contains("DCS"))
            .Select(type => type.FullName).ToList();
        Assert.AreEqual(0, names.Count, string.Join(", ", names));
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