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
- **Voice, push-to-talk and the DCS and LotATC links.**
- **The Controls page,** with the same actions as in the WPF client.
- **The AWACS overlay,** with typing frequencies and instructor mode, **the client list and the server's settings.**
- **The Favourites, Settings and Help pages.** Everything on the Settings page is saved as in the WPF client.

- **The check for updates and starting as administrator,** both also with the settings of the WPF client.

## What is missing

Nothing that the WPF client has on Windows, as far as we know. It isn't in `publish.ps1` or the installer, so no release has it.

## What differs from WPF on purpose

| Avalonia | WPF |
|---|---|
| The overlay is resized by the grip in its bottom right corner, drawn by SRS | The same grip, drawn by Windows |
| Clicking beside the handle of a slider jumps there | Moves a step |
| Opened again, the overlay has exactly its old size | About 1 pixel larger with five radios (#183) |
| If a sound device fails to start, the client stays open | It closes |
| An overlay saved outside the screens moves back without a word | Shows a message |
| A frequency typed in the AWACS overlay is also used when another program gets the focus | Only after Enter or a click elsewhere in SRS |
| Favourites are always editable, and are moved by the handle at their left | Edited after a double click, and moved by the whole row |
| A profile name that is taken is refused in the window itself | In a message above it |
| No ticks along the sliders of the settings | Ticks |
| Without `SRS-AutoUpdater.exe` (on Linux, or a build of your own) an update is only offered as a page to download it from | Offers to install it, and then says that it can't |
| Restarting as administrator happens before any window or port is opened | Beside it, so for a moment there are two clients |

## How it is tested

The update question was tried with a build that calls itself 2.4.0.0 and the real list of releases, on Windows and in the
Linux container. The restart as administrator was tried on a Windows that doesn't ask, with a stand-in as the program that starts;
the question of Windows itself, the auto updater and the client running as administrator were not tried.

`OverlayRecordingTests` runs the same random steps on the overlays of both clients, small and AWACS, and they must match the same recordings, made with WPF:
texts, colours, what is shown or disabled, and what changes in the radios. `AvaloniaOverlayTests` checks what the recording
doesn't see: scaling, saved place and size, and real clicks. `AvaloniaPagesTests` checks that
opening the Settings page changes nothing, even with odd values in the files, and that each of its controls saves its own
setting and no other.

**Tried in DCS by script on 24 December 2026 (`b2bf8259`):** auto connect, the cockpit's radios and knobs, AM guard and MIDS in the Hornet; push-to-talk and the
overlay key while DCS has the keyboard; a second client received the voice; an AM call goes silent while talking with realistic TX and a MIDS call
stays audible (#169); reconnecting; hearing in the Huey and A-10C II; tuning the F-15C in the overlay. Both overlays stay above DCS in a
window, and DCS gets the keyboard back about 2 seconds after the overlay was used. That run found #185 and #186. **Not tried:** DCS in full screen,
VR, instructor mode in a real aircraft and automatic profiles.

## Linux

It runs since 24 December 2026, but isn't released and nobody has used it on a real desktop.

| | |
|---|---|
| Sound | `SRS.Audio.Devices.MiniAudio`: PulseAudio, PipeWire or ALSA. `native/linux-x64/srs_miniaudio.so` was built with `native/build.sh` on Ubuntu 22.04 and needs glibc 2.34 or later (Ubuntu 22.04, Debian 12). Without a sound system the client starts without sound |
| Keys and mouse | `SRS.Input.Linux` asks X11 what is held down, whatever program has the focus. On a Wayland desktop that only works while a program that uses X11 has it: SRS itself, or a game in Wine or Proton that doesn't use Wine's own Wayland mode. Keys have the same numbers as on Windows, so a profile works on both |
| Joysticks | `SRS.Input.Linux` reads `/dev/input/js*`, also in the background and on Wayland. A joystick keeps its id in another USB port, but it has another one than on Windows, so its buttons have to be assigned again. Only the first 128 buttons count, as on Windows |
| Window | Has the title bar of the desktop instead of our own |
| Log | `clientlog-avalonia.txt` beside the program, as on Windows. A package that installs to a folder that can't be written needs another place |
| Settings | What only Windows has is greyed out: administrator rights, the path for DCS, Xbox controllers and more input devices, and voice activation |
| Not there | Keys while a program that uses Wayland itself has the focus, voice activation, and giving the focus back to DCS |

Windows still uses WASAPI and DirectInput.

**Tried in an Ubuntu 22.04 container** with a virtual screen (Xvfb and Openbox) and virtual sound devices of PulseAudio, together with
the command line server built for Linux: connecting, External AWACS mode, hearing a call and not hearing one on another
frequency, sending with a key from both windows, resizing the overlay, losing the server, and closing. The tests of the sound
library pass there too. **Not tried:** a real desktop (GNOME, KDE), Wayland, PipeWire, a real headset, the delay of the voice, and
the overlay above a game.

```sh
dotnet publish src/SRS.Client.Avalonia/SRS.Client.Avalonia.csproj -c Release -r linux-x64 --self-contained -o srs-client
srs-client/SR-ClientRadio-Avalonia -cfg=$HOME/srs/
```

Ubuntu needs `libx11-6 libice6 libsm6 libxi6 libxrandr2 libxcursor1 libfontconfig1 libicu70`, which a desktop has already.

The keys were tried in the same container: push-to-talk, the overlay key and a side button of the mouse while another program had the
focus. Its kernel has no joysticks, so a pipe with the events of the kernel took the place of one. A real joystick, and
unplugging it, hasn't been tried.

The Favourites and Settings pages were used there too, with mouse and keyboard: adding, renaming, moving and removing a server,
making a profile and changing a switch.
So were the client list, the server's settings and the AWACS overlay: typing a frequency, opening a tab and resizing.
