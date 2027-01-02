---
title: Chat commands
parent: SRS in DCS
nav_order: 6
---

# Chat commands
{: .no_toc }

In multiplayer, you can control your radios and transponder by typing in the DCS chat, which can be handy in VR. Commands work in both the team chat and the all chat. Other players can see them, so use the team chat for frequencies and codes that the other side shouldn't know.

Upper or lower case makes no difference, and you can combine several commands in one message, for one radio or for the transponder.

1. TOC
{:toc}

## Radios

Start with `SRSRADIO`, followed by the radio: `RADIO 2` changes radio 2, while `SELECT 2` also selects it.

```
SRSRADIO RADIO 2 FREQUENCY 251
SRSRADIO SELECT 1 FRQ 253.23
SRSRADIO RADIO 1 CHN UP GUARD ON
```

| Command | Short form | What it does |
|---|---|---|
| `FREQUENCY 251.5` | `FREQ`, `FRQ` | Sets the frequency in MHz |
| `CHANNEL UP`, `CHANNEL DOWN` | `CHN UP`, `CHN +`, `CHN -` | Selects the next or previous [preset channel](../client/presets.md) |
| `GUARD ON`, `GUARD OFF` | `GRD` | Turns the guard receiver on or off |
| `VOLUME 0.5` | `VOL` | Sets the volume from 0.0 to 1.0. Leave a space before the number |

These commands have the same limits as your SRS keys: you can't tune a radio that the cockpit controls, or override the cockpit's radio selector. See [SRS keys and cockpit controls](keys.md).

## Transponder

Start with `SRSTRANS`:

```
SRSTRANS POWER ON M3 7000
SRSTRANS M3 7777 M1 12 M4 ON IDENT ON
```

| Command | What it does |
|---|---|
| `POWER ON`, `POWER OFF` | Turns the transponder on or off. `PWR` also works |
| `M1 12`, `M2 1234`, `M3 7000` | Sets the code for a mode. Use `OFF` instead of a code to turn the mode off |
| `M4 ON`, `M4 OFF` | Turns mode 4 on or off |
| `IDENT ON`, `IDENT OFF` | Turns IDENT on or off |

This only works if you control the transponder in the overlay, not in the cockpit.

## The server's frequencies

On some servers, you can type `-freq` in the all chat to get a list of frequencies. The server's owner has to [set this up](../server/auto-connect.md#show-frequencies-in-the-chat).
