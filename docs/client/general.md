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

- **Microphone:** what others hear. Without one you can still listen.
- **Speakers:** where you hear the radios.
- **Mic output (optional):** plays your own transmissions on a second device, for example to record them. Most people leave it at *NO MIC OUTPUT / PASSTHROUGH*.
- **Speaker boost:** makes all voices louder or quieter. The radio effects make voices quieter, so a little boost is normal.
- **Audio Preview:** you hear yourself with the radio effect. Not available while you are connected.

The bars show how loud your microphone and speakers are.

{: .new }
If a device is unplugged while you are connected, SRS tells you. The default speakers take over until yours are back. A microphone is never replaced: you are silent until it is plugged in again.

## Server

Type an address, such as `srs.example.com` or `203.0.113.5:5002`, and press **Connect**. Without a port, 5002 is used. The list next to it has your favourites.

When you join a DCS server that has SRS, the client connects by itself. See [Auto Connect](settings.md#auto-connect).

**Show Server Settings** lists the rules of the server you are on, such as line of sight or encryption.

## Windows

- **Toggle Radio Overlay:** the small window with your radios
- **Toggle AWACS Overlay:** the large one with ten radios
- **Toggle Client List:** who is on the server and on which side. You can mute people there, only for yourself. **R** marks those who allow recording.

## Presets folder

**Browse Presets Folder** picks where your [channel lists and AWACS radios](presets.md) are, for example one folder for each server. **Reset** goes back to the folder of the client.

## External AWACS Mode

Talk without being in an aircraft, or without DCS. See [External AWACS Mode](../eam.md).

## Status

At the bottom: the current [profile](profiles.md), the **unit** you are in as DCS calls it, how many are connected, your position, and four lights:

| Light | Green means |
|---|---|
| Server | Connected to the SRS server |
| VOIP | Voice gets through |
| Game | DCS sends your radios |
| LotATC | [LotATC](other-programs.md#lotatc) sends its position |

If **Server** is green and **VOIP** isn't, the UDP port of the server is closed, or something on your network blocks it.

## Favourites

On the **Favourites** tab, enter a name, an address and, if you use it, the password for External AWACS Mode. The one marked **Is Default** is chosen when SRS starts.
