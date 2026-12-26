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

For controllers who use [LotATC](https://www.lotatc.com/). Run it on the same PC as SRS, and use [External AWACS Mode](../eam.md).

- SRS takes the position of your LotATC station, so range and terrain count for you. The **LotATC** light turns green.
- LotATC can answer whether terrain is in the way.
- A server can send the transponders of its players to LotATC, see [Export and logs](../server/settings.md#export-and-logs).

## VAICOM

VAICOM uses your push-to-talk for commands to DCS. Turn on **Allow VAICOM TX Inhibit** so that it can hold back your voice while you talk to it, and others don't hear your commands.

## Stream Deck, button boxes and scripts

Other programs can work your radios with a UDP message to port **9040** on the same PC. It is one line of JSON:

```json
{ "Command": 12, "RadioId": 1, "Frequency": 251.0 }
```

`RadioId` is 0 for the intercom and 1 to 10 for the radios. Frequencies are in MHz.

| Command | What it does | Needs |
|---|---|---|
| 0 | Changes the frequency by this much | `RadioId`, `Frequency` |
| 1 | Selects a radio | `RadioId` |
| 2 | Guard on or off | `RadioId` |
| 3, 4 | Channel up, channel down | `RadioId` |
| 5 | Volume, 0.0 to 1.0 | `RadioId`, `Volume` |
| 6 | Transponder on or off | `Enabled` |
| 7, 13, 8 | Mode 1, mode 2, mode 3 | `Code` |
| 9 | Mode 4 | `Enabled` |
| 10 | IDENT | `Enabled` |
| 11 | Sets guard | `RadioId`, `Enabled` |
| 12 | Sets the frequency | `RadioId`, `Frequency` |
| 14, 15 | Retransmit: change it, set it | `RadioId`, and `Enabled` for 15 |
| 16, 17 | Simultaneous transmission: change it, set it | `Enabled` for 17 |
| 18, 19 | This radio talks along: change it, set it | `RadioId`, and `Enabled` for 19 |
| 20 | Number of the intercom | `RadioId` |

The same limits count as for your keys: a radio that the cockpit controls can't be tuned this way.

SRS also sends its state several times a second to ports **7080** and **7082** as JSON, for panels that show it.

## Web pages

{: .new }
A web page on the same PC can do the same through a WebSocket on port **9041**. It is off until you name the pages that may, in `global.cfg`:

```ini
CommandListenerWebSocketOrigins=https://example.com
```

## Discord, TeamSpeak and others

SRS doesn't get in their way. Use another push-to-talk key for them.
