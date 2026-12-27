---
title: Troubleshooting
nav_order: 10
---

# Troubleshooting
{: .no_toc }

1. TOC
{:toc}

## Nobody can hear me

1. **Is VOIP green on the General tab?** If not, the server's UDP port is closed or something on your network is blocking it.
2. **Does the light of the radio brighten when you talk?** If not, check that push-to-talk is bound, and in the right [profile](client/profiles.md). If DCS runs as administrator, turn on **Require Admin** in SRS. In some aircraft the SRS key doesn't work on its own, see [SRS keys and cockpit controls](dcs/keys.md#it-doesnt-transmit).
3. **Do your settings match?** Compare the frequency, AM or FM, and encryption with the other person.
4. **Can you hear yourself on a [test frequency](server/settings.md#test-and-lobby-frequencies)?** If not, check your microphone with **Audio Preview**. In Windows, go to **Settings > Privacy & security > Microphone** and make sure that desktop apps can use it.

## I can't hear anyone

- The radio is off, or its volume is at 0 in the cockpit or the overlay.
- The other person is on the opposing side, out of range or behind terrain, on servers that simulate this.
- You've muted them in the client list.
- **Sonic Studio 3**, which comes with some ASUS motherboards, can mistake radio voices for noise and filter them out. Disable it, or its virtual mixer in the Windows sound settings.

## I hear noise instead of voices

The other person uses [encryption](dcs/encryption.md), and you don't, or you use a different key. If the server has **Strict Radio Encryption**, you also hear noise if only you are encrypting.

## My intercom is always on

Your aircraft has a hot mic, and it's switched on. SRS keeps it open even with **ALWAYS allow SRS Hotkeys**, so that you can use the same keys in every aircraft without losing it.

- [Turn it off in the aircraft](dcs/keys.md#turn-the-hot-mic-off).
- Or use [voice detection](client/settings.md#intercom-hot-mic-voice-detection), so that it only transmits while you speak.

## I can't hear other people in my recordings

They haven't given permission. Everyone has to turn on **Allow Transmissions To Be Recorded** themselves, see [Recording](client/recording.md).

## SRS doesn't detect my aircraft

If the **Game** light isn't green:

1. Connect to an SRS server. SRS only looks for DCS while it's connected.
2. Close DCS and run the installer again. Leave **Install DCS Client Scripts** ticked.
3. Check that `Saved Games\DCS\Mods\Services\DCS-SRS` and `Saved Games\DCS\Scripts\Hooks\DCS-SRS-hook.lua` exist.
4. Search for `SRS` in `Saved Games\DCS\Logs\dcs.log`. Script errors are logged there, and so is the reason if DCS couldn't start SRS.
5. Another mod may be interfering. As a test, close DCS, rename the `Saved Games\DCS\Scripts` folder and install SRS again.

## SRS doesn't connect by itself

- **Auto Connect** must be on in the settings.
- The DCS server must [announce its SRS server](server/auto-connect.md).

## SRS disconnects while I'm not flying

If you're neither in DCS nor in External AWACS Mode, SRS has nothing to send and disconnects after 10 minutes. Press **Connect** again, or join the DCS server.

## My joystick isn't detected

1. Press **Rescan Controller Input Devices** on the Controls tab.
2. Turn on **Allow More Controller Input Devices** in the settings and restart SRS.
3. If it's still missing, look for it in `clientlog.txt`. Copy its ID, such as `c537046d-0000-0000-0000-504944564944`, into a new file called `whitelist.txt` next to the client, and restart SRS.

## Voices cut in and out

This is usually packet loss, often on Wi-Fi. Try a network cable, or compare with another server.

## Others hear themselves through me

Your microphone is picking up your speakers. Use a headset, or turn the speakers down. Also check in Windows that **Listen to this device** is off for your microphone.

## The server says the port is in use

Another SRS server is already running on this computer, possibly the command line server in the background. Look for `SRS-Server` in Task Manager.

## Can I run the client on Linux?

It isn't supported, but some people run it with Wine. [Issue 621](https://github.com/ciribob/DCS-SimpleRadioStandalone/issues/621) has their notes. The [command line server](server/command-line.md) does run on Linux.

## Get help

On [Discord](https://discord.gg/baw7g3t), read **#dcs-getting-started** and **#dcs-common-issues** first, then ask in **#dcs-simpleradio-support**. Attach `clientlog.txt`, or `serverlog.txt` for a server problem, and `dcs.log` if it involves DCS.

{: .new }
The logs no longer contain passwords or keys. If you share the log of an older server, remove the HTTP API key first.
