---
title: External AWACS Mode
nav_order: 6
---

# External AWACS Mode (EAM)
{: .no_toc }

External AWACS Mode lets you use SRS without being in an aircraft: as a controller with [LotATC](client/other-programs.md#lotatc), with DCS closed, or in [another game](without-dcs.md). You get an intercom and ten radios that you tune yourself.

{: .note }
Don't use it while you're playing DCS on the same PC. In multiplayer, SRS already works in every slot. That includes spectators, unless the server has turned off **Spectator Audio**.

1. TOC
{:toc}

## Connect

External AWACS Mode must be turned on by the server, and you need the password for your side. Ask the server's owner for it.

1. Connect to the server on the **General** tab.
2. Open **External AWACS Mode (EAM)** and enter the **coalition password** and a **name**.
3. Press **Connect External AWACS Mode (EAM)**. The password determines whether you join red or blue. If it's wrong, SRS tells you.
4. Press **Toggle AWACS Overlay** to show [your radios](client/overlays.md#awacs-overlay).

![External AWACS Mode, connected](images/client-eam.png)

To leave the mode, press the same button again. If you save the server as a [favourite](client/general.md#favourites), SRS can remember the password.

{: .warning }
You need an SRS key to talk, see [Controls](client/controls.md). If your game runs as administrator, turn on **Require Admin**.

## Your radios

SRS uses the first of these that it finds:

1. the radios sent by the server, if it sends any and your [profile](client/settings.md#controls-and-cockpit) allows it
2. your own `awacs-radios-custom.json`
3. `awacs-radios.json`, which comes with SRS

To change the radios or add named channels, see [Presets](client/presets.md#radios-of-the-awacs-overlay).

## Talk on several radios

- **Simultaneous transmission** transmits on every radio you mark.
- **Retransmit** links people who are on different frequencies.

Both are explained under [AWACS overlay](client/overlays.md#awacs-overlay).

## Position

Without a position, range and terrain don't affect you: you hear everyone, and everyone hears you. With LotATC, SRS uses the position of your LotATC station, so the server's limits apply to you as well.

## Instructor Mode

Instructors can listen and talk on the intercom of an aircraft. The server must allow it, and you need to turn on **Instructor Mode** in your profile. An **Instr.** tab then appears on the radios in the AWACS overlay, with a list of aircraft. Select one to turn that radio into the aircraft's intercom, and press **Stop** to end it.
