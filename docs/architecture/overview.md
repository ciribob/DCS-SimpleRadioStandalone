# How SRS is built

An overview of the code on `modernisation/phase1-tests`. How far it is: [progress.md](progress.md). The old and new structure compared: [rebuild-summary.md](rebuild-summary.md). The reasons are in [modernisation-plan.md](modernisation-plan.md), and what users notice is in [changes-since-2.5.0.0.md](changes-since-2.5.0.0.md).

![The layers of SRS](overview.svg)

**In short:** the client and the server are complete without a window. A window, a game or a sound device is something you plug in. In 2.5.0.0 most of this was in the WPF client and one library, `Common`, held together by globals.

## The rules

`DependencyTests` fails when one of the first three is broken.

1. A library only uses what is below it, and the client and the server never use each other.
2. Nothing in the core knows a game, WPF or Windows.
3. A namespace is the project and its folder, such as `SRS.Client.Core.Voice`.
4. There are no globals. `App` makes one client with `ClientFactory`, and `DesktopClient` (both in `SRS.Client.Desktop`) adds sound, keys and view models for the windows, so a program can also run two.
5. What is sent keeps the names of 2.4.1.0. Each is written on its property, and `WireNamesTests` compares them all.

## Who does what

| Library | Start reading at | Uses |
| --- | --- | --- |
| `SRS.Protocol` | `NetworkMessage`, `UDPVoicePacket`, `Player/ClientData` | nothing |
| `SRS.Settings` | `ClientSettings`, `ProfileSettings`, `ServerSettings`, `Files/ConfigFile` | Protocol |
| `SRS.Radios` | `State/PlayerRadios`, `RadioControls`, `RadioUpdater`, `ReceiveDecision` | Protocol, Settings |
| `SRS.Audio` | `Receiving/VoiceJitterBuffer`, `Mixing/RadioMixingProvider`, `RadioSounds` | Protocol |
| `SRS.Audio.Devices`, `SRS.Input` | `IAudioBackend`, `InputDevices` | nothing; Settings |
| `SRS.Client.Net` | `ServerConnection`, `VoiceConnection`; `SendOnlyClient`, `GatewayClient` | Protocol, Settings |
| `SRS.Client.Core` | `ISRSClient`, `SRSClient`, `ClientSession`, `Voice/VoiceClient` | all of the above |
| `SRS.Adapters.DCS` | `DCSAdapter`; `DCSRadios` (from DCS), `DCSState` (to DCS) | Client.Core |
| `SRS.Client.Desktop` | `DesktopAudio`, `DesktopKeys`, `OpenWindows`, `StartArguments`; for both desktop clients | Client.ViewModels, Adapters.DCS |
| `SRS.Client.ViewModels` | `MainViewModel`, `Overlays/`, `SettingsViewModel` | Client.Core, Updates |
| `SRS.Server.Core` | `SRSServer`, `ClientRules`, `UDPVoiceRouter` | Protocol, Settings |
| `SRS.Server.ViewModels` | the server window without WPF | Server.Core, Updates |

## What happens when somebody talks

1. **Microphone:** `Audio.Devices.Wasapi` records. `Voice/Microphone` suppresses noise and cuts 40 ms pieces.
2. **Push-to-talk:** `KeyListener` reads the keys through `SRS.Input`, and `PushToTalk` decides which radios send.
3. **To the server:** `VoiceEncoder` makes Opus, `VoiceSender` numbers the packets, `VoiceConnection` sends them by UDP.
4. **On the server:** `UDPVoiceRouter` passes each packet to those who may hear it.
5. **Heard or not:** `VoiceReceiver` asks `ReceiveDecision` which of our radios hears it, at what strength, and whether it can be decrypted.
6. **To the speakers:** the jitter buffer puts packets in order, `RadioMixingProvider` adds radio effects and tones, `VoiceMixer` mixes all radios.

## What happens when a frequency changes in the cockpit

1. The Lua scripts in DCS send JSON by UDP to this PC. `DCSExport` reads it as `DCSRadios`.
2. `RadioUpdater` brings it into `PlayerRadios`, together with what was set in the overlay.
3. `ClientSession` tells `ServerConnection`, which tells the server by TCP. The server's `ClientRules` checks it and tells the other clients.
4. `DCSExport` answers DCS and flight panels with `DCSState`: the radios, who is talking, and how many are listening.

LotATC, VAICOM and commands from other programs come in the same way. Without a game, External AWACS mode or `OwnRadios` sets the radios.

## Where to put something new

| You want to | Do this |
| --- | --- |
| support another game | write an `IGameAdapter` in a new `SRS.Adapters.*`, and add it in `ClientFactory` |
| run sound on Linux | use `SRS.Audio.Devices.MiniAudio` from the branch `modernisation/avalonia-client` |
| support keys or joysticks on another system | write devices for `SRS.Input` in a new library, as `SRS.Input.Linux` does on the branch `modernisation/avalonia-client` |
| add a setting | add a property and its line in the map in `SRS.Settings`, then a row in the view model |
| change a window | the view model first, with a test, then the XAML |
| send something new | `SRS.Protocol`, `PROTOCOL.md`, and `wire_names.txt` with its reason |
| write another client or bot | [build-your-own-client.md](../build-your-own-client.md) |
| write windows in another toolkit | [build-your-own-window.md](../build-your-own-window.md) |

## Tests

Each library has its tests in `tests/<library>.Tests`, or in the one that covers its layer. `SRS.Programs.Tests` has the windows, game links and External Audio, and is the only one that needs Windows. Many compare with recordings made from the old code, so a change in behaviour shows up as a difference in a file.
