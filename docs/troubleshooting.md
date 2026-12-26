---
title: Troubleshooting
nav_order: 10
---

# Troubleshooting
{: .no_toc }

1. TOC
{:toc}

## Nobody hears me

1. **VOIP** on the General tab isn't green: the UDP port of the server is closed, or something on your network blocks it.
2. The light of the radio doesn't change when you talk: the push-to-talk isn't bound, belongs to another [profile](client/profiles.md), or DCS runs as administrator and SRS doesn't. Turn on **Require Admin**. In some aircraft the SRS key alone can't talk, see [SRS keys and cockpit controls](dcs/keys.md#it-doesnt-talk).
3. It changes, but nobody answers: compare frequency, AM or FM, and encryption. Talk on a [test frequency](server/settings.md#frequencies-with-a-special-meaning) to hear yourself.
4. You don't hear yourself there either: check the microphone with **Audio Preview**, and in Windows under **Privacy & security > Microphone** that desktop apps may use it.

## I hear nobody

- The volume in the cockpit or in the overlay is at 0, or the radio is off.
- The other one is on the other side, out of range or behind a mountain, if the server counts that.
- You have muted them in the client list.
- **Sonic Studio 3**, which comes with some ASUS boards, can filter out radio voices because it takes them for noise. Turn it off, or its virtual mixer in the sound settings of Windows.

## My intercom is always on

Your aircraft has a hot mic, and it is switched on. SRS keeps it open also with **ALWAYS allow SRS Hotkeys**, so that you can use the same keys everywhere and still have a hot mic. [Where to turn it off](dcs/keys.md#turn-the-hot-mic-off) in each aircraft. [Voice detection](client/settings.md#intercom-hot-mic-voice-detection) sends only while you speak.

## I can't hear people in my recordings

They haven't allowed it. Everybody has to turn on **Allow Transmissions To Be Recorded** themselves, see [Recording](client/recording.md).

## I hear noise instead of voices

They use [encryption](dcs/encryption.md) with another key, or you do.

## SRS doesn't see my aircraft

The **Game** light isn't green.

1. Close DCS and run the installer again, with **Install scripts** on.
2. Check that these are there: `Saved Games\DCS\Mods\Services\DCS-SRS` and `Saved Games\DCS\Scripts\Hooks\DCS-SRS-hook.lua`.
3. Look for `SRS` in `Saved Games\DCS\Logs\dcs.log`. Errors of a script are there.
4. Another mod can be in the way. Rename `Saved Games\DCS\Scripts` for a test.

## It doesn't connect by itself

- **Auto Connect** has to be on.
- The DCS server has to [announce its SRS server](server/auto-connect.md).

## My joystick isn't listed

1. Press **Rescan Controller Input Devices** on the Controls tab.
2. Turn on **Allow More Controller Input Devices** and start SRS again.
3. If it still isn't there, look for it in `clientlog.txt`. Copy its ID, such as `c537046d-0000-0000-0000-504944564944`, into a new file `whitelist.txt` beside the client.

## Voices cut in and out

Usually lost packets on Wi-Fi. Try a cable, or another server to compare.

## Others hear themselves through me

Your microphone picks up your speakers. Use a headset, or lower the speakers. Check in Windows that the microphone isn't played on your speakers (**Listen to this device**).

## The server says the port is in use

Another SRS server runs on this computer, maybe without a window. Look for `SRS-Server` in the Task Manager.

## Can I run the client on Linux?

It isn't made for it, but some people run it with Wine. [Issue 621](https://github.com/ciribob/DCS-SimpleRadioStandalone/issues/621) has their notes. The server without a window [runs on Linux](server/command-line.md).

## Ask for help

On [Discord](https://discord.gg/baw7g3t), read **#dcs-getting-started** and **#dcs-common-issues** first, then ask in **#dcs-simpleradio-support**. Attach `clientlog.txt`, or `serverlog.txt` for a server, and `dcs.log` if it concerns DCS.

{: .new }
The logs have no passwords or keys in them any more. In logs of older servers, remove the HTTP API key first.
