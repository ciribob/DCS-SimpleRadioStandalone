---
title: Build your own client
parent: For developers
nav_order: 2
---

# Build your own SRS client

[SRS](https://github.com/ciribob/DCS-SimpleRadioStandalone) is built from libraries that you can use in your own programs, such as a different user interface, a bot, an ATC tool or a gateway to another voice system. They require .NET 10.

**Licence:** the libraries are GPL-3.0. If you distribute a program that uses them, it must also be licensed under GPL-3.0, and its source code must be available.

## Which library do I need?

| You want to | Use |
|---|---|
| Talk and listen | `SRSClient` in **SRS.Client.Core** |
| Transmit existing audio, such as announcements | `SendOnlyClient` in **SRS.Client.Net**, with `VoiceEncoder` from **SRS.Audio** |
| Connect people on another voice system to SRS | `GatewayClient` in **SRS.Client.Net**, with `VoiceEncoder` from **SRS.Audio** |
| Build a desktop client with WPF, Avalonia or similar | **SRS.Client.ViewModels** has view models for the main window (connecting, audio, External AWACS mode), favourites, presets, players and server settings, on top of `SRSClient`. See [Build your own SRS windows](build-your-own-window.md) |
| Run a server inside your program | `SRSServer` in **SRS.Server.Core** |
| Build a window for a server | **SRS.Server.ViewModels**: start and stop, settings and the list of clients, on top of `SRSServer` |
| Only read and write the messages | **SRS.Protocol**, which needs nothing else |

Add these for audio devices, input devices and games:

| Package | For |
|---|---|
| SRS.Audio.Devices.Wasapi | Microphone and speakers on Windows |
| SRS.Input.DirectInput | Keyboard, mouse and joysticks on Windows |
| SRS.Adapters.DCS, with LotATC and VAICOM | Radios and position from these programs |

## Talk and listen

A Windows console program with one radio. Pressing Enter starts and stops talking.

```csharp
using System;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using SRS.Audio.Devices.Wasapi;
using SRS.Client.Core;
using SRS.Client.Core.Voice;
using SRS.Settings;
using SRS.Settings.Input;

// settings are files in a folder, the same as those of the SRS client
var folder = Path.Combine(AppContext.BaseDirectory, "settings") + Path.DirectorySeparatorChar;
Directory.CreateDirectory(folder);
using var settings = new ClientSettingsStore(folder);

await using var client = new SRSClient(new ClientSession(settings) { Name = "My client" },
    session => new OwnRadios(session, OwnRadios.Tunable(251e6)) { Coalition = 2 });

// every connection has a new voice, so connect the devices to it here
VoiceDevices devices = null;
client.Connected += _ =>
{
    devices = new VoiceDevices(client.Voice, new WasapiBackend());
    devices.StartSpeakers();
    devices.StartMicrophone();
    return Task.CompletedTask;
};
client.Disconnected += why =>
{
    devices?.Dispose();
    Console.WriteLine($"Disconnected: {why.Reason}");
    return Task.CompletedTask;
};

await client.ConnectAsync(IPEndPoint.Parse("127.0.0.1:5002"));

var talking = false;
Console.WriteLine("Enter: talk or stop. Q and Enter: quit");
while (Console.ReadLine() is { } line && line != "q")
{
    talking = !talking;
    client.Voice?.PushToTalk.Update(talking ? [InputBinding.Ptt] : []);
}
```

Good to know:

- **Radios:** `client.Session.Controls` tunes and selects them, `client.Session.Player` has their state. Radio 0 is the intercom, so `OwnRadios` starts at radio 1.
- **Who is talking:** `client.Session.Player.Receiving[radio]` says whether something is received and from whom. There's no event for this, so read it on a timer. 20 times a second is plenty.
- **Threads:** events are raised on background threads. A user interface has to switch to its own thread.
- **Without sound devices:** feed 16 kHz mono sound to `client.Voice.Microphone.Add`, and read 48 kHz stereo from `client.Voice.Mixer.Output`. [SRS.Sample.Headless](https://github.com/ciribob/DCS-SimpleRadioStandalone/tree/modernisation/phase1-tests/tools/SRS.Sample.Headless) does that.
- **Without a game:** `OwnRadios` as above, or the External AWACS mode of the server with `StartExternalAWACSAsync`.
- **Your own game:** implement `IGameAdapter` and call `session.UpdateRadiosAsync` about once a second. If you don't call it for 10 seconds, SRS assumes that the radios are gone.

## Only send

```csharp
using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using SRS.Audio.Codecs;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;

var radios = new PlayerRadioData();
radios.radios[1].freq = 251e6;
radios.radios[1].modulation = Modulation.AM;
var self = new ClientData
{
    ClientGuid = ShortGuid.NewGuid(), Name = "Announcer", Coalition = 2, RadioInfo = radios,
    LatLngPosition = new LatLngPosition()
};

var client = new SendOnlyClient(self, IPEndPoint.Parse("127.0.0.1:5002"));
client.Connect();
if (!await client.Connected) return;
while (!client.VoiceReady && client.IsConnected) await Task.Delay(100);
await Task.Delay(1000); // give other clients time to learn about this radio

// 16 kHz mono: here a tone of 2 seconds
var sound = new short[32000];
for (var i = 0; i < sound.Length; i++) sound[i] = (short)(8000 * Math.Sin(i * 2 * Math.PI * 440 / 16000));
var frames = new List<byte[]>();
using (var encoder = new VoiceEncoder())
{
    encoder.Add(sound, frames);
    encoder.Finish(frames);
}

// one frame every 40 ms, not all at once
var sender = new VoiceSender(self.ClientGuid);
using var clock = new PeriodicTimer(TimeSpan.FromMilliseconds(40));
foreach (var frame in frames)
{
    await clock.WaitForNextTickAsync();
    client.Send(sender, frame, [251e6], [(byte)Modulation.AM], [0], 0);
}

await Task.Delay(500); // when a client leaves, listeners discard any audio they haven't played yet
client.Leave();
await client.Ended;
```

## Speak for others

`GatewayClient` uses one connection for many people, and reconnects if it's lost. It doesn't create a thread, so call `Update` and `Set` for everyone about once a second, always from the same thread. Give each person a unique GUID and set `GatewayClient = true`. The [DCS voice gateway](dcs-voice-gateway.md) is a complete example; its code is on a separate branch. Servers up to 2.5.0.0 ignore changes to someone you already added: call `Remove` and then `Set` there. By default, a newer server only accepts gateways on the same computer. The server's owner can [allow other addresses](server/gateways.md#which-gateways-can-connect).

## Versions

- Packages have the version of the SRS release they belong to. NuGet shows 2.5.0.0 as 2.5.0.
- Servers refuse clients that are too old. Update the packages when servers stop accepting your program.
- The interfaces can still change from release to release.

## What works where

| | Windows x64 | Linux x64 |
|---|---|---|
| Connection, voice, radios, mixing | Yes | Yes |
| Noise suppression | Yes | Yes |
| Microphone and speakers | Yes | With `SRS.Audio.Devices.MiniAudio` from the branch `modernisation/avalonia-client` |
| Keys and joysticks | Yes | Yes, but on Wayland keys only while an X11 program has the focus |

Opus and the noise suppression are also included for Linux with an ARM processor and for Mac, but this hasn't been tested. MP3 recording doesn't work on those systems.

The sounds of aircraft cockpits (`AudioEffects\Ambient`) aren't included in the packages because of their size. Everything else works without them. To add them, copy the folder from an SRS installation to your program.
