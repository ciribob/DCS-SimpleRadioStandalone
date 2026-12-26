---
title: Work with other programs
parent: The client
nav_order: 8
---

# Work with other programs
{: .no_toc }

1. TOC
{:toc}

## LotATC

If you're a controller with [LotATC](https://www.lotatc.com/), run it on the same PC as SRS and use [External AWACS Mode](../eam.md).

- SRS uses the position of your LotATC station, so range and terrain affect you. The **LotATC** light turns green.
- LotATC tells SRS whether terrain blocks your line of sight to other players.
- A server can also send its players' transponders to LotATC, see [Export and logs](../server/settings.md#export-and-logs).

## VAICOM

VAICOM uses your push-to-talk key for voice commands to DCS. Turn on **Allow VAICOM TX Inhibit** so that VAICOM can mute you in SRS while you give a command, and other players don't hear it.

## Stream Deck, button boxes and scripts

Other programs on the same PC can control your radios by sending a UDP message to port **9040**. Each message is one line of JSON:

```json
{ "Command": 12, "RadioId": 1, "Frequency": 251.0 }
```

`RadioId` is 0 for the intercom and 1 to 10 for the radios. Frequencies are in MHz.

| Command | What it does | Fields |
|---|---|---|
| 0 | Changes the frequency by this amount | `RadioId`, `Frequency` |
| 1 | Selects a radio | `RadioId` |
| 2 | Toggles guard | `RadioId` |
| 3, 4 | Next channel, previous channel | `RadioId` |
| 5 | Sets the volume, 0.0 to 1.0 | `RadioId`, `Volume` |
| 6 | Turns the transponder on or off | `Enabled` |
| 7, 13, 8 | Sets the code for mode 1, mode 2, mode 3 | `Code` |
| 9 | Turns mode 4 on or off | `Enabled` |
| 10 | Turns IDENT on or off | `Enabled` |
| 11 | Turns guard on or off | `RadioId`, `Enabled` |
| 12 | Sets the frequency | `RadioId`, `Frequency` |
| 14, 15 | Toggles retransmit, turns it on or off | `RadioId`, and `Enabled` for 15 |
| 16, 17 | Toggles simultaneous transmission, turns it on or off | `Enabled` for 17 |
| 18, 19 | Toggles whether this radio is part of a simultaneous transmission, turns it on or off | `RadioId`, and `Enabled` for 19 |
| 20 | Sets the intercom number | `RadioId` |

These commands have the same limits as your SRS keys. For example, you can't tune a radio that the cockpit controls.

SRS also sends its state as JSON several times a second to ports **7080** and **7082**, for panels and displays.

## Web pages

{: .new }
A web page on the same PC can send the same commands through a WebSocket on port **9041**. This is off by default. To turn it on, list the pages you allow in `global.cfg`:

```ini
CommandListenerWebSocketOrigins=https://example.com
```

## Discord, TeamSpeak and others

You can use them alongside SRS. Just bind a different push-to-talk key.
