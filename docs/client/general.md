---
title: General tab
parent: The client
nav_order: 1
---

# General tab
{: .no_toc }

1. TOC
{:toc}

![The General tab, connected to a server](../images/client-general.png)

## Microphone and speakers

- **Microphone:** used to transmit. Without one, you can still listen.
- **Speakers:** where you hear the radios.
- **Mic output (optional):** plays your own transmissions on a second device, for example to record them. Most people leave this on *NO MIC OUTPUT / PASSTHROUGH*.
- **Speaker Boost:** makes all voices louder or quieter. The radio effects lower the volume, so a small boost is normal.
- **Audio Preview:** lets you hear yourself with a typical radio effect. It isn't available while you're connected.

The bars show the levels of your microphone and speakers.

{: .new }
If your speakers are unplugged while you're connected, sound moves to the default speakers until yours are plugged back in. If your microphone is unplugged, you're muted until it returns. SRS never switches to another one, so a webcam's microphone can't go live unexpectedly. With **Default Microphone**, SRS uses the one that's the default in Windows when you connect. If you change it, reconnect. SRS notes this in `clientlog.txt`, but doesn't show a message.

## Server

Enter an address, such as `srs.example.com` or `203.0.113.5:5002`, and press **Connect**. If you leave out the port, SRS uses 5002. The list next to the address contains your favourites.

When you join a DCS server that uses SRS, the client connects by itself. See [Auto Connect](settings.md#auto-connect).

**Show Server Settings** lists the rules of the server you're on, such as line of sight and encryption.

## Windows

- **Toggle Radio Overlay:** the small window with your radios.
- **Toggle AWACS Overlay:** the large window with ten radios.
- **Toggle Client List:** everyone on the server, and their side. You can mute people here. You no longer hear them, and your radios don't retransmit them. An **R** marks people who allow recording.

## Presets folder

**Browse Presets Folder** selects the folder with your [channel lists and AWACS radios](presets.md), so that you can keep a separate folder for each server. **Reset** goes back to the client's own folder.

## External AWACS Mode

Lets you talk without being in an aircraft, or without DCS. See [External AWACS Mode](../eam.md).

## Status

The bottom of the tab shows your current [profile](profiles.md), your **unit** (the name DCS uses for your aircraft), the number of connected clients, your position, and four lights. SRS only looks for DCS and LotATC while it's connected to a server.

| Light | Green when |
|---|---|
| Server | You're connected to the SRS server |
| VOIP | The voice connection works |
| Game | SRS receives your radios from DCS |
| LotATC | SRS receives your position from [LotATC](other-programs.md#lotatc) |

If **Server** is green but **VOIP** isn't, the server's UDP port is closed or something on your network is blocking it.

## Favourites

On the **Favourites** tab, enter a name, an address and optionally the password for External AWACS Mode. To use a favourite, choose it from the list on the General tab. When SRS starts, it selects the favourite marked **Is Default** and fills in its address and password. If none is marked, it shows the address you used last. The first favourite you add is marked automatically.
