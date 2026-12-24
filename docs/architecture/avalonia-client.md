# The Avalonia client

`src/SRS.Client.Avalonia` is the client with Avalonia windows. It stands beside the WPF client so that both can be compared,
and isn't in `publish.ps1` or a release. The WPF client stays the one to use.

Both use the same libraries, view models, texts and settings files. Only the windows and a thin layer around them differ:

| 24 December 2026 | Lines without blanks |
|---|---|
| Shared by both | about 22,200 C# |
| Only WPF | 2,209 C#, 3,882 XAML |
| Only Avalonia | about 1,120 C#, 830 XAML |

## How to start it

```pwsh
dotnet build src/SRS.Client.Avalonia/SRS.Client.Avalonia.csproj -c Release -p:Platform=x64
dotnet src/SRS.Client.Avalonia/bin/x64/Release/net10.0/win-x64/SR-ClientRadio-Avalonia.dll
```

Add `-cfg=<folder>\` to use the settings of another client. Run one client at a time: both want the same ports from DCS.
Its log is `clientlog-avalonia.txt`.

## What it has

- **The radio overlay,** complete: three to five radios, intercom, transponder, presets, encryption, retransmission, guard and
  what works from the cockpit. Everything in it grows with the window, and the window keeps its shape.
- **The General page:** devices, levels, Audio Preview, connecting, presets folder and External AWACS mode. Light and dark.
- **Voice, push-to-talk and the DCS and LotATC links,** with the keys that are already in the profile.

## What is missing

- The AWACS overlay, client list and settings of the server.
- The Controls, Favourites, Settings and Help pages. Change these in the WPF client; both read the same files.
- The check for updates, and starting as administrator.
- An always-on-top test above DCS itself.

What isn't there is greyed out and says so.

## What differs from WPF on purpose

| Avalonia | WPF |
|---|---|
| The overlay is resized by the grip in its bottom right corner, drawn by SRS | The same grip, drawn by Windows |
| Clicking beside the handle of a slider jumps there | Moves a step |
| Opened again, the overlay has exactly its old size | About 1 pixel larger with five radios (#183) |
| If a sound device fails to start, the client stays open | It closes |
| An overlay saved outside the screens moves back without a word | Shows a message |

## How it is tested

`OverlayRecordingTests` runs the same random steps on both overlays, and both must match the same recording, made with WPF:
texts, colours, what is shown or disabled, and what changes in the radios. `AvaloniaOverlayTests` checks what the recording
doesn't see: scaling, saved place and size, and real clicks.

## Linux

Started on 24 December 2026. The client builds for Linux (`dotnet publish -r linux-x64`), but has never run there.

| | |
|---|---|
| Sound | `SRS.Audio.Devices.MiniAudio`: PulseAudio, PipeWire or ALSA. Its Linux file, `native/linux-x64/srs_miniaudio.so`, still has to be built with `native/build.sh`. Without it the client starts without sound |
| Keys | `WindowKeys`: the keyboard, only while a window of SRS has the focus. Keys have the same numbers as on Windows, so a profile works on both |
| Not there | Joysticks and mouse buttons, keys while a game has the focus, voice activation, and giving the focus back to DCS |

Windows still uses WASAPI and DirectInput.

## Known problem

Avalonia 11.2.7 brings `Tmds.DBus.Protocol` 0.20.0, which has a
[known security problem](https://github.com/advisories/GHSA-xrw6-gwf8-vvr9) (NU1903). It is only used on Linux, where this client
doesn't run yet. Avalonia 11.3.24 brings the repaired 0.21.3, and should replace it before anyone uses this on Linux.
