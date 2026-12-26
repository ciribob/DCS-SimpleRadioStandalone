---
title: External AWACS Mode
nav_order: 6
---

# External AWACS Mode (EAM)
{: .no_toc }

Talk on SRS without sitting in an aircraft: as a controller with [LotATC](client/other-programs.md#lotatc), with DCS closed, or in [another game](without-dcs.md). You get an intercom and ten radios that you tune yourself.

{: .note }
Don't use it while you play DCS on the same PC. SRS works in every slot of a multiplayer server without it, also as a spectator.

1. TOC
{:toc}

## Join

The server has to have External AWACS Mode on, and you need the password of a side. Ask the owner of the server.

1. Connect to the server on the **General** tab.
2. Open **External AWACS Mode (EAM)** and enter the **coalition password** and a **name**.
3. Press **Connect External AWACS Mode (EAM)**. The password decides whether you are red or blue.
4. Press **Toggle AWACS Overlay** to see [your radios](client/overlays.md#awacs-overlay).

![External AWACS Mode, connected](images/client-eam.png)

Press the button again to leave the mode. With a [favourite](client/general.md#favourites), SRS remembers the password.

{: .warning }
Push-to-talk needs a key, see [Controls](client/controls.md). Without DCS, turn on **Require Admin** if your game runs as administrator.

## Your radios

They come from the first of these that exists:

1. the server, if it sends radios for this mode and you allow it in your [profile](client/settings.md#controls-and-cockpit)
2. your `awacs-radios-custom.json`
3. `awacs-radios.json`, which comes with SRS

How to change them, and add channels with names, is under [Presets](client/presets.md#radios-of-the-awacs-overlay).

## Talk on several radios

- **Simultaneous transmission** talks on all the radios you mark.
- **Retransmit** connects people on different frequencies.

Both are explained under [AWACS overlay](client/overlays.md#awacs-overlay).

## Position

Without a position, distance and terrain don't limit you: you hear everybody, and they hear you. With LotATC, SRS uses the place of your LotATC station, and the limits of the server count for you as well.

## Instructor Mode

An instructor can listen to the intercom of an aircraft. The server has to allow it, and you turn on **Instructor Mode** in your profile. In the AWACS overlay, the tab **Instr.** of a radio then lists the aircraft. Choose one, and that radio is its intercom until you press **Stop**.
