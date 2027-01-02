# The SRS rebuild: what we did, and why

26 December 2026, for gcask. It describes the branch
[`modernisation/phase1-tests`](https://github.com/ciribob/DCS-SimpleRadioStandalone/tree/modernisation/phase1-tests)
(draft pull request [1047](https://github.com/ciribob/DCS-SimpleRadioStandalone/pull/1047)), compared with 2.5.0.0.

## In short

- The code is split into small libraries. The client and the server now work without a window, and DCS is an add-on to the client instead of being built in.
- **It is meant to behave like 2.5.0.0.** The network format is the same, so old and new clients and servers work together. Where behaviour differs, it is a bug fix or a decision, and it is [listed](changes-since-2.5.0.0.md).
- There were 10 test methods and now there are over 470. They run on every push, and most run on Linux too.
- **It isn't released.** Scripts have compared it with the real 2.5.0.0 at length, but no two people have talked over it yet.

## Why

SRS started in 2016 as a proof of concept and grew for ten years without a large refactor. That caused four problems:

1. **Nobody could reuse it.** The rules for radios, voice and settings were spread over the WPF client and `Common`. Another client, a bot or a gateway had to copy code.
2. **It was tied to Windows, WPF and DCS.** Arma and Star Citizen players use SRS too, and people ask for Linux.
3. **Everything could reach everything.** Global objects such as `ServerSettingsStore.Instance` were used in about 400 places, so it was hard to test a part alone or see what a change would affect.
4. **There were hardly any tests,** so every change was a risk.

The aim was to separate the core from the windows. Others can then build on the libraries, and we can move to Avalonia without writing the client again.

## The structure, before and after

### 2.5.0.0

```text
  Client (WPF)    Server (WPF)   Server (command line)   External Audio   Lua bridge   AutoUpdater
        |               |                  |                   |              |             |
        +---------------+------------------+---------+---------+--------------+-------------+
                                                     |
                                                  Common
                 messages, settings, sound, network, the server, update check, Windows devices
```

`Common` had 148 files and about 19,500 lines. The client had another 14,200, with most of its rules inside windows and global objects.

### Now

```text
  Programs      Client (WPF)      Server (WPF)     Server (command line)     External Audio
                     |                 |                    |                       |
  Windows       Client.Desktop         |                    |                       |
  without WPF   Client.ViewModels  Server.ViewModels        |                       |
                     |                 |                    |                       |
  Games         Adapters.DCS           |                    |                       |
                     |                 +---------+----------+                       |
  Complete      Client.Core                 Server.Core                             |
  without            |                           |                                  |
  a window           |                           |                                  |
  Parts         Client.Net   Radios   Audio   Input   Audio.Devices   (External Audio uses Client.Net and Audio)
                     |          |       |       |
                     +----------+---+---+-------+
                                    |
  Base                          Settings
                                Protocol
```

Every name has `SRS.` in front of it. The diagram is simplified: the exact references are in [overview.md](overview.md), which also follows a voice packet and a frequency change through the code.

### Where things went

| In 2.5.0.0 | Now |
|---|---|
| Messages and voice packets in `Common` | `SRS.Protocol`, which depends on nothing |
| `GlobalSettingsStore`, `ServerSettingsStore`, `SyncedServerSettings` and SharpConfig | `SRS.Settings`: typed settings and our own reader for the same files |
| `ClientStateSingleton` and radio rules in several places | `SRS.Radios` |
| Sound effects, mixing and recording in `Common` and the client | `SRS.Audio`; WASAPI is in `SRS.Audio.Devices.Wasapi` |
| Keys and joysticks in the client | `SRS.Input`; DirectInput is in `SRS.Input.DirectInput` |
| TCP and UDP in `Common` | `SRS.Client.Net` for clients, `SRS.Server.Core` for the server |
| `UDPClientAudioProcessor` (899 lines) and other managers | `SRS.Client.Core`, in small classes such as `VoiceReceiver`, `PushToTalk` and `VoiceTransmitter` |
| Links to DCS, LotATC and VAICOM in the client | `SRS.Adapters.DCS` |
| Logic in the windows, such as `ClientSettingsViewModel` (1,237 lines) | `SRS.Client.ViewModels`, which doesn't know WPF |
| `EventBus` and other `.Instance` objects | Gone. Objects are passed to the constructors that need them |

### Rules that keep it that way

`DependencyTests` fails the build if a library uses something above it, if the core uses WPF or Windows code, or if a namespace doesn't match its folder. `WireNamesTests` fails if a name in a network message changes.

### What we chose not to do

- **No dependency injection container.** One class puts the client together, and that is easier to follow.
- **No new behaviour along the way.** Some improvements to the sound were made and then taken out again, such as better handling of lost packets. They can come back after the release.
- **No Avalonia in this release.** WPF ships first.

## What else came out of it

- **Bugs:** 263 numbered entries, over 200 of them fixed. Many were already in 2.5.0.0: [known-bugs.md](known-bugs.md).
- **Security:** in 2.5.0.0 any connection can rename or remove any player, and voice is accepted from any address. Both are closed, and the server has limits for message sizes, password attempts and voice packets.
- **Manual:** it has moved from the wiki into `docs/` and is published at <https://ciribob.github.io/DCS-SimpleRadioStandalone/>.

## How we know it behaves the same

The released 2.5.0.0 client and the rebuilt one were given the same input at the same time:

| Check | Result |
|---|---|
| Messages, radios, push-to-talk and overlay, for 102 aircraft types | The latest run made 1,534 comparisons. The 15 differences are all one light that 2.5.0.0 wrongly leaves on |
| Sound: modulations, encryption, distance, terrain, cockpit noise | The same level, except for decided changes such as MIDS tones and the very end of a call |
| Three hours with 80 simulated players, then two hours with 150 | No voice loss seen, and no growing delay |
| In DCS: Hornet, Huey, F-15C, A-10C II | Auto connect, cockpit radios, guard and push-to-talk work |
| Two older DIS Gateway builds | Work from the server's own computer |

The rebuilt server uses more memory than the old one. With equal players on both it was 99 MB against 87 MB. Details are in [side-by-side.md](side-by-side.md).

## What this means for your parts

- **Building and publishing:** the projects are in `src/`, `tests/` and `tools/`. `publish.ps1` has the new paths and also copies licence texts. The released programs keep their file names.
- **Packages:** versions are in `Directory.Packages.props` for all projects, and shared settings are in `Directory.Build.props`. Lock files work as before.
- **CI:** `build.yml` has a new job that runs five of the six test projects on Linux. "Sign (Test)" and the VirusTotal scan after it are switched off for now. The release and signing workflows are unchanged.
- **PROTOCOL.md:** the messages are the same. It now also describes the server's new checks and limits, and corrects a few details.
- **AGENTS.md:** updated for the new structure and rules.

## What server owners must know

**Gateways on another computer are refused** until the owner sets `GATEWAY_ALLOWED_IPS` or `ALLOW_GATEWAYS`. Voice must also come from the same address as the player's connection, unless `ALLOW_VOICE_FROM_OTHER_IPS` is on.

## What is left

**Before a beta**

1. Two people talking, for part of the time with one of them on 2.5.0.0.
2. A real headset and joystick, unplugged while connected.
3. The real installer over an installed 2.5.0.0. So far it has only run on copies.
4. Release notes.

**Later:** the Avalonia client (`modernisation/avalonia-client`) and the DCS voice gateway (`modernisation/dcs-gateway`), each on a branch of its own.

## Where a second pair of eyes would help

- **The split:** is anything in the wrong library, or hard to find?
- **`publish.ps1` and the workflows:** did we break something you rely on?
- **`PROTOCOL.md`:** is it still right?
- **The voice test:** it needs a second person.

Good places to start reading are [overview.md](overview.md), then `ClientSession` and `VoiceReceiver` in `SRS.Client.Core`, and `ClientRules` in `SRS.Server.Core`.
