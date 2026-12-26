---
title: Chat commands
parent: SRS in DCS
nav_order: 5
---

# Chat commands
{: .no_toc }

In multiplayer you can work your radios and transponder from the DCS chat, for example in VR. Write in the team chat or to all. Others see what you type, so keep codes and secret frequencies to the team chat.

Capital letters don't matter, and you can put several commands in one line.

1. TOC
{:toc}

## Radios

Start with `SRSRADIO`, then say which radio: `RADIO 2` changes radio 2, and `SELECT 2` also selects it.

```
SRSRADIO RADIO 2 FREQUENCY 251
SRSRADIO SELECT 1 FRQ 253.23
SRSRADIO RADIO 1 CHN UP GUARD ON
```

| Command | Short | What it does |
|---|---|---|
| `FREQUENCY 251.5` | `FREQ`, `FRQ` | Tunes, in MHz |
| `CHANNEL UP`, `CHANNEL DOWN` | `CHN`, and `+` or `-` | The next [preset](../client/presets.md) |
| `GUARD ON`, `GUARD OFF` | `GRD` | Listens on guard too |
| `VOLUME 0.5` | `VOL` | 0.0 to 1.0. Leave a space before the number |

The same limits count as for your keys: a radio that the cockpit controls can't be tuned this way, and the cockpit's radio switch can't be overruled. See [SRS keys and cockpit controls](keys.md).

## Transponder

Start with `SRSTRANS`:

```
SRSTRANS POWER ON M3 7000
SRSTRANS M3 7777 M1 12 M4 ON IDENT ON
```

| Command | What it does |
|---|---|
| `POWER ON`, `POWER OFF` | On and off, also `PWR` |
| `M1 12`, `M2 1234`, `M3 7000` | The code of a mode. `OFF` instead of the code turns it off |
| `M4 ON`, `M4 OFF` | Mode 4 |
| `IDENT ON`, `IDENT OFF` | IDENT |

This only works if you set the transponder in the overlay, not in the cockpit.

## Frequencies of the server

A server can answer `-freq` with its frequencies, if its owner [set that up](../server/auto-connect.md#frequencies-in-the-chat).
